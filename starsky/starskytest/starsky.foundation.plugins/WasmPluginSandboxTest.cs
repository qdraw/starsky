using System;
using System.Diagnostics;
using System.Text;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.plugins.Models;
using starsky.foundation.plugins.Services;

namespace starskytest.starsky.foundation.plugins;

[TestClass]
public sealed class WasmPluginSandboxTest
{
	private static readonly byte[] Input = Encoding.UTF8.GetBytes("{\"hello\":\"world\"}");

	private static void RunSandbox(string wat, PluginLimits? limits, byte[]? input)
	{
		using var sandbox = PluginTestHelper.Sandbox(wat, limits);
		sandbox.Execute(input ?? Input, CancellationToken.None);
	}

	private static PluginException Run(string wat, PluginLimits? limits = null,
		byte[]? input = null)
	{
		// constructing is part of the run: some problems are found when loading the module
		return Assert.ThrowsExactly<PluginException>(() =>
			RunSandbox(wat, limits, input));
	}

	[TestMethod]
	public void Execute_Success_ReturnsOutput()
	{
		using var sandbox = PluginTestHelper.Sandbox(PluginTestHelper.Wat());

		var output = sandbox.Execute(Input, CancellationToken.None);

		Assert.AreEqual(PluginTestHelper.ValidOutput, Encoding.UTF8.GetString(output));
	}

	[TestMethod]
	public void Execute_CanRunRepeatedly_WithoutSharedState()
	{
		// a counter in the module would be 1,2,3 when the instance was reused
		const string wat = """
						   (module
						     (memory (export "memory") 1)
						     (global $count (mut i32) (i32.const 0))
						     (data (i32.const 1024) "x")
						     (func (export "alloc") (param i32) (result i32) (i32.const 4096))
						     (func (export "suggest_tags") (param i32 i32) (result i64)
						       (global.set $count (i32.add (global.get $count) (i32.const 1)))
						       (i64.or (i64.shl (i64.const 1024) (i64.const 32)) (i64.extend_i32_u (global.get $count)))))
						   """;
		using var sandbox = PluginTestHelper.Sandbox(wat);

		for ( var i = 0; i < 3; i++ )
		{
			Assert.HasCount(1, sandbox.Execute(Input, CancellationToken.None));
		}
	}

	[TestMethod]
	public void Execute_ReceivesTheInput()
	{
		// returns the input as output
		const string wat = """
						   (module
						     (memory (export "memory") 1)
						     (func (export "alloc") (param i32) (result i32) (i32.const 4096))
						     (func (export "suggest_tags") (param $p i32) (param $l i32) (result i64)
						       (i64.or (i64.shl (i64.extend_i32_u (local.get $p)) (i64.const 32))
						               (i64.extend_i32_u (local.get $l)))))
						   """;
		using var sandbox = PluginTestHelper.Sandbox(wat);

		var output = sandbox.Execute(Input, CancellationToken.None);

		Assert.AreSequenceEqual(Input, output);
	}

	[TestMethod]
	public void Constructor_InvalidWasmBytes_IsInvalidModule()
	{
		var exception = Assert.ThrowsExactly<PluginException>(() =>
			new WasmPluginSandbox([1, 2, 3], "suggest_tags", PluginTestHelper.Limits()));

		Assert.AreEqual(PluginErrorKind.InvalidModule, exception.Kind);
	}

	[TestMethod]
	public void Constructor_MissingAlloc_IsInvalidModule()
	{
		var exception = Run(PluginTestHelper.Wat(includeAlloc: false));

		Assert.AreEqual(PluginErrorKind.InvalidModule, exception.Kind);
	}

	[TestMethod]
	public void Constructor_MethodNotExported_IsInvalidModule()
	{
		var exception = Assert.ThrowsExactly<PluginException>(() =>
			PluginTestHelper.Sandbox(PluginTestHelper.Wat(), null, "other"));

		Assert.AreEqual(PluginErrorKind.InvalidModule, exception.Kind);
	}

	[TestMethod]
	public void Constructor_WrongMethodSignature_IsInvalidModule()
	{
		const string wat = """
						   (module
						     (memory (export "memory") 1)
						     (func (export "alloc") (param i32) (result i32) (i32.const 4096))
						     (func (export "suggest_tags") (param i32) (result i64) (i64.const 0)))
						   """;

		var exception = Assert.ThrowsExactly<PluginException>(() => PluginTestHelper.Sandbox(wat));

		Assert.AreEqual(PluginErrorKind.InvalidModule, exception.Kind);
	}

	[TestMethod]
	public void Constructor_NoMemoryExport_IsInvalidModule()
	{
		const string wat = """
						   (module
						     (func (export "alloc") (param i32) (result i32) (i32.const 0))
						     (func (export "suggest_tags") (param i32 i32) (result i64) (i64.const 0)))
						   """;

		var exception = Assert.ThrowsExactly<PluginException>(() => PluginTestHelper.Sandbox(wat));

		Assert.AreEqual(PluginErrorKind.InvalidModule, exception.Kind);
	}

	[TestMethod]
	[DataRow("wasi_snapshot_preview1", "fd_write",
		"(func (param i32 i32 i32 i32) (result i32))")] // filesystem / stdout
	[DataRow("wasi_snapshot_preview1", "environ_get", "(func (param i32 i32) (result i32))")]
	[DataRow("wasi_snapshot_preview1", "sock_send",
		"(func (param i32 i32 i32 i32 i32) (result i32))")] // network
	[DataRow("wasi_snapshot_preview1", "path_open",
		"(func (param i32 i32 i32 i32 i32 i64 i64 i32 i32) (result i32))")]
	[DataRow("env", "host_log", "(func (param i32))")] // a host function
	public void Constructor_ModuleImportsACapability_IsDenied(string module, string name,
		string type)
	{
		var wat = PluginTestHelper.Wat(top: $"(import \"{module}\" \"{name}\" {type})");

		var exception = Assert.ThrowsExactly<PluginException>(() => PluginTestHelper.Sandbox(wat));

		Assert.AreEqual(PluginErrorKind.CapabilityDenied, exception.Kind);
		Assert.AreEqual("capability-denied", exception.ErrorCode);
		Assert.Contains(name, exception.Message);
	}

	[TestMethod]
	public void Constructor_ImportedMemory_IsDenied()
	{
		const string wat = """
						   (module
						     (import "env" "memory" (memory 1))
						     (func (export "alloc") (param i32) (result i32) (i32.const 0))
						     (func (export "suggest_tags") (param i32 i32) (result i64) (i64.const 0)))
						   """;

		var exception = Assert.ThrowsExactly<PluginException>(() => PluginTestHelper.Sandbox(wat));

		Assert.AreEqual(PluginErrorKind.CapabilityDenied, exception.Kind);
	}

	[TestMethod]
	public void Execute_InfiniteLoop_StopsByFuel()
	{
		var limits = PluginTestHelper.Limits(s => s.MaxFuel = 100_000);

		var exception = Run(PluginTestHelper.Wat(methodBody: "(loop $l (br $l)) (i64.const 0)"),
			limits);

		Assert.AreEqual(PluginErrorKind.OutOfFuel, exception.Kind);
	}

	[TestMethod]
	public void Execute_InfiniteLoop_StopsByTimeWhenFuelIsHuge()
	{
		var limits = PluginTestHelper.Limits(s =>
		{
			s.MaxFuel = ulong.MaxValue / 2;
			s.MaxExecutionMilliseconds = 200;
		});
		var stopwatch = Stopwatch.StartNew();

		var exception = Run(PluginTestHelper.Wat(methodBody: "(loop $l (br $l)) (i64.const 0)"),
			limits);

		Assert.AreEqual(PluginErrorKind.Timeout, exception.Kind);
		Assert.IsLessThan(10_000, stopwatch.ElapsedMilliseconds);
	}

	[TestMethod]
	public void Execute_AfterATimeout_NextRunIsNotInterrupted()
	{
		// loops when the first input byte is '1', otherwise returns the static output
		var packed = ( 1024L << 32 ) | ( uint ) PluginTestHelper.ValidOutput.Length;
		var wat = PluginTestHelper.Wat(methodBody: $$"""
												  (if (i32.eq (i32.load8_u (local.get 0)) (i32.const 49))
												    (then (loop $l (br $l))))
												  (i64.const {{packed}})
												  """);
		var limits = PluginTestHelper.Limits(s =>
		{
			s.MaxFuel = ulong.MaxValue / 2;
			s.MaxExecutionMilliseconds = 150;
		});
		using var sandbox = PluginTestHelper.Sandbox(wat, limits);

		Assert.ThrowsExactly<PluginException>(() =>
			sandbox.Execute("1"u8.ToArray(), CancellationToken.None));
		var output = sandbox.Execute("0"u8.ToArray(), CancellationToken.None);

		Assert.AreEqual(PluginTestHelper.ValidOutput, Encoding.UTF8.GetString(output));
	}

	[TestMethod]
	public void Execute_Cancelled_StopsTheModule()
	{
		var limits = PluginTestHelper.Limits(s =>
		{
			s.MaxFuel = ulong.MaxValue / 2;
			s.MaxExecutionMilliseconds = 30_000;
		});
		using var sandbox = PluginTestHelper.Sandbox(
			PluginTestHelper.Wat(methodBody: "(loop $l (br $l)) (i64.const 0)"), limits);
		using var cancellation = new CancellationTokenSource(150);

		var exception = Assert.ThrowsExactly<PluginException>(() =>
			sandbox.Execute(Input, cancellation.Token));

		Assert.AreEqual(PluginErrorKind.Cancelled, exception.Kind);
	}

	[TestMethod]
	public void Execute_AlreadyCancelled_Throws()
	{
		using var sandbox = PluginTestHelper.Sandbox(PluginTestHelper.Wat());
		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();

		Assert.ThrowsExactly<OperationCanceledException>(() =>
			sandbox.Execute(Input, cancellation.Token));
	}

	[TestMethod]
	public void Execute_InitialMemoryAboveLimit_CanNotStart()
	{
		// 1000 pages = 64 MB, the default limit is 16 MiB
		var exception = Run(PluginTestHelper.Wat(memoryPages: 1000));

		Assert.AreEqual(PluginErrorKind.MemoryLimit, exception.Kind);
	}

	[TestMethod]
	public void Execute_MemoryGrowAboveLimit_IsRefused()
	{
		// traps when memory.grow is refused (returns -1)
		const string body = """
							(if (i32.eq (memory.grow (i32.const 1000)) (i32.const -1)) (then unreachable))
							(i64.const 0)
							""";

		var exception = Run(PluginTestHelper.Wat(methodBody: body));

		Assert.AreEqual(PluginErrorKind.Trap, exception.Kind);
	}

	[TestMethod]
	public void Execute_MemoryGrowWithinLimit_Works()
	{
		var length = PluginTestHelper.ValidOutput.Length;
		var body = $$"""
					 (if (i32.eq (memory.grow (i32.const 10)) (i32.const -1)) (then unreachable))
					 (i64.const {{( 1024L << 32 ) | ( uint ) length}})
					 """;
		using var sandbox = PluginTestHelper.Sandbox(PluginTestHelper.Wat(methodBody: body));

		Assert.HasCount(length, sandbox.Execute(Input, CancellationToken.None));
	}

	[TestMethod]
	public void Execute_Trap_IsReported()
	{
		var exception = Run(PluginTestHelper.Wat(methodBody: "unreachable"));

		Assert.AreEqual(PluginErrorKind.Trap, exception.Kind);
		Assert.AreEqual("trap", exception.ErrorCode);
	}

	[TestMethod]
	public void Execute_StackOverflow_IsATrapNotACrash()
	{
		const string top = "(func $f (result i32) (i32.add (call $f) (i32.const 1)))";
		var exception = Run(PluginTestHelper.Wat(top: top, methodBody: "(drop (call $f)) (i64.const 0)"));

		Assert.AreEqual(PluginErrorKind.Trap, exception.Kind);
	}

	[TestMethod]
	public void Execute_InputTooLarge_IsRefusedBeforeRunning()
	{
		var limits = PluginTestHelper.Limits(s => s.MaxInputBytes = 10);

		var exception = Run(PluginTestHelper.Wat(), limits);

		Assert.AreEqual(PluginErrorKind.InputTooLarge, exception.Kind);
	}

	[TestMethod]
	public void Execute_OutputTooLarge_IsRefused()
	{
		var limits = PluginTestHelper.Limits(s => s.MaxOutputBytes = 8);

		var exception = Run(PluginTestHelper.Wat(), limits);

		Assert.AreEqual(PluginErrorKind.OutputTooLarge, exception.Kind);
	}

	[TestMethod]
	public void Execute_HugeOutputLength_IsRefusedWithoutReading()
	{
		// length 0xFFFFFFFF
		var exception = Run(PluginTestHelper.Wat(
			methodBody: $"(i64.const {( 1024L << 32 ) | 0xFFFFFFFFL})"));

		Assert.AreEqual(PluginErrorKind.OutputTooLarge, exception.Kind);
	}

	[TestMethod]
	public void Execute_OutputOutsideMemory_IsRefused()
	{
		// memory is 65536 bytes, 65000 + 1000 is outside
		var exception = Run(PluginTestHelper.Wat(
			methodBody: $"(i64.const {( 65000L << 32 ) | 1000L})"));

		Assert.AreEqual(PluginErrorKind.InvalidOutput, exception.Kind);
	}

	[TestMethod]
	public void Execute_AllocReturnsPointerOutsideMemory_IsRefused()
	{
		const string wat = """
						   (module
						     (memory (export "memory") 1)
						     (func (export "alloc") (param i32) (result i32) (i32.const 65530))
						     (func (export "suggest_tags") (param i32 i32) (result i64) (i64.const 0)))
						   """;

		var exception = Run(wat);

		Assert.AreEqual(PluginErrorKind.InvalidOutput, exception.Kind);
	}

	[TestMethod]
	public void Execute_StartFunctionThatLoopsForever_IsInterrupted()
	{
		var limits = PluginTestHelper.Limits(s => s.MaxFuel = 100_000);
		const string wat = """
						   (module
						     (memory (export "memory") 1)
						     (func $start (loop $l (br $l)))
						     (start $start)
						     (func (export "alloc") (param i32) (result i32) (i32.const 4096))
						     (func (export "suggest_tags") (param i32 i32) (result i64) (i64.const 0)))
						   """;

		var exception = Run(wat, limits);

		Assert.AreEqual(PluginErrorKind.OutOfFuel, exception.Kind);
	}
}

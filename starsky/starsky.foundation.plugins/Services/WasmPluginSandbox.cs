using System;
using System.Linq;
using System.Threading;
using Wasmtime;
using starsky.foundation.plugins.Models;
using Module = Wasmtime.Module;

namespace starsky.foundation.plugins.Services;

/// <summary>
///     One compiled plugin module. Every call gets a fresh Store (no state is shared between
///     calls) and an EMPTY Linker: no WASI, no host functions, no preopened directories, no
///     environment variables and no sockets exist for the guest. Modules that declare any import
///     are refused when loading.
///     ABI (all numbers are i32 unless noted):
///     - export memory "memory"
///     - export "alloc"(size) -> ptr: the host copies the UTF-8 JSON event there
///     - export {method}(ptr, len) -> i64: (outPtr &lt;&lt; 32) | outLen, UTF-8 JSON result
/// </summary>
public sealed class WasmPluginSandbox : IDisposable
{
	private const int MaxTableElements = 10_000;
	private const int MaxStackBytes = 512 * 1024;
	private readonly Engine _engine;
	private readonly object _gate = new();
	private readonly PluginLimits _limits;
	private readonly string _method;
	private readonly Module _module;

	/// <exception cref="PluginException">InvalidModule or CapabilityDenied</exception>
	public WasmPluginSandbox(byte[] wasm, string method, PluginLimits limits)
	{
		_limits = limits;
		_method = method;

		using var config = new Config()
			.WithFuelConsumption(true)
			.WithEpochInterruption(true)
			.WithMaximumStackSize(MaxStackBytes)
			.WithDebugInfo(false)
			.WithWasmThreads(false);
		_engine = new Engine(config);

		try
		{
			_module = Module.FromBytes(_engine, "plugin", wasm);
		}
		catch ( Exception exception ) when ( exception is not OutOfMemoryException )
		{
			_engine.Dispose();
			throw new PluginException(PluginErrorKind.InvalidModule,
				"module can not be compiled (is it a valid .wasm file?)", exception);
		}

		try
		{
			ValidateShape();
		}
		catch
		{
			_module.Dispose();
			_engine.Dispose();
			throw;
		}
	}

	public void Dispose()
	{
		lock ( _gate )
		{
			_module.Dispose();
			_engine.Dispose();
		}
	}

	private void ValidateShape()
	{
		if ( _module.Imports.Count > 0 )
		{
			var first = _module.Imports[0];
			throw new PluginException(PluginErrorKind.CapabilityDenied,
				$"module imports '{first.ModuleName}.{first.Name}', plugins have no host " +
				$"functions, WASI, filesystem, network or environment access " +
				$"({_module.Imports.Count} import(s))");
		}

		if ( _module.Exports.OfType<MemoryExport>().All(e => e.Name != PluginConstants.MemoryExport) )
		{
			throw new PluginException(PluginErrorKind.InvalidModule,
				$"module must export memory '{PluginConstants.MemoryExport}'");
		}

		var memory = _module.Exports.OfType<MemoryExport>()
			.First(e => e.Name == PluginConstants.MemoryExport);
		if ( memory.Is64Bit )
		{
			throw new PluginException(PluginErrorKind.InvalidModule, "64-bit memory is not supported");
		}

		RequireFunction(PluginConstants.AllocExport, [ValueKind.Int32], [ValueKind.Int32]);
		RequireFunction(_method, [ValueKind.Int32, ValueKind.Int32], [ValueKind.Int64]);
	}

	private void RequireFunction(string name, ValueKind[] parameters, ValueKind[] results)
	{
		var function = _module.Exports.OfType<FunctionExport>().FirstOrDefault(e => e.Name == name);
		if ( function == null ||
			 !function.Parameters.SequenceEqual(parameters) ||
			 !function.Results.SequenceEqual(results) )
		{
			throw new PluginException(PluginErrorKind.InvalidModule,
				$"module must export function '{name}' with signature " +
				$"({string.Join(", ", parameters)}) -> ({string.Join(", ", results)})");
		}
	}

	/// <summary>
	///     Run the plugin once. Calls are serialized per plugin, because wall-clock interruption
	///     (epochs) is a property of the engine.
	/// </summary>
	/// <exception cref="PluginException">every expected failure</exception>
	public byte[] Execute(ReadOnlySpan<byte> input, CancellationToken cancellationToken)
	{
		if ( input.Length > _limits.MaxInputBytes )
		{
			throw new PluginException(PluginErrorKind.InputTooLarge,
				$"input is {input.Length} bytes, the limit is {_limits.MaxInputBytes}");
		}

		cancellationToken.ThrowIfCancellationRequested();

		lock ( _gate )
		{
			using var store = new Store(_engine);
			store.SetLimits(_limits.MaxMemoryBytes, MaxTableElements, 1, 10, 1);
			store.Fuel = _limits.MaxFuel;
			store.SetEpochDeadline(1);

			var timedOut = false;
			using var timer = new Timer(_ =>
			{
				timedOut = true;
				_engine.IncrementEpoch();
			}, null, _limits.MaxExecutionMilliseconds, Timeout.Infinite);
			var cancelRegistration = cancellationToken.Register(_engine.IncrementEpoch);

			try
			{
				return Run(store, input);
			}
			catch ( TrapException exception )
			{
				throw MapTrap(exception, timedOut, cancellationToken);
			}
			catch ( WasmtimeException exception )
			{
				// instantiation failures: for example a memory that is larger than the limit
				throw new PluginException(PluginErrorKind.MemoryLimit,
					"module could not be instantiated within the resource limits", exception);
			}
			finally
			{
				// wait for a running callback, so it can not interrupt the next execution
				using var timerDone = new ManualResetEvent(false);
				timer.Dispose(timerDone);
				timerDone.WaitOne();
				cancelRegistration.Dispose();
			}
		}
	}

	private static PluginException MapTrap(TrapException exception, bool timedOut,
		CancellationToken cancellationToken)
	{
		switch ( exception.Type )
		{
			case TrapCode.OutOfFuel:
				return new PluginException(PluginErrorKind.OutOfFuel,
					"execution budget (fuel) exhausted", exception);
			case TrapCode.Interrupt when cancellationToken.IsCancellationRequested && !timedOut:
				return new PluginException(PluginErrorKind.Cancelled, "execution cancelled",
					exception);
			case TrapCode.Interrupt:
				return new PluginException(PluginErrorKind.Timeout,
					"execution time limit exceeded", exception);
			default:
				return new PluginException(PluginErrorKind.Trap,
					$"plugin trapped: {exception.Type}", exception);
		}
	}

	private byte[] Run(Store store, ReadOnlySpan<byte> input)
	{
		// nothing is defined on the linker on purpose
		using var linker = new Linker(_engine);
		var instance = linker.Instantiate(store, _module);

		var memory = instance.GetMemory(PluginConstants.MemoryExport)
					 ?? throw new PluginException(PluginErrorKind.InvalidModule, "no memory");
		var alloc = instance.GetFunction(PluginConstants.AllocExport)
					?? throw new PluginException(PluginErrorKind.InvalidModule, "no alloc");
		var method = instance.GetFunction(_method)
					 ?? throw new PluginException(PluginErrorKind.InvalidModule, "no method");

		var inputPtr = Convert.ToInt32(alloc.Invoke(input.Length));
		if ( !InBounds(memory, inputPtr, input.Length) )
		{
			throw new PluginException(PluginErrorKind.InvalidOutput,
				"alloc returned a pointer outside the memory");
		}

		input.CopyTo(memory.GetSpan(inputPtr, input.Length));

		var packed = Convert.ToInt64(method.Invoke(inputPtr, input.Length));
		var outPtr = ( int ) ( ( ulong ) packed >> 32 );
		var outLen = ( int ) ( ( ulong ) packed & 0xFFFFFFFF );

		if ( outLen < 0 || outLen > _limits.MaxOutputBytes )
		{
			throw new PluginException(PluginErrorKind.OutputTooLarge,
				$"output is larger than the limit of {_limits.MaxOutputBytes} bytes");
		}

		if ( outPtr < 0 || !InBounds(memory, outPtr, outLen) )
		{
			throw new PluginException(PluginErrorKind.InvalidOutput,
				"output points outside the plugin memory");
		}

		return memory.GetSpan(outPtr, outLen).ToArray();
	}

	private static bool InBounds(Memory memory, int ptr, int length)
	{
		return ptr >= 0 && length >= 0 && ( long ) ptr + length <= memory.GetLength();
	}
}

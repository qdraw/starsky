using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.storage.Storage;
using starskyfilehashcli;
using starskytest.FakeMocks;

namespace starskytest.starskyfilehashcli;

[TestClass]
public sealed class FileHashCommandLineServiceTest
{
	private string _dir = string.Empty;

	[TestInitialize]
	public void Initialize()
	{
		_dir = Path.Combine(Path.GetTempPath(), "starskyfilehashcli_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_dir);
	}

	[TestCleanup]
	public void Cleanup()
	{
		if ( Directory.Exists(_dir) )
		{
			Directory.Delete(_dir, true);
		}
	}

	private static (int Code, string Out, string Err) Run(params string[] args)
	{
		var logger = new FakeIWebLogger();
		var output = new StringWriter();
		var error = new StringWriter();
		var code = new FileHashCommandLineService(new StorageHostFullPathFilesystem(logger), logger, output, error).Run(args);
		return ( code, output.ToString(), error.ToString() );
	}

	private string WriteFile(string name, byte[] content)
	{
		var path = Path.Combine(_dir, name);
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllBytes(path, content);
		return path;
	}

	/// <summary>
	///     pat(n, seed) from the FileHash specification
	/// </summary>
	private static byte[] Pattern(int length, int seed = 0)
	{
		return Enumerable.Range(0, length).Select(i => ( byte ) ( i * 31 + 7 + seed )).ToArray();
	}

	[TestMethod]
	public void Help_ReturnsOk()
	{
		var result = Run("--help");
		Assert.AreEqual(FileHashCommandLineService.ExitOk, result.Code);
		Assert.Contains("Usage: starskyfilehashcli", result.Out);
	}

	[TestMethod]
	public void Version_ReturnsOk()
	{
		var result = Run("--version");
		Assert.AreEqual(FileHashCommandLineService.ExitOk, result.Code);
		Assert.IsFalse(string.IsNullOrWhiteSpace(result.Out));
	}

	[TestMethod]
	[DataRow]
	[DataRow("--mode")]
	[DataRow("--mode", "nope", "file.bin")]
	[DataRow("--unknown", "file.bin")]
	public void InvalidArguments_ReturnsUsage(params string[] args)
	{
		var result = Run(args);
		Assert.AreEqual(FileHashCommandLineService.ExitUsage, result.Code);
		Assert.AreNotEqual(string.Empty, result.Err);
	}

	[TestMethod]
	[DataRow("subpath", "3DT24YB7JWSLQYWNW6PIQCUFIM")]
	[DataRow("host", "2L6IZT7JSSH2ZR6G2RYJQNLRGU")]
	public void SmallFile_MatchesSpecificationVectors(string mode, string expected)
	{
		// f01_small.bin = pat(100)
		var path = WriteFile("f01_small.bin", Pattern(100));
		var result = Run("--mode", mode, path);

		Assert.AreEqual(FileHashCommandLineService.ExitOk, result.Code);
		var columns = result.Out.TrimEnd().Split('\t');
		Assert.AreEqual(mode, columns[0]);
		Assert.AreEqual(expected, columns[1]);
		Assert.AreEqual("true", columns[2]);
		Assert.AreEqual(Path.GetFullPath(path), columns[3]);
	}

	[TestMethod]
	public void EmptyFile_BothModes_DiffersBecauseOfPadding()
	{
		var path = WriteFile("f02_empty.bin", []);
		var result = Run("--mode", "both", path);

		var lines = result.Out.TrimEnd().Split('\n').Select(l => l.TrimEnd('\r').Split('\t'))
			.ToList();
		Assert.HasCount(2, lines);
		Assert.AreEqual("O24XH55ZCCRCEVRBFRR23N5BAM", lines.Single(l => l[0] == "subpath")[1]);
		Assert.AreEqual("2QOYZWMPACZAJ2MABGMOZ6CCPY", lines.Single(l => l[0] == "host")[1]);
	}

	[TestMethod]
	public void Directory_IsNotRecursiveByDefault()
	{
		WriteFile("a.bin", Pattern(10));
		WriteFile("sub/b.bin", Pattern(20));

		var flat = Run(_dir);
		Assert.HasCount(1, flat.Out.TrimEnd().Split('\n'));

		var recursive = Run("-r", _dir);
		Assert.HasCount(2, recursive.Out.TrimEnd().Split('\n'));
	}

	[TestMethod]
	public void MissingFile_ReturnsFileFailed_WithRealFalse()
	{
		var path = Path.Combine(_dir, "missing.bin");
		var result = Run(path);

		Assert.AreEqual(FileHashCommandLineService.ExitFileFailed, result.Code);
		Assert.Contains("Not found", result.Err);
		Assert.AreEqual("false", result.Out.TrimEnd().Split('\t')[2]);
	}

	[TestMethod]
	public void Json_OutputsArray()
	{
		var path = WriteFile("f04_130k.bin", Pattern(130000));
		var result = Run("--json", path);

		Assert.AreEqual(FileHashCommandLineService.ExitOk, result.Code);
		using var doc = JsonDocument.Parse(result.Out);
		var item = doc.RootElement[0];
		Assert.AreEqual("subpath", item.GetProperty("mode").GetString());
		Assert.AreEqual("HCY56S5STTYV2KGQPM77JJLNIY", item.GetProperty("hash").GetString());
		Assert.IsTrue(item.GetProperty("real").GetBoolean());
	}

	[TestMethod]
	public void Tenant_DoesNotChangeTheHash()
	{
		var path = WriteFile("tenant.bin", Pattern(130000));
		var withoutTenant = Run(path);
		var withTenant = Run("--tenant", "acme", path);

		Assert.AreEqual(FileHashCommandLineService.ExitOk, withTenant.Code);
		Assert.AreEqual(withoutTenant.Out, withTenant.Out);
	}

	[TestMethod]
	[DataRow("Acme")]
	[DataRow("../acme")]
	public void Tenant_Invalid_IsUsageError(string tenant)
	{
		var path = WriteFile("tenant-invalid.bin", Pattern(10));
		var result = Run("--tenant", tenant, path);

		Assert.AreEqual(FileHashCommandLineService.ExitUsage, result.Code);
		Assert.Contains("--tenant needs a tenant id", result.Err);
	}

	[TestMethod]
	public void Tenant_Missing_IsUsageError()
	{
		var result = Run("--tenant");

		Assert.AreEqual(FileHashCommandLineService.ExitUsage, result.Code);
	}
}

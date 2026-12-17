using Microsoft.VisualStudio.TestTools.UnitTesting;
using starskyfilehashcli;

namespace starskytest.starskyfilehashcli;

[TestClass]
public sealed class ProgramTest
{
	[TestMethod]
	public void Main_Help_ReturnsOk()
	{
		Assert.AreEqual(FileHashCommandLineService.ExitOk, Program.Main(["--help"]));
	}

	[TestMethod]
	public void Main_NoArguments_ReturnsUsage()
	{
		Assert.AreEqual(FileHashCommandLineService.ExitUsage, Program.Main([]));
	}
}

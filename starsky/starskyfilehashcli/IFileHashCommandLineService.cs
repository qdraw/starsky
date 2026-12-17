namespace starskyfilehashcli;

public interface IFileHashCommandLineService
{
	/// <summary>
	///     Run the command line
	/// </summary>
	/// <param name="args">command line arguments</param>
	/// <returns>exit code</returns>
	int Run(string[] args);
}

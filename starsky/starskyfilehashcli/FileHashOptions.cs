using System.Collections.Generic;

namespace starskyfilehashcli;

public sealed class FileHashOptions
{
	public FileHashOptions(string mode, bool recursive, bool json, List<string> paths)
	{
		Mode = mode;
		Recursive = recursive;
		Json = json;
		Paths = paths;
	}

	public string Mode { get; }
	public bool Recursive { get; }
	public bool Json { get; }
	public List<string> Paths { get; }
}

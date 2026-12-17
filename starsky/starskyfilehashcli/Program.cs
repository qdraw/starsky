using System;
using starsky.foundation.platform.Services;
using starsky.foundation.storage.Storage;

namespace starskyfilehashcli;

public static class Program
{
	public static int Main(string[] args)
	{
		var logger = new WebLogger();
		return new FileHashCommandLineService(new StorageHostFullPathFilesystem(logger), logger,
			Console.Out, Console.Error).Run(args);
	}
}

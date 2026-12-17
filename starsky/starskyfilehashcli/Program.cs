using System;
using starsky.foundation.platform.Services;

namespace starskyfilehashcli;

public static class Program
{
	public static int Main(string[] args)
	{
		return new FileHashCommandLineService(new WebLogger(), Console.Out, Console.Error)
			.Run(args);
	}
}

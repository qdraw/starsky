using System.ComponentModel;
using Medallion.Shell;
using starsky.foundation.platform.Interfaces;
using static Medallion.Shell.Shell;

namespace starsky.foundation.video.Process;

public class FfmpegRunner(string ffMpegPath, IWebLogger logger)
{
	/// <param name="fullFilePath">input file</param>
	/// <param name="ffmpegInputArguments">passed to ffmpeg</param>
	/// <param name="format">output format, e.g. image2</param>
	/// <param name="failureIsExpected">a failure is a normal outcome (e.g. no cover art), so it is not logged as an error</param>
	public async Task<(Stream, bool)> RunProcessAsync(string fullFilePath,
		string ffmpegInputArguments, string format, bool failureIsExpected = false)
	{
		ArgumentNullException.ThrowIfNull(fullFilePath);

		var argumentsWithPipeEnd =
			$"-i \"{fullFilePath}\" {ffmpegInputArguments} -f {format} pipe:1";

		var memoryStream = new MemoryStream();

		try
		{
			var command = Default.Run(ffMpegPath,
				options: opts =>
				{
					opts.StartInfo(si =>
						si.Arguments = argumentsWithPipeEnd);
				}) > memoryStream;

			var result = await command.Task;

			await LogInformationOrError(command, result, argumentsWithPipeEnd,
				failureIsExpected);

			memoryStream.Seek(0, SeekOrigin.Begin);

			return (memoryStream, result.Success);
		}
		catch ( Win32Exception exception )
		{
			throw new ArgumentException("Error when trying to start the ffmpeg process.  " +
										"Please make sure ffmpeg is installed, and its path is properly " +
										"specified in the options. - " +
										$" {ffMpegPath} {argumentsWithPipeEnd}", exception);
		}
	}

	private async Task LogInformationOrError(Command command, CommandResult result,
		string argumentsWithPipeEnd, bool failureIsExpected)
	{
		if ( !result.Success && failureIsExpected )
		{
			// the ffmpeg banner is large, so it is not read here
			logger.LogDebug($"[FfmpegRunProcessAsync] expected failure ~ ffmpeg " +
							$"{argumentsWithPipeEnd}");
			return;
		}

		if ( !result.Success )
		{
			var error = await command.StandardError.ReadToEndAsync();

			logger.LogError($"[FfmpegRunProcessAsync] {result.Success} ~ ffmpeg " +
							$"{argumentsWithPipeEnd} " +
							$"run with result: \n {error}  ~ ");
			return;
		}

		logger.LogInformation($"[FfmpegRunProcessAsync] {result.Success} ~ ffmpeg " +
							  $"{argumentsWithPipeEnd} " +
							  $"run with result: {result.Success}  ~ ");
	}
}

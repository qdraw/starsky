using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using build;
using Serilog;
using static SimpleExec.Command;
using static build.Build;

namespace helpers;

public static class OpenApiHelper
{
	const string OpenApiJsonRelativePath = "documentation/static/openapi/openapi.json";

	/// <summary>
	///     Starts the web app once with the OpenAPI export enabled (it exits afterwards),
	///     copies the result to the documentation and regenerates the markdown
	///     Same steps as the pipeline: .github/workflows/webapp-update-openapi-dotnet.yml
	/// </summary>
	/// <param name="configuration">Debug or Release</param>
	/// <param name="noOpenApi">skip this step if true</param>
	public static void Generate(Configuration configuration, bool noOpenApi)
	{
		if ( noOpenApi )
		{
			Log.Information("skip the flag: --open-api is not used");
			return;
		}

		var solutionParent = WorkingDirectory.GetSolutionParentFolder();
		var repositoryRoot = Directory.GetParent(solutionParent)!.FullName;
		var webAppFolder = Path.Combine(solutionParent, "starsky");
		var configurationName = configuration.ToString();

		// A previous export would be copied if this run fails to write a new one
		var tempFolderGlob = Path.Combine(webAppFolder, "bin", configurationName);
		DeleteExistingExports(tempFolderGlob);

		// Only the web app is needed; the front-end (clientapp) is not part of the OpenAPI export
		Log.Information("Next: build web app for the OpenAPI export");
		Run("dotnet", $"build --nologo --configuration {configurationName}", webAppFolder);

		// Port 4000 (dev server) is often in use, so pick a free one for this run
		var port = GetFreePort();
		Log.Information("Next: export OpenAPI definitions on port {Port}", port);
		Run("dotnet", $"run --no-build --no-launch-profile --configuration {configurationName}",
			webAppFolder, env =>
			{
				env["ASPNETCORE_URLS"] = $"http://127.0.0.1:{port}";
				env["app__AddOpenApi"] = "true";
				env["app__AddOpenApiExport"] = "true";
				env["app__AddOpenApiExportExitAfter"] = "true";
				env["app__SyncOnStartup"] = "false";
				env["app__thumbnailGenerationIntervalInMinutes"] = "0";
				env["app__EnablePackageTelemetry"] = "false";
				env["app__useDiskWatcher"] = "false";
				env["app__GeoFilesSkipDownloadOnStartup"] = "true";
				env["app__ExiftoolSkipDownloadOnStartup"] = "true";
				env["app__ThumbnailCleanupSkipOnStartup"] = "true";
				// Also overrides an empty value inherited from the shell, which fails bool parsing
				env["app__FfmpegSkipPreflightCheck"] = "true";
			});

		var exported = FindExports(tempFolderGlob).FirstOrDefault();
		if ( exported == null )
		{
			throw new FileNotFoundException(
				"OpenAPI export not found (starsky.json) in " + tempFolderGlob);
		}

		var target = Path.Combine(repositoryRoot, OpenApiJsonRelativePath);
		File.Copy(exported, target, true);
		Log.Information("Copied {Source} to {Target}", exported, target);

		Run(NodeBaseCommand, "scripts/openapi.js", Path.Combine(repositoryRoot, "documentation"));
	}

	static int GetFreePort()
	{
		// Port 0 lets the OS choose; released again before the web app binds to it
		var listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		try
		{
			return ( ( IPEndPoint ) listener.LocalEndpoint ).Port;
		}
		finally
		{
			listener.Stop();
		}
	}

	static string[] FindExports(string binConfigurationFolder) =>
		!Directory.Exists(binConfigurationFolder)
			? []
			: Directory.GetFiles(binConfigurationFolder, "starsky.json",
				SearchOption.AllDirectories).Where(p =>
				Path.GetFileName(Path.GetDirectoryName(p)) == "temp").ToArray();

	static void DeleteExistingExports(string binConfigurationFolder)
	{
		foreach ( var file in FindExports(binConfigurationFolder) )
		{
			File.Delete(file);
		}
	}
}

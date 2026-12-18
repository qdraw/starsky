using System.Runtime.InteropServices;
using starsky.foundation.injection;
using starsky.foundation.native.Trash.Helpers;
using starsky.foundation.native.Trash.Interfaces;
using starsky.foundation.platform.Architecture;

namespace starsky.foundation.native.Trash;

[Service(typeof(ITrashService), InjectionLifetime = InjectionLifetime.Scoped)]
public class TrashService : ITrashService
{
	/// <summary>
	///     Is the system trash supported
	/// </summary>
	/// <returns>true if supported, false if not supported</returns>
	public bool DetectToUseSystemTrash()
	{
		return DetectToUseSystemTrashInternal(RuntimeInformation.IsOSPlatform,
			Environment.UserInteractive,
			Environment.UserName);
	}

	/// <summary>
	///     Does not check if the file exists
	///     Trash file for macOS, Windows and Linux (FreeDesktop.org trash)
	/// </summary>
	/// <param name="fullPath">system path</param>
	/// <returns>operation succeed (NOT if file is gone)</returns>
	public bool? Trash(string fullPath)
	{
		return Trash([fullPath]);
	}

	public bool? Trash(List<string> fullPaths)
	{
		var currentPlatform = OperatingSystemHelper.GetPlatform();
		var macOsTrash = MacOsTrashBindingHelper.Trash(fullPaths, currentPlatform);
		var (windowsTrash, _) = WindowsShellTrashBindingHelper.Trash(fullPaths, currentPlatform);
		var linuxTrash = LinuxTrashHelper.Trash(fullPaths, currentPlatform);
		// only the helper of the current platform returns a value; no `??` chain, so
		// there are no branches that can only be reached on another OS
		return new[] { macOsTrash, windowsTrash, linuxTrash }.FirstOrDefault(result =>
			result.HasValue);
	}

	/// <summary>
	///     Is the system trash supported
	/// </summary>
	/// <param name="runtimeInformationIsOsPlatform">RuntimeInformation.IsOSPlatform</param>
	/// <param name="environmentUserInteractive">Environment.UserInteractive</param>
	/// <param name="environmentUserName">Environment.UserName</param>
	/// <param name="hasDesktopSession">Linux only: overwrite the desktop session detection</param>
	/// <returns>true if supported, false if not supported</returns>
	internal static bool DetectToUseSystemTrashInternal(
		IsOsPlatformDelegate runtimeInformationIsOsPlatform,
		bool environmentUserInteractive,
		string environmentUserName,
		bool? hasDesktopSession = null)
	{
		// ReSharper disable once ConvertIfStatementToReturnStatement
		if ( runtimeInformationIsOsPlatform(OSPlatform.FreeBSD) ||
			 environmentUserName == "root" || !environmentUserInteractive )
		{
			return false;
		}

		if ( runtimeInformationIsOsPlatform(OSPlatform.Linux) )
		{
			// Environment.UserInteractive is always true on Unix, so a headless server
			// is detected by the lack of a desktop session; it keeps the internal trash
			return ( hasDesktopSession ?? LinuxTrashHelper.HasDesktopSession() ) &&
				   LinuxTrashHelper.IsTrashAvailable();
		}

		// ReSharper disable once InvertIf
		if ( runtimeInformationIsOsPlatform(OSPlatform.Windows) )
		{
			var (driveHasBin, _, _) = WindowsShellTrashBindingHelper.DriveHasRecycleBin();
			return driveHasBin;
		}

		return true;
	}

	/// <summary>
	///     Use to overwrite the RuntimeInformation.IsOSPlatform
	/// </summary>
	internal delegate bool IsOsPlatformDelegate(OSPlatform osPlatform);
}

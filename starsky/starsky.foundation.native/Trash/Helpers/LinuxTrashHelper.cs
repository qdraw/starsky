using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace starsky.foundation.native.Trash.Helpers;

/// <summary>
///     Trash a file on Linux following the FreeDesktop.org Trash specification
///     (GNOME/Nautilus, KDE/Dolphin, XFCE/Thunar, Cinnamon, MATE, etc. all read this location)
///     so the item shows up in the desktop's own trash and can be restored from there.
///     @see: https://specifications.freedesktop.org/trash-spec/latest/
///     Only the home trash ($XDG_DATA_HOME/Trash) is used; when the file lives on another
///     device it is copied and then removed.
///     There is NO check if the file exists; a missing file returns false.
/// </summary>
public static class LinuxTrashHelper
{
	private const string FilesFolder = "files";
	private const string InfoFolder = "info";

	/// <summary>
	///     Trash endpoint
	/// </summary>
	/// <param name="filesFullPath">list of paths</param>
	/// <param name="platform">current os</param>
	/// <param name="dataHome">overwrite for XDG_DATA_HOME (used in tests)</param>
	/// <param name="fileSystem">overwrite the file operations (used in tests)</param>
	/// <returns>null if not Linux, otherwise true if every item is trashed</returns>
	internal static bool? Trash(List<string> filesFullPath, OSPlatform platform,
		string? dataHome = null, LinuxTrashFileSystem? fileSystem = null)
	{
		if ( platform != OSPlatform.Linux )
		{
			return null;
		}

		var fs = fileSystem ?? new LinuxTrashFileSystem();
		var trashRoot = Path.Combine(dataHome ?? GetDataHome(), "Trash");
		try
		{
			fs.CreateDirectory(Path.Combine(trashRoot, FilesFolder));
			fs.CreateDirectory(Path.Combine(trashRoot, InfoFolder));
		}
		catch ( Exception exception ) when ( exception is IOException
			or UnauthorizedAccessException )
		{
			return false;
		}

		return filesFullPath.Aggregate(true,
			(current, path) => TrashSingle(path, trashRoot, fs) && current);
	}

	/// <summary>
	///     Is there a graphical session (X11 or Wayland), so a user can open the trash
	/// </summary>
	internal static bool HasDesktopSession()
	{
		return !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")) ||
			   !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));
	}

	/// <summary>
	///     Is the home trash usable (creatable and writable)
	/// </summary>
	internal static bool IsTrashAvailable(string? dataHome = null,
		LinuxTrashFileSystem? fileSystem = null)
	{
		var fs = fileSystem ?? new LinuxTrashFileSystem();
		try
		{
			var trashRoot = Path.Combine(dataHome ?? GetDataHome(), "Trash");
			foreach ( var folder in new[] { FilesFolder, InfoFolder } )
			{
				var path = Path.Combine(trashRoot, folder);
				fs.CreateDirectory(path);
				// CreateDirectory succeeds on an existing read-only folder, so probe by writing
				var probe = Path.Combine(path, $".starsky-probe-{Guid.NewGuid():N}");
				using var _ = new FileStream(probe, FileMode.CreateNew, FileAccess.Write,
					FileShare.None, 1, FileOptions.DeleteOnClose);
			}

			return true;
		}
		catch ( Exception exception ) when ( exception is IOException
			or UnauthorizedAccessException )
		{
			return false;
		}
	}

	/// <summary>
	///     $XDG_DATA_HOME or ~/.local/share
	/// </summary>
	internal static string GetDataHome()
	{
		// Flatpak points XDG_DATA_HOME to the sandbox (~/.var/app/<id>/data); the desktop's
		// trash lives in the host's data home, which Flatpak exposes as HOST_XDG_DATA_HOME.
		var isFlatpak = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("FLATPAK_ID"));
		var dataHome = Environment.GetEnvironmentVariable(isFlatpak
			? "HOST_XDG_DATA_HOME"
			: "XDG_DATA_HOME");
		// the spec says that a relative path must be ignored
		if ( !string.IsNullOrWhiteSpace(dataHome) && Path.IsPathRooted(dataHome) )
		{
			return dataHome;
		}

		return Path.Combine(
			Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
			".local", "share");
	}

	private static bool TrashSingle(string fullPath, string trashRoot,
		LinuxTrashFileSystem fs)
	{
		var isDirectory = Directory.Exists(fullPath);
		if ( !isDirectory && !File.Exists(fullPath) )
		{
			return false;
		}

		try
		{
			var trimmed = fullPath.TrimEnd(Path.DirectorySeparatorChar);
			var (name, infoPath) = ReserveName(Path.GetFileName(trimmed), trashRoot);
			var targetPath = Path.Combine(trashRoot, FilesFolder, name);

			// the .trashinfo file is created first, so the name stays reserved
			File.WriteAllText(infoPath, CreateTrashInfo(Path.GetFullPath(trimmed)),
				new UTF8Encoding(false));

			try
			{
				MoveToTarget(trimmed, targetPath, isDirectory, fs);
			}
			catch
			{
				// keep the info file when a complete copy stays in the trash,
				// otherwise that item would be invisible to the desktop's trash
				if ( !File.Exists(targetPath) && !Directory.Exists(targetPath) )
				{
					File.Delete(infoPath);
				}

				throw;
			}

			return true;
		}
		catch ( Exception exception ) when ( exception is IOException
			or UnauthorizedAccessException or ArgumentException
			or NotSupportedException or System.Security.SecurityException )
		{
			return false;
		}
	}

	/// <summary>
	///     Find a name that is free in both files/ and info/
	///     FileMode.CreateNew makes this race-free against other processes
	/// </summary>
	private static (string name, string infoPath) ReserveName(string fileName, string trashRoot)
	{
		var extension = Path.GetExtension(fileName);
		var stem = Path.GetFileNameWithoutExtension(fileName);
		var counter = 0;
		while ( true )
		{
			var name = counter == 0 ? fileName : $"{stem}.{counter}{extension}";
			// incremented here, so every `continue` and retry below tries the next name
			counter++;
			var infoPath = Path.Combine(trashRoot, InfoFolder, name + ".trashinfo");
			if ( File.Exists(Path.Combine(trashRoot, FilesFolder, name)) ||
				 Directory.Exists(Path.Combine(trashRoot, FilesFolder, name)) )
			{
				continue;
			}

			try
			{
				using var _ = new FileStream(infoPath, FileMode.CreateNew);
				return ( name, infoPath );
			}
			catch ( IOException ) when ( File.Exists(infoPath) )
			{
				// taken by someone else, try the next name
			}
		}
	}

	private static void MoveToTarget(string source, string target, bool isDirectory,
		LinuxTrashFileSystem fs)
	{
		try
		{
			if ( isDirectory )
			{
				fs.MoveDirectory(source, target);
				return;
			}

			fs.MoveFile(source, target);
		}
		catch ( IOException ) when ( isDirectory
			? Directory.Exists(source)
			: File.Exists(source) )
		{
			// source is still there: most likely a different device, so copy and delete
			if ( isDirectory )
			{
				try
				{
					CopyDirectory(source, target, fs);
				}
				catch
				{
					DeleteTarget(target, fs);
					throw;
				}

				// A failure here can leave the source partly deleted, so the complete copy
				// stays in the trash (TrashSingle keeps its .trashinfo) and false is returned.
				fs.DeleteDirectory(source);
				return;
			}

			try
			{
				fs.CopyFile(source, target);
				fs.DeleteFile(source);
			}
			catch
			{
				// the source is still intact, so no stray copy may stay behind
				DeleteTarget(target, fs);
				throw;
			}
		}
	}

	/// <summary>
	///     Best effort cleanup of a (partial) copy; must not hide the original exception
	/// </summary>
	private static void DeleteTarget(string target, LinuxTrashFileSystem fs)
	{
		try
		{
			if ( Directory.Exists(target) )
			{
				fs.DeleteDirectory(target);
			}
			else if ( File.Exists(target) )
			{
				fs.DeleteFile(target);
			}
		}
		catch ( Exception exception ) when ( exception is IOException
			or UnauthorizedAccessException )
		{
			// nothing more we can do
		}
	}

	private static void CopyDirectory(string source, string target,
		LinuxTrashFileSystem fs)
	{
		Directory.CreateDirectory(target);
		foreach ( var file in Directory.GetFiles(source) )
		{
			fs.CopyFile(file, Path.Combine(target, Path.GetFileName(file)));
		}

		foreach ( var directory in Directory.GetDirectories(source) )
		{
			CopyDirectory(directory, Path.Combine(target, Path.GetFileName(directory)), fs);
		}
	}

	/// <summary>
	///     Content of the .trashinfo file
	/// </summary>
	internal static string CreateTrashInfo(string originalFullPath, DateTime? now = null)
	{
		var deletionDate = ( now ?? DateTime.Now ).ToString("yyyy-MM-dd'T'HH:mm:ss",
			CultureInfo.InvariantCulture);
		return "[Trash Info]\n" +
			   $"Path={EncodePath(originalFullPath)}\n" +
			   $"DeletionDate={deletionDate}\n";
	}

	/// <summary>
	///     Percent-encode like a URI, but keep the slashes (as the spec requires)
	/// </summary>
	internal static string EncodePath(string path)
	{
		var builder = new StringBuilder();
		foreach ( var value in Encoding.UTF8.GetBytes(path) )
		{
			var character = ( char ) value;
			if ( value < 0x80 && ( char.IsAsciiLetterOrDigit(character) ||
								   "/-_.~".Contains(character) ) )
			{
				builder.Append(character);
				continue;
			}

			builder.Append('%').Append(value.ToString("X2", CultureInfo.InvariantCulture));
		}

		return builder.ToString();
	}
}

/// <summary>
///     The file operations that can fail when the trash is on another device;
///     virtual so tests can simulate that without a second disk
/// </summary>
internal class LinuxTrashFileSystem
{
	public virtual void CreateDirectory(string path)
	{
		Directory.CreateDirectory(path);
	}

	public virtual void MoveFile(string source, string target)
	{
		File.Move(source, target);
	}

	public virtual void MoveDirectory(string source, string target)
	{
		Directory.Move(source, target);
	}

	public virtual void CopyFile(string source, string target)
	{
		File.Copy(source, target);
	}

	public virtual void DeleteFile(string path)
	{
		File.Delete(path);
	}

	public virtual void DeleteDirectory(string path)
	{
		Directory.Delete(path, true);
	}
}

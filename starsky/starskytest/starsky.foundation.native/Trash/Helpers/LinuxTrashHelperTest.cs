using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.native.Trash.Helpers;
using starskytest.FakeMocks;

namespace starskytest.starsky.foundation.native.Trash.Helpers;

// the tests change environment variables, which are process-global
[TestClass]
[DoNotParallelize]
public class LinuxTrashHelperTest
{
	private static string CreateTempRoot()
	{
		var root = Path.Combine(Path.GetTempPath(), "starsky-linux-trash-" + Guid.NewGuid());
		Directory.CreateDirectory(root);
		return root;
	}

	[TestMethod]
	public void Trash_NotLinux_ReturnsNull()
	{
		Assert.IsNull(LinuxTrashHelper.Trash(["test"], OSPlatform.Windows));
		Assert.IsNull(LinuxTrashHelper.Trash(["test"], OSPlatform.OSX));
	}

	[TestMethod]
	public void Trash_File_MovesAndWritesTrashInfo()
	{
		var root = CreateTempRoot();
		try
		{
			var dataHome = Path.Combine(root, "data");
			var source = Path.Combine(root, "my photo.jpg");
			File.WriteAllText(source, "content");

			var result = LinuxTrashHelper.Trash([source], OSPlatform.Linux, dataHome);

			Assert.IsTrue(result);
			Assert.IsFalse(File.Exists(source));
			Assert.IsTrue(File.Exists(Path.Combine(dataHome, "Trash", "files", "my photo.jpg")));
			var info = File.ReadAllText(Path.Combine(dataHome, "Trash", "info",
				"my photo.jpg.trashinfo"));
			Assert.StartsWith("[Trash Info]\nPath=", info);
			Assert.Contains("my%20photo.jpg", info);
			Assert.Contains("DeletionDate=", info);
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[TestMethod]
	public void Trash_SameNameTwice_GetsUniqueName()
	{
		var root = CreateTempRoot();
		try
		{
			var dataHome = Path.Combine(root, "data");
			var first = Path.Combine(root, "a", "test.jpg");
			var second = Path.Combine(root, "b", "test.jpg");
			Directory.CreateDirectory(Path.GetDirectoryName(first)!);
			Directory.CreateDirectory(Path.GetDirectoryName(second)!);
			File.WriteAllText(first, "1");
			File.WriteAllText(second, "2");

			var result = LinuxTrashHelper.Trash([first, second], OSPlatform.Linux, dataHome);

			Assert.IsTrue(result);
			Assert.IsTrue(File.Exists(Path.Combine(dataHome, "Trash", "files", "test.jpg")));
			Assert.IsTrue(File.Exists(Path.Combine(dataHome, "Trash", "files", "test.1.jpg")));
			Assert.IsTrue(File.Exists(Path.Combine(dataHome, "Trash", "info",
				"test.1.jpg.trashinfo")));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[TestMethod]
	public void Trash_Directory_Moves()
	{
		var root = CreateTempRoot();
		try
		{
			var dataHome = Path.Combine(root, "data");
			var folder = Path.Combine(root, "album");
			Directory.CreateDirectory(folder);
			File.WriteAllText(Path.Combine(folder, "a.jpg"), "a");

			var result = LinuxTrashHelper.Trash([folder], OSPlatform.Linux, dataHome);

			Assert.IsTrue(result);
			Assert.IsFalse(Directory.Exists(folder));
			Assert.IsTrue(File.Exists(Path.Combine(dataHome, "Trash", "files", "album", "a.jpg")));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[TestMethod]
	public void Trash_MissingFile_ReturnsFalse()
	{
		var root = CreateTempRoot();
		try
		{
			var result = LinuxTrashHelper.Trash(
				new List<string> { Path.Combine(root, "missing.jpg") }, OSPlatform.Linux,
				Path.Combine(root, "data"));
			Assert.IsFalse(result);
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	[TestMethod]
	public void EncodePath_KeepsSlashes_EncodesSpecial()
	{
		Assert.AreEqual("/home/u/a%20b%C3%A9%25.jpg",
			LinuxTrashHelper.EncodePath("/home/u/a bé%.jpg"));
	}

	[TestMethod]
	public void CreateTrashInfo_Format()
	{
		var result = LinuxTrashHelper.CreateTrashInfo("/home/u/a.jpg",
			new DateTime(2026, 12, 18, 10, 30, 5));
		Assert.AreEqual(
			"[Trash Info]\nPath=/home/u/a.jpg\nDeletionDate=2026-12-18T10:30:05\n", result);
	}

	[TestMethod]
	public void GetDataHome_IgnoresRelativeXdg()
	{
		var previous = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
		try
		{
			Environment.SetEnvironmentVariable("XDG_DATA_HOME", "relative/path");
			Assert.IsTrue(Path.IsPathRooted(LinuxTrashHelper.GetDataHome()));
			Environment.SetEnvironmentVariable("XDG_DATA_HOME", Path.GetTempPath());
			Assert.AreEqual(Path.GetTempPath(), LinuxTrashHelper.GetDataHome());
		}
		finally
		{
			Environment.SetEnvironmentVariable("XDG_DATA_HOME", previous);
		}
	}
	private static void WithEnvironment(Dictionary<string, string?> variables, Action action)
	{
		var previous = new Dictionary<string, string?>();
		foreach ( var name in variables.Keys )
		{
			previous[name] = Environment.GetEnvironmentVariable(name);
		}

		try
		{
			foreach ( var (name, value) in variables )
			{
				Environment.SetEnvironmentVariable(name, value);
			}

			action();
		}
		finally
		{
			foreach ( var (name, value) in previous )
			{
				Environment.SetEnvironmentVariable(name, value);
			}
		}
	}

	private static void WithRoot(Action<string, string> action)
	{
		var root = CreateTempRoot();
		try
		{
			action(root, Path.Combine(root, "data"));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}

	private static string TrashFile(string dataHome, string folder, string name)
	{
		return Path.Combine(dataHome, "Trash", folder, name);
	}

	private static string CreateFile(string root, string name = "photo.jpg")
	{
		var path = Path.Combine(root, name);
		File.WriteAllText(path, "content");
		return path;
	}

	private static string CreateFolderWithSubfolder(string root)
	{
		var folder = Path.Combine(root, "album");
		Directory.CreateDirectory(Path.Combine(folder, "sub"));
		File.WriteAllText(Path.Combine(folder, "a.jpg"), "a");
		File.WriteAllText(Path.Combine(folder, "sub", "b.jpg"), "b");
		return folder;
	}

	[TestMethod]
	public void Trash_TrashFolderCannotBeCreated_ReturnsFalse()
	{
		WithRoot((root, dataHome) =>
		{
			Directory.CreateDirectory(dataHome);
			// a file where the Trash folder should be
			File.WriteAllText(Path.Combine(dataHome, "Trash"), "");
			var source = CreateFile(root);

			Assert.IsFalse(LinuxTrashHelper.Trash([source], OSPlatform.Linux, dataHome));
			Assert.IsTrue(File.Exists(source));
		});
	}

	[TestMethod]
	public void Trash_NoDataHome_UsesXdgDataHome()
	{
		WithRoot((root, dataHome) =>
		{
			var source = CreateFile(root);
			WithEnvironment(
				new Dictionary<string, string?>
				{
					{ "FLATPAK_ID", null }, { "XDG_DATA_HOME", dataHome }
				},
				() => Assert.IsTrue(LinuxTrashHelper.Trash([source], OSPlatform.Linux)));

			Assert.IsTrue(File.Exists(TrashFile(dataHome, "files", "photo.jpg")));
		});
	}

	[TestMethod]
	public void IsTrashAvailable_Writable_ReturnsTrue()
	{
		WithRoot((_, dataHome) =>
			Assert.IsTrue(LinuxTrashHelper.IsTrashAvailable(dataHome)));
	}

	[TestMethod]
	public void IsTrashAvailable_NoDataHome_UsesXdgDataHome()
	{
		WithRoot((_, dataHome) => WithEnvironment(
			new Dictionary<string, string?> { { "FLATPAK_ID", null }, { "XDG_DATA_HOME", dataHome } },
			() => Assert.IsTrue(LinuxTrashHelper.IsTrashAvailable())));
	}

	[TestMethod]
	public void IsTrashAvailable_NotCreatable_ReturnsFalse()
	{
		WithRoot((_, dataHome) =>
		{
			Directory.CreateDirectory(dataHome);
			File.WriteAllText(Path.Combine(dataHome, "Trash"), "");
			Assert.IsFalse(LinuxTrashHelper.IsTrashAvailable(dataHome));
		});
	}

	[TestMethod]
	[DataRow(null, null, false)]
	[DataRow("", "", false)]
	[DataRow(":0", null, true)]
	[DataRow(null, "wayland-0", true)]
	[DataRow(":0", "wayland-0", true)]
	public void HasDesktopSession(string? display, string? wayland, bool expected)
	{
		WithEnvironment(
			new Dictionary<string, string?>
			{
				{ "DISPLAY", display }, { "WAYLAND_DISPLAY", wayland }
			},
			() => Assert.AreEqual(expected, LinuxTrashHelper.HasDesktopSession()));
	}

	[TestMethod]
	public void GetDataHome_Flatpak_UsesHostDataHome()
	{
		var host = Path.GetTempPath();
		WithEnvironment(
			new Dictionary<string, string?>
			{
				{ "FLATPAK_ID", "nl.qdraw.starsky" },
				{ "HOST_XDG_DATA_HOME", host },
				{ "XDG_DATA_HOME", Path.Combine(host, "sandbox") }
			},
			() => Assert.AreEqual(host, LinuxTrashHelper.GetDataHome()));
	}

	[TestMethod]
	public void GetDataHome_FlatpakWithoutHostVariable_FallsBackToHome()
	{
		WithEnvironment(
			new Dictionary<string, string?>
			{
				{ "FLATPAK_ID", "nl.qdraw.starsky" },
				{ "HOST_XDG_DATA_HOME", null },
				{ "XDG_DATA_HOME", Path.Combine(Path.GetTempPath(), "sandbox") }
			},
			() => Assert.EndsWith(Path.Combine(".local", "share"),
				LinuxTrashHelper.GetDataHome()));
	}

	[TestMethod]
	public void GetDataHome_NoVariables_FallsBackToHome()
	{
		WithEnvironment(
			new Dictionary<string, string?> { { "FLATPAK_ID", null }, { "XDG_DATA_HOME", null } },
			() => Assert.EndsWith(Path.Combine(".local", "share"),
				LinuxTrashHelper.GetDataHome()));
	}

	[TestMethod]
	public void Trash_NameTakenInFilesAsDirectory_GetsUniqueName()
	{
		WithRoot((root, dataHome) =>
		{
			Directory.CreateDirectory(TrashFile(dataHome, "files", "photo.jpg"));
			var source = CreateFile(root);

			Assert.IsTrue(LinuxTrashHelper.Trash([source], OSPlatform.Linux, dataHome));
			Assert.IsTrue(File.Exists(TrashFile(dataHome, "files", "photo.1.jpg")));
		});
	}

	[TestMethod]
	public void Trash_NameTakenInInfo_GetsUniqueName()
	{
		WithRoot((root, dataHome) =>
		{
			Directory.CreateDirectory(Path.Combine(dataHome, "Trash", "info"));
			File.WriteAllText(TrashFile(dataHome, "info", "photo.jpg.trashinfo"), "");
			var source = CreateFile(root);

			Assert.IsTrue(LinuxTrashHelper.Trash([source], OSPlatform.Linux, dataHome));
			Assert.IsTrue(File.Exists(TrashFile(dataHome, "files", "photo.1.jpg")));
			Assert.IsTrue(File.Exists(TrashFile(dataHome, "info", "photo.1.jpg.trashinfo")));
		});
	}

	[TestMethod]
	public void Trash_OtherDevice_File_CopiesAndDeletesSource()
	{
		WithRoot((root, dataHome) =>
		{
			var source = CreateFile(root);
			var fs = new FakeLinuxTrashFileSystem
			{
				OnMoveFile = (_, _) => throw new IOException("cross-device")
			};

			Assert.IsTrue(LinuxTrashHelper.Trash([source], OSPlatform.Linux, dataHome, fs));
			Assert.IsFalse(File.Exists(source));
			Assert.IsTrue(File.Exists(TrashFile(dataHome, "files", "photo.jpg")));
			Assert.IsTrue(File.Exists(TrashFile(dataHome, "info", "photo.jpg.trashinfo")));
		});
	}

	[TestMethod]
	public void Trash_OtherDevice_Directory_CopiesAndDeletesSource()
	{
		WithRoot((root, dataHome) =>
		{
			var source = CreateFolderWithSubfolder(root);
			var fs = new FakeLinuxTrashFileSystem
			{
				OnMoveDirectory = (_, _) => throw new IOException("cross-device")
			};

			Assert.IsTrue(LinuxTrashHelper.Trash([source], OSPlatform.Linux, dataHome, fs));
			Assert.IsFalse(Directory.Exists(source));
			Assert.IsTrue(File.Exists(TrashFile(dataHome, "files", Path.Combine("album", "a.jpg"))));
			Assert.IsTrue(File.Exists(TrashFile(dataHome, "files",
				Path.Combine("album", "sub", "b.jpg"))));
		});
	}

	[TestMethod]
	public void Trash_OtherDevice_File_DeleteSourceFails_RemovesCopyAndInfo()
	{
		WithRoot((root, dataHome) =>
		{
			var source = CreateFile(root);
			var fs = new FakeLinuxTrashFileSystem
			{
				OnMoveFile = (_, _) => throw new IOException("cross-device"),
				OnDeleteFile = path =>
				{
					if ( path == source )
					{
						throw new UnauthorizedAccessException("read-only folder");
					}
				}
			};

			Assert.IsFalse(LinuxTrashHelper.Trash([source], OSPlatform.Linux, dataHome, fs));
			Assert.IsTrue(File.Exists(source));
			Assert.IsFalse(File.Exists(TrashFile(dataHome, "files", "photo.jpg")));
			Assert.IsFalse(File.Exists(TrashFile(dataHome, "info", "photo.jpg.trashinfo")));
		});
	}

	[TestMethod]
	public void Trash_OtherDevice_File_CleanupAlsoFails_KeepsCopyAndInfo()
	{
		WithRoot((root, dataHome) =>
		{
			var source = CreateFile(root);
			var fs = new FakeLinuxTrashFileSystem
			{
				OnMoveFile = (_, _) => throw new IOException("cross-device"),
				OnDeleteFile = _ => throw new IOException("cannot delete")
			};

			Assert.IsFalse(LinuxTrashHelper.Trash([source], OSPlatform.Linux, dataHome, fs));
			Assert.IsTrue(File.Exists(source));
			// the copy could not be removed, so its info must stay for the desktop trash
			Assert.IsTrue(File.Exists(TrashFile(dataHome, "files", "photo.jpg")));
			Assert.IsTrue(File.Exists(TrashFile(dataHome, "info", "photo.jpg.trashinfo")));
		});
	}

	[TestMethod]
	public void Trash_OtherDevice_File_CopyFails_RemovesInfo()
	{
		WithRoot((root, dataHome) =>
		{
			var source = CreateFile(root);
			var fs = new FakeLinuxTrashFileSystem
			{
				OnMoveFile = (_, _) => throw new IOException("cross-device"),
				OnCopyFile = (_, _) => throw new IOException("disk full")
			};

			Assert.IsFalse(LinuxTrashHelper.Trash([source], OSPlatform.Linux, dataHome, fs));
			Assert.IsTrue(File.Exists(source));
			Assert.IsFalse(File.Exists(TrashFile(dataHome, "files", "photo.jpg")));
			Assert.IsFalse(File.Exists(TrashFile(dataHome, "info", "photo.jpg.trashinfo")));
		});
	}

	[TestMethod]
	public void Trash_OtherDevice_Directory_CopyFails_RemovesPartialCopyAndInfo()
	{
		WithRoot((root, dataHome) =>
		{
			var source = CreateFolderWithSubfolder(root);
			var fs = new FakeLinuxTrashFileSystem
			{
				OnMoveDirectory = (_, _) => throw new IOException("cross-device"),
				// fails on the file in the subfolder, after the first file was copied
				OnCopyFile = (path, _) =>
				{
					if ( path.EndsWith("b.jpg") )
					{
						throw new IOException("disk full");
					}
				}
			};

			Assert.IsFalse(LinuxTrashHelper.Trash([source], OSPlatform.Linux, dataHome, fs));
			Assert.IsTrue(Directory.Exists(source));
			Assert.IsFalse(Directory.Exists(TrashFile(dataHome, "files", "album")));
			Assert.IsFalse(File.Exists(TrashFile(dataHome, "info", "album.trashinfo")));
		});
	}

	[TestMethod]
	public void Trash_OtherDevice_Directory_CopyAndCleanupFail_KeepsPartialCopyAndInfo()
	{
		WithRoot((root, dataHome) =>
		{
			var source = CreateFolderWithSubfolder(root);
			var fs = new FakeLinuxTrashFileSystem
			{
				OnMoveDirectory = (_, _) => throw new IOException("cross-device"),
				OnCopyFile = (path, _) =>
				{
					if ( path.EndsWith("b.jpg") )
					{
						throw new IOException("disk full");
					}
				},
				OnDeleteDirectory = _ => throw new UnauthorizedAccessException("locked")
			};

			Assert.IsFalse(LinuxTrashHelper.Trash([source], OSPlatform.Linux, dataHome, fs));
			Assert.IsTrue(Directory.Exists(TrashFile(dataHome, "files", "album")));
			Assert.IsTrue(File.Exists(TrashFile(dataHome, "info", "album.trashinfo")));
		});
	}

	[TestMethod]
	public void Trash_OtherDevice_Directory_DeleteSourceFails_KeepsCompleteCopyAndInfo()
	{
		WithRoot((root, dataHome) =>
		{
			var source = CreateFolderWithSubfolder(root);
			var fs = new FakeLinuxTrashFileSystem
			{
				OnMoveDirectory = (_, _) => throw new IOException("cross-device"),
				OnDeleteDirectory = path =>
				{
					if ( path == source )
					{
						throw new IOException("busy");
					}
				}
			};

			Assert.IsFalse(LinuxTrashHelper.Trash([source], OSPlatform.Linux, dataHome, fs));
			// the source may be partly deleted, so the complete copy must stay restorable
			Assert.IsTrue(File.Exists(TrashFile(dataHome, "files",
				Path.Combine("album", "sub", "b.jpg"))));
			Assert.IsTrue(File.Exists(TrashFile(dataHome, "info", "album.trashinfo")));
		});
	}

	[TestMethod]
	public void Trash_File_MoveFailsAndSourceIsGone_ReturnsFalseWithoutCopy()
	{
		WithRoot((root, dataHome) =>
		{
			var source = CreateFile(root);
			var fs = new FakeLinuxTrashFileSystem
			{
				OnMoveFile = (path, _) =>
				{
					File.Delete(path);
					throw new IOException("source vanished");
				}
			};

			Assert.IsFalse(LinuxTrashHelper.Trash([source], OSPlatform.Linux, dataHome, fs));
			Assert.IsFalse(File.Exists(TrashFile(dataHome, "files", "photo.jpg")));
			Assert.IsFalse(File.Exists(TrashFile(dataHome, "info", "photo.jpg.trashinfo")));
		});
	}

	[TestMethod]
	public void Trash_Directory_MoveFailsAndSourceIsGone_ReturnsFalseWithoutCopy()
	{
		WithRoot((root, dataHome) =>
		{
			var source = CreateFolderWithSubfolder(root);
			var fs = new FakeLinuxTrashFileSystem
			{
				OnMoveDirectory = (path, _) =>
				{
					Directory.Delete(path, true);
					throw new IOException("source vanished");
				}
			};

			Assert.IsFalse(LinuxTrashHelper.Trash([source], OSPlatform.Linux, dataHome, fs));
			Assert.IsFalse(Directory.Exists(TrashFile(dataHome, "files", "album")));
			Assert.IsFalse(File.Exists(TrashFile(dataHome, "info", "album.trashinfo")));
		});
	}

	[TestMethod]
	public void Trash_InvalidPath_ReturnsFalseAndRemovesInfo()
	{
		WithRoot((root, dataHome) =>
		{
			var source = CreateFile(root);
			var fs = new FakeLinuxTrashFileSystem
			{
				OnMoveFile = (_, _) => throw new ArgumentException("invalid path")
			};

			Assert.IsFalse(LinuxTrashHelper.Trash([source], OSPlatform.Linux, dataHome, fs));
			Assert.IsTrue(File.Exists(source));
			Assert.IsFalse(File.Exists(TrashFile(dataHome, "info", "photo.jpg.trashinfo")));
		});
	}

	[TestMethod]
	public void Trash_SecondItemFails_ReturnsFalseButTrashesTheFirst()
	{
		WithRoot((root, dataHome) =>
		{
			var source = CreateFile(root);

			var result = LinuxTrashHelper.Trash([Path.Combine(root, "missing.jpg"), source],
				OSPlatform.Linux, dataHome);

			Assert.IsFalse(result);
			Assert.IsTrue(File.Exists(TrashFile(dataHome, "files", "photo.jpg")));
		});
	}

	[TestMethod]
	public void LinuxTrashFileSystem_Defaults_WorkOnRealFiles()
	{
		WithRoot((root, _) =>
		{
			var fs = new LinuxTrashFileSystem();
			var source = CreateFile(root);
			var copy = Path.Combine(root, "copy.jpg");
			var moved = Path.Combine(root, "moved.jpg");

			fs.CopyFile(source, copy);
			fs.MoveFile(copy, moved);
			Assert.IsTrue(File.Exists(moved));
			fs.DeleteFile(moved);
			Assert.IsFalse(File.Exists(moved));

			var folder = CreateFolderWithSubfolder(root);
			var movedFolder = Path.Combine(root, "album2");
			fs.MoveDirectory(folder, movedFolder);
			Assert.IsTrue(Directory.Exists(movedFolder));
			fs.DeleteDirectory(movedFolder);
			Assert.IsFalse(Directory.Exists(movedFolder));
		});
	}
	[TestMethod]
	public void Trash_NoPermissionToCreateTrashFolder_ReturnsFalse()
	{
		WithRoot((root, dataHome) =>
		{
			var source = CreateFile(root);
			var fs = new FakeLinuxTrashFileSystem
			{
				OnCreateDirectory = _ => throw new UnauthorizedAccessException("no access")
			};

			Assert.IsFalse(LinuxTrashHelper.Trash([source], OSPlatform.Linux, dataHome, fs));
			Assert.IsTrue(File.Exists(source));
		});
	}

	[TestMethod]
	public void IsTrashAvailable_NoPermission_ReturnsFalse()
	{
		WithRoot((_, dataHome) =>
		{
			var fs = new FakeLinuxTrashFileSystem
			{
				OnCreateDirectory = _ => throw new UnauthorizedAccessException("no access")
			};
			Assert.IsFalse(LinuxTrashHelper.IsTrashAvailable(dataHome, fs));
		});
	}

	[TestMethod]
	public void Trash_UnexpectedException_ReturnsFalse()
	{
		var exceptions = new Exception[]
		{
			new UnauthorizedAccessException("denied"),
			new NotSupportedException("path format"),
			new System.Security.SecurityException("security")
		};
		foreach ( var exception in exceptions )
		{
			WithRoot((root, dataHome) =>
			{
				var source = CreateFile(root);
				var fs = new FakeLinuxTrashFileSystem { OnMoveFile = (_, _) => throw exception };

				Assert.IsFalse(LinuxTrashHelper.Trash([source], OSPlatform.Linux, dataHome, fs),
					exception.GetType().Name);
				Assert.IsTrue(File.Exists(source));
			});
		}
	}
}

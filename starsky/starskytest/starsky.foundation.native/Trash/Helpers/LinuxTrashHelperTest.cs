using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.native.Trash.Helpers;

namespace starskytest.starsky.foundation.native.Trash.Helpers;

[TestClass]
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
			StringAssert.StartsWith(info, "[Trash Info]\nPath=");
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
}

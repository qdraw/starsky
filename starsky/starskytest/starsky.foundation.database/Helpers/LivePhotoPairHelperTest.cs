using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.database.Helpers;
using starsky.foundation.database.Models;

namespace starskytest.starsky.foundation.database.Helpers;

[TestClass]
public sealed class LivePhotoPairHelperTest
{
	[TestMethod]
	[DataRow("/a/IMG_1.HEIC", "/a/IMG_1.MOV")]
	[DataRow("/a/IMG_1.heic", "/a/IMG_1.mov")]
	[DataRow("/a/IMG_1.jpg", "/a/IMG_1.mov")]
	public void FindVideoPath_Pair(string still, string video)
	{
		var items = new List<FileIndexItem> { new(still), new(video) };
		Assert.AreEqual(video, LivePhotoPairHelper.FindVideoPath(items[0], items));
	}

	[TestMethod]
	public void FindVideoPath_VideoItself_ReturnsNull()
	{
		var items = new List<FileIndexItem> { new("/a/IMG_1.heic"), new("/a/IMG_1.mov") };
		Assert.IsNull(LivePhotoPairHelper.FindVideoPath(items[1], items));
	}

	[TestMethod]
	public void FindVideoPath_StillWithoutVideo_ReturnsNull()
	{
		var items = new List<FileIndexItem> { new("/a/IMG_1.heic"), new("/a/IMG_1.dng") };
		Assert.IsNull(LivePhotoPairHelper.FindVideoPath(items[0], items));
	}

	[TestMethod]
	public void FindVideoPath_Mp4IsNotAPair()
	{
		var items = new List<FileIndexItem> { new("/a/IMG_1.heic"), new("/a/IMG_1.mp4") };
		Assert.IsNull(LivePhotoPairHelper.FindVideoPath(items[0], items));
	}

	[TestMethod]
	public void FindVideoPath_DifferentFolder_ReturnsNull()
	{
		var items = new List<FileIndexItem> { new("/a/IMG_1.heic"), new("/b/IMG_1.mov") };
		Assert.IsNull(LivePhotoPairHelper.FindVideoPath(items[0], items));
	}

	[TestMethod]
	public void FindVideoPath_HeicAndJpg_IsAmbiguous()
	{
		var items = new List<FileIndexItem>
		{
			new("/a/IMG_1.heic"), new("/a/IMG_1.jpg"), new("/a/IMG_1.mov")
		};
		Assert.IsNull(LivePhotoPairHelper.FindVideoPath(items[0], items));
	}

	[TestMethod]
	public void FindVideoPath_Directory_ReturnsNull()
	{
		var dir = new FileIndexItem("/a/IMG_1.heic") { IsDirectory = true };
		var items = new List<FileIndexItem> { dir, new("/a/IMG_1.mov") };
		Assert.IsNull(LivePhotoPairHelper.FindVideoPath(dir, items));
	}

	[TestMethod]
	public void FindVideoPath_NoFileName_ReturnsNull()
	{
		var item = new FileIndexItem { FileName = string.Empty, ParentDirectory = "/a" };
		var items = new List<FileIndexItem> { item, new("/a/IMG_1.mov") };
		Assert.IsNull(LivePhotoPairHelper.FindVideoPath(item, items));
	}
}

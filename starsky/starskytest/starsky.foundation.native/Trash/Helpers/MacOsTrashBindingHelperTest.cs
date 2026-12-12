using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.native.Trash.Helpers;
using starsky.foundation.platform.Architecture;
using starskytest.FakeCreateAn;

namespace starskytest.starsky.foundation.native.Trash.Helpers;

[TestClass]
public class MacOsTrashBindingHelperTest
{
	public required TestContext TestContext { get; set; }

	[TestMethod]
	public void MacOsTrashBindingHelper_Non_SupportOs()
	{
		var result =
			MacOsTrashBindingHelper.Trash(["destPath"], OSPlatform.Linux);

		Assert.IsNull(result);
	}

	[TestMethod]
	public void MacOsTrashBindingHelper_OnMacOS__MacOnly()
	{
		if ( OperatingSystemHelper.GetPlatform() != OSPlatform.OSX )
		{
			Assert.Inconclusive("This test if for macOS Only");
			return;
		}

		// the does not need to exist to be true
		var result = MacOsTrashBindingHelper.Trash(["destPath"], OSPlatform.OSX);
		Assert.IsTrue(result);
	}

	[TestMethod]
	public async Task Trash_ShouldRemove_OnMacOS()
	{
		if ( OperatingSystemHelper.GetPlatform() != OSPlatform.OSX )
		{
			Assert.Inconclusive("This test if for macOS Only");
			return;
		}

		var createAnImage = new CreateAnImage();
		var fileName =
			$"starsky_unit_test_{DateTime.UtcNow.ToString("yyyy-MM-dd-HH-mm-ss", CultureInfo.InvariantCulture)}.jpg";
		var destPath = Path.Combine(createAnImage.BasePath, fileName);
		File.Copy(createAnImage.FullFilePath, destPath, true);

		var result = MacOsTrashBindingHelper.Trash(destPath, OSPlatform.OSX);

		var timer = Stopwatch.StartNew();
		while ( File.Exists(destPath) && timer.Elapsed < TimeSpan.FromSeconds(15) )
		{
			await Task.Delay(100, TestContext.CancellationTokenSource.Token);
		}

		Assert.IsTrue(result);

		var exists = File.Exists(destPath);
		if ( exists )
		{
			File.Delete(destPath);
		}

		Assert.IsFalse(exists);

		await Task.Delay(500, TestContext.CancellationTokenSource.Token);

		var trashPath =
			Path.Combine(Environment.GetFolderPath(
					Environment.SpecialFolder.UserProfile),
				".Trash", fileName);

		// When running on macOS and external drive
		if ( !File.Exists(trashPath) && createAnImage.BasePath.StartsWith("/Volumes") )
		{
			var volumeRegex = new Regex("^(/Volumes/[^/]+/)", RegexOptions.None,
				TimeSpan.FromMilliseconds(200));
			var volumeName = volumeRegex.Match(createAnImage.BasePath).Value;
			Directory.Exists(Path.Combine(volumeName, ".Trashes"));
			trashPath = Path.Combine(volumeName, ".Trashes", fileName);
			File.Exists(trashPath);
		}
		else
		{
			File.Exists(trashPath);
		}

		File.Delete(trashPath);
	}

	[TestMethod]
	public void CreateCfArray__MacOnly()
	{
		if ( OperatingSystemHelper.GetPlatform() != OSPlatform.OSX )
		{
			Assert.Inconclusive("This test if for macOS Only");
			return;
		}

		var result = MacOsTrashBindingHelper.CreateCfArray([]);
		Assert.IsNotNull(result.ToString());
	}

	[TestMethod]
	public void CreateCfArrayTest_OtherOs()
	{
		if ( OperatingSystemHelper.GetPlatform() == OSPlatform.OSX )
		{
			Assert.Inconclusive("This test if for non-macOS Only");
			return;
		}

		string? exception = null;
		try
		{
			MacOsTrashBindingHelper.CreateCfArray([]);
		}
		catch ( DllNotFoundException e )
		{
			exception = e.Message;
		}

		Assert.IsNotNull(exception);
	}

	[TestMethod]
	public void CreateCfStringTest_OtherOs()
	{
		if ( OperatingSystemHelper.GetPlatform() == OSPlatform.OSX )
		{
			Assert.Inconclusive("This test if for non-macOS Only");
			return;
		}

		string? exception = null;
		try
		{
			MacOsTrashBindingHelper.CreateCfString("test");
		}
		catch ( DllNotFoundException e )
		{
			exception = e.Message;
		}

		Assert.IsNotNull(exception);
	}


	[TestMethod]
	public void TrashInternal_OtherOs()
	{
		if ( OperatingSystemHelper.GetPlatform() == OSPlatform.OSX )
		{
			Assert.Inconclusive("This test is for non-macOS only");
			return;
		}

		// Act & Assert
		Assert.ThrowsExactly<DllNotFoundException>(() =>
			MacOsTrashBindingHelper.TrashInternal([]));
	}

	[TestMethod]
	public void GetUrls_OtherOs()
	{
		if ( OperatingSystemHelper.GetPlatform() == OSPlatform.OSX )
		{
			Assert.Inconclusive("This test is for non-macOS only");
			return;
		}

		// Act & Assert
		Assert.ThrowsExactly<DllNotFoundException>(() =>
			MacOsTrashBindingHelper.GetUrls(["value"]));
	}

	[TestMethod]
	public void CreateCfString_OtherOs()
	{
		if ( OperatingSystemHelper.GetPlatform() == OSPlatform.OSX )
		{
			Assert.Inconclusive("This test is for non-macOS only");
			return;
		}

		// Act & Assert
		Assert.ThrowsExactly<DllNotFoundException>(() =>
			MacOsTrashBindingHelper.CreateCfString("value"));
	}

	[TestMethod]
	public void CreateCfString_GetSelector()
	{
		if ( OperatingSystemHelper.GetPlatform() == OSPlatform.OSX )
		{
			Assert.Inconclusive("This test is for non-macOS only");
			return;
		}

		// Act & Assert
		Assert.ThrowsExactly<DllNotFoundException>(() =>
			MacOsTrashBindingHelper.GetSelector("value"));
	}

	[TestMethod]
	[DynamicData(nameof(GetCfStringEncodingTestData))]
	public void CfStringEncoding_Tests(uint expected, uint actual)
	{
		Assert.AreEqual(expected, actual);
	}

	public static IEnumerable<object[]> GetCfStringEncodingTestData()
	{
		yield return
		[
			( uint ) 0x0100,
			( uint ) MacOsTrashBindingHelper.CfStringEncoding.UTF16
		];
		yield return
		[
			( uint ) 0x10000100,
			( uint ) MacOsTrashBindingHelper.CfStringEncoding.UTF16BE
		];
		yield return
		[
			( uint ) 0x14000100,
			( uint ) MacOsTrashBindingHelper.CfStringEncoding.UTF16LE
		];
		yield return
		[
			( uint ) 0x0600,
			( uint ) MacOsTrashBindingHelper.CfStringEncoding.ASCII
		];
	}
}

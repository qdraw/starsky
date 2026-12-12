using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.platform.Enums;
using starsky.foundation.platform.Models;
using starsky.foundation.platform.Thumbnails;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Generators;
using starskytest.FakeMocks;
using starskytest.starsky.foundation.rawdecode;

namespace starskytest.starsky.foundation.thumbnailgeneration.GenerationFactory.Generators;

[TestClass]
public class RawDecodeThumbnailGeneratorTests
{
	private static RawDecodeThumbnailGenerator CreateSut(byte[] rawFile)
	{
		var storage = new FakeIStorage(["/"], ["/test.raf", "/broken.raf", "/test.jpg"],
			new List<byte[]> { rawFile, new byte[64], new byte[8] });
		return new RawDecodeThumbnailGenerator(new FakeSelectorStorage(storage),
			new FakeIWebLogger(), new AppSettings());
	}

	private static byte[] ValidRaf()
	{
		var samples = new ushort[16 * 16];
		for ( var i = 0; i < samples.Length; i++ )
		{
			samples[i] = (ushort) ( 2000 + ( i * 40 ) );
		}

		return SyntheticRaf.Create(16, 16, 14, SyntheticRaf.Words(samples), "X70");
	}

	[TestMethod]
	public async Task GenerateThumbnail_NotARawExtension_ReturnsNothing()
	{
		var results = await CreateSut(ValidRaf()).GenerateThumbnail("/test.jpg", "hash",
			ThumbnailImageFormat.jpg, [ThumbnailSize.Small]);
		Assert.IsEmpty(results);
	}

	[TestMethod]
	public async Task GenerateThumbnail_UndecodableRaw_FailsInsteadOfThrowing()
	{
		var results = await CreateSut(ValidRaf()).GenerateThumbnail("/broken.raf", "hash",
			ThumbnailImageFormat.jpg, [ThumbnailSize.Small]);
		Assert.IsNotEmpty(results);
		Assert.IsTrue(results.All(r => !r.Success));
	}

	[TestMethod]
	public async Task GenerateThumbnail_DecodableRaw_ReportsAResultPerSize()
	{
		var results = ( await CreateSut(ValidRaf()).GenerateThumbnail("/test.raf", "hash",
			ThumbnailImageFormat.jpg, [ThumbnailSize.Small, ThumbnailSize.Large]) ).ToList();
		Assert.IsNotEmpty(results);
		Assert.IsTrue(results.Exists(r => r.Success), string.Join(";", results.Select(r => r.ErrorMessage)));
	}
}

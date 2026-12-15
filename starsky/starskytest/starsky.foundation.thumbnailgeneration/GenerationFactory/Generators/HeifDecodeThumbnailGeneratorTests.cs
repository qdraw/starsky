using System.IO;
using System;
using starsky.foundation.platform.Models;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.platform.Enums;
using starsky.foundation.platform.Thumbnails;
using starsky.foundation.thumbnailgeneration.GenerationFactory.Generators;
using starskytest.FakeMocks;
using starskytest.starsky.foundation.heifdecode;

namespace starskytest.starsky.foundation.thumbnailgeneration.GenerationFactory.Generators;

[TestClass]
public class HeifDecodeThumbnailGeneratorTests
{
	public TestContext TestContext { get; set; } = null!;

	private static byte[] ValidHeic()
	{
		var (hvcc, sample) = HeifDecoderTest.TileParts();
		var heif = new SyntheticHeif();
		var ispe = heif.AddProperty(SyntheticHeif.Ispe(72, 56));
		var hvccIndex = heif.AddProperty(hvcc);
		heif.AddItem(1, "hvc1", sample, false, 0, ispe, hvccIndex);
		return heif.Build();
	}

	private static HeifDecodeThumbnailGenerator CreateSut(bool enabled = true)
	{
		var storage = new FakeIStorage(["/"], ["/test.heic", "/broken.heic", "/test.jpg"],
			new List<byte[]> { ValidHeic(), new byte[64], new byte[8] });
		return new HeifDecodeThumbnailGenerator(new FakeSelectorStorage(storage), new FakeIWebLogger(),
			new AppSettings { HeifDecodeThumbnail = enabled });
	}

	[TestMethod]
	public async Task GenerateThumbnail_NotHeic_ReturnsNothing()
	{
		var results = await CreateSut().GenerateThumbnail("/test.jpg", "hash", ThumbnailImageFormat.jpg,
			[ThumbnailSize.Small]);
		Assert.IsEmpty(results);
	}

	[TestMethod]
	public async Task GenerateThumbnail_Disabled_ReturnsNothing()
	{
		var results = await CreateSut(false).GenerateThumbnail("/test.heic", "hash",
			ThumbnailImageFormat.jpg, [ThumbnailSize.Small]);
		Assert.IsEmpty(results);
	}

	[TestMethod]
	public async Task GenerateThumbnail_CorruptHeic_FailsInsteadOfThrowing()
	{
		var results = await CreateSut().GenerateThumbnail("/broken.heic", "hash", ThumbnailImageFormat.jpg,
			[ThumbnailSize.Small]);
		Assert.IsNotEmpty(results);
		Assert.IsTrue(results.All(r => !r.Success));
	}

	[TestMethod]
	public async Task GenerateThumbnail_ValidHeic_Succeeds()
	{
		var results = ( await CreateSut().GenerateThumbnail("/test.heic", "hash", ThumbnailImageFormat.jpg,
			[ThumbnailSize.Small, ThumbnailSize.Large]) ).ToList();
		Assert.IsNotEmpty(results);
		Assert.IsTrue(results.Exists(r => r.Success), string.Join(";", results.Select(r => r.ErrorMessage)));
	}

	[TestMethod]
	public void RenderJpeg_ProducesJpeg()
	{
		var jpeg = HeifDecodeThumbnailGenerator.RenderJpeg(ValidHeic(), TestContext.CancellationToken);
		Assert.AreEqual(0xFF, jpeg[0]);
		Assert.AreEqual(0xD8, jpeg[1]);
	}

	/// <summary>A stream that cannot seek, like a network or archive stream</summary>
	private sealed class NonSeekableStream(Stream inner) : Stream
	{
		public override bool CanRead => true;
		public override bool CanSeek => false;
		public override bool CanWrite => false;
		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override void Flush()
		{
		}

		public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
		public override void SetLength(long value) => throw new NotSupportedException();
		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
	}

	private sealed class NonSeekableStorage(List<byte[]> files)
		: FakeIStorage(["/"], ["/test.heic"], files)
	{
		public override Stream ReadStream(string path, int maxRead = -1) =>
			new NonSeekableStream(base.ReadStream(path, maxRead));
	}

	[TestMethod]
	public async Task GenerateThumbnail_NonSeekableStream_StillDecodes()
	{
		var storage = new NonSeekableStorage([ValidHeic()]);
		var sut = new HeifDecodeThumbnailGenerator(new FakeSelectorStorage(storage), new FakeIWebLogger(),
			new AppSettings());

		var results = ( await sut.GenerateThumbnail("/test.heic", "hash", ThumbnailImageFormat.jpg,
			[ThumbnailSize.Small]) ).ToList();

		Assert.IsTrue(results.Exists(r => r.Success), string.Join(";", results.Select(r => r.ErrorMessage)));
	}
}

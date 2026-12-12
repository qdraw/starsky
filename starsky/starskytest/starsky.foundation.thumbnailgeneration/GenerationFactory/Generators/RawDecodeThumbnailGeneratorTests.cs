using System.IO;
using System;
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
			samples[i] = ( ushort ) ( 2000 + ( i * 40 ) );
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
		: FakeIStorage(["/"], ["/test.raf"], files)
	{
		public override Stream ReadStream(string path, int maxRead = -1) =>
			new NonSeekableStream(base.ReadStream(path, maxRead));
	}

	[TestMethod]
	public async Task GenerateThumbnail_NonSeekableStream_StillDecodes()
	{
		var storage = new NonSeekableStorage([ValidRaf()]);
		var sut = new RawDecodeThumbnailGenerator(new FakeSelectorStorage(storage), new FakeIWebLogger(),
			new AppSettings());

		var results = ( await sut.GenerateThumbnail("/test.raf", "hash", ThumbnailImageFormat.jpg,
			[ThumbnailSize.Small]) ).ToList();

		Assert.IsTrue(results.Exists(r => r.Success), string.Join(";", results.Select(r => r.ErrorMessage)));
	}

	[TestMethod]
	public async Task GenerateThumbnail_SettingOff_ReturnsNothing()
	{
		var storage = new FakeIStorage(["/"], ["/test.raf"], new List<byte[]> { ValidRaf() });
		var sut = new RawDecodeThumbnailGenerator(new FakeSelectorStorage(storage), new FakeIWebLogger(),
			new AppSettings { RawDecodeThumbnail = false });

		Assert.IsEmpty(await sut.GenerateThumbnail("/test.raf", "hash", ThumbnailImageFormat.jpg,
			[ThumbnailSize.Small]));
	}
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MailKit;
using MailKit.Net.Imap;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MimeKit;
using starsky.feature.mailimport;
using starsky.feature.mailimport.Clients;
using starsky.foundation.platform.Models;
using starskytest.FakeMocks;

namespace starskytest.starsky.feature.mailimport;

[TestClass]
public class MailKitMailImportClientTest
{
	public TestContext TestContext { get; set; } = null!;

	private static MessageSummary Summary(uint uid, DateTimeOffset? date,
		params BodyPartBasic[] parts)
	{
		var multipart = new BodyPartMultipart(new ContentType("multipart", "mixed"), string.Empty);
		foreach ( var part in parts )
		{
			multipart.BodyParts.Add(part);
		}

		return new MessageSummary(0)
		{
			UniqueId = new UniqueId(uid),
			InternalDate = date,
			Body = multipart
		};
	}

	private static BodyPartBasic Attachment(string name, string spec)
	{
		return new BodyPartBasic(new ContentType("application", "gpx+xml"), spec)
		{
			ContentDisposition =
				new ContentDisposition(ContentDisposition.Attachment) { FileName = name }
		};
	}

	[TestMethod]
	public async Task OpenAsync_UnknownProviderWithoutHost_Throws()
	{
		var client = new MailKitMailImportClient();
		await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () =>
			await client.OpenAsync(new MailImportAccountSettings { Provider = "Imap" },
				CancellationToken.None));
	}

	[TestMethod]
	public async Task OpenAsync_ConnectionRefused_Throws()
	{
		var client = new MailKitMailImportClient();
		await Assert.ThrowsAsync<Exception>(async () =>
			await client.OpenAsync(
				new MailImportAccountSettings { Host = "127.0.0.1", Port = 1 },
				CancellationToken.None));
	}

	[TestMethod]
	public void ToAttachments_FiltersOnDate_AndBuildsKey()
	{
		var since = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc);
		var parts = new Dictionary<string, (UniqueId, BodyPartBasic)>();
		var summaries = new List<IMessageSummary>
		{
			Summary(1, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
				Attachment("old.gpx", "2")),
			Summary(2, new DateTimeOffset(2026, 1, 3, 0, 0, 0, TimeSpan.Zero),
				Attachment("new.gpx", "2")),
			Summary(3, null, Attachment("nodate.gpx", "2"))
		};

		var result = MailKitMailImportClient.ToAttachments(summaries, 7, since, null, parts);

		Assert.HasCount(2, result);
		Assert.AreEqual("7:2:2", result[0].Key);
		Assert.AreEqual("new.gpx", result[0].FileName);
		Assert.AreEqual(2u, result[0].Uid);
		Assert.AreEqual("7:3:2", result[1].Key);
		Assert.HasCount(2, parts);
	}

	[TestMethod]
	public void ToAttachments_Label_Filters()
	{
		var withLabel = Summary(1, null, Attachment("a.gpx", "2"));
		withLabel.GMailLabels = ["GPX"];
		var otherLabel = Summary(2, null, Attachment("b.gpx", "2"));
		otherLabel.GMailLabels = ["other"];
		var noLabels = Summary(3, null, Attachment("c.gpx", "2"));

		var result = MailKitMailImportClient.ToAttachments(
			[withLabel, otherLabel, noLabels], 1, DateTime.MinValue, "gpx",
			new Dictionary<string, (UniqueId, BodyPartBasic)>());

		Assert.HasCount(1, result);
		Assert.AreEqual("a.gpx", result[0].FileName);
	}

	[TestMethod]
	public void ToAttachments_SkipsForwardedMessage_AndEmptyName()
	{
		var message = new BodyPartMessage(new ContentType("message", "rfc822"), "3")
		{
			ContentDisposition = new ContentDisposition(ContentDisposition.Attachment)
		};
		var summary = Summary(1, null, message, Attachment("", "2"));

		var result = MailKitMailImportClient.ToAttachments([summary], 1, DateTime.MinValue,
			null, new Dictionary<string, (UniqueId, BodyPartBasic)>());

		Assert.HasCount(1, result);
		Assert.AreEqual(string.Empty, result[0].FileName);
	}

	[TestMethod]
	public void FetchItems_NoLabel_NoGmailItems()
	{
		var items = MailKitMailImportClient.FetchItems(string.Empty, new ImapCapabilities([], []));
		Assert.IsFalse(items.HasFlag(MessageSummaryItems.GMailLabels));
	}

	[TestMethod]
	public void FetchItems_LabelWithoutGmail_Throws()
	{
		Assert.ThrowsExactly<NotSupportedException>(() =>
			MailKitMailImportClient.FetchItems("gpx", new ImapCapabilities([], [])));
	}

	[TestMethod]
	public void FetchItems_LabelWithGmail_AddsLabels()
	{
		var items = MailKitMailImportClient.FetchItems("gpx", new ImapCapabilities([ImapCapability.GMailExt1], []));
		Assert.IsTrue(items.HasFlag(MessageSummaryItems.GMailLabels));
	}

	[TestMethod]
	public async Task OpenAsync_ConnectionRefusedWithoutSsl_Throws()
	{
		var client = new MailKitMailImportClient();
		await Assert.ThrowsAsync<Exception>(async () =>
			await client.OpenAsync(
				new MailImportAccountSettings { Host = "127.0.0.1", Port = 1, UseSsl = false },
				CancellationToken.None));
	}

	[TestMethod]
	public void ToAttachments_PartWithoutName_UsesEmptyFileName()
	{
		var part = new BodyPartBasic(new ContentType("application", "gpx+xml"), "2")
		{
			ContentDisposition = new ContentDisposition(ContentDisposition.Attachment)
		};
		var result = MailKitMailImportClient.ToAttachments([Summary(1, null, part)], 1,
			DateTime.MinValue, null, new Dictionary<string, (UniqueId, BodyPartBasic)>());

		Assert.AreEqual(string.Empty, result[0].FileName);
	}

	private static MailImportAccountSettings ServerAccount(FakeImapServer server,
		string? label = null, string mailbox = "INBOX") =>
		new()
		{
			Host = "127.0.0.1",
			Port = server.Port,
			UseSsl = false,
			Username = "u",
			Password = "p",
			Mailbox = mailbox,
			RequiredLabel = label ?? string.Empty
		};

	private static readonly DateTime Since = new(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc);

	[TestMethod]
	public async Task Session_ListAndDownload_RoundTrip()
	{
		using var server = new FakeImapServer([
			new FakeImapServer.Mail(1, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
				"old.gpx", "old"),
			new FakeImapServer.Mail(2, new DateTimeOffset(2026, 1, 3, 0, 0, 0, TimeSpan.Zero),
				"new.gpx", "hello")
		]);
		var folder = Path.Combine(Path.GetTempPath(), "starsky-mailkit-" + Guid.NewGuid());
		try
		{
			await using var session = await new MailKitMailImportClient().OpenAsync(
				ServerAccount(server), CancellationToken.None);

			var list = await session.ListAttachmentsAsync(Since, CancellationToken.None);
			Assert.HasCount(1, list);
			Assert.AreEqual("new.gpx", list[0].FileName);

			var path = await session.DownloadAsync(list[0], folder, "new.gpx",
				CancellationToken.None);
			Assert.AreEqual("hello", await File.ReadAllTextAsync(path, TestContext.CancellationToken));
		}
		finally
		{
			if ( Directory.Exists(folder) )
			{
				Directory.Delete(folder, true);
			}
		}
	}

	[TestMethod]
	public async Task Session_Download_NotListed_Throws()
	{
		using var server = new FakeImapServer([]);
		await using var session = await new MailKitMailImportClient().OpenAsync(
			ServerAccount(server), CancellationToken.None);

		await Assert.ThrowsExactlyAsync<KeyNotFoundException>(async () =>
			await session.DownloadAsync(new MailAttachment { Key = "x" }, "unused", "a.gpx",
				CancellationToken.None));
	}

	[TestMethod]
	public async Task Session_OtherMailbox_AndGmailLabel()
	{
		using var server = new FakeImapServer([
			new FakeImapServer.Mail(1, new DateTimeOffset(2026, 1, 3, 0, 0, 0, TimeSpan.Zero),
				"a.gpx", "a", "GPX"),
			new FakeImapServer.Mail(2, new DateTimeOffset(2026, 1, 3, 0, 0, 0, TimeSpan.Zero),
				"b.gpx", "b", "other")
		], true);
		await using var session = await new MailKitMailImportClient().OpenAsync(
			ServerAccount(server, "gpx", "Archive"), CancellationToken.None);

		var list = await session.ListAttachmentsAsync(Since, CancellationToken.None);

		Assert.AreEqual("a.gpx", list.Single().FileName);
	}

	[TestMethod]
	public async Task Session_LabelWithoutGmail_Throws()
	{
		using var server = new FakeImapServer([]);
		await using var session = await new MailKitMailImportClient().OpenAsync(
			ServerAccount(server, "gpx"), CancellationToken.None);

		await Assert.ThrowsExactlyAsync<NotSupportedException>(async () =>
			await session.ListAttachmentsAsync(Since, CancellationToken.None));
	}

	[TestMethod]
	public async Task Session_Download_PartIsNotMimePart_Throws()
	{
		// the listing says gpx, the server then serves an embedded message
		using var server = new FakeImapServer([
			new FakeImapServer.Mail(1, new DateTimeOffset(2026, 1, 3, 0, 0, 0, TimeSpan.Zero),
				"a.gpx", "Subject: x\r\n\r\nbody", null, "message/rfc822")
		]);
		await using var session = await new MailKitMailImportClient().OpenAsync(
			ServerAccount(server), CancellationToken.None);
		var list = await session.ListAttachmentsAsync(Since, CancellationToken.None);

		await Assert.ThrowsExactlyAsync<InvalidDataException>(async () =>
			await session.DownloadAsync(list.Single(), Path.GetTempPath(), "a.gpx",
				CancellationToken.None));
	}

	[TestMethod]
	public async Task Session_Download_EmptyBody_Throws()
	{
		using var server = new FakeImapServer([
			new FakeImapServer.Mail(1, new DateTimeOffset(2026, 1, 3, 0, 0, 0, TimeSpan.Zero),
				"a.gpx", string.Empty)
		]);
		await using var session = await new MailKitMailImportClient().OpenAsync(
			ServerAccount(server), CancellationToken.None);
		var list = await session.ListAttachmentsAsync(Since, CancellationToken.None);

		await Assert.ThrowsExactlyAsync<InvalidDataException>(async () =>
			await session.DownloadAsync(list.Single(), Path.GetTempPath(), "a.gpx",
				CancellationToken.None));
	}
}

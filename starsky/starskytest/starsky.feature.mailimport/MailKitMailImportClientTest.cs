using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MailKit;
using MailKit.Net.Imap;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MimeKit;
using starsky.feature.mailimport.Clients;
using starsky.foundation.platform.Models;

namespace starskytest.starsky.feature.mailimport;

[TestClass]
public class MailKitMailImportClientTest
{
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
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using starsky.feature.mailimport;
using starsky.feature.mailimport.Interfaces;
using starsky.foundation.platform.Models;

namespace starskytest.FakeMocks;

public class FakeMailImportClient : IMailImportClient
{
	public List<MailAttachment> Attachments { get; set; } = [];
	public bool ThrowOnOpen { get; set; }
	public HashSet<string> ThrowOnDownloadFor { get; } = [];
	public int OpenCount { get; private set; }
	public bool Disposed { get; private set; }

	/// <summary>When set, opening waits until the task completes</summary>
	public Task? OpenGate { get; set; }

	public async Task<IMailImportSession> OpenAsync(MailImportAccountSettings account,
		CancellationToken cancellationToken)
	{
		OpenCount++;
		cancellationToken.ThrowIfCancellationRequested();
		if ( OpenGate != null )
		{
			await OpenGate;
		}

		if ( ThrowOnOpen )
		{
			throw new InvalidOperationException("login failed");
		}

		return new Session(this);
	}

	private sealed class Session(FakeMailImportClient parent) : IMailImportSession
	{
		public Task<List<MailAttachment>> ListAttachmentsAsync(DateTime sinceUtc,
			CancellationToken cancellationToken)
		{
			return Task.FromResult(parent.Attachments);
		}

		public async Task<string> DownloadAsync(MailAttachment attachment, string localFolder,
			string localFileName, CancellationToken cancellationToken)
		{
			if ( parent.ThrowOnDownloadFor.Contains(attachment.Key) )
			{
				throw new IOException("download failed");
			}

			Directory.CreateDirectory(localFolder);
			var path = Path.Combine(localFolder, localFileName);
			await File.WriteAllTextAsync(path, "content", cancellationToken);
			return path;
		}

		public ValueTask DisposeAsync()
		{
			parent.Disposed = true;
			return ValueTask.CompletedTask;
		}
	}
}

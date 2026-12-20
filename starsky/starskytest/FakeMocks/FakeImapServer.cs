using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace starskytest.FakeMocks;

/// <summary>
///     Minimal plain-text IMAP server on loopback, just enough for MailKit to log in,
///     list and download attachments
/// </summary>
public sealed partial class FakeImapServer : IDisposable
{
	public sealed record Mail(uint Uid, DateTimeOffset Date, string FileName, string Content,
		string? Label = null,
		string PartContentType = "application/gpx+xml");

	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
	private readonly CancellationTokenSource _cts = new();
	private readonly Task _loop;

	public FakeImapServer(List<Mail> mails, bool gmail = false)
	{
		Mails = mails;
		Gmail = gmail;
		_listener.Start();
		_loop = Task.Run(AcceptLoop);
	}

	public List<Mail> Mails { get; }
	public bool Gmail { get; }
	public uint UidValidity { get; set; } = 7;
	public int Port => ( ( IPEndPoint ) _listener.LocalEndpoint ).Port;

	public void Dispose()
	{
		_cts.Cancel();
		_listener.Stop();
		try
		{
			_loop.Wait(TimeSpan.FromSeconds(2));
		}
		catch ( AggregateException )
		{
			// listener stopped
		}

		_cts.Dispose();
	}

	private async Task AcceptLoop()
	{
		while ( !_cts.IsCancellationRequested )
		{
			TcpClient client;
			try
			{
				client = await _listener.AcceptTcpClientAsync(_cts.Token);
			}
			catch ( Exception )
			{
				return;
			}

			_ = Task.Run(() => Serve(client));
		}
	}

	private async Task Serve(TcpClient client)
	{
		using var _ = client;
		var stream = client.GetStream();
		var reader = new System.IO.StreamReader(stream, Encoding.ASCII);

		async Task Send(string text)
		{
			await stream.WriteAsync(Encoding.UTF8.GetBytes(text));
		}

		try
		{
			await Send("* OK ready\r\n");
			while ( await reader.ReadLineAsync() is { } line )
			{
				var parts = line.Split(' ', 3);
				if ( parts.Length < 2 )
				{
					continue;
				}

				var tag = parts[0];
				var command = parts[1].ToUpperInvariant();
				var args = parts.Length > 2 ? parts[2] : string.Empty;
				if ( command == "UID" )
				{
					var sub = args.Split(' ', 2);
					command = "UID " + sub[0].ToUpperInvariant();
					args = sub.Length > 1 ? sub[1] : string.Empty;
				}

				switch ( command )
				{
					case "CAPABILITY":
						await Send($"* CAPABILITY {Capabilities}\r\n{tag} OK done\r\n");
						break;
					case "LOGIN":
						await Send($"{tag} OK [CAPABILITY {Capabilities}] logged in\r\n");
						break;
					case "NAMESPACE":
						await Send($"* NAMESPACE ((\"\" \"/\")) NIL NIL\r\n{tag} OK done\r\n");
						break;
					case "LIST":
						await Send(List(args) + $"{tag} OK done\r\n");
						break;
					case "SELECT":
					case "EXAMINE":
						await Send($"* {Mails.Count} EXISTS\r\n* OK [UIDVALIDITY {UidValidity}]" +
								   $" ok\r\n* OK [UIDNEXT 100] ok\r\n{tag} OK [READ-ONLY] done\r\n");
						break;
					case "UID SEARCH":
						await Send("* SEARCH " + string.Join(' ', Mails.ConvertAll(m => m.Uid)) +
								   $"\r\n{tag} OK done\r\n");
						break;
					case "UID FETCH":
						await Send(Fetch(args) + $"{tag} OK done\r\n");
						break;
					case "LOGOUT":
						await Send($"* BYE\r\n{tag} OK done\r\n");
						return;
					default:
						await Send($"{tag} OK done\r\n");
						break;
				}
			}
		}
		catch ( Exception )
		{
			// client went away
		}
	}

	private string Capabilities => "IMAP4rev1 NAMESPACE" + ( Gmail ? " X-GM-EXT-1" : "" );

	private static string List(string args)
	{
		var name = args.Split(' ', 2)[^1].Trim('"');
		return name.Length == 0
			? "* LIST (\\Noselect) \"/\" \"\"\r\n"
			: $"* LIST (\\HasNoChildren) \"/\" \"{name}\"\r\n";
	}

	private string Fetch(string args)
	{
		var set = args.Split(' ', 2)[0].Split(',');
		var sb = new StringBuilder();
		var index = 0;
		foreach ( var mail in Mails )
		{
			index++;
			if ( !Array.Exists(set, s => InSet(s, mail.Uid)) )
			{
				continue;
			}

			if ( BodySection().IsMatch(args) )
			{
				var mime = $"Content-Type: {mail.PartContentType}\r\n\r\n";
				sb.Append($"* {index} FETCH (UID {mail.Uid} BODY[2.MIME] {{{mime.Length}}}\r\n" +
						  $"{mime} BODY[2] {{{mail.Content.Length}}}\r\n{mail.Content})\r\n");
				continue;
			}

			var date = mail.Date.UtcDateTime.ToString("dd-MMM-yyyy HH:mm:ss",
				System.Globalization.CultureInfo.InvariantCulture) + " +0000";
			var labels = Gmail && mail.Label != null ? $" X-GM-LABELS (\"{mail.Label}\")" : "";
			sb.Append($"* {index} FETCH (UID {mail.Uid}" +
					  $" INTERNALDATE \"{date}\"" + labels + " BODYSTRUCTURE ((\"TEXT\" \"PLAIN\" (\"CHARSET\" \"utf-8\") NIL " +
					  "NIL \"7BIT\" 2 1 NIL NIL NIL)(\"APPLICATION\" \"GPX+XML\" " +
					  $"(\"NAME\" \"{mail.FileName}\") NIL NIL \"7BIT\" {mail.Content.Length} NIL " +
					  $"(\"ATTACHMENT\" (\"FILENAME\" \"{mail.FileName}\")) NIL NIL) " +
					  "\"MIXED\" (\"BOUNDARY\" \"x\") NIL NIL))\r\n");
		}

		return sb.ToString();
	}

	private static bool InSet(string item, uint uid)
	{
		// MailKit sends ranges like 1:2
		var bounds = item.Split(':');
		var from = uint.Parse(bounds[0]);
		var to = bounds.Length > 1 ? uint.Parse(bounds[1]) : from;
		return uid >= from && uid <= to;
	}

	[GeneratedRegex(@"BODY(\.PEEK)?\[", RegexOptions.IgnoreCase)]
	private static partial Regex BodySection();
}

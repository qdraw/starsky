using System;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using starsky.foundation.platform.Enums;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.JsonConverter;
using starsky.foundation.platform.Models;
using starsky.foundation.platform.Tenancy;
using starsky.foundation.realtime.Helpers;
using starsky.foundation.realtime.Interfaces;
using starsky.foundation.realtime.Model;
using System.Security.Claims;

[assembly: InternalsVisibleTo("starskytest")]
#pragma warning disable CS9113 // Parameter is unread.

namespace starsky.foundation.realtime.Middleware;

public sealed class WebSocketConnectionsMiddleware(RequestDelegate _,
	WebSocketConnectionsOptions options,
	IWebSocketConnectionsService connectionsService, IWebLogger logger)
{
	private readonly IWebSocketConnectionsService _connectionsService = connectionsService ??
							  throw new ArgumentNullException(nameof(connectionsService));
	private readonly IWebLogger _logger = logger ?? throw new ArgumentNullException(nameof(logger));
	private readonly WebSocketConnectionsOptions _options = options ?? throw new ArgumentNullException(nameof(options));

	public async Task Invoke(HttpContext context)
	{
		if ( !ValidateOrigin(context) )
		{
			context.Response.StatusCode = StatusCodes.Status403Forbidden;
			return;
		}

		if ( !context.WebSockets.IsWebSocketRequest )
		{
			context.Response.StatusCode = StatusCodes.Status400BadRequest;
			return;
		}

		await HandleWebSocketRequestAsync(context);
	}

	private async Task HandleWebSocketRequestAsync(HttpContext context)
	{
		var webSocket = await context.WebSockets.AcceptWebSocketAsync();

		if ( context.User.Identity?.IsAuthenticated == false )
		{
			// Status Code 1008 PolicyViolation
			await webSocket.CloseOutputAsync(WebSocketCloseStatus.PolicyViolation,
				"Please login first", CancellationToken.None);
			return;
		}

		// the tenant of the url; the membership middleware already refused non-members
		var tenantId = context.RequestServices?.GetService<ITenantContext>()?.TenantId
		               ?? TenantIdHelper.DefaultTenantId;
		var webSocketConnection =
			new WebSocketConnection(webSocket, _logger, _options.ReceivePayloadBufferSize)
			{
				TenantId = tenantId,
				UserId = int.TryParse(
					context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId)
					? userId
					: null
			};

		// Capture before the HttpContext can be disposed by the pipeline.
		var requestAborted = context.RequestAborted;
		webSocketConnection.NewConnection += async (_, _) =>
			await SendWelcomeMessageAsync(webSocketConnection, requestAborted);

		_connectionsService.AddConnection(webSocketConnection);
		try
		{
			await webSocketConnection.ReceiveMessagesUntilCloseAsync();
			await CloseWebSocketIfNeededAsync(webSocketConnection, webSocket);
		}
		finally
		{
			// Guarantee cleanup even if an unexpected WebSocketError code or other
			// exception propagates out of the receive loop above; otherwise the
			// connection is leaked forever in the singleton _connections dictionary.
			_connectionsService.RemoveConnection(webSocketConnection.Id);
		}
	}

	private async Task SendWelcomeMessageAsync(WebSocketConnection webSocketConnection,
		CancellationToken requestAborted)
	{
		try
		{
			await Task.Delay(150, requestAborted);
			var welcomeMessage = new ApiNotificationResponseModel<HeartbeatModel>(
				new HeartbeatModel(null))
			{ Type = ApiNotificationType.Welcome };
			await webSocketConnection.SendAsync(JsonSerializer.Serialize(
				welcomeMessage, DefaultJsonSerializer.CamelCaseNoEnters), requestAborted);
		}
		catch ( WebSocketException )
		{
			// if the client is closing the socket the wrong way
		}
		catch ( OperationCanceledException )
		{
			// client disconnected before the welcome message could be sent
		}
		catch ( Exception exception )
		{
			// This runs from an async void event handler (NewConnection += async ...).
			// An exception that escapes there is thrown on the thread pool and takes the
			// whole process down, e.g. ObjectDisposedException when the socket was already
			// disposed. A missing welcome message is harmless, so log and continue.
			_logger.LogInformation(exception,
				"[WebSocketConnectionsMiddleware] Could not send welcome message");
		}
	}

	private static async Task CloseWebSocketIfNeededAsync(WebSocketConnection webSocketConnection,
		WebSocket webSocket)
	{
		if ( !webSocketConnection.CloseStatus.HasValue )
		{
			return;
		}

		await webSocket.CloseOutputAsync(webSocketConnection.CloseStatus.Value,
			webSocketConnection.CloseStatusDescription, CancellationToken.None);
	}

	private bool ValidateOrigin(HttpContext context)
	{
		var origin = context.Request.Headers.Origin.ToString();
		if ( _options.AllowedOrigins is { Count: > 0 } )
		{
			return _options.AllowedOrigins.Contains(origin);
		}

		return IsSameHost(origin, context.Request.Host.Host);
	}

	/// <summary>
	///     Without a configured list: browsers always send an Origin on a websocket handshake,
	///     so it must be the host that is serving this page. Other clients send none.
	///     Only the host is compared (not scheme/port) to keep working behind a reverse proxy.
	/// </summary>
	internal static bool IsSameHost(string origin, string requestHost)
	{
		if ( string.IsNullOrEmpty(origin) )
		{
			return true;
		}

		return Uri.TryCreate(origin, UriKind.Absolute, out var originUri) &&
			   string.Equals(originUri.Host, requestHost, StringComparison.OrdinalIgnoreCase);
	}
}

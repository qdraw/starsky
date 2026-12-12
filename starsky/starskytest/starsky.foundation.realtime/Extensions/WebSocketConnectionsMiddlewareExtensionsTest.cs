using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.realtime.Extentions;
using starsky.foundation.realtime.Interfaces;
using starsky.foundation.realtime.Model;
using starskytest.FakeMocks;

namespace starskytest.starsky.foundation.realtime.Extensions;

[TestClass]
public sealed class WebSocketConnectionsMiddlewareExtensionsTest
{
	[TestMethod]
	public async Task CreateDefaultBuilder_TestAppWebSocket_NotFailing()
	{
		var builder = WebApplication.CreateBuilder();
		builder.WebHost.UseUrls("http://localhost:9824");
		builder.Services.AddSingleton<IWebLogger, FakeIWebLogger>();
		builder.Services.AddSingleton<IWebSocketConnectionsService, FakeIWebSocketConnectionsService>();
		var app = builder.Build();
		app.MapWebSocketConnections("/test", new WebSocketConnectionsOptions(), false);
		app.MapWebSocketConnections("/test1", new WebSocketConnectionsOptions());

		await app.StartAsync(TestContext.CancellationTokenSource.Token);

		// it should not fail
		var fakeService = app.Services.GetService<IWebSocketConnectionsService>();
		Assert.IsNotNull(fakeService);

		await app.StopAsync(TestContext.CancellationTokenSource.Token);
	}

	[TestMethod]
	public void ExpectedException_ArgumentNullException()
	{
		// Arrange
		IApplicationBuilder app = null!;

		// Act & Assert
		var exception = Assert.ThrowsExactly<ArgumentNullException>(() =>
		{
			app.MapWebSocketConnections("/test1", new WebSocketConnectionsOptions());
		});

		// Optionally, verify the exception message or other properties
		Assert.AreEqual("app", exception.ParamName); // Assuming the exception's ParamName is "app"
	}

	public required TestContext TestContext { get; set; }
}

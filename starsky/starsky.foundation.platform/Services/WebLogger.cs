using System;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using starsky.foundation.injection;
using starsky.foundation.platform.Interfaces;

namespace starsky.foundation.platform.Services;

[SuppressMessage("Usage", "CA2254:The logging message template should not vary between calls to " +
						  "'LoggerExtensions.LogInformation(ILogger, string?, params object?[])'")]
[Service(typeof(IWebLogger), InjectionLifetime = InjectionLifetime.Singleton)]
public sealed class WebLogger : IWebLogger
{
	private readonly IConsole? _console;
	private readonly ILogger? _logger;

	/// <summary>
	///     Trace = 0, Debug = 1, Information = 2, Warning = 3, Error = 4, Critical = 5, and None = 6.
	///     @see https://docs.microsoft.com/en-us/aspnet/core/fundamentals/logging/?view=aspnetcore-6.0
	/// </summary>
	/// <param name="loggerFactory">ILoggerFactory</param>
	/// <param name="scopeFactory">optional scopeFactory</param>
	public WebLogger(ILoggerFactory? loggerFactory = null,
		IServiceScopeFactory? scopeFactory = null)
	{
		_logger = loggerFactory?.CreateLogger("app");
		if ( scopeFactory == null )
		{
			return;
		}

		// IConsole is registered as scoped, but ConsoleWrapper is stateless and not
		// IDisposable, so disposing the scope does not affect the instance we keep.
		// The scope is still disposed so it is not leaked for the lifetime of this singleton.
		using var scope = scopeFactory.CreateScope();
		_console = scope.ServiceProvider.GetService<IConsole>();
	}

	public void LogDebug(string? message, params object[] args)
	{
		if ( string.IsNullOrWhiteSpace(message) )
		{
			return;
		}

		if ( _logger == null )
		{
			_console?.WriteLine(message);
			return;
		}

		SafeLog(() => _logger.LogDebug(message, args));
	}

	public void LogInformation(string? message, params object[] args)
	{
		if ( string.IsNullOrWhiteSpace(message) )
		{
			return;
		}

		if ( _logger == null )
		{
			_console?.WriteLine(message);
			return;
		}

		SafeLog(() => _logger.LogInformation(message, args));
	}

	public void LogInformation(Exception exception, string message,
		params object[] args)
	{
		if ( _logger == null )
		{
			_console?.WriteLine($"{exception.Message} {message}");
			return;
		}

		SafeLog(() => _logger.LogInformation(exception, message, args));
	}

	public void LogError(string? message, params object[] args)
	{
		if ( string.IsNullOrWhiteSpace(message) )
		{
			return;
		}

		if ( _logger == null )
		{
			_console?.WriteLine(message);
			return;
		}

		SafeLog(() => _logger.LogError(message, args));
	}

	public void LogError(Exception exception, string message, params object[] args)
	{
		if ( _logger == null )
		{
			_console?.WriteLine($"{exception.Message} {message}");
			return;
		}

		SafeLog(() => _logger.LogError(exception, message, args));
	}

	public void LogWarning(Exception exception, string message, params object[] args)
	{
		if ( _logger == null )
		{
			_console?.WriteLine($"{exception.Message} {message}");
			return;
		}

		SafeLog(() => _logger.LogWarning(exception, message, args));
	}

	private void SafeLog(Action logAction)
	{
		try
		{
			logAction();
		}
		catch ( Exception exception )
		{
			_console?.WriteLine($"Logging failed: {exception.Message}");
		}
	}
}

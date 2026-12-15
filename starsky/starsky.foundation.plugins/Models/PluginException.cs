using System;

namespace starsky.foundation.plugins.Models;

public enum PluginErrorKind
{
	/// <summary>module can not be compiled or has a wrong shape</summary>
	InvalidModule,

	/// <summary>module imports something (WASI, env, ...): every capability is denied</summary>
	CapabilityDenied,
	InputTooLarge,
	Timeout,
	OutOfFuel,
	MemoryLimit,
	Trap,
	OutputTooLarge,
	InvalidOutput,
	Cancelled,

	/// <summary>the photo is gone or changed before the suggestion could be saved</summary>
	PhotoNotFound
}

/// <summary>
///     Expected plugin problem. Message is safe to log, ErrorCode is safe to expose
/// </summary>
public sealed class PluginException(PluginErrorKind kind, string message, Exception? inner = null)
	: Exception(message, inner)
{
	public PluginErrorKind Kind { get; } = kind;

	public string ErrorCode => Kind switch
	{
		PluginErrorKind.InvalidModule => "invalid-module",
		PluginErrorKind.CapabilityDenied => "capability-denied",
		PluginErrorKind.InputTooLarge => "input-too-large",
		PluginErrorKind.Timeout => "timeout",
		PluginErrorKind.OutOfFuel => "out-of-fuel",
		PluginErrorKind.MemoryLimit => "memory-limit",
		PluginErrorKind.Trap => "trap",
		PluginErrorKind.OutputTooLarge => "output-too-large",
		PluginErrorKind.InvalidOutput => "invalid-output",
		PluginErrorKind.Cancelled => "cancelled",
		PluginErrorKind.PhotoNotFound => "photo-not-found",
		_ => "error"
	};
}

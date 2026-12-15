using System;
using System.Threading;

namespace starsky.foundation.rawdecode;

/// <summary>
///     Lets a caller stop a decode of a hostile file that is valid but very expensive. The
///     token flows (AsyncLocal) into the parallel loops; the decoders check it per row.
/// </summary>
public static class RawDeadline
{
	private static readonly AsyncLocal<CancellationToken> Current = new();

	/// <summary>Decodes and renders in the current async flow throw OperationCanceledException once cancelled</summary>
	public static IDisposable Begin(CancellationToken token)
	{
		var previous = Current.Value;
		Current.Value = token;
		return new Scope(previous);
	}

	internal static void Check() => Current.Value.ThrowIfCancellationRequested();

	private sealed class Scope(CancellationToken previous) : IDisposable
	{
		public void Dispose() => Current.Value = previous;
	}
}

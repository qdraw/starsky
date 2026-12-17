namespace starskyfilehashcli;

public sealed class HashResult
{
	public string Mode { get; set; } = string.Empty;
	public string Hash { get; set; } = string.Empty;

	/// <summary>
	///     False when the hash is a random fallback (missing file or timeout)
	/// </summary>
	public bool Real { get; set; }

	public string Path { get; set; } = string.Empty;
}

using System.Collections.Generic;
using starsky.foundation.plugins.Models;

namespace starsky.foundation.plugins.Interfaces;

public interface IPluginSuggestionStore
{
	/// <summary>
	///     Claim (plugin, photo). False when this pair already has a pending or finished result
	///     that has not expired: that is how the same photo never runs twice
	/// </summary>
	bool TryBegin(string pluginId, string pluginVersion, string fileHash, string filePath);

	void Complete(string pluginId, string fileHash, IReadOnlyList<string> tags);

	void Fail(string pluginId, string fileHash, string errorCode);

	/// <summary>
	///     Non-expired results for a sub path
	/// </summary>
	IReadOnlyList<PluginSuggestion> GetByFilePath(string filePath);

	int Count { get; }
}

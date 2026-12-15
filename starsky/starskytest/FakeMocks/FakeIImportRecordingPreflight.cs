using System.Collections.Generic;
using System.Threading.Tasks;
using starsky.foundation.database.Models;
using starsky.foundation.import.Interfaces;
using starsky.foundation.import.Models;

namespace starskytest.FakeMocks;

/// <summary>
///     Records the temp paths the controller hands to the import; returns an empty list
/// </summary>
public class FakeIImportRecordingPreflight : IImport
{
	public List<List<string>> PreflightCalls { get; } = [];

	/// <summary>
	///     The content of the files at the moment Preflight was called
	///     (the controller deletes them later)
	/// </summary>
	public List<byte[]> PreflightContents { get; } = [];

	public Task<List<ImportIndexItem>> Preflight(List<string> fullFilePathsList,
		ImportSettingsModel importSettings)
	{
		PreflightCalls.Add([.. fullFilePathsList]);
		foreach ( var path in fullFilePathsList )
		{
			PreflightContents.Add(System.IO.File.ReadAllBytes(path));
		}

		return Task.FromResult(new List<ImportIndexItem>());
	}

	public Task<List<ImportIndexItem>> Importer(IEnumerable<string> inputFullPathList,
		ImportSettingsModel importSettings)
	{
		return Task.FromResult(new List<ImportIndexItem>());
	}
}

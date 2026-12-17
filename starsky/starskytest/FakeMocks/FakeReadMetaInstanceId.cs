using System.Collections.Generic;
using System.Threading.Tasks;
using starsky.foundation.database.Models;
using starsky.foundation.readmeta.Interfaces;

namespace starskytest.FakeMocks;

/// <summary>
///     Returns a configured InstanceId per path (empty when the path is not configured)
/// </summary>
public sealed class FakeReadMetaInstanceId(Dictionary<string, string> idsByPath) : IReadMeta
{
	public List<string> Reads { get; } = [];

	public Task<FileIndexItem?> ReadExifAndXmpFromFileAsync(string subPath)
	{
		Reads.Add(subPath);
		idsByPath.TryGetValue(subPath, out var id);
		return Task.FromResult<FileIndexItem?>(new FileIndexItem(subPath) { InstanceId = id });
	}

	public Task<List<FileIndexItem>> ReadExifAndXmpFromFileAddFilePathHashAsync(
		List<string> subPathList, List<string>? fileHashes = null)
	{
		return Task.FromResult(new List<FileIndexItem>());
	}

	public bool? RemoveReadMetaCache(string fullFilePath)
	{
		return true;
	}

	public void RemoveReadMetaCache(IEnumerable<FileIndexItem> objectExifToolModel)
	{
	}

	public void UpdateReadMetaCache(IEnumerable<FileIndexItem> objectExifToolModel)
	{
	}
}

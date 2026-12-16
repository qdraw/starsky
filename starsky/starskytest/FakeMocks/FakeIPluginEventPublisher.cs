using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using starsky.foundation.database.Models;
using starsky.foundation.plugins.Interfaces;

namespace starskytest.FakeMocks;

public sealed class FakeIPluginEventPublisher : IPluginEventPublisher
{
	public List<FileIndexItem?> Published { get; } = [];

	/// <summary>
	///     Simulates a publisher that breaks, to check that an import does not notice
	/// </summary>
	public bool Throw { get; set; }

	public Task PublishPhotoImportedAsync(FileIndexItem? item)
	{
		Published.Add(item);
		return Throw ? throw new InvalidOperationException("publisher failed") : Task.CompletedTask;
	}
}

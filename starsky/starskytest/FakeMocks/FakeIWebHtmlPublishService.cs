using System.Collections.Generic;
using System.Threading.Tasks;
using starsky.feature.webhtmlpublish.Interfaces;
using starsky.foundation.database.Models;

#pragma warning disable 1998

namespace starskytest.FakeMocks;

public class FakeIWebHtmlPublishService : IWebHtmlPublishService
{
	public List<string> ItemNamesGenerateZip { get; set; } = new();

	public List<(List<FileIndexItem> Items, string OutputFolder, bool MoveSourceFiles)>
		RenderCopyCalls { get; } = new();

	public async Task<Dictionary<string, bool>?> RenderCopy(
		List<FileIndexItem> fileIndexItemsList, string publishProfileName, string itemName,
		string outputParentFullFilePathFolder, bool moveSourceFiles = false)
	{
		RenderCopyCalls.Add(( fileIndexItemsList, outputParentFullFilePathFolder,
			moveSourceFiles ));
		return new Dictionary<string, bool>();
	}

	public async Task GenerateZip(string fullFileParentFolderPath, string itemName,
		Dictionary<string, bool>? renderCopyResult)
	{
		ItemNamesGenerateZip.Add(itemName);
	}
}

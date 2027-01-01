using starsky.foundation.storage.Storage;
using starsky.foundation.video.Process.Types;

namespace starsky.foundation.video.Process.Interfaces;

public interface IVideoProcess
{
	Task<VideoResult> RunVideo(string subPath,
		string beforeFileHash, VideoProcessTypes type);

	/// <summary>
	///     Put a tiled still image together into one frame
	/// </summary>
	Task<VideoResult> RunTileGrid(string subPath, string beforeFileHash, ImageTileGrid grid);

	bool CleanTemporaryFile(string resultResultPath,
		SelectorStorage.StorageServices? resultResultPathType);
}

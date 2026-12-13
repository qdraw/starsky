using System.Collections.Generic;
using System.Threading.Tasks;

namespace starsky.foundation.thumbnailgeneration.GenerationFactory.Gpx;

public interface IOpenStreetMapTileClient
{
	/// <summary>
	///     Download tiles. All or nothing, a half map looks broken
	/// </summary>
	/// <param name="tiles">tiles to get</param>
	/// <returns>png bytes per tile, null when offline or any tile failed</returns>
	Task<Dictionary<MapTileKey, byte[]>?> GetTilesAsync(IReadOnlyCollection<MapTileKey> tiles);
}

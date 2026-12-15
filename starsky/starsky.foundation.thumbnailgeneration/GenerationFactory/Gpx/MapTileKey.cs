namespace starsky.foundation.thumbnailgeneration.GenerationFactory.Gpx;

/// <summary>
///     Slippy map tile address (zoom/x/y)
/// </summary>
public readonly record struct MapTileKey(int Zoom, int X, int Y);

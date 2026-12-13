namespace starsky.foundation.video.Process.Types;

public enum VideoProcessTypes
{
	Thumbnail,

	/// <summary>
	///     Embedded album art of an audio file, fails when there is none
	/// </summary>
	AudioCoverArt,

	/// <summary>
	///     Rendered waveform of an audio file
	/// </summary>
	AudioWaveform
}

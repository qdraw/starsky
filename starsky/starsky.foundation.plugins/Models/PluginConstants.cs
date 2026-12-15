namespace starsky.foundation.plugins.Models;

public static class PluginConstants
{
	/// <summary>
	///     The only event that can be bound in version 1 of the manifest
	/// </summary>
	public const string EventPhotoImportedV1 = "photo.imported.v1";

	/// <summary>
	///     Background queue job type
	/// </summary>
	public const string PhotoImportedJobType = "Plugin.PhotoImported.v1";

	public const int ManifestSchemaVersion = 1;
	public const int EventSchemaVersion = 1;
	public const int OutputSchemaVersion = 1;

	/// <summary>
	///     Name of the exported linear memory
	/// </summary>
	public const string MemoryExport = "memory";

	/// <summary>
	///     Exported allocator: (size: i32) -> ptr: i32. The host copies the event in here
	/// </summary>
	public const string AllocExport = "alloc";

	public const int MaxCapabilitiesPerManifest = 16;

	public const int MaxManifestBytes = 16 * 1024;
}

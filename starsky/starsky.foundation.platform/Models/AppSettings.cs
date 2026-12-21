using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using starsky.foundation.platform.Attributes;
using starsky.foundation.platform.Enums;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Helpers.Slug;
using starsky.foundation.platform.JsonConverter;
using TimeZoneConverter;

namespace starsky.foundation.platform.Models;

[SuppressMessage("Performance", "CA1822:Mark members as static")]
[SuppressMessage("ReSharper", "S2325: Static property")]
public sealed class AppSettings
{
	/// <summary>
	///     The available database types
	/// </summary>
	public enum DatabaseTypeList
	{
		Mysql = 1,
		Sqlite = 2,
		InMemoryDatabase = 3
	}

	/// <summary>
	///     What is the type of the application that is running different CLI types or Web
	/// </summary>
	public enum StarskyAppType
	{
		/// <summary>
		///     Mvc controller / Web interface
		/// </summary>
		WebController = 0,

		/// <summary>
		///     Importer CLI
		/// </summary>
		Importer = 1,

		/// <summary>
		///     Sync CLI
		/// </summary>
		Sync = 2,

		/// <summary>
		///     WebHTML CLI
		/// </summary>
		WebHtml = 3,

		/// <summary>
		///     Geo CLI
		/// </summary>
		Geo = 4,

		/// <summary>
		///     WebFTP CLI
		/// </summary>
		WebFtp = 5,

		/// <summary>
		///     Admin CLI
		/// </summary>
		Admin = 6,

		/// <summary>
		///     Thumbnail Generator CLI
		/// </summary>
		Thumbnail = 7,

		/// <summary>
		///     Meta Thumbnail Generator CLI
		/// </summary>
		MetaThumbnail = 8,

		/// <summary>
		///     Seed application for demos
		/// </summary>
		DemoSeed = 10,

		/// <summary>
		///     Download external dependencies
		/// </summary>
		DependenciesDownload = 11,

		/// <summary>
		///     Mount watcher
		/// </summary>
		MountWatcher = 12
	}

	/// <summary>
	///     Used for CloneToDisplay
	/// </summary>
	public const string CloneToDisplaySecurityWarning =
		"warning: The field is not empty but for security reasons it is not shown";

	public AppSettings()
	{
		ReadOnlyFolders = [];
		DatabaseConnection = SqLiteFullPath("Data Source=data.db", BaseDirectoryProject);

		// Cache for thumbs
		ThumbnailTempFolder = Path.Combine(BaseDirectoryProject, "thumbnailTempFolder");

		// Temp folder, should be cleaned
		TempFolder = Path.Combine(BaseDirectoryProject, "temp");

		DependenciesFolder = Path.Combine(BaseDirectoryProject, "dependencies");

		ExifToolPathDefaultPrivate = GetDefaultExifToolPath();

		var helper = new AppSettingsCreateDefaultFolders(BaseDirectoryProject, ThumbnailTempFolder,
			StorageFolder, TempFolder, DependenciesFolder);
		helper.CreateDefaultFolders();

		// Set the default write to appSettings file
		AppSettingsPath = Path.Combine(BaseDirectoryProject, "appsettings.patch.json");
		AppSettingsLocalPath = Path.Combine(BaseDirectoryProject, "appsettings.local.json");
	}

	/// <summary>
	///     Root of the project with replaced value
	/// </summary>
	public string BaseDirectoryProject => BaseDirectoryProjectHelper.BaseDirectoryProject;

	/// <summary>
	///     Application Type, defaults to WebController
	/// </summary>
	[JsonConverter(typeof(JsonStringEnumConverter))]
	// newtonsoft uses: StringEnumConverter
	public StarskyAppType ApplicationType { get; set; }

	/// <summary>
	///     Get the Application Version of Starsky
	/// </summary>
	public string AppVersion
	{
		get
		{
			var assemblyVersion = Assembly.GetExecutingAssembly().GetName().Version?.ToString();
			return string.IsNullOrEmpty(assemblyVersion)
				? string.Empty
				: new Regex("\\.0$", RegexOptions.None,
						TimeSpan.FromMilliseconds(100))
					.Replace(assemblyVersion, string.Empty);
		}
	}

	[PackageTelemetry]
	public DateTime AppVersionBuildDateTime =>
		DateAssembly.GetBuildDate(Assembly.GetExecutingAssembly());

	/// <summary>
	///     Get the git commit hash of the current build (if available).
	/// </summary>
	[PackageTelemetry]
	public string AppVersionCommitHash => GitShaAssembly.GitHash(Assembly.GetExecutingAssembly());

	/// <summary>
	///     Main Storage provider on disk
	/// </summary>
	public string StorageFolder
	{
		get
		{
			// ReSharper disable once ArrangeAccessorOwnerBody
			return string.IsNullOrEmpty(field)
				? Path.Combine(BaseDirectoryProject, "storageFolder")
				: field;
		}
		set
		{
			var storageFolder = ReplaceEnvironmentVariable(value);
			// ReSharper disable once ArrangeAccessorOwnerBody
			field = PathHelper.AddBackslash(storageFolder);
		}
	} = string.Empty;

	/// <summary>
	///     Parent of the folders of tenants that have no explicit folders:
	///     TenantsRoot/{tenantId}/{storage,thumbnails,temp}. Must not be inside any tenant's StorageFolder
	/// </summary>
	public string TenantsRoot
	{
		get => string.IsNullOrEmpty(field)
			? Path.Combine(BaseDirectoryProject, "tenants")
			: field;
		set => field = ReplaceEnvironmentVariable(value);
	} = string.Empty;

	/// <summary>
	///     Allow overwriting this name in AppSettingsController
	/// </summary>
	public bool StorageFolderAllowEdit =>
		string.IsNullOrEmpty(
			Environment.GetEnvironmentVariable("app__storageFolder"));

	/// <summary>
	///     Maps virtual subPaths to physical paths outside StorageFolder.
	///     Key: subPath (e.g. "/2024"), Value: physical OS path (e.g. "/data/archive/2024").
	///     Longer keys take precedence over shorter ones.
	/// </summary>
	public Dictionary<string, string> StorageFolderMappings
	{
		get;
		set => field = value?.ToDictionary(mapping => mapping.Key.Trim(), mapping => mapping.Value)!;
	} = new();

	[PackageTelemetry] public bool? Verbose { get; set; }

	[PackageTelemetry]
	public string Name
	{
		get => field ?? "Starsky"; // defaults to this
		set
		{
			if ( string.IsNullOrWhiteSpace(value) )
			{
				field = string.Empty;
				return;
			}

			field = value;
		}
	}

	/// <summary>
	///     Type of the database, sqlite, mysql or inMemory
	/// </summary>
	[JsonConverter(typeof(JsonStringEnumConverter))]
	[PackageTelemetry]
	// newtonsoft uses: StringEnumConverter
	public DatabaseTypeList DatabaseType { get; set; } = DatabaseTypeList.Sqlite;

	/// <summary>
	///     Connection string for the database
	/// </summary>
	public string DatabaseConnection
	{
		get;
		set
		{
			var connection = ReplaceEnvironmentVariable(value);
			field = SqLiteFullPath(connection, BaseDirectoryProject);
		}
	}

	/// <summary>
	///     Auto storage structure
	/// </summary>
	[PackageTelemetry]
	public AppSettingsStructureModel Structure { get; set; } = new();

	[PackageTelemetry]
	public AppSettingsImportTransformationModel ImportTransformation { get; set; } = new();

	[PackageTelemetry] public AppSettingsImportBackupModel ImportBackup { get; set; } = new();

	[PackageTelemetry] public AppSettingsMountWatcherModel ImportMountWatcher { get; set; } = new();

	/// <summary>
	///     Background queue backend configuration.
	/// </summary>
	[PackageTelemetry]
	public AppSettingsQueueModel Queue { get; set; } = new();

	/// <summary>
	///     Used for syncing gpx files
	/// </summary>
	[PackageTelemetry]
	public string CameraTimeZone
	{
		get => CameraTimeZoneInfo == null ? string.Empty : CameraTimeZoneInfo.Id;
		set => CameraTimeZoneInfo = ConvertTimeZoneId(value);
	}

	[JsonIgnore] public TimeZoneInfo? CameraTimeZoneInfo { get; set; }

	/// <summary>
	///     Location of storage of Thumbnails
	/// </summary>
	public string ThumbnailTempFolder
	{
		get => field ??= string.Empty;
		set
		{
			var thumbnailTempFolder = ReplaceEnvironmentVariable(value);
			field = PathHelper.AddBackslash(thumbnailTempFolder);
		}
	}

	/// <summary>
	///     Which format to use for the thumbnail
	/// </summary>
	[PackageTelemetry]
	[JsonConverter(typeof(JsonStringEnumConverter))]
	public ThumbnailImageFormat ThumbnailImageFormat { get; set; } =
		ThumbnailImageFormat.webp;

	/// <summary>
	///     Location of temp folder
	/// </summary>
	public string TempFolder
	{
		get => AssemblyDirectoryReplacer(field);
		set
		{
			var tempFolder = ReplaceEnvironmentVariable(value);
			field = PathHelper.AddBackslash(tempFolder);
		}
	}

	/// <summary>
	///     Location of dependencies folder
	/// </summary>
	public string DependenciesFolder
	{
		get => AssemblyDirectoryReplacer(field);
		set
		{
			var dependenciesFolder = ReplaceEnvironmentVariable(value);
			field = PathHelper.AddBackslash(dependenciesFolder);
		}
	}

	/// <summary>
	///     To store the settings by user in the AppData folder
	///     Used by the Desktop App
	///     See also AppSettingsLocalPath
	/// </summary>
	public string AppSettingsPath
	{
		get => AssemblyDirectoryReplacer(field);
		// ReSharper disable once MemberCanBePrivate.Global
		set;
		// set by ctor
	}

	/// <summary>
	///     To store the settings by user in the AppData folder
	///     Used by the Desktop App
	///     See also AppSettingsPath
	/// </summary>
	public string AppSettingsLocalPath
	{
		get => AssemblyDirectoryReplacer(field);
		// ReSharper disable once MemberCanBePrivate.Global
		set;
		// set by ctor
	}

	/// <summary>
	///     Is the host of the Application Windows
	/// </summary>
	public bool IsWindows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

	/// <summary>
	///     Private Location of ExifTool.exe
	/// </summary>
	private string? ExifToolPathPrivate { get; set; }

	/// <summary>
	///     Set in ctor on startup
	/// </summary>
	private string ExifToolPathDefaultPrivate { get; }

	/// <summary>
	///     Location of ExifTool.exe
	/// </summary>
	public string ExifToolPath
	{
		get => string.IsNullOrEmpty(ExifToolPathPrivate)
			? GetDefaultExifToolPath()
			: ExifToolPathPrivate;
		set
		{
			if ( value != ExifToolPathDefaultPrivate )
			{
				ExifToolPathPrivate = value;
			}
		}
	}

	/// <summary>
	///     Create xmp when importing
	/// </summary>
	[PackageTelemetry]
	public bool ExifToolImportXmpCreate { get; set; } = true; // -x -clean command

	/// <summary>
	///     fallback in constructor
	///     use env variable: app__ReadOnlyFolders__0 - value
	/// </summary>
	[PackageTelemetry]
	public List<string> ReadOnlyFolders { get; set; }

	/// <summary>
	///     Use Memory Cache to speed up the application
	/// </summary>
	[PackageTelemetry]
	public bool? AddMemoryCache { get; set; } = true;

	/// <summary>
	///     Expose the OpenAPI document at `/openapi/{Name}.json`
	/// </summary>
	[PackageTelemetry]
	public bool? AddOpenApi { get; set; } = false;

	/// <summary>
	///     Show the Scalar API reference at `/scalar`. Implies AddOpenApi
	/// </summary>
	[PackageTelemetry]
	public bool? AddScalar { get; set; } = false;

	/// <summary>
	///     Expose the Model Context Protocol (MCP) endpoint for AI agents at `/starsky/mcp`
	///     Only read-only tools unless McpAllowWrite is true
	/// </summary>
	[PackageTelemetry]
	public bool? McpEnabled { get; set; } = false;

	/// <summary>
	///     Register the tools that change files (move to trash) in the MCP endpoint
	///     Each call needs a confirmation step. Requires McpEnabled
	/// </summary>
	[PackageTelemetry]
	public bool? McpAllowWrite { get; set; } = false;

	/// <summary>
	///     Maximum number of files that a single MCP write call may touch
	/// </summary>
	public int McpMaxItemsPerCall { get; set; } = 25;

	/// <summary>
	///     Export the OpenAPI document (use AddOpenApi and AddOpenApiExport to export)
	/// </summary>
	[PackageTelemetry]
	public bool? AddOpenApiExport { get; set; } = false;

	/// <summary>
	///     Stop application after OpenAPI export.
	///     Need to set AddOpenApi and AddOpenApiExport also to true to take effect
	/// </summary>
	[PackageTelemetry]
	public bool? AddOpenApiExportExitAfter { get; set; } = false;

	/// <summary>
	///     Set Meta Thumbnails on import
	/// </summary>
	[PackageTelemetry]
	public bool? MetaThumbnailOnImport { get; set; } = true;

	/// <summary>
	///     When enabled the storage folder is deleted on startup
	///     Should use: app__storageFolder environment variable
	/// </summary>
	[PackageTelemetry]
	public bool? DemoUnsafeDeleteStorageFolder { get; set; } = false;

	/// <summary>
	///     Other tenants (not the default tenant) that are emptied and filled with the demo
	///     data too in demo mode. Opt-in: a tenant that is not listed is never deleted
	/// </summary>
	public List<string> DemoTenantIds { get; set; } = new();

	/// <summary>
	///     Data for the demo mode
	/// </summary>
	public List<AppSettingsKeyValue> DemoData { get; set; } = new();


	/// <summary>
	///     Private field: Publishing profiles
	/// </summary>
	private Dictionary<string, List<AppSettingsPublishProfiles>> PublishProfilesPrivate
	{
		get;
		set;
	} =
		new();

	/// <summary>
	///     Publishing profiles used within the publishing module (Order by Key)
	/// </summary>
	[PackageTelemetry]
	public Dictionary<string, List<AppSettingsPublishProfiles>>? PublishProfiles
	{
		get => PublishProfilesPrivate;
		set
		{
			if ( value == null )
			{
				return;
			}

			PublishProfilesPrivate = value
				.OrderBy(obj => obj.Key)
				.ToDictionary(obj => obj.Key,
					obj => obj.Value);
		}
	}

	/// <summary>
	///     Represents the default settings for publish profiles,
	///     including configuration and feature specifications
	///     used when no specific profile overrides are provided.
	/// </summary>
	[PackageTelemetry]
	public AppSettingsPublishProfilesDefaults PublishProfilesDefaults { get; set; } =
		new();

	/// <summary>
	///     Represents the remote publishing profiles configuration for the application.
	/// </summary>
	public AppSettingsPublishProfilesRemote PublishProfilesRemote { get; set; } = new();

	/// <summary>
	///     Set this value to `true` to keep `/account/register` open for everyone. (Security Issue)
	///     This setting is by default false. The only 2 build in exceptions are when there are no
	///     accounts, or you already logged in
	/// </summary>
	[PackageTelemetry]
	public bool? IsAccountRegisterOpen { get; set; }

	/// <summary>
	///     Used for Desktop App, to allow localhost logins without password and use default account
	/// </summary>
	[PackageTelemetry]
	public bool? NoAccountLocalhost { get; set; } = false;

	/// <summary>
	///     When a new account is created, which Account Role is assigned
	///     Defaults to User, but can also be Administrator
	///     The first account is always Administrator
	///     and exceptions for specific emails can be set in AccountRolesDefaultByEmailRegisterOverwrite
	/// </summary>
	[JsonConverter(typeof(JsonStringEnumConverter))]
	[PackageTelemetry]
	public AccountRoles.AppAccountRoles AccountRegisterDefaultRole { get; set; } =
		AccountRoles.AppAccountRoles.User;


	/// <summary>
	///     Limit the requests per client IP on the endpoints that work without a login
	///     (login, register, health check for updates, geo lookup, search suggest).
	///     Turn off when a reverse proxy already does this.
	///     use env variable: app__UseRateLimiting
	///     Can be switched at runtime when the limiter was enabled at startup (end-to-end tests)
	/// </summary>
	public bool? UseRateLimiting { get; set; } = true;

	/// <summary>
	///     IP addresses or CIDR networks (e.g. "172.17.0.1" or "10.0.0.0/8") of reverse proxies
	///     that are trusted to set the X-Forwarded-For / X-Forwarded-Proto headers.
	///     Leave empty (the default) to trust only loopback, which is enough when the reverse
	///     proxy connects to this app over localhost (e.g. NgInx on the same host).
	///     Only set this when the proxy connects from a different host/container (e.g. Docker),
	///     and only to that proxy's own address — do NOT use this to "trust everyone", that lets
	///     any client spoof their IP and bypass the login/register rate limiter and the
	///     NoAccountLocalhost auto-login check.
	///     use env variable: app__TrustedProxies__0, app__TrustedProxies__1, ...
	/// </summary>
	public List<string>? TrustedProxies { get; set; }

	/// <summary>
	///     Add Cloudflare's published edge IP ranges to TrustedProxies automatically (see
	///     CloudflareTrustedProxiesHelper for the list), instead of pasting them into
	///     TrustedProxies by hand. Only enable this when Cloudflare is actually in front of this
	///     app, and the origin is not otherwise reachable directly (firewall it to Cloudflare's
	///     IPs, use Cloudflare Tunnel, or Authenticated Origin Pulls) — trusting the header is not
	///     a substitute for that.
	///     use env variable: app__TrustedProxiesCloudflare
	/// </summary>
	public bool? TrustedProxiesCloudflare { get; set; } = false;

	/// <summary>
	///     Optional path to a PKCS#12 (.pfx) certificate. When set, new ASP.NET data protection keys
	///     (used to sign the login cookie) are encrypted with it before they are stored in the
	///     database. Existing keys stay readable and are replaced by encrypted ones on key rotation.
	///     use env variable: app__DataProtectionCertificatePath
	///     Not part of the settings file written by the settings API (JsonIgnore).
	/// </summary>
	[JsonIgnore]
	public string? DataProtectionCertificatePath { get; set; }

	/// <summary>
	///     Password for the certificate in DataProtectionCertificatePath (can be empty)
	///     use env variable: app__DataProtectionCertificatePassword
	/// </summary>
	[JsonIgnore]
	public string? DataProtectionCertificatePassword { get; set; }

	/// <summary>
	///     Value for AccountRolesDefaultByEmailRegisterOverwrite
	/// </summary>
	private Dictionary<string, string>
		AccountRolesByEmailRegisterOverwritePrivate
	{ get; } =
		new();

	/// <summary>
	///     Overwrite when registering a new account to give the account a specific role
	///     First key is the identifier e.g. "demo@qdraw.nl"
	///     and the second key is the role name e.g. "Administrator" or "User"
	/// </summary>
	/// <remarks>
	///     { "demo@qdraw.nl": "Administrator" }
	/// </remarks>
	public Dictionary<string, string>? AccountRolesByEmailRegisterOverwrite
	{
		get => AccountRolesByEmailRegisterOverwritePrivate;
		init
		{
			if ( value == null )
			{
				return;
			}

			foreach ( var singleValue in value.Where(singleValue =>
						 AccountRoles.GetAllRoles().Contains(singleValue.Value)) )
			{
				AccountRolesByEmailRegisterOverwritePrivate.TryAdd(
					singleValue.Key, singleValue.Value);
			}
		}
	}

	/// <summary>
	///     Add the default account as admin, other accounts as AccountRegisterDefaultRole
	/// </summary>
	[PackageTelemetry]
	public bool? AccountRegisterFirstRoleAdmin { get; set; } = true;

	[PackageTelemetry] public int MaxDegreesOfParallelism { get; set; } = 6;

	[PackageTelemetry] public int MaxDegreesOfParallelismThumbnail { get; set; } = 3;

	/// <summary>
	///     Set to false when running on http-only service.
	///     You should enable this when going to production
	///     Ignored in Debug/Develop mode
	/// </summary>
	[PackageTelemetry]
	public bool? UseHttpsRedirection { get; set; } = false;

	/// <summary>
	///     Set to false when running on http-only service.
	///     You should enable this when going to production
	///     Ignored in Debug/Develop mode
	/// </summary>
	[PackageTelemetry]
	public bool? HttpsOn { get; set; } = false;

	/// <summary>
	///     Use WebSockets to update the UI realtime
	/// </summary>
	[PackageTelemetry]
	public bool? UseRealtime { get; set; } = true;

	/// <summary>
	///     Watch the fileSystem for changes
	/// </summary>
	[PackageTelemetry]
	public bool? UseDiskWatcher { get; set; } = true;

	/// <summary>
	///     Check if there are updates
	/// </summary>
	[PackageTelemetry]
	public bool? CheckForUpdates { get; set; } = true;

	/// <summary>
	///     Ignore the directories when running sync
	///     use env variable: app__SyncIgnore__0 - value
	///     Use always UNIX style
	/// </summary>
	public List<string> SyncIgnore { get; set; } = ["/lost+found", "/.stfolder", "/.git"];

	/// <summary>
	///     Auto Sync on Startup
	/// </summary>
	[PackageTelemetry]
	public bool? SyncOnStartup { get; set; } = true;

	/// <summary>
	///     Ignore this part of a path while importing
	///     use env variable: app__importIgnore__0 - value
	///     Use always UNIX style
	///     Ignore folders
	/// </summary>
	public List<string> ImportIgnore { get; set; } =
		["lost+found", ".Trashes"];

	/// <summary>
	///     According to Phil Harvey (exiftool's creator),
	///     Quicktime timestamps are supposed to be set to UTC time as per the standard.
	///     But it seems a lot of cameras don't do this
	///     We assume that the standard is followed,
	///     and for Camera brands that don't follow the specs use
	///     this setting.
	/// </summary>
	[PackageTelemetry]
	public List<CameraMakeModel>? VideoUseLocalTime { get; set; } =
		[new CameraMakeModel("Sony", "A58")];

	/// <summary>
	///     Private storage for EnablePackageTelemetry
	/// </summary>
	private bool? EnablePackageTelemetryPrivate { get; set; }

	/// <summary>
	///     Disable logout buttons in UI
	///     And hides server specific features that are strange on a local desktop
	///     Enable Desktop based features
	/// </summary>
	[PackageTelemetry]
	public bool? UseLocalDesktop { get; set; } = false;

	/// <summary>
	///     Editor by imageFormat
	/// </summary>
	[PackageTelemetry]
	public List<AppSettingsDefaultEditorApplication> DefaultDesktopEditor { get; set; } = [];

	/// <summary>
	///     When open with desktop app, open the raw or jpeg (Default: NotSet / Jpeg)
	/// </summary>
	[PackageTelemetry]
	public CollectionsOpenType.RawJpegMode DesktopCollectionsOpen { get; set; } =
		CollectionsOpenType.RawJpegMode.Default;

	/// <summary>
	///     Number of files to open before confirmation
	/// </summary>
	[PackageTelemetry]
	public int? DesktopEditorAmountBeforeConfirmation { get; set; }

	/// <summary>
	///     Helps us improve the software
	///     Please keep this enabled
	/// </summary>
	public bool? EnablePackageTelemetry
	{
		get
		{
			// ReSharper disable once InvertIf
			if ( EnablePackageTelemetryPrivate == null )
			{
#pragma warning disable CS0162
#if DEBUG
				return false;
#endif
				// ReSharper disable once HeuristicUnreachableCode
				return true;
#pragma warning restore CS0162
			}

			return EnablePackageTelemetryPrivate;
		}
		// ReSharper disable once PropertyCanBeMadeInitOnly.Global
		set { EnablePackageTelemetryPrivate = value; }
	}

	/// <summary>
	///     Show what is sent in console/logger
	/// </summary>
	public bool? EnablePackageTelemetryDebug { get; set; } = false;

	/// <summary>
	///     Time to wait to avoid duplicate requests in the UseDiskWatcher API
	/// </summary>
	[PackageTelemetry]
	public double UseDiskWatcherIntervalInMilliseconds { get; set; } = 10000;

	/// <summary>
	///     When sync update last edited time in db, you disable it when you share a database between
	///     multiple computers
	/// </summary>
	[PackageTelemetry]
	public bool? SyncAlwaysUpdateLastEditedTime { get; set; } = true;

	/// <summary>
	///     Use the system trash (if available)
	///     This system trash is not supported on all platforms
	///     or when running as a Windows service it's not supported
	///     Please check IMoveToTrashService.IsEnabled() instead
	/// </summary>
	[PackageTelemetry]
	public bool? UseSystemTrash { get; set; }

	/// <summary>
	///     For background task with lower priority e.g. thumbnails
	///     it skips the current task if the current process is too busy
	/// </summary>
	[PackageTelemetry]
	public double CpuUsageMaxPercentage { get; set; } = 75;

	/// <summary>
	///     Use the preview embedded in RAW (and JPEG) files as a source for thumbnails. On by
	///     default; set to false to skip it, e.g. to test the other generators locally.
	/// </summary>
	[PackageTelemetry]
	public bool? EmbeddedRawThumbnail { get; set; } = true;

	/// <summary>
	///     Use the operating system preview (macOS) as a source for thumbnails. On by default;
	///     set to false to skip it, e.g. to test the other generators locally.
	/// </summary>
	[PackageTelemetry]
	public bool? NativePreviewThumbnail { get; set; } = true;

	/// <summary>
	///     Decode the sensor data of RAW files (managed code, no embedded preview) to make
	///     thumbnails. Slower than reading the embedded preview, which stays the fallback for
	///     formats that cannot be decoded. On by default.
	/// </summary>
	[PackageTelemetry]
	public bool? RawDecodeThumbnail { get; set; } = true;

	/// <summary>
	///     Decode HEIC/HEIF files with the managed HEVC decoder (starsky.foundation.heifdecode) to
	///     make thumbnails, after the operating system preview failed. Useful on Linux and Docker,
	///     where no system decoder exists. On by default.
	/// </summary>
	[PackageTelemetry]
	public bool? HeifDecodeThumbnail { get; set; } = true;

	/// <summary>
	///     Use OpenStreetMap (tile.openstreetmap.org) as background of GPX thumbnails. Tile
	///     coordinates, so the rough location of the track, are sent to that server.
	///     When the server cannot be reached the background is white. Set to false to never
	///     make a request. On by default.
	/// </summary>
	[PackageTelemetry]
	public bool? GpxThumbnailOpenStreetMap { get; set; } = true;

	/// <summary>
	///     Background Task to run when the CPU is not busy
	/// </summary>
	[PackageTelemetry]
	public int? ThumbnailGenerationIntervalInMinutes { get; set; } = 15;

	/// <summary>
	///     Clean non referenced thumbnails on startup
	///     Recommended to keep false
	/// </summary>
	[PackageTelemetry]
	public bool? ThumbnailCleanupSkipOnStartup { get; set; } = false;

	/// <summary>
	///     Skip download GeoFiles on startup
	///     Recommended to keep false
	/// </summary>
	[PackageTelemetry]
	public bool? GeoFilesSkipDownloadOnStartup { get; set; } = false;

	/// <summary>
	///     Skip download ExifTool on startup
	///     Recommended to keep false
	/// </summary>
	[PackageTelemetry]
	public bool? ExiftoolSkipDownloadOnStartup { get; set; } = false;

	/// <summary>
	///     Skip download Ffmpeg on startup
	///     Recommended to keep false
	/// </summary>
	[PackageTelemetry]
	public bool? FfmpegSkipDownloadOnStartup { get; set; } = false;

	/// <summary>
	///     Skip a preflight check for ffmpeg
	/// </summary>
	[PackageTelemetry]
	public bool FfmpegSkipPreflightCheck { get; set; }

	/// <summary>
	///     Skip download ImageOptimisation on startup
	///     Recommended to keep false
	/// </summary>
	[PackageTelemetry]
	public bool? ImageOptimisationDownloadOnStartup { get; set; } = false;

	/// <summary>
	///     Exe path to Ffmpeg
	/// </summary>
	[PackageTelemetry]
	public string? FfmpegPath { get; set; }

	/// <summary>
	///     Cloud import settings for automatic import from cloud storage
	/// </summary>
	public CloudImportSettings? CloudImport { get; set; } = new();

	/// <summary>
	///     Mail import settings for automatic import of attachments from mailboxes (IMAP)
	/// </summary>
	public MailImportSettings? MailImport { get; set; } = new();

	public OpenTelemetrySettings? OpenTelemetry { get; set; } = new();

	/// <summary>
	///     Send anonymous crash reports (unhandled exceptions only, no personal data)
	///     Only active when a DSN is available
	///     Disable with: app__EnableCrashReports=false
	/// </summary>
	public bool? EnableCrashReports { get; set; } = true;

	public SentrySettings? Sentry { get; set; } = new();


	public bool IsVerbose()
	{
		return Verbose == true;
	}

	// Used to template config > appSettingsPubProfile
	public string GetWebSafeReplacedName(string input, string name)
	{
		// Included slash dd the end of this file
		return PathHelper.AddSlash(input.Replace("{name}",
			GenerateSlugHelper.GenerateSlug(name, true)));
	}

	internal static TimeZoneInfo ConvertTimeZoneId(string value)
	{
		if ( string.IsNullOrEmpty(value) )
		{
			return TimeZoneInfo.Local;
		}

		// when Windows 2019 is more common: TimeZoneInfo FindSystemTimeZoneById
		// Windows 10 May 2019
		// https://learn.microsoft.com/en-us/dotnet/core/extensions/globalization-icu
		return TZConvert.GetTimeZoneInfo(value);
	}


	private string GetDefaultExifToolPath()
	{
		return IsWindows
			? Path.Combine(DependenciesFolder, "exiftool-windows", "exiftool.exe")
			: Path.Combine(DependenciesFolder, "exiftool-unix", "exiftool");
	}

	/// <summary>
	///     Is the file read only (only by folder name)
	/// </summary>
	/// <param name="f">filepath</param>
	/// <returns>true = don't edit</returns>
	public bool IsReadOnly(string f)
	{
		if ( ReadOnlyFolders.Count == 0 )
		{
			return false;
		}

		var result = ReadOnlyFolders.Find(f.Contains);
		return result != null;
	}


	// -------------------------------------------------
	// ------------------- Modifiers -------------------
	// -------------------------------------------------

	private string AssemblyDirectoryReplacer(string? value)
	{
		value ??= string.Empty;
		return value.Replace("{AssemblyDirectory}", BaseDirectoryProject);
	}

	/// <returns>AppSettings duplicated</returns>
	/// <summary>
	///     Duplicate this item in memory. AND remove _databaseConnection
	/// </summary>
	/// <returns>AppSettings duplicated></returns>
	[SuppressMessage("ReSharper", "InvertIf")]
	public AppSettings CloneToDisplay()
	{
		var userProfileFolder = Environment.GetFolderPath(
			Environment.SpecialFolder.UserProfile); // can be null on azure webapp

		var appSettings = this.CloneViaJson();
		appSettings ??= new AppSettings();

		if ( appSettings.DatabaseType != DatabaseTypeList.Sqlite )
		{
			appSettings.DatabaseConnection = CloneToDisplaySecurityWarning;
		}

		if ( appSettings.DatabaseType == DatabaseTypeList.Sqlite &&
			 !string.IsNullOrEmpty(userProfileFolder) )
		{
			appSettings.DatabaseConnection =
				appSettings.DatabaseConnection.Replace(userProfileFolder, "~");
		}

		appSettings.PublishProfilesRemote =
			appSettings.PublishProfilesRemote.DisplaySecurity(CloneToDisplaySecurityWarning);

		if ( !string.IsNullOrEmpty(appSettings.AppSettingsPath) &&
			 !string.IsNullOrEmpty(userProfileFolder) )
		{
			appSettings.AppSettingsPath =
				appSettings.AppSettingsPath.Replace(userProfileFolder, "~");
		}

		if ( !string.IsNullOrEmpty(appSettings.AppSettingsLocalPath) &&
			 !string.IsNullOrEmpty(userProfileFolder) )
		{
			appSettings.AppSettingsLocalPath =
				appSettings.AppSettingsLocalPath.Replace(userProfileFolder, "~");
		}

		if ( appSettings.PublishProfiles != null )
		{
			foreach ( var value in
					 appSettings.PublishProfiles.SelectMany(profile =>
						 profile.Value) )
			{
				ReplaceAppSettingsPublishProfilesCloneToDisplay(value);
			}
		}

		ReplaceOpenTelemetryData(appSettings);
		if ( !string.IsNullOrEmpty(appSettings.Sentry?.Dsn) )
		{
			appSettings.Sentry.Dsn = CloneToDisplaySecurityWarning;
		}

		ReplaceCloudImportData(appSettings);
		ReplaceMailImportData(appSettings);

		Queue.RabbitMq.Password = CloneToDisplaySecurityWarning;

		return appSettings;
	}

	private static void ReplaceCloudImportData(AppSettings appSettings)
	{
		foreach ( var provider in appSettings.CloudImport?.Providers ?? [] )
		{
			provider.Credentials = new CloudProviderCredentials
			{
				RefreshToken = CloneToDisplaySecurityWarning
			};
		}
	}

	private static void ReplaceMailImportData(AppSettings appSettings)
	{
		foreach ( var account in appSettings.MailImport?.Accounts ?? [] )
		{
			account.Password = CloneToDisplaySecurityWarning;
		}
	}

	private static void ReplaceOpenTelemetryData(AppSettings appSettings)
	{
		if ( appSettings.OpenTelemetry == null )
		{
			return;
		}

		if ( !string.IsNullOrEmpty(appSettings.OpenTelemetry.Header) )
		{
			appSettings.OpenTelemetry.Header =
				CloneToDisplaySecurityWarning;
		}

		if ( !string.IsNullOrEmpty(appSettings.OpenTelemetry.MetricsHeader) )
		{
			appSettings.OpenTelemetry.MetricsHeader =
				CloneToDisplaySecurityWarning;
		}

		if ( !string.IsNullOrEmpty(appSettings.OpenTelemetry.LogsHeader) )
		{
			appSettings.OpenTelemetry.LogsHeader =
				CloneToDisplaySecurityWarning;
		}

		if ( !string.IsNullOrEmpty(appSettings.OpenTelemetry.TracesHeader) )
		{
			appSettings.OpenTelemetry.TracesHeader =
				CloneToDisplaySecurityWarning;
		}
	}

	private static void ReplaceAppSettingsPublishProfilesCloneToDisplay(
		AppSettingsPublishProfiles value)
	{
		if ( !string.IsNullOrEmpty(value.Path) &&
			 value.Path != AppSettingsPublishProfiles.GetDefaultPath() )
		{
			value.Path = CloneToDisplaySecurityWarning;
		}
		else if ( value.Path == AppSettingsPublishProfiles.GetDefaultPath() )
		{
			value.ResetPath();
		}

		if ( !string.IsNullOrEmpty(value.Prepend) )
		{
			value.Prepend = CloneToDisplaySecurityWarning;
		}
	}

	/// <summary>
	///     StorageFolders ends always with a backslash
	/// </summary>
	/// <param name="subpath">in OS Style, StorageFolder ends with backslash</param>
	/// <returns></returns>
	public string FullPathStorageFolderToDatabaseStyle(string subpath)
	{
		foreach ( var mapping in
				 StorageFolderMappings
					 .OrderByDescending(m => m.Value.Length) )
		{
			var physicalBase = mapping.Value.TrimEnd('/', '\\');
			if ( Path.DirectorySeparatorChar == '\\' )
			{
				physicalBase = physicalBase.Replace('/', '\\');
			}

			if ( subpath != physicalBase &&
				 !subpath.StartsWith(physicalBase + Path.DirectorySeparatorChar) )
			{
				continue;
			}

			var remainder = subpath[physicalBase.Length..];
			var dbKey = mapping.Key.TrimEnd('/');
			return PathHelper.PrefixDbSlash(dbKey + PathReplaceToDatabaseStyle(remainder));
		}

		var databaseFilePath = subpath.Replace(StorageFolder, string.Empty);
		databaseFilePath = PathReplaceToDatabaseStyle(databaseFilePath);

		return PathHelper.PrefixDbSlash(databaseFilePath);
	}

	/// <summary>
	///     Temp folder ends always with a backslash
	/// </summary>
	/// <param name="subpath">in OS Style, StorageFolder ends with backslash</param>
	/// <returns></returns>
	internal string FullPathTempFolderToDatabaseStyle(string subpath)
	{
		var databaseFilePath = subpath.Replace(TempFolder, string.Empty);
		databaseFilePath = PathReplaceToDatabaseStyle(databaseFilePath);
		return PathHelper.PrefixDbSlash(databaseFilePath);
	}

	/// <summary>
	///     Rename a list to database style (short style)
	/// </summary>
	/// <param name="localSubFolderList"></param>
	/// <returns></returns>
	public List<string> RenameListItemsToDbStyle(IEnumerable<string> localSubFolderList)
	{
		return localSubFolderList.Select(FullPathStorageFolderToDatabaseStyle).ToList();
	}

	/// <summary>
	///     Rename a list to database style (short style)
	/// </summary>
	/// <param name="localSubFolderList"></param>
	/// <returns></returns>
	public IEnumerable<KeyValuePair<string, DateTime>> RenameListItemsToDbStyle(
		IEnumerable<KeyValuePair<string, DateTime>> localSubFolderList)
	{
		return localSubFolderList.Select(item =>
				new KeyValuePair<string, DateTime>(FullPathStorageFolderToDatabaseStyle(item.Key),
					item.Value))
			.ToList();
	}


	/// <summary>
	///     Rename a list to database style (short style)
	/// </summary>
	/// <param name="localSubFolderList"></param>
	/// <returns></returns>
	public List<string> RenameTempListItemsToDbStyle(IEnumerable<string> localSubFolderList)
	{
		return localSubFolderList.Select(FullPathTempFolderToDatabaseStyle).ToList();
	}

	/// <summary>
	///     Replace windows \\ > /
	/// </summary>
	/// <param name="subPath">path to replace</param>
	/// <returns>replaced output</returns>
	private static string PathReplaceToDatabaseStyle(string subPath)
	{
		if ( Path.DirectorySeparatorChar.ToString() == "\\" )
		{
			subPath = subPath.Replace("\\", "/");
		}

		return subPath;
	}

	/// <summary>
	///     Replace windows \\ > /
	/// </summary>
	/// <param name="subPath">path to replace</param>
	/// <returns>replaced output</returns>
	private static string PathToFileReplacePathStyle(string subPath)
	{
		if ( Path.DirectorySeparatorChar.ToString() == "\\" )
		{
			subPath = subPath.Replace("/", "\\");
		}

		return subPath;
	}

	/// <summary>
	///     from relative database path => file location path
	/// </summary>
	/// <param name="databaseFilePath">databaseFilePath</param>
	/// <returns></returns>
	public string DatabasePathToFilePath(string databaseFilePath)
	{
		foreach ( var mapping in
				 StorageFolderMappings.OrderByDescending(m => m.Key.Length) )
		{
			var key = mapping.Key.TrimEnd('/');
			if ( databaseFilePath != key &&
				 !databaseFilePath.StartsWith(key + "/") )
			{
				continue;
			}

			var remainder = databaseFilePath[key.Length..];
			var physicalBase = mapping.Value.TrimEnd('/', '\\');
			var combined = PathToFileReplacePathStyle(physicalBase + remainder);
			var canonical = Path.GetFullPath(combined);
			var canonicalBase = Path.GetFullPath(physicalBase);
			if ( canonical != canonicalBase &&
				 !canonical.StartsWith(canonicalBase + Path.DirectorySeparatorChar,
					 StringComparison.OrdinalIgnoreCase) )
			{
				throw new UnauthorizedAccessException(
					"Path traversal detected: resolved path is outside the mapped root.");
			}

			return canonical;
		}

		var filepath = PathToFileReplacePathStyle(StorageFolder + databaseFilePath);
		EnsureInsideStorageFolder(databaseFilePath, filepath);
		return filepath;
	}

	/// <summary>
	///     Same protection as the mapped roots: a subPath is user input (mkdir, rename,
	///     upload target, import structure) and must not leave the storage folder via '..'
	/// </summary>
	private void EnsureInsideStorageFolder(string databaseFilePath, string filepath)
	{
		// only paths with a '..' can leave the root, so skip the canonicalisation otherwise
		if ( !databaseFilePath.Contains("..", StringComparison.Ordinal) )
		{
			return;
		}

		var canonicalBase = Path.GetFullPath(StorageFolder)
			.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
		var canonical = Path.GetFullPath(filepath);
		if ( canonical != canonicalBase &&
			 !canonical.StartsWith(canonicalBase + Path.DirectorySeparatorChar,
				 StringComparison.OrdinalIgnoreCase) )
		{
			throw new UnauthorizedAccessException(
				"Path traversal detected: resolved path is outside the storage folder.");
		}
	}

	/// <summary>
	///     Temp folder relative path
	/// </summary>
	/// <param name="databaseFilePath">databaseFilePath</param>
	/// <returns></returns>
	public string DatabasePathToTempFolderFilePath(string databaseFilePath)
	{
		var filepath = TempFolder + databaseFilePath;

		filepath = PathToFileReplacePathStyle(filepath);

		return filepath;
	}

	/// <summary>
	///     Used to reference other environment variables in the config
	/// </summary>
	/// <param name="input">the input, the env should start with a $</param>
	/// <returns>the value or the input when nothing is found</returns>
	internal static string ReplaceEnvironmentVariable(string input)
	{
		if ( string.IsNullOrEmpty(input) || !input.StartsWith('$') )
		{
			return input;
		}

		var value = Environment.GetEnvironmentVariable(input.Remove(0, 1));
		return string.IsNullOrEmpty(value) ? input : value;
	}

	/// <summary>
	///     Replaces a SQLite url with a full directory path in the connection string
	/// </summary>
	/// <param name="connectionString">SQLite</param>
	/// <param name="baseDirectoryProject">path</param>
	/// <returns></returns>
	/// <exception cref="ArgumentException">
	///     The 'DatabaseConnection' field is null or empty or
	///     missing Data Source in connection string
	/// </exception>
	public string SqLiteFullPath(string connectionString, string baseDirectoryProject)
	{
		if ( DatabaseType == DatabaseTypeList.Mysql &&
			 string.IsNullOrWhiteSpace(connectionString) )
		{
			throw new ArgumentException("The 'DatabaseConnection' field is null or empty");
		}

		if ( DatabaseType != DatabaseTypeList.Sqlite )
		{
			return connectionString; // mysql does not need this
		}

		if ( IsVerbose() )
		{
			Console.WriteLine(connectionString);
		}

		if ( !connectionString.Contains("Data Source=") )
		{
			throw
				new ArgumentException("missing Data Source in connection string");
		}

		var databaseFileName = connectionString.Replace("Data Source=", "");

		// Check if path is not absolute already
		if ( databaseFileName.Contains('/') || databaseFileName.Contains('\\') )
		{
			return connectionString;
		}

		// Return if running in Microsoft.EntityFrameworkCore.Sqlite (location is now root folder)
		if ( baseDirectoryProject.Contains("entityframeworkcore") )
		{
			return connectionString;
		}

		var dataSource = "Data Source=" + baseDirectoryProject +
						 Path.DirectorySeparatorChar + databaseFileName;
		return dataSource;
	}

	public static explicit operator AppSettingsTransferObject(AppSettings appSettings)
	{
		var transferObject = new AppSettingsTransferObject();
		CopyProperties(appSettings, transferObject);
		return transferObject;
	}

	public static explicit operator AppSettings(AppSettingsTransferObject transferObject)
	{
		var appSettings = new AppSettings();
		CopyProperties(transferObject, appSettings);
		return appSettings;
	}

	internal static void CopyProperties(object source, object destination)
	{
		var sourceType = source.GetType();
		var destinationType = destination.GetType();

		var sourceProperties = sourceType.GetProperties();
		foreach ( var sourceProperty in sourceProperties )
		{
			var destinationProperty = destinationType.GetProperty(sourceProperty.Name);

			if ( destinationProperty == null ||
				 !destinationProperty.CanWrite )
			{
				continue;
			}

			var value = sourceProperty.GetValue(source);
			destinationProperty.SetValue(destination, value);
		}
	}
}

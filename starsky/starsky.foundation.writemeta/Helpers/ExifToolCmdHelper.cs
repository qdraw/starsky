using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using starsky.foundation.database.Helpers;
using starsky.foundation.database.Interfaces;
using starsky.foundation.database.Models;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Models;
using starsky.foundation.readmeta.Interfaces;
using starsky.foundation.storage.Interfaces;
using starsky.foundation.storage.Services;
using starsky.foundation.writemeta.Interfaces;
using starsky.foundation.writemeta.Models;
using starsky.foundation.writemeta.Services;

namespace starsky.foundation.writemeta.Helpers;

public sealed class ExifToolCmdHelper
{
	private const string ExifToolConfigFileName = "exiftool.config";
	private readonly AppSettings _appSettings;
	private readonly IExifTool _exifTool;
	private readonly IStorage _iStorage;
	private readonly IReadMeta _readMeta;
	private readonly IThumbnailQuery _thumbnailQuery;
	private readonly IStorage _thumbnailStorage;
	private readonly IWebLogger _webLogger;

	/// <summary>
	///     Run ExifTool
	/// </summary>
	/// <param name="exifTool">ExifTool Abstraction</param>
	/// <param name="iStorage">Source storage provider</param>
	/// <param name="thumbnailStorage">Thumbnail Storage Abstraction provider</param>
	/// <param name="readMeta">ReadMeta abstraction</param>
	/// <param name="thumbnailQuery">thumbnailQuery</param>
	/// <param name="appSettings">app settings</param>
	public ExifToolCmdHelper(IExifTool exifTool, IStorage iStorage,
		IStorage thumbnailStorage, IReadMeta readMeta, IThumbnailQuery thumbnailQuery,
		IWebLogger webLogger, AppSettings appSettings)
	{
		_exifTool = exifTool;
		_iStorage = iStorage;
		_readMeta = readMeta;
		_thumbnailQuery = thumbnailQuery;
		_webLogger = webLogger;
		_thumbnailStorage = thumbnailStorage;
		_appSettings = appSettings;
	}


	/// <summary>
	///     For Raw files us an external .xmp sidecar file, and add this to the PathsList
	/// </summary>
	/// <param name="inputSubPaths">list of files to update</param>
	/// <returns>list of files, where needed for raw-files there are .xmp used</returns>
	[SuppressMessage("Performance",
		"CA1859:Use concrete types when possible for improved performance")]
	private static IEnumerable<string> PathsListTagsFromFile(List<string> inputSubPaths)
	{
		var pathsList = new List<string>();
		foreach ( var subPath in inputSubPaths )
		{
			if ( ExtensionRolesHelper.IsExtensionForceXmp(subPath) )
			{
				var xmpPath = ExtensionRolesHelper.ReplaceExtensionWithXmp(subPath);
				pathsList.Add(xmpPath);
				continue;
			}

			pathsList.Add(subPath);
		}

		return pathsList;
	}


	/// <summary>
	///     Get command line args for exifTool by updateModel as data, comparedNames
	/// </summary>
	/// <param name="updateModel">data</param>
	/// <param name="comparedNames">list of fields that are changed, other fields are ignored</param>
	/// <param name="includeSoftware">to include the original software name</param>
	/// <returns>command line args</returns>
	internal string ExifToolCommandLineArgs(FileIndexItem updateModel,
		List<string> comparedNames, bool includeSoftware)
	{
		var command = string.Empty;

		// Update AI config needed first to be working
		command = UpdateAiConfig(command, comparedNames, updateModel);

		const string initCommand = "-json -overwrite_original"; // to check if nothing
		command += initCommand;

		// Create an XMP File -> as those files don't support those tags
		// Check first if it is needed

		// When change update metadata.md

		command = UpdateKeywordsCommand(command, comparedNames, updateModel);
		command = UpdateInstanceIdCommand(command, comparedNames, updateModel);
		command = UpdateDescriptionCommand(command, comparedNames, updateModel);
		command = UpdateTitleCommand(command, comparedNames, updateModel);
		command = UpdateColorClassCommand(command, comparedNames, updateModel);

		command = UpdateGpsLatitudeCommand(command, comparedNames, updateModel);
		command = UpdateGpsLongitudeCommand(command, comparedNames, updateModel);
		command = UpdateLocationAltitudeCommand(command, comparedNames, updateModel);

		command = UpdateLocationCountryCommand(command, comparedNames, updateModel);
		command = UpdateLocationCountryCodeCommand(command, comparedNames, updateModel);
		command = UpdateLocationStateCommand(command, comparedNames, updateModel);
		command = UpdateLocationCityCommand(command, comparedNames, updateModel);

		command = UpdateSoftwareCommand(command, comparedNames, updateModel, includeSoftware);

		command = UpdateImageHeightCommand(command, comparedNames, updateModel);
		command = UpdateImageWidthCommand(command, comparedNames, updateModel);

		command = UpdateOrientationCommand(command, comparedNames, updateModel);
		command = UpdateDateTimeCommand(command, comparedNames, updateModel);

		command = UpdateIsoSpeedCommand(command, comparedNames, updateModel);
		command = UpdateApertureCommand(command, comparedNames, updateModel);
		command = UpdateShutterSpeedCommand(command, comparedNames, updateModel);

		command = UpdateFocalLengthCommand(command, comparedNames, updateModel);

		command = UpdateMakeModelCommand(command, comparedNames, updateModel);
		command = UpdateImageStabilization(command, comparedNames, updateModel);
		command = UpdateArtist(command, comparedNames, updateModel);

		// AI models
		command = UpdateSuggestedTags(command, comparedNames, updateModel);
		command = UpdateRejectedTags(command, comparedNames, updateModel);
		command = UpdateImageClassificationModel(command, comparedNames, updateModel);
		command = UpdateImageClassificationGeneratedAt(command, comparedNames, updateModel);

		if ( command == initCommand )
		{
			return string.Empty;
		}

		return command;
	}

	internal string GetConfigPath()
	{
		var appSettingsDirectory = Path.GetDirectoryName(_appSettings.AppSettingsPath);
		if ( !string.IsNullOrWhiteSpace(appSettingsDirectory) )
		{
			var appSettingsConfigPath = Path.Combine(appSettingsDirectory, ExifToolConfigFileName);
			if ( File.Exists(appSettingsConfigPath) )
			{
				return appSettingsConfigPath;
			}
		}

		// Fall back to the binary directory where exiftool.config is deployed
		return Path.Combine(_appSettings.BaseDirectoryProject, ExifToolConfigFileName);
	}

	private string UpdateAiConfig(string command, List<string> comparedNames,
		FileIndexItem updateModel)
	{
		var required = new List<string>
			{
				nameof(FileIndexItem.SuggestedTags), nameof(FileIndexItem.RejectedTags),
				nameof(FileIndexItem.ImageClassificationModel),
				nameof(FileIndexItem.ImageClassificationGeneratedAt)
			};

		if ( updateModel.ImageStabilisation != ImageStabilisationType.Unknown )
		{
			required.Add(nameof(FileIndexItem.ImageStabilisation));
		}

		var requiredLower = required.Select(x => x.ToLowerInvariant());

		if ( !comparedNames.Intersect(requiredLower).Any() )
		{
			return command;
		}

		var configPath = GetConfigPath();
		if ( File.Exists(configPath) )
		{
			command += $" -config \"{configPath}\" ";
			return command;
		}

		_webLogger.LogError($"[UpdateAiConfig] Missing ExifTool config: {configPath}");

		return command;
	}

	private static string UpdateArtist(string command, List<string> comparedNames,
		FileIndexItem updateModel)
	{
		if ( comparedNames.Contains(nameof(FileIndexItem.Artist)
				 .ToLowerInvariant()) &&
			 !string.IsNullOrEmpty(updateModel.Artist) )
		{
			// ExifTool supports composite tags.
			// ExifTool will automatically write:
			// XMP-dc:Creator
			// EXIF:Artist
			// IPTC:By-line
			command +=
				$" -Artist=\"{updateModel.Artist.QuotesCommandLineEscape()}\" -XMP-dc:Creator=\"{updateModel.Artist.QuotesCommandLineEscape()}\" ";
		}

		return command;
	}

	private static string UpdateSuggestedTags(string command, List<string> comparedNames,
		FileIndexItem updateModel)
	{
		if ( !comparedNames.Contains(nameof(FileIndexItem.SuggestedTags).ToLowerInvariant()) ||
			 string.IsNullOrWhiteSpace(updateModel.SuggestedTags) )
		{
			return command;
		}

		var value = updateModel.SuggestedTags.QuotesCommandLineEscape();
		command += $" -sep \", \" -XMP-qdraw:SuggestedTags=\"{value}\" ";

		return command;
	}

	private static string UpdateRejectedTags(string command, List<string> comparedNames,
		FileIndexItem updateModel)
	{
		if ( !comparedNames.Contains(nameof(FileIndexItem.RejectedTags).ToLowerInvariant()) ||
			 string.IsNullOrWhiteSpace(updateModel.RejectedTags) )
		{
			return command;
		}

		var value = updateModel.RejectedTags.QuotesCommandLineEscape();
		command += $" -sep \", \" -XMP-qdraw:RejectedTags=\"{value}\" ";

		return command;
	}

	private static string UpdateImageClassificationModel(string command,
		List<string> comparedNames,
		FileIndexItem updateModel)
	{
		if ( !comparedNames.Contains(nameof(FileIndexItem.ImageClassificationModel)
				 .ToLowerInvariant()) ||
			 string.IsNullOrWhiteSpace(updateModel.ImageClassificationModel) )
		{
			return command;
		}

		var value = updateModel.ImageClassificationModel.QuotesCommandLineEscape();
		command += $" -XMP-qdraw:ImageClassificationModel=\"{value}\" ";

		return command;
	}

	private static string UpdateImageClassificationGeneratedAt(string command,
		List<string> comparedNames,
		FileIndexItem updateModel)
	{
		if ( !comparedNames.Contains(nameof(FileIndexItem.ImageClassificationGeneratedAt)
				 .ToLowerInvariant()) ||
			 updateModel.ImageClassificationGeneratedAt.Year < 2 )
		{
			return command;
		}

		var value = updateModel.ImageClassificationGeneratedAt.ToString("o",
			CultureInfo.InvariantCulture);
		command += $" -XMP-qdraw:ImageClassificationGeneratedAt=\"{value}\" ";

		return command;
	}

	/// <summary>
	///     Create an XMP file when it not exist
	/// </summary>
	/// <param name="updateModel">model</param>
	/// <param name="inputSubPaths">list of paths</param>
	/// <returns>void</returns>
	internal async Task CreateXmpFileIsNotExist(FileIndexItem updateModel,
		List<string> inputSubPaths)
	{
		foreach ( var subPath in inputSubPaths )
		{
			// only for raw files
			if ( !ExtensionRolesHelper.IsExtensionForceXmp(subPath) )
			{
				return;
			}

			var withXmpPath = ExtensionRolesHelper.ReplaceExtensionWithXmp(subPath);

			if ( _iStorage.ExistFile(withXmpPath) )
			{
				continue;
			}

			var exifCopy = new ExifCopy(_iStorage, _thumbnailStorage, _exifTool,
				_readMeta, _thumbnailQuery, _webLogger, _appSettings);
			exifCopy.XmpCreate(withXmpPath);

			_webLogger.LogInformation($"Create template xmp file for: {withXmpPath}");

			var comparedNames =
				FileIndexCompareHelper.Compare(new FileIndexItem(), updateModel);
			var command = ExifToolCommandLineArgs(updateModel, comparedNames, true);

			await _exifTool.WriteTagsAsync(withXmpPath, command);

			_webLogger.LogInformation($"Done xmp file for: {withXmpPath}");
		}
	}

	public Task<ExifToolCmdHelperWriteResultModel> UpdateAsync(FileIndexItem updateModel,
		List<string> comparedNames, bool includeSoftware = true, bool renameThumbnail = true)
	{
		var exifUpdateFilePaths = new List<string> { updateModel.FilePath! };
		return UpdateAsync(updateModel, exifUpdateFilePaths, comparedNames, includeSoftware,
			renameThumbnail);
	}

	/// <summary>
	///     Update Async with ExifTool
	/// </summary>
	/// <param name="updateModel">data</param>
	/// <param name="inputSubPaths">paths</param>
	/// <param name="comparedNames">changed</param>
	/// <param name="includeSoftware">overwrite Starsky name</param>
	/// <param name="renameThumbnail">update name</param>
	/// <param name="cancellationToken">to cancel</param>
	/// <returns>Tuple (command, hash)</returns>
	public async Task<ExifToolCmdHelperWriteResultModel> UpdateAsync(FileIndexItem updateModel,
		List<string> inputSubPaths, List<string> comparedNames, bool includeSoftware,
		bool renameThumbnail, CancellationToken cancellationToken = default)
	{
		// Creation and update .xmp file with all available content
		await CreateXmpFileIsNotExist(updateModel, inputSubPaths);

		// Rename .dng files .xmp to update in exifTool
		var subPathsList = PathsListTagsFromFile(inputSubPaths);

		var command = ExifToolCommandLineArgs(updateModel, comparedNames, includeSoftware);

		var result = new ExifToolCmdHelperWriteResultModel(command);
		foreach ( var path in subPathsList.Where(path => _iStorage.ExistFile(path)) )
		{
			// to rename to filename of the thumbnail to the new hash
			if ( !renameThumbnail )
			{
				await _exifTool.WriteTagsAsync(path, command);
				continue;
			}

			var beforeFileHash = await BeforeFileHash(updateModel, path);

			var renameModel = await _exifTool.WriteTagsAndRenameThumbnailAsync(path,
				beforeFileHash, command, cancellationToken);

			result.NewFileHashes.Add(renameModel.NewFileHash);
			result.Rename.Add(renameModel);
			await _thumbnailQuery.RenameAsync(beforeFileHash, renameModel.NewFileHash);
		}

		return result;
	}

	private async Task<string> BeforeFileHash(FileIndexItem updateModel, string path)
	{
		if ( updateModel.FilePath == path )
		{
			return updateModel.FileHash!;
		}

		var fileHashService = new FileHash(_iStorage, _webLogger);
		return ( await fileHashService.GetHashCodeAsync(path, null) ).Key;
	}

	/// <summary>
	///     -GPSAltitude="10" -gpsaltituderef#="1" -xmp-exif:GPSAltitude="10" -xmp-exif:gpsaltituderef#="1"
	/// </summary>
	/// <param name="command">the command where to add to</param>
	/// <param name="comparedNames">list of field that are changed</param>
	/// <param name="updateModel">model with data</param>
	/// <returns></returns>
	private static string UpdateLocationAltitudeCommand(
		string command, List<string> comparedNames, FileIndexItem updateModel)
	{
		// -GPSAltitude="+160" -GPSAltitudeRef=above
		if ( comparedNames.Contains(nameof(FileIndexItem.LocationAltitude).ToLowerInvariant()) )
		{
			// 0 = "Above Sea Level"
			// 1 = Below Sea Level
			var gpsAltitudeRef = "0";
			var gpsAltitude =
				"+" + updateModel.LocationAltitude.ToString(CultureInfo.InvariantCulture);
			if ( updateModel.LocationAltitude < 0 )
			{
				gpsAltitudeRef = "1";
				gpsAltitude = "-" +
							  ( updateModel.LocationAltitude * -1 ).ToString(CultureInfo
								  .InvariantCulture);
			}

			command +=
				$" -GPSAltitude=\"{gpsAltitude}\" -gpsaltituderef#=\"{gpsAltitudeRef}\" " +
				$"-xmp-exif:GPSAltitude=\"{gpsAltitude}\" -xmp-exif:gpsaltituderef#=\"{gpsAltitudeRef}\" ";
		}

		return command;
	}

	private static string UpdateGpsLatitudeCommand(
		string command, List<string> comparedNames, FileIndexItem updateModel)
	{
		// To Reset Image:
		// exiftool reset.jpg -gps:all= -xmp:geotag= -City= -xmp:City= -State= -xmp:State= -overwrite_original

		// CultureInfo.InvariantCulture is used for systems where comma is the default seperator
		if ( comparedNames.Contains(nameof(FileIndexItem.Latitude).ToLowerInvariant()) )
		{
			var latitudeString = updateModel.Latitude.ToString(CultureInfo.InvariantCulture);
			command +=
				$" -GPSLatitude=\"{latitudeString}\" -GPSLatitudeRef=\"{latitudeString}\" "
				+ $" -xmp-exif:GPSLatitude={latitudeString} "
				+ $" -xmp-exif:GPSLatitudeRef={latitudeString} ";
		}

		return command;
	}

	private static string UpdateGpsLongitudeCommand(string command, List<string> comparedNames,
		FileIndexItem updateModel)
	{
		if ( comparedNames.Contains(nameof(FileIndexItem.Longitude).ToLowerInvariant()) )
		{
			var longitudeString = updateModel.Longitude.ToString(CultureInfo.InvariantCulture);
			command +=
				$" -GPSLongitude=\"{longitudeString}\" -GPSLongitudeRef=\"{longitudeString}\" "
				+ $" -xmp-exif:GPSLongitude={longitudeString} "
				+ $" -xmp-exif:GPSLongitudeRef={longitudeString} ";
		}

		return command;
	}

	private static string UpdateKeywordsCommand(string command, List<string> comparedNames,
		FileIndexItem updateModel)
	{
		if ( !comparedNames.Contains(nameof(FileIndexItem.Tags).ToLowerInvariant()) )
		{
			return command;
		}

		var tags = updateModel.Tags.QuotesCommandLineEscape();
		command += " -sep \", \" \"-xmp:subject\"=\"" + tags
													  + $" \" -Keywords=\"{tags}\""; // space before

		return command;
	}

	private static string UpdateInstanceIdCommand(string command, List<string> comparedNames,
		FileIndexItem updateModel)
	{
		if ( !comparedNames.Contains(nameof(FileIndexItem.InstanceId).ToLowerInvariant()) ||
		     string.IsNullOrWhiteSpace(updateModel.InstanceId) )
		{
			return command;
		}

		var instanceId = updateModel.InstanceId.QuotesCommandLineEscape();
		command += $" -XMP-xmpMM:InstanceID=\"{instanceId}\" ";

		return command;
	}

	private static string UpdateLocationCityCommand(string command, List<string> comparedNames,
		FileIndexItem updateModel)
	{
		if ( comparedNames.Contains(nameof(FileIndexItem.LocationCity).ToLowerInvariant()) )
		{
			command += " -City=\"" + updateModel.LocationCity.QuotesCommandLineEscape()
								   + "\" -xmp:City=\"" + updateModel.LocationCity.QuotesCommandLineEscape() + "\"";
		}

		return command;
	}

	/// <summary>
	///     Add state to ExifTool command
	///     to remove:
	///     -Country-PrimaryLocationName="" -Country=""  -XMP:CountryCode=""
	///     -Country-PrimaryLocationCode=""
	///     -State="" -Province-State="" -City="" -xmp:City="" -overwrite_original
	/// </summary>
	/// <param name="command">Command that is used</param>
	/// <param name="comparedNames">names lowercase</param>
	/// <param name="updateModel">the model with the data</param>
	/// <returns></returns>
	private static string UpdateLocationStateCommand(string command, List<string> comparedNames,
		FileIndexItem updateModel)
	{
		if ( comparedNames.Contains(nameof(FileIndexItem.LocationState).ToLowerInvariant()) )
		{
			command += " -State=\"" + updateModel.LocationState.QuotesCommandLineEscape()
									+ "\" -Province-State=\"" + updateModel.LocationState.QuotesCommandLineEscape() +
									"\"";
		}

		return command;
	}

	private static string UpdateLocationCountryCommand(
		string command, List<string> comparedNames, FileIndexItem updateModel)
	{
		if ( comparedNames.Contains(nameof(FileIndexItem.LocationCountry).ToLowerInvariant()) )
		{
			command += " -Country=\"" + updateModel.LocationCountry.QuotesCommandLineEscape()
									  + "\" -Country-PrimaryLocationName=\"" +
									  updateModel.LocationCountry.QuotesCommandLineEscape() + "\"";
		}

		return command;
	}

	private static string UpdateLocationCountryCodeCommand(
		string command, List<string> comparedNames, FileIndexItem updateModel)
	{
		if ( comparedNames.Contains(
				nameof(FileIndexItem.LocationCountryCode).ToLowerInvariant()) )
		{
			command += " -Country-PrimaryLocationCode=\"" + updateModel.LocationCountryCode.QuotesCommandLineEscape()
														  + "\" -XMP:CountryCode=\"" +
														  updateModel.LocationCountryCode.QuotesCommandLineEscape() +
														  "\"";
		}

		return command;
	}


	private static string UpdateDescriptionCommand(string command, List<string> comparedNames,
		FileIndexItem updateModel)
	{
		if ( !comparedNames.Contains(nameof(FileIndexItem.Description).ToLowerInvariant()) )
		{
			return command;
		}

		var description = updateModel.Description.QuotesCommandLineEscape();
		command += " -Caption-Abstract=\"" + description
										   + "\" -Description=\"" +
										   description + "\""
										   + $" \"-xmp-dc:description={description}\"";

		return command;
	}

	/// <summary>
	///     Update Software field
	/// </summary>
	/// <param name="command">exiftool command to add it to</param>
	/// <param name="comparedNames">list of all fields that are edited</param>
	/// <param name="updateModel">the model that has the data</param>
	/// <param name="includeSoftware">to include the original software name</param>
	/// <returns></returns>
	internal static string UpdateSoftwareCommand(string command, List<string> comparedNames,
		FileIndexItem updateModel, bool includeSoftware)
	{
		if ( !comparedNames.Contains(nameof(FileIndexItem.Software).ToLowerInvariant()) )
		{
			return command;
		}

		if ( includeSoftware )
		{
			// add space before
			command +=
				$" -Software=\"{updateModel.Software.QuotesCommandLineEscape()}\" -CreatorTool=\"{updateModel.Software.QuotesCommandLineEscape()}\" " +
				$"-HistorySoftwareAgent=\"{updateModel.Software.QuotesCommandLineEscape()}\" " +
				"-HistoryParameters=\"\" -PMVersion=\"\" ";
		}
		else
		{
			command +=
				" -Software=\"Starsky\" -CreatorTool=\"Starsky\" -HistorySoftwareAgent=\"Starsky\" " +
				"-HistoryParameters=\"\" -PMVersion=\"\" ";
		}

		return command;
	}

	/// <summary>
	///     Update Meta Field that contains Image Height (DOES NOT change the actual size)
	/// </summary>
	/// <param name="command">exiftool command to add it to</param>
	/// <param name="comparedNames">list of all fields that are edited</param>
	/// <param name="updateModel">the model that has the data</param>
	/// <returns></returns>
	private static string UpdateImageHeightCommand(string command, List<string> comparedNames,
		FileIndexItem updateModel)
	{
		if ( !comparedNames.Contains(nameof(FileIndexItem.ImageHeight).ToLowerInvariant()) )
		{
			return command;
		}

		// add space before
		command +=
			$" -exifimageheight={updateModel.ImageHeight} ";

		return command;
	}

	/// <summary>
	///     Update Meta Field that contains Image Width (DOES NOT change the actual size)
	/// </summary>
	/// <param name="command">exiftool command to add it to</param>
	/// <param name="comparedNames">list of all fields that are edited</param>
	/// <param name="updateModel">the model that has the data</param>
	/// <returns></returns>
	[SuppressMessage("ReSharper", "SuggestBaseTypeForParameter")]
	private static string UpdateImageWidthCommand(string command, List<string> comparedNames,
		FileIndexItem updateModel)
	{
		if ( !comparedNames.Contains(nameof(FileIndexItem.ImageWidth).ToLowerInvariant()) )
		{
			return command;
		}

		// add space before
		command +=
			$" -exifimagewidth={updateModel.ImageWidth} ";

		return command;
	}

	private static string UpdateTitleCommand(string command, List<string> comparedNames,
		FileIndexItem updateModel)
	{
		if ( !comparedNames.Contains(nameof(FileIndexItem.Title).ToLowerInvariant()) )
		{
			return command;
		}

		var title = updateModel.Title.QuotesCommandLineEscape();
		command += " -ObjectName=\"" + title + "\""
				   + " \"-title\"=" + "\"" + title + "\""
				   + $" \"-xmp-dc:title={title}\"";

		return command;
	}

	private static string UpdateColorClassCommand(string command, List<string> comparedNames,
		FileIndexItem updateModel)
	{
		if ( comparedNames.Contains(nameof(FileIndexItem.ColorClass).ToLowerInvariant()) &&
			 updateModel.ColorClass != ColorClassParser.Color.DoNotChange )
		{
			var intColorClass = ( int ) updateModel.ColorClass;

			var colorDisplayName = EnumHelper.GetDisplayName(updateModel.ColorClass);
			command += " \"-xmp:Label\"=" + "\"" + colorDisplayName + "\"" + " -ColorClass=\"" +
					   intColorClass +
					   "\" -Prefs=\"Tagged:0 ColorClass:" + intColorClass +
					   " Rating:0 FrameNum:0\" ";
		}

		return command;
	}

	private static string UpdateOrientationCommand(string command, List<string> comparedNames,
		FileIndexItem updateModel)
	{
		// // exiftool -Orientation#=5
		if ( comparedNames.Contains(nameof(FileIndexItem.Orientation).ToLowerInvariant()) &&
			 updateModel.Orientation != ImageRotation.Rotation.DoNotChange )
		{
			var intOrientation = ( int ) updateModel.Orientation;
			command += " \"-Orientation#=" + intOrientation + "\" ";
		}

		return command;
	}

	private static string UpdateDateTimeCommand(string command, List<string> comparedNames,
		FileIndexItem updateModel)
	{
		if ( comparedNames.Contains(nameof(FileIndexItem.DateTime).ToLowerInvariant()) &&
			 updateModel.DateTime.Year > 2 )
		{
			var exifToolDatetimeString = updateModel.DateTime.ToString(
				"yyyy:MM:dd HH:mm:ss",
				CultureInfo.InvariantCulture);
			command +=
				$" -AllDates=\"{exifToolDatetimeString}\" \"-xmp:datecreated={exifToolDatetimeString}\" ";
		}

		return command;
	}

	private static string UpdateIsoSpeedCommand(string command, List<string> comparedNames,
		FileIndexItem updateModel)
	{
		if ( comparedNames.Contains(nameof(FileIndexItem.IsoSpeed).ToLowerInvariant()) )
		{
			command += $" -ISO=\"{updateModel.IsoSpeed}\" \"-xmp:ISO={updateModel.IsoSpeed}\" ";
		}

		return command;
	}

	private static string UpdateApertureCommand(string command, List<string> comparedNames,
		FileIndexItem updateModel)
	{
		// Warning: Sorry, Aperture is not writable => FNumber is writable
		// XMP,http://ns.adobe.com/exif/1.0/,exif:FNumber,9/1
		if ( !comparedNames.Contains(nameof(FileIndexItem.Aperture).ToLowerInvariant()) )
		{
			return command;
		}

		var aperture = updateModel.Aperture.ToString(CultureInfo.InvariantCulture);
		command += $" -FNumber=\"{aperture}\" \"-xmp:FNumber={aperture}\" ";
		return command;
	}

	private static string UpdateShutterSpeedCommand(string command, List<string> comparedNames,
		FileIndexItem updateModel)
	{
		// // -ExposureTime=1/31
		// Warning: Sorry, ShutterSpeed is not writable => ExposureTime is writable
		if ( !comparedNames.Contains(nameof(FileIndexItem.ShutterSpeed).ToLowerInvariant()) )
		{
			return command;
		}

		command +=
			$" -ExposureTime=\"{updateModel.ShutterSpeed.QuotesCommandLineEscape()}\" \"-xmp:ExposureTime={updateModel.ShutterSpeed.QuotesCommandLineEscape()}\" ";

		return command;
	}

	private static string UpdateMakeModelCommand(string command, List<string> comparedNames,
		FileIndexItem updateModel)
	{
		// Make and Model are not writable so those never exist in this list
		if ( !comparedNames.Contains(nameof(FileIndexItem.MakeModel).ToLowerInvariant()) )
		{
			return command;
		}

		var make = updateModel.Make.QuotesCommandLineEscape();
		var model = updateModel.Model.QuotesCommandLineEscape();
		command += " -make=\"" + make + "\"" + " -model=\"" + model + "\"";

		if ( !string.IsNullOrWhiteSpace(updateModel.LensModel) )
		{
			// add space before
			command +=
				$" -lensmodel=\"{updateModel.LensModel.QuotesCommandLineEscape()}\" -xmp:lensmodel=\"{updateModel.LensModel.QuotesCommandLineEscape()}\"";
		}

		if ( !string.IsNullOrWhiteSpace(updateModel.MakeCameraSerial) )
		{
			// add space before
			command +=
				$" -SerialNumber=\"{updateModel.MakeCameraSerial.QuotesCommandLineEscape()}\" -xmp:SerialNumber=\"{updateModel.MakeCameraSerial.QuotesCommandLineEscape()}\"";
		}

		return command;
	}

	private static string UpdateFocalLengthCommand(string command, List<string> comparedNames,
		FileIndexItem updateModel)
	{
		if ( !comparedNames.Contains(nameof(FileIndexItem.FocalLength).ToLowerInvariant()) )
		{
			return command;
		}

		var focalLength =
			$"{updateModel.FocalLength.ToString(CultureInfo.InvariantCulture)} mm";
		command += $" -FocalLength=\"{focalLength}\" \"-xmp:FocalLength={focalLength}\" ";

		return command;
	}

	private static string UpdateImageStabilization(string command, List<string> comparedNames,
		FileIndexItem updateModel)
	{
		if ( comparedNames.Contains(nameof(FileIndexItem.ImageStabilisation)
				 .ToLowerInvariant()) &&
			 updateModel.ImageStabilisation != ImageStabilisationType.Unknown )
		{
			command += $" -ImageStabilization=\"{updateModel.ImageStabilisation}\" " +
					   $"-XMP-qdraw:ImageStabilization=\"{updateModel.ImageStabilisation}\" ";
		}

		return command;
	}
}

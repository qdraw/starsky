using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using starsky.feature.webhtmlpublish.Interfaces;
using starsky.feature.webhtmlpublish.Services;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Interfaces;
using starsky.foundation.platform.Models;
using starsky.foundation.readmeta.Services;
using starsky.foundation.storage.Interfaces;
using starsky.foundation.storage.Models;
using starsky.foundation.storage.Storage;
using starsky.foundation.platform.Tenancy;

namespace starsky.feature.webhtmlpublish.Helpers;

public class PublishCli
{
	private readonly AppSettings _appSettings;
	private readonly ArgsHelper _argsHelper;
	private readonly IConsole _console;
	private readonly IStorage _hostFileSystemStorage;
	private readonly IWebLogger _logger;
	private readonly IPublishPreflight _publishPreflight;
	private readonly IWebHtmlPublishService _publishService;
	private readonly ISelectorStorage _storageSelector;
	private readonly IStorage _subPathStorage;
	private readonly ITenantSettings? _tenantSettings;

	public PublishCli(ISelectorStorage storageSelector, IPublishPreflight publishPreflight,
		IWebHtmlPublishService publishService, AppSettings appSettings, IConsole console,
		IWebLogger logger, ITenantSettings? tenantSettings = null)
	{
		_tenantSettings = tenantSettings;
		_publishPreflight = publishPreflight;
		_publishService = publishService;
		_appSettings = appSettings;
		_console = console;
		_argsHelper = new ArgsHelper(appSettings, console);
		_hostFileSystemStorage =
			storageSelector.Get(SelectorStorage.StorageServices.HostFilesystem);
		_subPathStorage = storageSelector.Get(SelectorStorage.StorageServices.SubPath);
		_storageSelector = storageSelector;
		_logger = logger;
	}

	/// <summary>
	///     Command Line Helper to server WebHtml Content
	/// </summary>
	/// <param name="args">arguments to adjust settings, see starskywebhtml/readme.md for more details</param>
	/// <returns>void</returns>
	public async Task Publisher(string[] args)
	{
		_appSettings.Verbose = ArgsHelper.NeedVerbose(args);

		if ( ArgsHelper.NeedHelp(args) )
		{
			_appSettings.ApplicationType = AppSettings.StarskyAppType.WebHtml;
			_argsHelper.NeedHelpShowDialog();
			return;
		}

		if ( TenantAmbient.Current != TenantIdHelper.DefaultTenantId )
		{
			await PublishTenantFolder(args);
			return;
		}

		var inputFullPath = _argsHelper.GetPathFormArgs(args, false);
		if ( string.IsNullOrWhiteSpace(inputFullPath) )
		{
			_console.WriteLine("Please use the -p to add a path first");
			return;
		}

		if ( _hostFileSystemStorage.IsFolderOrFile(inputFullPath) !=
			 FolderOrFileModel.FolderOrFileTypeList.Folder )
		{
			_console.WriteLine("Please add a valid folder: " + inputFullPath + ". " +
							   "This folder is not found");
			return;
		}

		var settingsFullFilePath = Path.Combine(inputFullPath, "_settings.json");
		if ( _hostFileSystemStorage.ExistFile(settingsFullFilePath) )
		{
			_console.WriteLine($"You have already run this program for this folder remove the " +
							   $"_settings.json first and try it again");
			return;
		}

		var itemName = _publishPreflight.GetNameConsole(inputFullPath, args);

		if ( _appSettings.IsVerbose() )
		{
			_console.WriteLine("Name: " + itemName);
			_console.WriteLine("inputPath " + inputFullPath);
		}

		// used in this session to find the photos back
		// outside the webRoot of iStorage
		_appSettings.StorageFolder = inputFullPath;

		// use relative to StorageFolder
		var listOfFiles = GetExifToolFiles("/");

		var fileIndexList = await new ReadMeta(_subPathStorage, _appSettings, null!, _logger)
			.ReadExifAndXmpFromFileAddFilePathHashAsync(listOfFiles);

		var profileName = GetProfileName(args);

		await _publishService.RenderCopy(fileIndexList, profileName,
			itemName, inputFullPath, true);

		_console.WriteLine("publish done");
	}

	/// <summary>
	///     A tenant publishes a folder of its own storage. The folder is a subPath (or a full
	///     --path inside that storage), and the result goes to the temp folder of the tenant, as
	///     the web app does. The source files are copied, never moved: they are the library
	/// </summary>
	private async Task PublishTenantFolder(string[] args)
	{
		if ( _tenantSettings == null )
		{
			_console.WriteLine("--tenant is not supported without the settings of the tenant");
			return;
		}

		string subPath;
		try
		{
			subPath = ArgsHelper.IsFullPathInArgs(args)
				? new ArgsHelper(_appSettings, _console, _tenantSettings).GetPathFormArgs(args)
				: ArgsHelper.GetSubPathFormArgs(args);
		}
		catch ( ArgumentException exception )
		{
			_console.WriteLine(exception.Message);
			return;
		}

		if ( subPath.Length <= 1 )
		{
			_console.WriteLine("Please use the -s to add a subpath first");
			return;
		}

		if ( _subPathStorage.IsFolderOrFile(subPath) !=
		     FolderOrFileModel.FolderOrFileTypeList.Folder )
		{
			_console.WriteLine($"Please add a valid folder: {_tenantSettings.TenantId}:{subPath}. " +
			                   "This folder is not found");
			return;
		}

		var itemName = _publishPreflight.GetNameConsole(subPath, args);
		var listOfFiles = GetExifToolFiles(subPath);

		var fileIndexList = await new ReadMeta(_subPathStorage, _appSettings, null!, _logger)
			.ReadExifAndXmpFromFileAddFilePathHashAsync(listOfFiles);

		var outputFolder = _tenantSettings.TempFolder;
		await _publishService.RenderCopy(fileIndexList, GetProfileName(args), itemName,
			outputFolder);

		_console.WriteLine($"publish done: {outputFolder}");
	}

	// One shared call site: a method-group delegate is cached by the compiler, so a call
	// site that runs once only ever exercises one of the two cache branches
	private System.Collections.Generic.List<string> GetExifToolFiles(string subPath)
	{
		return _subPathStorage.GetAllFilesInDirectory(subPath)
			.Where(ExtensionRolesHelper.IsExtensionExifToolSupported).ToList();
	}

	private string GetProfileName(string[] args)
	{
		var publishPreflight =
			new PublishPreflight(_appSettings, _console, _storageSelector, _logger);
		var profileName = ArgsHelper.GetProfile(args);

		if ( publishPreflight.GetPublishProfileKey(profileName) != profileName )
		{
			profileName = publishPreflight.GetPublishProfileNameByIndex(0);
			_console.WriteLine(
				$"Profile not found, uses default {profileName} use --profile to select one");
		}
		else
		{
			_console.WriteLine("Running profile: " + profileName);
		}

		return profileName;
	}
}

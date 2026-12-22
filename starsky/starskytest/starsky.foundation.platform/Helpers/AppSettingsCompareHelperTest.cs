using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using starsky.foundation.platform.Enums;
using starsky.foundation.platform.Helpers;
using starsky.foundation.platform.Models;
using starsky.foundation.platform.Models.PublishProfileRemote;

namespace starskytest.starsky.foundation.platform.Helpers;

[TestClass]
public sealed class AppSettingsCompareHelperTest
{
	[TestMethod]
	public void NewObject()
	{
		var input = new AppSettings();
		AppSettingsCompareHelper.Compare(input);

		Assert.AreEqual(input.Name, new AppSettings().Name);
	}

	[TestMethod]
	public void Structure()
	{
		var source = new AppSettings
		{
			Structure =
				new AppSettingsStructureModel("/yyyy_MM_dd/yyyyMMdd_HHmmss_{filenamebase}.ext")
				{
					Rules =
					[
						new StructureRule
						{
							Pattern = "/yyyy_MM_dd/clip/yyyyMMdd_HHmmss_{filenamebase}.ext",
							Conditions = new StructureRuleConditions
							{
								ImageFormats = [ExtensionRolesHelper.ImageFormat.mp4]
							}
						}
					]
				}
		};

		var to = new AppSettings
		{
			Structure =
				new AppSettingsStructureModel("/mm/yyyy_MM_dd/yyyyMMdd_HHmmss_{filenamebase}.ext")
				{
					Rules =
					[
						new StructureRule
						{
							Pattern = "/yyyy_MM_dd/test/yyyyMMdd_HHmmss_{filenamebase}.ext",
							Conditions = new StructureRuleConditions
							{
								ImageFormats = [ExtensionRolesHelper.ImageFormat.jpg]
							}
						}
					]
				}
		};

		AppSettingsCompareHelper.Compare(source, to);

		Assert.AreEqual(source.Structure.DefaultPattern, to.Structure.DefaultPattern);
		Assert.AreEqual(source.Structure.Rules[0].Conditions, to.Structure.Rules[0].Conditions);
		Assert.AreEqual(source.Structure.Rules[0].Pattern, to.Structure.Rules[0].Pattern);
	}

	[TestMethod]
	public void Structure_Ignore_DefaultOption()
	{
		var source = new AppSettings
		{
			Structure =
				new AppSettingsStructureModel("/yyyy_MM_dd/yyyyMMdd_HHmmss_{filenamebase}.ext")
				{
					Rules =
					[
						new StructureRule
						{
							Pattern = "/yyyy_MM_dd/clip/yyyyMMdd_HHmmss_{filenamebase}.ext",
							Conditions = new StructureRuleConditions
							{
								ImageFormats = [ExtensionRolesHelper.ImageFormat.mp4]
							}
						}
					]
				}
		};

		var to = new AppSettings { Structure = new AppSettingsStructureModel() };

		AppSettingsCompareHelper.Compare(source, to);

		Assert.AreEqual("/yyyy_MM_dd/yyyyMMdd_HHmmss_{filenamebase}.ext",
			source.Structure.DefaultPattern);
		Assert.AreEqual(ExtensionRolesHelper.ImageFormat.mp4,
			source.Structure.Rules[0].Conditions.ImageFormats[0]);
		Assert.AreEqual("/yyyy_MM_dd/clip/yyyyMMdd_HHmmss_{filenamebase}.ext",
			source.Structure.Rules[0].Pattern);
	}

	[TestMethod]
	public void AppSettingsImportTransformationModel()
	{
		var source = new AppSettings
		{
			ImportTransformation =
				new AppSettingsImportTransformationModel
				{
					Rules =
					[
						new TransformationRule
						{
							ColorClass = ColorClassParser.Color.Superior,
							Conditions = new TransformationConditions
							{
								ImageFormats = [ExtensionRolesHelper.ImageFormat.png],
								Origin = "test-1"
							}
						}
					]
				}
		};

		var to = new AppSettings
		{
			ImportTransformation =
				new AppSettingsImportTransformationModel
				{
					Rules =
					[
						new TransformationRule
						{
							ColorClass = ColorClassParser.Color.Extras,
							Conditions = new TransformationConditions
							{
								ImageFormats = [ExtensionRolesHelper.ImageFormat.jpg],
								Origin = "test"
							}
						}
					]
				}
		};

		AppSettingsCompareHelper.Compare(source, to);

		Assert.AreEqual(source.ImportTransformation.Rules[0].ColorClass,
			to.ImportTransformation.Rules[0].ColorClass);
		Assert.AreEqual(source.ImportTransformation.Rules[0].Conditions.Origin,
			to.ImportTransformation.Rules[0].Conditions.Origin);
		Assert.AreEqual(source.ImportTransformation.Rules[0].Conditions.ImageFormats[0],
			to.ImportTransformation.Rules[0].Conditions.ImageFormats[0]);
	}

	[TestMethod]
	public void AppSettingsImportTransformationModel_Ignore_DefaultOption()
	{
		var source = new AppSettings
		{
			ImportTransformation = new AppSettingsImportTransformationModel
			{
				Rules =
				[
					new TransformationRule
					{
						ColorClass = ColorClassParser.Color.Superior,
						Conditions = new TransformationConditions
						{
							ImageFormats = [ExtensionRolesHelper.ImageFormat.png],
							Origin = "test-1"
						}
					}
				]
			}
		};

		var to = new AppSettings
		{
			ImportTransformation = new AppSettingsImportTransformationModel()
		};

		AppSettingsCompareHelper.Compare(source, to);

		Assert.AreEqual(ColorClassParser.Color.Superior,
			source.ImportTransformation.Rules[0].ColorClass);
		Assert.AreEqual("test-1",
			source.ImportTransformation.Rules[0].Conditions.Origin);
		Assert.AreEqual(ExtensionRolesHelper.ImageFormat.png,
			source.ImportTransformation.Rules[0].Conditions.ImageFormats[0]);
	}

	[TestMethod]
	public void AppSettingsImportBackupModel()
	{
		var source = new AppSettings
		{
			ImportBackup = new AppSettingsImportBackupModel
			{
				Enabled = false,
				StorageFolder = "/test-1"
			}
		};

		var to = new AppSettings
		{
			ImportBackup = new AppSettingsImportBackupModel
			{
				Enabled = true,
				StorageFolder = "/test"
			}
		};

		AppSettingsCompareHelper.Compare(source, to);

		Assert.IsTrue(source.ImportBackup.Enabled);
		Assert.AreEqual("/test", source.ImportBackup.StorageFolder);
	}

	[TestMethod]
	public void AppSettingsImportBackupModel_Ignore_DefaultOption()
	{
		var source = new AppSettings
		{
			ImportBackup = new AppSettingsImportBackupModel
			{
				Enabled = true,
				StorageFolder = "/test"
			}
		};

		var to = new AppSettings { ImportBackup = new AppSettingsImportBackupModel() };

		AppSettingsCompareHelper.Compare(source, to);

		Assert.IsTrue(source.ImportBackup.Enabled);
		Assert.AreEqual("/test",
			source.ImportBackup.StorageFolder);
	}

	[TestMethod]
	public void AppSettingsMountWatcher()
	{
		var source = new AppSettings
		{
			ImportMountWatcher = new AppSettingsMountWatcherModel { DeleteAfter = false }
		};

		var to = new AppSettings
		{
			ImportMountWatcher = new AppSettingsMountWatcherModel { DeleteAfter = true }
		};

		AppSettingsCompareHelper.Compare(source, to);

		Assert.IsTrue(source.ImportMountWatcher.DeleteAfter);
	}

	[TestMethod]
	public void ImportMountWatcherModel_Ignore_DefaultOption()
	{
		var source = new AppSettings
		{
			ImportMountWatcher = new AppSettingsMountWatcherModel { DeleteAfter = true }
		};

		var to = new AppSettings { ImportMountWatcher = new AppSettingsMountWatcherModel() };

		AppSettingsCompareHelper.Compare(source, to);

		Assert.IsTrue(source.ImportMountWatcher.DeleteAfter);
	}

	[TestMethod]
	public void AppSettingsQueueModel()
	{
		var source = new AppSettings
		{
			Queue = new AppSettingsQueueModel
			{
				Default = QueueBackendType.InMemory,
				DatabasePollIntervalInMilliseconds = 500,
				Queues = new Dictionary<string, QueueBackendType>
				{
					{ "Update", QueueBackendType.InMemory }
				},
				RabbitMq = new AppSettingsRabbitMqModel
				{
					Host = "localhost",
					Port = 5672,
					Username = "guest",
					Password = "guest",
					VirtualHost = "/"
				}
			}
		};

		var to = new AppSettings
		{
			Queue = new AppSettingsQueueModel
			{
				Default = QueueBackendType.RabbitMq,
				DatabasePollIntervalInMilliseconds = 900,
				Queues = new Dictionary<string, QueueBackendType>
				{
					{ "ImageClassification", QueueBackendType.Database }
				},
				RabbitMq = new AppSettingsRabbitMqModel
				{
					Host = "mq.internal",
					Port = 5673,
					Username = "starsky",
					Password = "secret",
					VirtualHost = "/starsky"
				}
			}
		};

		var compare = AppSettingsCompareHelper.Compare(source, to);

		Assert.AreEqual(QueueBackendType.RabbitMq, source.Queue.Default);
		Assert.AreEqual(900, source.Queue.DatabasePollIntervalInMilliseconds);
		Assert.AreEqual(QueueBackendType.Database,
			source.Queue.Queues["ImageClassification"]);
		Assert.AreEqual("mq.internal", source.Queue.RabbitMq.Host);
		Assert.AreEqual("queue", compare.LastOrDefault());
	}

	[TestMethod]
	public void AppSettingsQueueModel_Ignore_DefaultOption()
	{
		var source = new AppSettings
		{
			Queue = new AppSettingsQueueModel
			{
				Default = QueueBackendType.Database,
				Queues = new Dictionary<string, QueueBackendType>
				{
					{ "Update", QueueBackendType.RabbitMq }
				}
			}
		};

		var to = new AppSettings { Queue = new AppSettingsQueueModel() };

		var compare = AppSettingsCompareHelper.Compare(source, to);

		Assert.AreEqual(QueueBackendType.Database, source.Queue.Default);
		Assert.AreEqual(QueueBackendType.RabbitMq, source.Queue.Queues["Update"]);
		Assert.DoesNotContain(compare, "queue");
	}

	[TestMethod]
	public void StringCompare()
	{
		var source = new AppSettings
		{
			DatabaseType = AppSettings.DatabaseTypeList.Sqlite,
			DatabaseConnection = "Data Source=source"
		};

		var to = new AppSettings
		{
			DatabaseType = AppSettings.DatabaseTypeList.Sqlite,
			DatabaseConnection = "Data Source=to"
		};

		AppSettingsCompareHelper.Compare(source, to);
		Assert.AreEqual(source.DatabaseConnection, to.DatabaseConnection);
	}

	[TestMethod]
	public void NullableBoolCompare()
	{
		var source = new AppSettings { Verbose = true };

		var to = new AppSettingsTransferObject
		{
			Verbose = false // or null
		};

		AppSettingsCompareHelper.Compare(source, to);
		Assert.AreEqual(source.Verbose, to.Verbose);
	}

	[TestMethod]
	public void ListStringCompare()
	{
		var source = new AppSettings { ReadOnlyFolders = ["/test"] };

		var to = new AppSettings { ReadOnlyFolders = ["/test2"] };

		AppSettingsCompareHelper.Compare(source, to);
		Assert.AreEqual(source.ReadOnlyFolders.FirstOrDefault(),
			to.ReadOnlyFolders.FirstOrDefault());
	}

	[TestMethod]
	public void ListStringCompare_Same()
	{
		var source = new AppSettings { ReadOnlyFolders = ["/same"] };

		var to = new AppSettings { ReadOnlyFolders = ["/same"] };

		var compare = AppSettingsCompareHelper.Compare(source, source);

		Assert.AreEqual(source.ReadOnlyFolders.FirstOrDefault(),
			to.ReadOnlyFolders.FirstOrDefault());
		Assert.IsEmpty(compare);
	}

	[TestMethod]
	public void DatabaseTypeListCompare()
	{
		var source = new AppSettings { DatabaseType = AppSettings.DatabaseTypeList.Sqlite };

		var to = new AppSettings { DatabaseType = AppSettings.DatabaseTypeList.InMemoryDatabase };

		AppSettingsCompareHelper.Compare(source, to);
		Assert.AreEqual(source.DatabaseType, to.DatabaseType);
	}

	[TestMethod]
	public void DesktopCollectionsOpenCompare()
	{
		var source = new AppSettings
		{
			DesktopCollectionsOpen = CollectionsOpenType.RawJpegMode.Raw
		};

		var to = new AppSettings { DesktopCollectionsOpen = CollectionsOpenType.RawJpegMode.Jpeg };

		AppSettingsCompareHelper.Compare(source, to);
		Assert.AreEqual(source.DesktopCollectionsOpen, to.DesktopCollectionsOpen);
	}

	[TestMethod]
	public void DesktopCollectionsOpenCompare_DefaultIgnore()
	{
		var source = new AppSettings
		{
			DesktopCollectionsOpen = CollectionsOpenType.RawJpegMode.Raw
		};

		var to = new AppSettings
		{
			DesktopCollectionsOpen = CollectionsOpenType.RawJpegMode.Default
		};

		AppSettingsCompareHelper.Compare(source, to);

		Assert.AreEqual(CollectionsOpenType.RawJpegMode.Raw, source.DesktopCollectionsOpen);
	}

	[TestMethod]
	public void ListAppSettingsPublishProfilesCompare()
	{
		var source = new AppSettings
		{
			PublishProfiles = new Dictionary<string, List<AppSettingsPublishProfiles>>
			{
				{
					"zz__example", [
						new AppSettingsPublishProfiles
						{
							ContentType = TemplateContentType.Jpeg,
							SourceMaxWidth = 1000,
							OverlayMaxWidth = 380,
							Path =
								"{AssemblyDirectory}/EmbeddedViews/qdrawlarge.png",
							Folder = "1000",
							Append = "_kl1k"
						}
					]
				}
			}
		};

		var to = new AppSettings
		{
			PublishProfiles = new Dictionary<string, List<AppSettingsPublishProfiles>>
			{
				{
					"zz__example2", [
						new AppSettingsPublishProfiles
						{
							ContentType = TemplateContentType.Jpeg,
							SourceMaxWidth = 300,
							OverlayMaxWidth = 380,
							Folder = "1000",
							Append = "_kl1k"
						}
					]
				}
			}
		};

		var compare = AppSettingsCompareHelper.Compare(source, to);

		Assert.AreEqual(source.PublishProfiles.Keys.FirstOrDefault(),
			to.PublishProfiles.Keys.FirstOrDefault());
		Assert.AreEqual("PublishProfiles".ToLowerInvariant(), compare.FirstOrDefault());
	}

	[TestMethod]
	public void ListAppSettingsStringDictionary_Changed()
	{
		var source = new AppSettings
		{
			AccountRolesByEmailRegisterOverwrite = new Dictionary<string, string>
			{
				{ "zz__example2", "Administrator" }
			}
		};

		var to = new AppSettings
		{
			AccountRolesByEmailRegisterOverwrite = new Dictionary<string, string>
			{
				{ "zz__example2", "User" }
			}
		};

		var compare = AppSettingsCompareHelper.Compare(source, to);

		Assert.AreEqual(source.AccountRolesByEmailRegisterOverwrite.Keys.FirstOrDefault(),
			to.AccountRolesByEmailRegisterOverwrite.Keys.FirstOrDefault());
		Assert.AreEqual("AccountRolesByEmailRegisterOverwrite".ToLowerInvariant(),
			compare.FirstOrDefault());
	}

	[TestMethod]
	public void ListAppSettingsStringDictionary_Equal()
	{
		var source = new AppSettings
		{
			AccountRolesByEmailRegisterOverwrite = new Dictionary<string, string>
			{
				{ "zz__example2", "Administrator" }
			}
		};

		var to = new AppSettings
		{
			AccountRolesByEmailRegisterOverwrite =
				source.AccountRolesByEmailRegisterOverwrite
		};

		var compare = AppSettingsCompareHelper.Compare(source, to);
		var expected = source.AccountRolesByEmailRegisterOverwrite.Keys.FirstOrDefault();
		var actual = to.AccountRolesByEmailRegisterOverwrite.Keys.FirstOrDefault();
		Assert.AreEqual(expected, actual);
		Assert.IsEmpty(compare);
	}

	[TestMethod]
	public void ListAppSettingsStringDictionary_IgnoreOverwrite()
	{
		var source = new AppSettings
		{
			AccountRolesByEmailRegisterOverwrite = new Dictionary<string, string>
			{
				{ "zz__example2", "Administrator" }
			}
		};

		var to = new AppSettings { AccountRolesByEmailRegisterOverwrite = null };

		AppSettingsCompareHelper.Compare(source, to);

		var actual = to.AccountRolesByEmailRegisterOverwrite?.Keys.FirstOrDefault();
		Assert.IsNull(actual);
	}

	[TestMethod]
	public void KeyValuePairStringString_Changed()
	{
		var source = new AppSettings
		{
			DemoData = [new AppSettingsKeyValue { Key = "1", Value = "2" }]
		};

		var to = new AppSettings
		{
			DemoData = [new AppSettingsKeyValue { Key = "3", Value = "4" }]
		};

		var compare = AppSettingsCompareHelper.Compare(source, to);

		Assert.AreEqual(source.DemoData.FirstOrDefault()?.Key,
			to.DemoData.FirstOrDefault()?.Key);
		Assert.AreEqual(source.DemoData.FirstOrDefault()?.Value,
			to.DemoData.FirstOrDefault()?.Value);

		Assert.AreEqual("DemoData".ToLowerInvariant(), compare.FirstOrDefault());
	}

	[TestMethod]
	public void KeyValuePairStringString_Equal()
	{
		var source = new AppSettings
		{
			DemoData = [new AppSettingsKeyValue { Key = "1", Value = "2" }]
		};

		var to = new AppSettings { DemoData = source.DemoData };

		var compare = AppSettingsCompareHelper.Compare(source, to);

		Assert.AreEqual(source.DemoData.FirstOrDefault()?.Key,
			to.DemoData.FirstOrDefault()?.Key);
		Assert.AreEqual(source.DemoData.FirstOrDefault()?.Value,
			to.DemoData.FirstOrDefault()?.Value);
		Assert.IsEmpty(compare);
	}

	[TestMethod]
	public void KeyValuePairStringString_IgnoreOverwrite()
	{
		var source = new AppSettings
		{
			DemoData = [new AppSettingsKeyValue { Key = "1", Value = "2" }]
		};

		var to = new AppSettings { DemoData = null! };

		var compare = AppSettingsCompareHelper.Compare(source, to);

		if ( to.DemoData != null )
		{
			Assert.Fail("to.DemoData should be null");
		}

		Assert.IsEmpty(compare);
	}

	[TestMethod]
	public void AppSettingsKeyValue_Compare()
	{
		var source = new AppSettings
		{
			DemoData = [new AppSettingsKeyValue { Key = "2", Value = "1" }]
		};

		var to = new AppSettings
		{
			DemoData = [new AppSettingsKeyValue { Key = "1", Value = "1" }]
		};

		AppSettingsCompareHelper.Compare(source, to);

		Assert.AreEqual(source.DemoData.FirstOrDefault(),
			to.DemoData.FirstOrDefault());
	}

	[TestMethod]
	public void AppSettingsKeyValue_Compare_Same()
	{
		var source = new AppSettings
		{
			DemoData = [new AppSettingsKeyValue { Key = "same", Value = "1" }]
		};

		var to = new AppSettings { DemoData = source.DemoData };

		AppSettingsCompareHelper.Compare(source, to);

		Assert.AreEqual(source.DemoData.FirstOrDefault(),
			to.DemoData.FirstOrDefault());
	}

	[TestMethod]
	public void ListAppSettingsPublishProfilesCompare_Same()
	{
		var source = new AppSettings
		{
			PublishProfiles = new Dictionary<string, List<AppSettingsPublishProfiles>>
			{
				{
					"same", [
						new AppSettingsPublishProfiles
						{
							ContentType = TemplateContentType.Jpeg,
							SourceMaxWidth = 300,
							OverlayMaxWidth = 380,
							Folder = "1000",
							Append = "_kl1k"
						}
					]
				}
			}
		};

		var to = new AppSettings
		{
			PublishProfiles = new Dictionary<string, List<AppSettingsPublishProfiles>>
			{
				{
					"same", [
						new AppSettingsPublishProfiles
						{
							ContentType = TemplateContentType.Jpeg,
							SourceMaxWidth = 300,
							OverlayMaxWidth = 380,
							Folder = "1000",
							Append = "_kl1k"
						}
					]
				}
			}
		};

		AppSettingsCompareHelper.Compare(source, to);
		Assert.AreEqual(source.PublishProfiles.Keys.FirstOrDefault(),
			to.PublishProfiles.Keys.FirstOrDefault());
	}

	[TestMethod]
	public void AppSettingsPublishProfilesDefaults_Difference()
	{
		var source = new AppSettings
		{
			PublishProfilesDefaults = new AppSettingsPublishProfilesDefaults()
		};

		var to = new AppSettings
		{
			PublishProfilesDefaults = new AppSettingsPublishProfilesDefaults
			{
				ProfileFeatures = new ProfileFeatures
				{
					Optimization = new Optimization { Enabled = true }
				},
				Optimizers =
				[
					new Optimizer
					{
						Id = "Optimizer1",
						Enabled = true,
						ImageFormats =
						[
							ExtensionRolesHelper.ImageFormat.jpg,
							ExtensionRolesHelper.ImageFormat.png
						],
						Options = new OptimizerOptions { Quality = 80 }
					}
				]
			}
		};

		AppSettingsCompareHelper.Compare(source, to);
		Assert.AreEqual(source.PublishProfilesDefaults,
			to.PublishProfilesDefaults);
	}

	[TestMethod]
	public void AppSettingsPublishProfilesDefaults_Same()
	{
		var source = new AppSettings
		{
			PublishProfilesDefaults = new AppSettingsPublishProfilesDefaults
			{
				ProfileFeatures = new ProfileFeatures
				{
					Optimization = new Optimization { Enabled = true }
				}
			}
		};

		var to = new AppSettings
		{
			PublishProfilesDefaults = new AppSettingsPublishProfilesDefaults
			{
				ProfileFeatures = new ProfileFeatures
				{
					Optimization = new Optimization { Enabled = true }
				}
			}
		};

		AppSettingsCompareHelper.Compare(source, to);
		Assert.AreEqual(source.PublishProfilesDefaults.ProfileFeatures.Optimization.Enabled,
			to.PublishProfilesDefaults.ProfileFeatures.Optimization.Enabled);
	}

	[TestMethod]
	public void AppSettingsPublishProfilesDefaults_Null()
	{
		var source = new AppSettings { PublishProfilesDefaults = null! };

		var to = new AppSettings { PublishProfilesDefaults = null! };

		AppSettingsCompareHelper.Compare(source, to);
		Assert.AreEqual(source.PublishProfilesDefaults,
			to.PublishProfilesDefaults);
	}

	[TestMethod]
	public void AppSettingsPublishProfilesRemote_Difference()
	{
		var source = new AppSettings
		{
			PublishProfilesRemote = new AppSettingsPublishProfilesRemote()
		};

		var to = new AppSettings
		{
			PublishProfilesRemote = new AppSettingsPublishProfilesRemote
			{
				Default =
				[
					new RemoteCredentialWrapper
					{
						Ftp = new FtpCredential { WebFtp = "ftp://dion:dion@example.com" }
					}
				]
			}
		};

		AppSettingsCompareHelper.Compare(source, to);
		Assert.AreEqual(source.PublishProfilesRemote,
			to.PublishProfilesRemote);
	}

	[TestMethod]
	public void AppSettingsPublishProfilesRemote_Same()
	{
		var source = new AppSettings
		{
			PublishProfilesRemote = new AppSettingsPublishProfilesRemote
			{
				Default =
				[
					new RemoteCredentialWrapper
					{
						Ftp = new FtpCredential { WebFtp = "ftp://dion:dion@example.com" }
					}
				]
			}
		};

		var to = new AppSettings
		{
			PublishProfilesRemote = new AppSettingsPublishProfilesRemote
			{
				Default =
				[
					new RemoteCredentialWrapper
					{
						Ftp = new FtpCredential { WebFtp = "ftp://dion:dion@example.com" }
					}
				]
			}
		};

		AppSettingsCompareHelper.Compare(source, to);
		Assert.AreEqual(source.PublishProfilesRemote.Default.FirstOrDefault()?.Ftp?.WebFtp,
			to.PublishProfilesRemote.Default.FirstOrDefault()?.Ftp?.WebFtp);
	}

	[TestMethod]
	public void AppSettingsPublishProfilesRemote_Null()
	{
		var source = new AppSettings { PublishProfilesRemote = null! };

		var to = new AppSettings { PublishProfilesRemote = null! };

		AppSettingsCompareHelper.Compare(source, to);
		Assert.AreEqual(source.PublishProfilesRemote,
			to.PublishProfilesRemote);
	}

	[TestMethod]
	public void AppSettingsPublishProfilesRemote_Null2()
	{
		var source = new AppSettings
		{
			PublishProfilesRemote = new AppSettingsPublishProfilesRemote
			{
				Default =
				[
					new RemoteCredentialWrapper
					{
						LocalFileSystem = new LocalFileSystemCredential { Path = "test" }
					}
				]
			}
		};

		var to = new AppSettings { PublishProfilesRemote = new AppSettingsPublishProfilesRemote() };

		AppSettingsCompareHelper.Compare(source, to);
		Assert.AreNotEqual(source.PublishProfilesRemote,
			to.PublishProfilesRemote);
	}

	[TestMethod]
	public void CompareDatabaseTypeList_NotFound()
	{
		var list = new List<string>();
		AppSettingsCompareHelper.CompareDatabaseTypeList("t",
			new AppSettings(),
			AppSettings.DatabaseTypeList.Mysql,
			AppSettings.DatabaseTypeList.Mysql, list);
		Assert.IsNotNull(list);
	}

	[TestMethod]
	public void CompareListString_NotFound()
	{
		var list = new List<string>();
		AppSettingsCompareHelper.CompareListString("t",
			new AppSettings(),
			["1"],
			["1"], list);
		Assert.IsNotNull(list);
	}

	[TestMethod]
	public void CompareListPublishProfiles_NotFound()
	{
		var list = new List<string>();
		AppSettingsCompareHelper.CompareListPublishProfiles("t",
			new AppSettings(),
			new Dictionary<string, List<AppSettingsPublishProfiles>>(),
			new Dictionary<string, List<AppSettingsPublishProfiles>>(), list);
		Assert.IsNotNull(list);
	}

	[TestMethod]
	public void CompareBool_NotFound()
	{
		var list = new List<string>();
		bool? boolValue = true;
		AppSettingsCompareHelper.CompareBool("t",
			new AppSettings(),
			boolValue,
			boolValue, list);
		Assert.IsNotNull(list);
	}

	[TestMethod]
	public void CompareString_NotFound()
	{
		var list = new List<string>();
		AppSettingsCompareHelper.CompareString("t",
			new AppSettings(),
			"Test",
			"test", list);
		Assert.IsNotNull(list);
	}

	[TestMethod]
	public void CompareInt_NotFound()
	{
		var list = new List<string>();
		AppSettingsCompareHelper.CompareInt("t",
			new AppSettings(),
			1,
			2, list);
		Assert.IsNotNull(list);
	}

	[TestMethod]
	public void OpenTelemetrySettings()
	{
		var source = new AppSettings
		{
			OpenTelemetry = new OpenTelemetrySettings
			{
				Header = "source/test",
				TracesEndpoint = "source/traces",
				TracesHeader = "source/traces",
				MetricsEndpoint = "source/metrics",
				MetricsHeader = "source/metrics",
				LogsEndpoint = "source/logs",
				LogsHeader = "source/logs"
			}
		};

		var to = new AppSettings
		{
			OpenTelemetry = new OpenTelemetrySettings
			{
				Header = "to/test",
				TracesEndpoint = "to/traces",
				TracesHeader = "to/traces",
				MetricsEndpoint = "to/metrics",
				MetricsHeader = "to/metrics",
				LogsEndpoint = "to/logs",
				LogsHeader = "to/logs"
			}
		};

		AppSettingsCompareHelper.Compare(source, to);

		Assert.AreEqual(source.OpenTelemetry.Header, to.OpenTelemetry.Header);
		Assert.AreEqual(source.OpenTelemetry.TracesEndpoint, to.OpenTelemetry.TracesEndpoint);
		Assert.AreEqual(source.OpenTelemetry.TracesHeader, to.OpenTelemetry.TracesHeader);
		Assert.AreEqual(source.OpenTelemetry.MetricsEndpoint, to.OpenTelemetry.MetricsEndpoint);
		Assert.AreEqual(source.OpenTelemetry.MetricsHeader, to.OpenTelemetry.MetricsHeader);
		Assert.AreEqual(source.OpenTelemetry.LogsEndpoint, to.OpenTelemetry.LogsEndpoint);
		Assert.AreEqual(source.OpenTelemetry.LogsHeader, to.OpenTelemetry.LogsHeader);
	}

	[TestMethod]
	public void OpenTelemetrySettings_Ignore_DefaultOption()
	{
		var source = new AppSettings
		{
			OpenTelemetry = new OpenTelemetrySettings
			{
				Header = "source/test",
				TracesEndpoint = "source/traces",
				TracesHeader = "source/traces",
				MetricsEndpoint = "source/metrics",
				MetricsHeader = "source/metrics",
				LogsEndpoint = "source/logs",
				LogsHeader = "source/logs"
			}
		};

		var to = new AppSettings { OpenTelemetry = new OpenTelemetrySettings() };

		AppSettingsCompareHelper.Compare(source, to);

		Assert.AreEqual("source/test", source.OpenTelemetry.Header);
		Assert.AreEqual("source/traces", source.OpenTelemetry.TracesEndpoint);
		Assert.AreEqual("source/metrics", source.OpenTelemetry.MetricsEndpoint);
		Assert.AreEqual("source/logs", source.OpenTelemetry.LogsEndpoint);
	}

	[TestMethod]
	public void AppSettingsDefaultEditorApplication()
	{
		var source = new AppSettings
		{
			DefaultDesktopEditor =
			[
				new AppSettingsDefaultEditorApplication
				{
					ImageFormats =
					[
						ExtensionRolesHelper.ImageFormat.bmp,
						ExtensionRolesHelper.ImageFormat.jpg
					],
					ApplicationPath = "source/test"
				}
			]
		};

		var to = new AppSettings
		{
			DefaultDesktopEditor =
			[
				new AppSettingsDefaultEditorApplication
				{
					ImageFormats = [ExtensionRolesHelper.ImageFormat.jpg],
					ApplicationPath = "to/test"
				}
			]
		};

		AppSettingsCompareHelper.Compare(source, to);

		Assert.HasCount(source.DefaultDesktopEditor.Count, to.DefaultDesktopEditor);
		Assert.AreEqual(source.DefaultDesktopEditor[0].ApplicationPath,
			to.DefaultDesktopEditor[0].ApplicationPath);
		Assert.AreSequenceEqual(source.DefaultDesktopEditor[0].ImageFormats, to.DefaultDesktopEditor[0].ImageFormats);
	}

	[TestMethod]
	public void AppSettingsDefaultEditorApplication_Ignore_DefaultOption()
	{
		var source = new AppSettings
		{
			DefaultDesktopEditor =
			[
				new AppSettingsDefaultEditorApplication
				{
					ImageFormats =
					[
						ExtensionRolesHelper.ImageFormat.bmp,
						ExtensionRolesHelper.ImageFormat.jpg
					],
					ApplicationPath = "source/test"
				}
			]
		};

		var to = new AppSettings { DefaultDesktopEditor = [] };

		AppSettingsCompareHelper.Compare(source, to);

		Assert.IsEmpty(to.DefaultDesktopEditor);
	}

	[TestMethod]
	public void AppSettingsCloudImport()
	{
		var source = new AppSettings { CloudImport = new CloudImportSettings { Providers = [] } };

		var to = new AppSettings
		{
			CloudImport = new CloudImportSettings
			{
				Providers =
				[
					new CloudImportProviderSettings
					{
						Id = "to/test",
						Provider = "Dropbox",
						RemoteFolder = "/to/test",
						Enabled = true,
						SyncFrequencyHours = 1,
						DeleteAfterImport = false
					}
				]
			}
		};

		AppSettingsCompareHelper.Compare(source, to);

		Assert.HasCount(source.CloudImport.Providers.Count, to.CloudImport.Providers);
		Assert.AreEqual(source.CloudImport.Providers[0].Id,
			to.CloudImport.Providers[0].Id);
		Assert.AreEqual(source.CloudImport.Providers[0].Provider,
			to.CloudImport.Providers[0].Provider);
		Assert.AreEqual(source.CloudImport.Providers[0].RemoteFolder,
			to.CloudImport.Providers[0].RemoteFolder);
		Assert.AreEqual(source.CloudImport.Providers[0].Enabled,
			to.CloudImport.Providers[0].Enabled);
		Assert.AreEqual(source.CloudImport.Providers[0].SyncFrequencyHours,
			to.CloudImport.Providers[0].SyncFrequencyHours);
		Assert.AreEqual(source.CloudImport.Providers[0].DeleteAfterImport,
			to.CloudImport.Providers[0].DeleteAfterImport);
	}

	[TestMethod]
	public void CloudImport_Null()
	{
		var source = new AppSettings { CloudImport = null! };

		var to = new AppSettings { CloudImport = null! };

		AppSettingsCompareHelper.Compare(source, to);
		Assert.AreEqual(source.CloudImport,
			to.CloudImport);
	}

	[TestMethod]
	public void AppSettingsCloudImport_Ignore_DefaultOption()
	{
		var source = new AppSettings
		{
			CloudImport = new CloudImportSettings
			{
				Providers =
				[
					new CloudImportProviderSettings
					{
						Id = "to/test",
						Provider = "Dropbox",
						RemoteFolder = "/to/test",
						Enabled = true,
						SyncFrequencyHours = 1,
						DeleteAfterImport = false
					}
				]
			}
		};

		var to = new AppSettings { CloudImport = new CloudImportSettings { Providers = [] } };

		AppSettingsCompareHelper.Compare(source, to);

		Assert.IsEmpty(to.CloudImport.Providers);
	}

	[TestMethod]
	public void AppSettingsMailImport()
	{
		var source = new AppSettings();
		var to = new AppSettings
		{
			MailImport = new MailImportSettings
			{
				Accounts = [new MailImportAccountSettings { Id = "to/test" }]
			}
		};

		var differences = AppSettingsCompareHelper.Compare(source, to);

		Assert.AreEqual("to/test", source.MailImport!.Accounts[0].Id);
		Assert.Contains("mailimport", differences);
	}

	[TestMethod]
	public void AppSettingsMailImport_Ignore_DefaultOption()
	{
		var source = new AppSettings
		{
			MailImport = new MailImportSettings
			{
				Accounts = [new MailImportAccountSettings { Id = "to/test" }]
			}
		};

		AppSettingsCompareHelper.Compare(source, new AppSettings());

		Assert.HasCount(1, source.MailImport.Accounts);
	}

	[TestMethod]
	public void AppSettingsMailImport_Null_KeepsExisting()
	{
		var source = new AppSettings
		{
			MailImport = new MailImportSettings
			{
				Accounts = [new MailImportAccountSettings { Id = "to/test" }]
			}
		};

		var differences =
			AppSettingsCompareHelper.Compare(source, new AppSettings { MailImport = null });

		Assert.HasCount(1, source.MailImport.Accounts);
		Assert.DoesNotContain("mailimport", differences);
	}

	[TestMethod]
	public void CompareListPublishProfiles_SameValue_NoDifference()
	{
		var profiles = new Dictionary<string, List<AppSettingsPublishProfiles>>
		{
			{ "test", [new AppSettingsPublishProfiles()] }
		};
		var differences = new List<string>();

		AppSettingsCompareHelper.CompareListPublishProfiles(
			nameof(AppSettings.PublishProfiles), new AppSettings(), profiles, profiles,
			differences);

		Assert.IsEmpty(differences);
	}

	[TestMethod]
	[DataRow(10, 10)] // unchanged
	[DataRow(10, 0)] // zero is not a value
	public void CompareInt_UnchangedOrZero_NoDifference(int oldValue, int newValue)
	{
		var source = new AppSettings { McpMaxItemsPerCall = oldValue };
		var differences = new List<string>();

		AppSettingsCompareHelper.CompareInt(nameof(AppSettings.McpMaxItemsPerCall), source,
			oldValue, newValue, differences);

		Assert.AreEqual(oldValue, source.McpMaxItemsPerCall);
		Assert.IsEmpty(differences);
	}

	[TestMethod]
	public void StorageFolderMappings_NullOldValue_DoesNothing()
	{
		var source = new AppSettings { StorageFolderMappings = null! };

		var transfer = new AppSettingsTransferObject
		{
			StorageFolderMappings = new Dictionary<string, string> { { "/new", "/data/new" } }
		};

		AppSettingsCompareHelper.Compare(source, transfer);

		Assert.IsNull(source.StorageFolderMappings);
	}

	[TestMethod]
	public void StorageFolderMappings_NullNewValue_KeepsExistingMappings()
	{
		var source = new AppSettings
		{
			StorageFolderMappings = new Dictionary<string, string> { { "/archive", "/data/archive" } }
		};

		var transfer = new AppSettingsTransferObject { StorageFolderMappings = null! };

		AppSettingsCompareHelper.Compare(source, transfer);

		Assert.IsTrue(source.StorageFolderMappings.ContainsKey("/archive"));
	}

	[TestMethod]
	public void StorageFolderMappings_EmptyNewValue_KeepsExistingMappings()
	{
		var source = new AppSettings
		{
			StorageFolderMappings = new Dictionary<string, string>
			{
				{ "/archive", "/data/archive" }
			}
		};

		var transfer = new AppSettingsTransferObject
		{
			StorageFolderMappings = new Dictionary<string, string>()
		};

		AppSettingsCompareHelper.Compare(source, transfer);

		Assert.IsTrue(source.StorageFolderMappings.ContainsKey("/archive"));
	}

	[TestMethod]
	public void StorageFolderMappings_NewMappingMergesWithPrevious()
	{
		var source = new AppSettings
		{
			StorageFolderMappings = new Dictionary<string, string>
			{
				{ "/old", "/data/old" }
			}
		};

		var transfer = new AppSettingsTransferObject
		{
			StorageFolderMappings = new Dictionary<string, string>
			{
				{ "/new", "/data/new" }
			}
		};

		AppSettingsCompareHelper.Compare(source, transfer);

		Assert.IsTrue(source.StorageFolderMappings.ContainsKey("/old"));
		Assert.IsTrue(source.StorageFolderMappings.ContainsKey("/new"));
	}

	[TestMethod]
	public void StorageFolderMappings_NewMappingOverridesExistingKey()
	{
		var source = new AppSettings
		{
			StorageFolderMappings = new Dictionary<string, string>
			{
				{ "/1999", "/mnt/old/1999" }
			}
		};

		var transfer = new AppSettingsTransferObject
		{
			StorageFolderMappings = new Dictionary<string, string>
			{
				{ "/1999", "/mnt/data/storage/100canon/1999" }
			}
		};

		AppSettingsCompareHelper.Compare(source, transfer);

		Assert.AreEqual("/mnt/data/storage/100canon/1999",
			source.StorageFolderMappings["/1999"]);
	}
}

using System.Globalization;
using starsky.Tests.Helpers;
using Starsky.Desktop.Resources;
using Starsky.Desktop.Services;

namespace starsky.Tests.Services;

[TestClass]
[SupportedOSPlatform("windows")]
[OSCondition(OperatingSystems.Windows)]
public class LanguageServiceTests
{
    private static readonly CultureInfo English = new("en-US");

    /// <summary>Runs <paramref name="test"/> and puts the English test culture back, whatever happens.</summary>
    private static void WithCultureRestored(Action test)
    {
        try
        {
            test();
        }
        finally
        {
            CultureInfo.DefaultThreadCurrentUICulture = English;
            CultureInfo.CurrentUICulture = English;
        }
    }

    [TestMethod]
    public void Supported_ListsEnglishAndDutchByTheirOwnNames()
    {
        var service = new LanguageService(TestSettings.Create());

        Assert.AreSequenceEqual(["en", "nl"], service.Supported.Select(l => l.Code).ToArray());
        Assert.AreSequenceEqual(["English", "Nederlands"], service.Supported.Select(l => l.DisplayName).ToArray());
    }

    [TestMethod]
    public void Apply_Dutch_SwitchesTextsAndDefaultThreadCulture()
    {
        WithCultureRestored(() =>
        {
            new LanguageService(TestSettings.Create()).Apply("nl");

            Assert.AreEqual("nl", CultureInfo.CurrentUICulture.Name);
            Assert.AreEqual("nl", CultureInfo.DefaultThreadCurrentUICulture!.Name);
            Assert.AreEqual("_Bestand", Strings.Get("Menu.File.Title"));
        });
    }

    [TestMethod]
    public void Apply_English_SwitchesBackFromDutch()
    {
        WithCultureRestored(() =>
        {
            var service = new LanguageService(TestSettings.Create());
            service.Apply("nl");

            service.Apply("en");

            Assert.AreEqual("_File", Strings.Get("Menu.File.Title"));
        });
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(null)]
    [DataRow("xx-unsupported")]
    public void Apply_EmptyOrUnsupported_FollowsWindowsLanguage(string? code)
    {
        WithCultureRestored(() =>
        {
            new LanguageService(TestSettings.Create()).Apply(code);

            Assert.AreEqual(LanguageService.SystemUiCultureName, CultureInfo.CurrentUICulture.Name);
        });
    }

    [TestMethod]
    public void Apply_CodeIsCaseInsensitive()
    {
        WithCultureRestored(() =>
        {
            new LanguageService(TestSettings.Create()).Apply("NL");

            Assert.AreEqual("nl", CultureInfo.CurrentUICulture.Name);
        });
    }

    [TestMethod]
    public void ApplyFromSettings_UsesSavedLanguage()
    {
        WithCultureRestored(() =>
        {
            new LanguageService(TestSettings.Create(s => s.Language = "nl")).ApplyFromSettings();

            Assert.AreEqual("nl", CultureInfo.CurrentUICulture.Name);
        });
    }
}

using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using Starsky.Desktop.Resources;

namespace starsky.Tests.Resources;

[TestClass]
[SupportedOSPlatform("windows")]
[OSCondition(OperatingSystems.Windows)]
public partial class LocalizationTests
{
    private static readonly CultureInfo Dutch = new("nl");

    private static Dictionary<string, string> Load(CultureInfo culture)
    {
        var manager = new ResourceManager("Starsky.Desktop.Resources.Strings", typeof(Strings).Assembly);
        var set = manager.GetResourceSet(culture, createIfNotExists: true, tryParents: false)!;
        return set.Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value!);
    }

    private static string SourceDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Starsky.Desktop.csproj")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Starsky.Desktop.csproj not found");
    }

    [TestMethod]
    public void EnglishAndDutch_HaveTheSameKeys()
    {
        var english = Load(CultureInfo.InvariantCulture).Keys.Order().ToArray();
        var dutch = Load(Dutch).Keys.Order().ToArray();

        Assert.AreSequenceEqual(english, dutch);
    }

    [TestMethod]
    public void EnglishAndDutch_UseTheSamePlaceholders()
    {
        var english = Load(CultureInfo.InvariantCulture);
        var dutch = Load(Dutch);

        foreach (var (key, value) in english)
        {
            var expected = Placeholder().Matches(value).Select(m => m.Value).Order().ToArray();
            var actual = Placeholder().Matches(dutch[key]).Select(m => m.Value).Order().ToArray();
            Assert.AreSequenceEqual(expected, actual, $"Placeholders differ for {key}");
        }
    }

    [TestMethod]
    public void EveryKeyUsedInSource_Exists()
    {
        var known = Load(CultureInfo.InvariantCulture).Keys.ToHashSet();
        var used = new List<(string File, string Key)>();

        foreach (var file in Directory.EnumerateFiles(SourceDirectory(), "*.*", SearchOption.AllDirectories)
                     .Where(f => (f.EndsWith(".xaml") || f.EndsWith(".cs"))
                                 && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                                 && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                                 && !f.Contains("starsky.Tests")))
        {
            var text = File.ReadAllText(file);
            used.AddRange(LocReference().Matches(text).Select(m => (file, m.Groups[1].Value)));
            used.AddRange(StringsCall().Matches(text)
                .Select(m => (file, m.Groups[1].Value)));
        }

        Assert.IsNotEmpty(used);
        var missing = used.Where(u => !known.Contains(u.Key)).Select(u => $"{Path.GetFileName(u.File)}: {u.Key}");
        Assert.IsEmpty(missing.ToArray(), "Keys used but not in Strings.resx");
    }

    [TestMethod]
    public void EveryKey_IsUsedSomewhere()
    {
        var all = string.Join("\n", Directory.EnumerateFiles(SourceDirectory(), "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".xaml") || f.EndsWith(".cs"))
                        && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                        && !f.Contains("starsky.Tests"))
            .Select(File.ReadAllText));

        // MountWatcher.Status.* are looked up by enum name at runtime.
        var unused = Load(CultureInfo.InvariantCulture).Keys
            .Where(k => !k.StartsWith("MountWatcher.Status.") && !all.Contains($"\"{k}\"") && !all.Contains($"Loc {k}}}"))
            .ToArray();

        Assert.IsEmpty(unused, "Keys in Strings.resx that nothing uses");
    }

    [TestMethod]
    public void Get_UsesCurrentUiLanguage()
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = Dutch;
            Assert.AreEqual("_Bestand", Strings.Get("Menu.File.Title"));
            Assert.AreEqual("Versie 1.2", Strings.Format("About.Version", "1.2"));

            CultureInfo.CurrentUICulture = new CultureInfo("en-US");
            Assert.AreEqual("_File", Strings.Get("Menu.File.Title"));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [TestMethod]
    public void Get_UnknownLanguage_FallsBackToEnglish()
    {
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("fr-FR");
            Assert.AreEqual("_File", Strings.Get("Menu.File.Title"));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    [TestMethod]
    public void Get_UnknownKey_ReturnsKeySoGapsAreVisible()
    {
        Assert.AreEqual("No.Such.Key", Strings.Get("No.Such.Key"));
    }

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"\{res:Loc ([A-Za-z0-9.]+)\}")]
    private static partial Regex LocReference();

    [GeneratedRegex(@"Strings\.(?:Get|Format)\(""([A-Za-z0-9.]+)""")]
    private static partial Regex StringsCall();
}

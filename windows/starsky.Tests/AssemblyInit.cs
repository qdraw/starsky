using System.Globalization;

namespace starsky.Tests;

[TestClass]
[SupportedOSPlatform("windows")]
[OSCondition(OperatingSystems.Windows)]
public static class AssemblyInit
{
    /// <summary>
    /// The app follows the OS display language. Tests assert English text, so pin it rather than
    /// depend on the developer's or CI machine's language.
    /// </summary>
    [AssemblyInitialize]
    public static void Initialize(TestContext _)
    {
        var english = new CultureInfo("en-US");
        CultureInfo.DefaultThreadCurrentUICulture = english;
        CultureInfo.CurrentUICulture = english;
    }
}

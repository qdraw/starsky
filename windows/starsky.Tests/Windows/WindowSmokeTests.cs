using System.Windows;
using System.Windows.Controls;
using Microsoft.Extensions.DependencyInjection;
using starsky.Tests.Helpers;
using Starsky.Desktop.Models;
using Starsky.Desktop.Services;
using Starsky.Desktop.ViewModels;
using Starsky.Desktop.Windows;

namespace starsky.Tests.Windows;

/// <summary>
/// Builds the real windows (never shown) through the real container to catch what unit tests on
/// view models cannot: XAML that fails to load, missing resources and broken bindings.
/// </summary>
[TestClass]
[SupportedOSPlatform("windows")]
[OSCondition(OperatingSystems.Windows)]
public class WindowSmokeTests
{
    [TestMethod]
    public void ErrorWindow_ShowsMessage()
    {
        var texts = WpfTestHost.Run(() =>
        {
            var window = new ErrorWindow(new ErrorViewModel("it broke"));
            WpfTestHost.PumpPending();
            return WpfTestHost.Descendants<TextBlock>(window).Select(t => t.Text).ToArray();
        });

        Assert.Contains("it broke", texts);
        Assert.IsEmpty(WpfTestHost.TakeBindingErrors());
    }

    [TestMethod]
    public void AboutWindow_ShowsVersion()
    {
        var texts = WpfTestHost.Run(() =>
        {
            var window = new AboutWindow(new AboutViewModel("9.9.9"));
            WpfTestHost.PumpPending();
            return WpfTestHost.Descendants<TextBlock>(window).Select(t => t.Text).ToArray();
        });

        Assert.Contains("Version 9.9.9", texts);
        Assert.IsEmpty(WpfTestHost.TakeBindingErrors());
    }

    [TestMethod]
    public void SplashWindow_ShowsStatus_AndHidesOnDismiss()
    {
        var (status, hidden) = WpfTestHost.Run(() =>
        {
            var viewModel = new SplashViewModel { StatusText = "Starting backend…" };
            var window = new SplashWindow(viewModel);
            window.Show();
            WpfTestHost.PumpPending();
            var text = WpfTestHost.Descendants<TextBlock>(window).Select(t => t.Text).ToArray();
            viewModel.DismissCommand.Execute(null);
            var wasHidden = !window.IsVisible;
            window.Close();
            return (text, wasHidden);
        });

        Assert.Contains("Starting backend…", status);
        Assert.IsTrue(hidden);
        Assert.IsEmpty(WpfTestHost.TakeBindingErrors());
    }

    [TestMethod]
    public void SettingsWindow_ReflectsSettings_FromContainer()
    {
        using var provider = TestServiceProvider.Build();
        provider.GetRequiredService<ISettingsService>().Current.Mode = RuntimeMode.Remote;

        var (remoteChecked, localChecked, urlEnabled) = WpfTestHost.Run(() =>
        {
            var window = provider.GetRequiredService<SettingsWindow>();
            WpfTestHost.PumpPending();
            var radios = WpfTestHost.Descendants<RadioButton>(window).ToArray();
            var url = WpfTestHost.Descendants<TextBox>(window).Single();
            return (radios[1].IsChecked, radios[0].IsChecked, url.IsEnabled);
        });

        Assert.IsTrue(remoteChecked.GetValueOrDefault());
        Assert.IsFalse(localChecked.GetValueOrDefault(true));
        Assert.IsTrue(urlEnabled);
        Assert.IsEmpty(WpfTestHost.TakeBindingErrors());
    }

    [TestMethod]
    public void UpdateWindow_BuildsFromContainer()
    {
        using var provider = TestServiceProvider.Build();

        var buttons = WpfTestHost.Run(() =>
        {
            var window = provider.GetRequiredService<UpdateWindow>();
            WpfTestHost.PumpPending();
            return WpfTestHost.Descendants<Button>(window).Select(b => b.Content?.ToString()).ToArray();
        });

        Assert.Contains("Update Now", buttons);
        Assert.IsEmpty(WpfTestHost.TakeBindingErrors());
    }

    [TestMethod]
    public void MainWindow_BuildsFromFactory_WithAllMenuCommandsBound()
    {
        using var provider = TestServiceProvider.Build();
        var factory = provider.GetRequiredService<IMainWindowFactory>();
        var init = new MainWindowInit(
            "http://localhost:5000", "?f=/x",
            new SavedWindowState { Left = 50, Top = 60, Width = 900, Height = 700 });

        var (unbound, geometry) = WpfTestHost.Run(() =>
        {
            var window = (MainWindow)factory.Create(init, provider.GetRequiredService<IWindowManager>());
            WpfTestHost.PumpPending();
            var withoutCommand = WpfTestHost.Descendants<MenuItem>(window)
                .Where(m => m.Command == null && m.Items.Count == 0 && m.IsEnabled)
                .Select(m => m.Header?.ToString())
                .ToArray();
            return (withoutCommand, (window.Left, window.Top, window.Width, window.Height));
        });

        Assert.IsEmpty(unbound, "Menu items without a bound command: " + string.Join(", ", unbound));
        Assert.AreEqual((50.0, 60.0, 900.0, 700.0), geometry);
        Assert.IsEmpty(WpfTestHost.TakeBindingErrors());
    }

    [TestMethod]
    public void MainWindow_ForwardsClosingAndClosedToWindowManager()
    {
        using var provider = TestServiceProvider.Build();
        var factory = provider.GetRequiredService<IMainWindowFactory>();
        var init = new MainWindowInit("http://localhost:5000", "?f=/x", new SavedWindowState());

        var events = WpfTestHost.Run(() =>
        {
            var window = factory.Create(init, provider.GetRequiredService<IWindowManager>());
            var seen = new List<string>();
            window.Closing += (_, _) => seen.Add("closing");
            window.Closed += (_, _) => seen.Add("closed");
            window.Close();
            return seen.ToArray();
        });

        Assert.AreSequenceEqual(["closing", "closed"], events);
    }

    [TestMethod]
    public void MainWindow_CurrentState_UsesViewModelRoute()
    {
        using var provider = TestServiceProvider.Build();
        var factory = provider.GetRequiredService<IMainWindowFactory>();
        var init = new MainWindowInit("http://localhost:5000", "?f=/restored", new SavedWindowState());

        var state = WpfTestHost.Run(() => factory.Create(init, provider.GetRequiredService<IWindowManager>()).GetCurrentState());

        Assert.AreEqual("?f=/restored", state.Route);
    }

    [TestMethod]
    public void AboutWindow_FollowsTheDutchUiLanguage()
    {
        var texts = WpfTestHost.Run(() =>
        {
            var previous = System.Globalization.CultureInfo.CurrentUICulture;
            System.Globalization.CultureInfo.CurrentUICulture = new System.Globalization.CultureInfo("nl");
            try
            {
                var window = new AboutWindow(new AboutViewModel("9.9.9"));
                WpfTestHost.PumpPending();
                return WpfTestHost.Descendants<TextBlock>(window).Select(t => t.Text)
                    .Concat(WpfTestHost.Descendants<Button>(window).Select(b => b.Content?.ToString() ?? "")).Append(window.Title)
                    .ToArray();
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentUICulture = previous;
            }
        });

        Assert.Contains("Versie 9.9.9", texts);
        Assert.Contains("Over Starsky", texts);
    }

    [TestMethod]
    public void MainWindow_BrowserAndSettingsControls_HaveAccessibleNames()
    {
        using var provider = TestServiceProvider.Build();
        var factory = provider.GetRequiredService<IMainWindowFactory>();
        var init = new MainWindowInit("http://localhost:5000", "?f=/x", new SavedWindowState());

        var (browserName, urlLabelled, feedbackLive) = WpfTestHost.Run(() =>
        {
            var main = (MainWindow)factory.Create(init, provider.GetRequiredService<IWindowManager>());
            var webView = WpfTestHost.Descendants<Microsoft.Web.WebView2.Wpf.WebView2>(main).Single();

            var settings = provider.GetRequiredService<SettingsWindow>();
            WpfTestHost.PumpPending();
            var url = WpfTestHost.Descendants<TextBox>(settings).Single();
            var feedback = WpfTestHost.Descendants<TextBlock>(settings)
                .First(t => System.Windows.Automation.AutomationProperties.GetLiveSetting(t)
                            != System.Windows.Automation.AutomationLiveSetting.Off);

            return (System.Windows.Automation.AutomationProperties.GetName(webView),
                System.Windows.Automation.AutomationProperties.GetLabeledBy(url) != null,
                System.Windows.Automation.AutomationProperties.GetLiveSetting(feedback));
        });

        Assert.AreEqual("Starsky web content", browserName);
        Assert.IsTrue(urlLabelled, "Server URL box must be labelled for screen readers");
        Assert.AreEqual(System.Windows.Automation.AutomationLiveSetting.Polite, feedbackLive);
    }

    [TestMethod]
    public void SettingsWindow_ShowsLanguagePicker_WithSavedLanguageSelected()
    {
        using var provider = TestServiceProvider.Build();
        provider.GetRequiredService<ISettingsService>().Current.Language = "nl";

        var (items, selected, labelled) = WpfTestHost.Run(() =>
        {
            var window = provider.GetRequiredService<SettingsWindow>();
            WpfTestHost.PumpPending();
            var combo = WpfTestHost.Descendants<ComboBox>(window).Single();
            return (combo.Items.Cast<LanguageOption>().Select(o => o.DisplayName).ToArray(),
                (combo.SelectedItem as LanguageOption)?.Code,
                System.Windows.Automation.AutomationProperties.GetLabeledBy(combo) != null);
        });

        Assert.AreSequenceEqual(["System default", "English", "Nederlands"], items);
        Assert.AreEqual("nl", selected);
        Assert.IsTrue(labelled);
        Assert.IsEmpty(WpfTestHost.TakeBindingErrors());
    }
}

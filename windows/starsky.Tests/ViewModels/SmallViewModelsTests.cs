using Starsky.Desktop.ViewModels;

namespace starsky.Tests.ViewModels;

[TestClass]
[SupportedOSPlatform("windows")]
[OSCondition(OperatingSystems.Windows)]
public class SmallViewModelsTests
{
    [TestMethod]
    public void ErrorViewModel_ExposesMessage_AndClosesOnCommand()
    {
        var vm = new ErrorViewModel("it broke");
        var closed = 0;
        vm.CloseRequested += (_, _) => closed++;

        vm.CloseCommand.Execute(null);

        Assert.AreEqual("it broke", vm.Message);
        Assert.AreEqual(1, closed);
    }

    [TestMethod]
    public void AboutViewModel_FormatsVersion_AndClosesOnCommand()
    {
        var vm = new AboutViewModel("1.2.3");
        var closed = 0;
        vm.CloseRequested += (_, _) => closed++;

        vm.CloseCommand.Execute(null);

        Assert.AreEqual("Version 1.2.3", vm.VersionText);
        Assert.AreEqual(1, closed);
    }

    [TestMethod]
    public void SplashViewModel_StatusText_StartsWithDefaultAndNotifies()
    {
        var vm = new SplashViewModel();
        var names = new List<string?>();
        vm.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        Assert.AreEqual("Starting…", vm.StatusText);
        vm.StatusText = "Waiting for backend…";

        Assert.AreEqual("Waiting for backend…", vm.StatusText);
        Assert.AreSequenceEqual([nameof(SplashViewModel.StatusText)], names);
    }

    [TestMethod]
    public void SplashViewModel_Dismiss_RaisesDismissRequested_NotClose()
    {
        var vm = new SplashViewModel();
        var dismissed = 0;
        var closed = 0;
        vm.DismissRequested += (_, _) => dismissed++;
        vm.CloseRequested += (_, _) => closed++;

        vm.DismissCommand.Execute(null);

        Assert.AreEqual(1, dismissed);
        Assert.AreEqual(0, closed);
    }

    [TestMethod]
    public void SplashViewModel_Dismiss_WithoutSubscribers_DoesNotThrow()
    {
        var vm = new SplashViewModel();

        vm.DismissCommand.Execute(null);

        Assert.IsTrue(vm.DismissCommand.CanExecute(null));
    }
}

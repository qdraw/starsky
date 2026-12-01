using Starsky.Desktop.Mvvm;

namespace starsky.Tests.Mvvm;

[TestClass]
[SupportedOSPlatform("windows")]
[OSCondition(OperatingSystems.Windows)]
public class CommandTests
{
    public TestContext TestContext { get; set; } = null!;

    private sealed class Sample : ObservableObject
    {
        private int _value;

        public int Value
        {
            get => _value;
            set => SetProperty(ref _value, value);
        }
    }

    private sealed class Window : ViewModelBase
    {
        public void Close() => RequestClose();
    }

    [TestMethod]
    public void RelayCommand_Execute_InvokesDelegate()
    {
        var calls = 0;
        var command = new RelayCommand(() => calls++);

        command.Execute(null);

        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public void RelayCommand_PassesParameter()
    {
        object? received = null;
        var command = new RelayCommand(p => received = p);

        command.Execute("undo");

        Assert.AreEqual("undo", received);
    }

    [TestMethod]
    public void RelayCommand_CanExecute_FollowsPredicate()
    {
        var allowed = false;
        var command = new RelayCommand(() => { }, () => allowed);

        Assert.IsFalse(command.CanExecute(null));
        allowed = true;
        Assert.IsTrue(command.CanExecute(null));
    }

    [TestMethod]
    public void RelayCommand_WithoutPredicate_CanAlwaysExecute()
    {
        Assert.IsTrue(new RelayCommand(() => { }).CanExecute(null));
    }

    [TestMethod]
    public void RelayCommand_RaiseCanExecuteChanged_NotifiesListeners()
    {
        var command = new RelayCommand(() => { });
        var raised = 0;
        command.CanExecuteChanged += (_, _) => raised++;

        command.RaiseCanExecuteChanged();

        Assert.AreEqual(1, raised);
    }

    [TestMethod]
    public void RelayCommand_RaiseCanExecuteChanged_WithoutSubscribers_DoesNotThrow()
    {
        var command = new RelayCommand(() => { });

        command.RaiseCanExecuteChanged();

        Assert.IsTrue(command.CanExecute(null));
    }

    [TestMethod]
    public async Task AsyncRelayCommand_ExecuteAsync_RunsDelegate()
    {
        var calls = 0;
        var command = new AsyncRelayCommand(() =>
        {
            calls++;
            return Task.CompletedTask;
        });

        await command.ExecuteAsync();

        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public async Task AsyncRelayCommand_WhileRunning_CannotExecute_AndNotifies()
    {
        var gate = new TaskCompletionSource();
        var command = new AsyncRelayCommand(() => gate.Task);
        var raised = 0;
        command.CanExecuteChanged += (_, _) => raised++;

        var running = command.ExecuteAsync();

        Assert.IsTrue(command.IsRunning);
        Assert.IsFalse(command.CanExecute(null));

        gate.SetResult();
        await running;

        Assert.IsFalse(command.IsRunning);
        Assert.IsTrue(command.CanExecute(null));
        Assert.AreEqual(2, raised);
    }

    [TestMethod]
    public async Task AsyncRelayCommand_WhileRunning_IgnoresSecondExecute()
    {
        var gate = new TaskCompletionSource();
        var calls = 0;
        var command = new AsyncRelayCommand(() =>
        {
            calls++;
            return gate.Task;
        });

        var first = command.ExecuteAsync();
        await command.ExecuteAsync();
        gate.SetResult();
        await first;

        Assert.AreEqual(1, calls);
    }

    [TestMethod]
    public async Task AsyncRelayCommand_WhenDelegateThrows_ResetsRunningState()
    {
        var command = new AsyncRelayCommand(() => throw new InvalidOperationException("boom"));

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => command.ExecuteAsync());

        Assert.IsFalse(command.IsRunning);
        Assert.IsTrue(command.CanExecute(null));
    }

    [TestMethod]
    public async Task AsyncRelayCommand_CanExecutePredicate_BlocksExecution()
    {
        var calls = 0;
        var command = new AsyncRelayCommand(() =>
        {
            calls++;
            return Task.CompletedTask;
        }, () => false);

        await command.ExecuteAsync();

        Assert.AreEqual(0, calls);
    }

    [TestMethod]
    [DoNotParallelize] // AsyncRelayCommand.UnhandledError is static
    public async Task AsyncRelayCommand_Execute_DelegateThrows_ReportedToUnhandledError()
    {
        var reported = new TaskCompletionSource<Exception>();
        AsyncRelayCommand.UnhandledError = ex => reported.TrySetResult(ex);
        try
        {
            var failure = new InvalidOperationException("offline");
            var command = new AsyncRelayCommand(() => throw failure);

            command.Execute(null);

            Assert.AreSame(failure, await reported.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken));
            Assert.IsTrue(command.CanExecute(null), "command must be usable again after a failure");
        }
        finally
        {
            AsyncRelayCommand.UnhandledError = null;
        }
    }

    [TestMethod]
    public async Task AsyncRelayCommand_Execute_Succeeds_RunsDelegateWithoutReportingError()
    {
        var ran = new TaskCompletionSource();
        var command = new AsyncRelayCommand(() =>
        {
            ran.SetResult();
            return Task.CompletedTask;
        });

        command.Execute(null);

        await ran.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken);
        Assert.IsTrue(command.CanExecute(null));
    }

    [TestMethod]
    public void ObservableObject_SetProperty_RaisesOnlyOnChange()
    {
        var sample = new Sample();
        var names = new List<string?>();
        sample.PropertyChanged += (_, e) => names.Add(e.PropertyName);

        sample.Value = 5;
        sample.Value = 5;

        Assert.AreSequenceEqual([nameof(Sample.Value)], names);
        Assert.AreEqual(5, sample.Value);
    }

    [TestMethod]
    public void ViewModelBase_RequestClose_RaisesCloseRequested()
    {
        var window = new Window();
        var raised = 0;
        window.CloseRequested += (_, _) => raised++;

        window.Close();

        Assert.AreEqual(1, raised);
    }

    [TestMethod]
    public void ViewModelBase_RequestClose_WithoutSubscribers_DoesNotThrow()
    {
        var window = new Window();
        window.Close();

        var raised = 0;
        window.CloseRequested += (_, _) => raised++;

        Assert.AreEqual(0, raised, "a close before anyone subscribed must not be replayed");
    }
}

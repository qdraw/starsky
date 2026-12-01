using Starsky.Desktop.Mvvm;

namespace Starsky.Desktop.ViewModels;

/// <summary>The menu bar: one view model per top-level menu.</summary>
public sealed class MainMenuViewModel(
    FileMenuViewModel file,
    EditMenuViewModel edit,
    SettingsMenuViewModel settings,
    ViewMenuViewModel view,
    HelpMenuViewModel help) : ObservableObject
{
    public FileMenuViewModel File { get; } = file;
    public EditMenuViewModel Edit { get; } = edit;
    public SettingsMenuViewModel Settings { get; } = settings;
    public ViewMenuViewModel View { get; } = view;
    public HelpMenuViewModel Help { get; } = help;
}

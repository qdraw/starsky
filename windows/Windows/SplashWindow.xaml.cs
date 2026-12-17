using System.Diagnostics.CodeAnalysis;
using System.Windows;
using Starsky.Desktop.ViewModels;

namespace Starsky.Desktop.Windows;

[ExcludeFromCodeCoverage]
public partial class SplashWindow : Window
{
    public SplashWindow(SplashViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.DismissRequested += (_, _) => Hide();
    }
}

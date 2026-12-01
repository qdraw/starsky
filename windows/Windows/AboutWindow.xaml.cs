using System.Diagnostics.CodeAnalysis;
using System.Windows;
using Starsky.Desktop.ViewModels;

namespace Starsky.Desktop.Windows;

[ExcludeFromCodeCoverage]
public partial class AboutWindow : Window
{
    public AboutWindow(AboutViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.CloseRequested += (_, _) => Close();
    }
}

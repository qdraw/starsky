using System.Diagnostics.CodeAnalysis;
using System.Windows;
using Starsky.Desktop.ViewModels;

namespace Starsky.Desktop.Windows;

[ExcludeFromCodeCoverage]
public partial class UpdateWindow : Window
{
    public UpdateWindow(UpdateViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.CloseRequested += (_, _) => Close();
    }
}

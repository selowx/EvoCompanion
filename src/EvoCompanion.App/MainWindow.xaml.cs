using System.Windows;
using EvoCompanion.App.Shell;

namespace EvoCompanion.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    public MainWindow(ShellViewModel viewModel) : this()
    {
        DataContext = viewModel;
    }
}

using System.Windows;
using EvoCompanion.App.Overlay;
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

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowThemeHelper.EnableDarkTitleBar(this);
    }
}

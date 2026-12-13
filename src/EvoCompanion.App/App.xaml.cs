using System.Windows;
using EvoCompanion.App.Shell;

namespace EvoCompanion.App;

public partial class App : Application
{
    private Bootstrapper? _bootstrapper;
    private ShellViewModel? _shellViewModel;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _bootstrapper = Bootstrapper.TryCreate();
        if (_bootstrapper is null)
        {
            Shutdown(0);
            return;
        }

        _bootstrapper.Start();
        _shellViewModel = new ShellViewModel(_bootstrapper);

        var window = new MainWindow(_shellViewModel);
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _shellViewModel?.Dispose();
        _bootstrapper?.Dispose();
        base.OnExit(e);
    }
}

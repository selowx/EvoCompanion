using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using EvoCompanion.App.Overlay;
using EvoCompanion.App.Shell;

namespace EvoCompanion.App;

public partial class MainWindow : Window
{
    private const double SplashHoldSeconds = 1.25;
    private const double SplashExitSeconds = 0.48;

    private readonly DispatcherTimer _splashExitTimer;
    private bool _splashExiting;

    public MainWindow()
    {
        InitializeComponent();

        _splashExitTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(SplashHoldSeconds)
        };
        _splashExitTimer.Tick += (_, _) =>
        {
            _splashExitTimer.Stop();
            BeginSplashExit();
        };

        Loaded += OnWindowLoaded;
        Closed += (_, _) =>
        {
            _splashExitTimer.Stop();
            SplashBarTranslate.BeginAnimation(TranslateTransform.XProperty, null);
        };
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

    private void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        StartSplashAnimations();
        _splashExitTimer.Start();
    }

    private void StartSplashAnimations()
    {
        var easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };

        var fadeIn = new DoubleAnimation(0.0, 1.0, TimeSpan.FromSeconds(0.45))
        {
            EasingFunction = easeOut
        };
        var zoomX = new DoubleAnimation(0.84, 1.04, TimeSpan.FromSeconds(SplashHoldSeconds + SplashExitSeconds))
        {
            EasingFunction = easeOut
        };
        var zoomY = new DoubleAnimation(0.84, 1.04, TimeSpan.FromSeconds(SplashHoldSeconds + SplashExitSeconds))
        {
            EasingFunction = easeOut
        };

        SplashContent.BeginAnimation(OpacityProperty, fadeIn);
        SplashScale.BeginAnimation(ScaleTransform.ScaleXProperty, zoomX);
        SplashScale.BeginAnimation(ScaleTransform.ScaleYProperty, zoomY);

        var barAnim = new DoubleAnimation(-128.0, 282.0, TimeSpan.FromSeconds(1.35))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
            RepeatBehavior = RepeatBehavior.Forever
        };
        SplashBarTranslate.BeginAnimation(TranslateTransform.XProperty, barAnim);
    }

    private void BeginSplashExit()
    {
        if (_splashExiting)
        {
            return;
        }

        _splashExiting = true;
        SplashOverlay.IsHitTestVisible = false;

        var exitDuration = TimeSpan.FromSeconds(SplashExitSeconds);
        var exitEase = new CubicEase { EasingMode = EasingMode.EaseOut };

        var scaleExitX = new DoubleAnimation(SplashScale.ScaleX, 1.10, exitDuration)
        {
            EasingFunction = exitEase
        };
        var scaleExitY = new DoubleAnimation(SplashScale.ScaleY, 1.10, exitDuration)
        {
            EasingFunction = exitEase
        };
        var fadeOut = new DoubleAnimation(1.0, 0.0, exitDuration)
        {
            EasingFunction = exitEase
        };

        fadeOut.Completed += (_, _) =>
        {
            SplashBarTranslate.BeginAnimation(TranslateTransform.XProperty, null);
            SplashOverlay.Visibility = Visibility.Collapsed;
        };

        SplashScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleExitX);
        SplashScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleExitY);
        SplashOverlay.BeginAnimation(OpacityProperty, fadeOut);
    }
}

using System.Windows;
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
    private Storyboard? _barStoryboard;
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
            _barStoryboard?.Stop(this);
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
        SplashScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, zoomX);
        SplashScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, zoomY);

        var barAnim = new DoubleAnimation(-128.0, 282.0, TimeSpan.FromSeconds(1.35))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
            RepeatBehavior = RepeatBehavior.Forever
        };
        Storyboard.SetTarget(barAnim, SplashBarTranslate);
        Storyboard.SetTargetProperty(barAnim, new PropertyPath(System.Windows.Media.TranslateTransform.XProperty));

        _barStoryboard = new Storyboard();
        _barStoryboard.Children.Add(barAnim);
        _barStoryboard.Begin(this, isControllable: true);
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
            _barStoryboard?.Stop(this);
            SplashOverlay.Visibility = Visibility.Collapsed;
        };

        SplashScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, scaleExitX);
        SplashScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, scaleExitY);
        SplashOverlay.BeginAnimation(OpacityProperty, fadeOut);
    }
}

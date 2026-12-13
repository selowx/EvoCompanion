using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;

namespace EvoCompanion.App.Services;

public sealed class ShutdownGuard : IDisposable
{
    private readonly Action _releaseAll;
    private readonly Action _flushProfiles;
    private readonly ILogger? _logger;
    private bool _disposed;

    public ShutdownGuard(Action releaseAll, Action flushProfiles, ILogger? logger = null)
    {
        _releaseAll = releaseAll ?? throw new ArgumentNullException(nameof(releaseAll));
        _flushProfiles = flushProfiles ?? throw new ArgumentNullException(nameof(flushProfiles));
        _logger = logger;

        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        if (Application.Current is not null)
        {
            Application.Current.DispatcherUnhandledException += OnDispatcherUnhandledException;
        }
    }

    public void ExecuteFailSafe()
    {
        try
        {
            _releaseAll();
        }
        catch
        {
            // Fail-safe release must never throw
        }

        try
        {
            _flushProfiles();
        }
        catch
        {
            // Best-effort flush
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
        AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
        if (Application.Current is not null)
        {
            Application.Current.DispatcherUnhandledException -= OnDispatcherUnhandledException;
        }

        ExecuteFailSafe();
    }

    private void OnProcessExit(object? sender, EventArgs e)
    {
        ExecuteFailSafe();
    }

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        _logger?.LogCritical(e.ExceptionObject as Exception, "Unhandled domain exception; executing fail-safe release.");
        ExecuteFailSafe();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _logger?.LogCritical(e.Exception, "Unhandled WPF dispatcher exception; executing fail-safe release.");
        ExecuteFailSafe();
    }
}

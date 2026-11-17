using System.Diagnostics;

namespace Marstek.Tray;

/// <summary>
/// Prevents a second instance. Launching again asks the first instance to show its window;
/// launching with --exit asks it to close gracefully (so no "dead" icon is left in the tray).
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    private readonly Mutex _mutex;
    private readonly EventWaitHandle _showEvent;
    private readonly EventWaitHandle _exitEvent;
    private readonly RegisteredWaitHandle _showRegistration;
    private readonly RegisteredWaitHandle _exitRegistration;

    private SingleInstance(Mutex mutex, string name)
    {
        _mutex = mutex;
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName(name));
        _exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ExitEventName(name));
        _showRegistration = ThreadPool.RegisterWaitForSingleObject(
            _showEvent, (_, _) => ShowRequested?.Invoke(), null, Timeout.Infinite, executeOnlyOnce: false);
        _exitRegistration = ThreadPool.RegisterWaitForSingleObject(
            _exitEvent, (_, _) => ExitRequested?.Invoke(), null, Timeout.Infinite, executeOnlyOnce: true);
    }

    /// <summary>Raised on a thread-pool thread.</summary>
    public event Action? ShowRequested;

    /// <summary>Raised on a thread-pool thread.</summary>
    public event Action? ExitRequested;

    public static SingleInstance? TryAcquire(string name)
    {
        var mutex = new Mutex(initiallyOwned: true, MutexName(name), out var createdNew);
        if (createdNew) return new SingleInstance(mutex, name);

        mutex.Dispose();
        return null;
    }

    /// <summary>Asks the running instance to show its window.</summary>
    public static void SignalShow(string name) => Signal(ShowEventName(name));

    /// <summary>Asks the running instance to exit. false — no instance is running.</summary>
    public static bool SignalExit(string name) => Signal(ExitEventName(name));

    /// <summary>
    /// Waits until the app's other processes have fully exited (and released the exe),
    /// so the installer can replace the file right away.
    /// </summary>
    public static bool WaitForOtherProcessesToExit(TimeSpan timeout)
    {
        using var current = Process.GetCurrentProcess();
        var deadline = DateTime.UtcNow + timeout;
        var allExited = true;

        foreach (var process in Process.GetProcessesByName(current.ProcessName))
        {
            using (process)
            {
                if (process.Id == current.Id) continue;

                var left = deadline - DateTime.UtcNow;
                if (left <= TimeSpan.Zero || !process.WaitForExit(left))
                    allExited = false;
            }
        }

        return allExited;
    }

    private static bool Signal(string eventName)
    {
        if (!EventWaitHandle.TryOpenExisting(eventName, out var handle))
            return false;

        using (handle) handle.Set();
        return true;
    }

    private static string MutexName(string name) => $@"Local\{name}.Mutex";

    private static string ShowEventName(string name) => $@"Local\{name}.Show";

    private static string ExitEventName(string name) => $@"Local\{name}.Exit";

    public void Dispose()
    {
        _showRegistration.Unregister(null);
        _exitRegistration.Unregister(null);
        _showEvent.Dispose();
        _exitEvent.Dispose();
        _mutex.ReleaseMutex();
        _mutex.Dispose();
    }
}

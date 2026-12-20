using System.Threading;
using System.Windows;
using System.Windows.Threading;
using CDRP.Core.Storage;
using CDRP.Services;

namespace CDRP
{
    public partial class App : Application
    {
        private const string InstanceMutexName = "CDRP-Custom-Discord-Rich-Presence";
        private const string ShowEventName = "CDRP-Custom-Discord-Rich-Presence-Show";

        private Mutex? _instanceMutex;
        private EventWaitHandle? _showEvent;
        private AppController? _controller;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // A second launch just brings the running window to the front.
            _instanceMutex = new Mutex(true, InstanceMutexName, out var isFirst);
            if (!isFirst)
            {
                if (EventWaitHandle.TryOpenExisting(ShowEventName, out var other))
                    other.Set();
                Shutdown();
                return;
            }

            var paths = AppPaths.Default;
            paths.EnsureCreated();
            Log.Init(paths.Log);
            Log.Info($"CDRP {AppController.Version} starting");
            DispatcherUnhandledException += OnUnhandledException;

            _controller = new AppController(paths, Dispatcher);
            var window = new MainWindow(_controller);
            _controller.Start();

            var minimized = e.Args.Contains("--minimized") || _controller.Settings.StartMinimized;
            if (!minimized || !_controller.Settings.MinimizeToTray)
                window.Show();
            if (minimized && !_controller.Settings.MinimizeToTray)
                window.WindowState = WindowState.Minimized;

            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            var thread = new Thread(() =>
            {
                while (_showEvent.WaitOne())
                    Dispatcher.BeginInvoke(window.ShowFromTray);
            }) { IsBackground = true, Name = "CDRP show-window listener" };
            thread.Start();
        }

        private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            Log.Error("Unhandled exception", e.Exception);
            MessageBox.Show(e.Exception.Message, "CDRP error", MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _controller?.Dispose();
            Log.Info("CDRP stopped");
            _instanceMutex?.Dispose();
            base.OnExit(e);
        }
    }
}

using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Makra
{
    public partial class App : Application
    {
        private const string ShowEventName = "Makra.Show.7B1E2C55";
        private static Mutex _mutex;
        private static EventWaitHandle _showSignal;

        /// <summary>Testy si okna oteviraji samy a nesmi se potkat s aplikaci, kterou ma uzivatel spustenou.</summary>
        internal static bool Testing;

        protected override void OnStartup(StartupEventArgs e)
        {
            if (Testing)
            {
                base.OnStartup(e);
                return;
            }
            bool created;
            _mutex = new Mutex(true, "Makra.SingleInstance.7B1E2C55", out created);
            if (!created)
            {
                ActivateRunningInstance();
                Shutdown();
                return;
            }

            base.OnStartup(e);
            DispatcherUnhandledException += OnUnhandled;

            Theme.Apply();
            SystemEvents.UserPreferenceChanged += (s, a) =>
            {
                if (a.Category == UserPreferenceCategory.General || a.Category == UserPreferenceCategory.Color ||
                    a.Category == UserPreferenceCategory.VisualStyle)
                    Dispatcher.BeginInvoke(new Action(Theme.Apply));
            };

            var w = new MainWindow();
            MainWindow = w;
            SessionEnding += (s, a) => w.AllowExit(); // vypinani Windows nesmi zastavit bezeni u hodin

            // druhe spusteni jen ukaze uz bezici okno, i kdyz je schovane u hodin
            _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            ThreadPool.RegisterWaitForSingleObject(_showSignal,
                (s, timedOut) => Dispatcher.BeginInvoke(new Action(w.ShowFromTray)), null, Timeout.Infinite, false);

            w.Show();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (_mutex != null)
            {
                try { _mutex.ReleaseMutex(); } catch (Exception) { }
            }
            base.OnExit(e);
        }

        private static void ActivateRunningInstance()
        {
            try
            {
                Native.AllowSetForegroundWindow(-1);
                using (var signal = EventWaitHandle.OpenExisting(ShowEventName)) signal.Set();
                return;
            }
            catch (WaitHandleCannotBeOpenedException) { } // bezi jeste verze 1.0
            catch (Exception ex) { Log("Druhe spusteni: " + ex.Message); }

            try
            {
                var me = Process.GetCurrentProcess();
                foreach (var p in Process.GetProcessesByName(me.ProcessName))
                {
                    if (p.Id == me.Id) continue;
                    IntPtr h = p.MainWindowHandle;
                    if (h == IntPtr.Zero) continue;
                    if (Native.IsIconic(h)) Native.ShowWindow(h, 9); // SW_RESTORE
                    Native.SetForegroundWindow(h);
                    break;
                }
            }
            catch (Exception) { }
        }

        private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            Log("Neosetrena chyba: " + e.Exception);
            MessageBox.Show("Něco se pokazilo:\n\n" + e.Exception.Message +
                            "\n\nPodrobnosti jsou v souboru makra.log ve složce " + Storage.Root,
                "Makra", MessageBoxButton.OK, MessageBoxImage.Warning);
            e.Handled = true;
        }

        public static void Log(string text)
        {
            try
            {
                Directory.CreateDirectory(Storage.Root);
                File.AppendAllText(Path.Combine(Storage.Root, "makra.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text + Environment.NewLine);
            }
            catch (Exception) { }
        }
    }
}

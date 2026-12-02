using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using NWOPC.OpcDa;

namespace NWOPC
{
    public partial class App : Application
    {
        // Nama global tetap berbasis GUID agar tetap berlaku walau folder dicopy atau exe diganti nama
        private const string SingleInstanceMutexName = @"Global\NWOPC_SingleInstance_7E9C4B12-6A38-4D5F-A1E2-8C4F0B7D3E91";
        private const string ShowWindowEventName = @"Global\NWOPC_ShowWindow_7E9C4B12-6A38-4D5F-A1E2-8C4F0B7D3E91";

        private Mutex _singleInstanceMutex;
        private EventWaitHandle _showWindowEvent;
        private CancellationTokenSource _signalCts;

        protected override void OnStartup(StartupEventArgs e)
        {
            bool isComAutoLaunch = IsComLaunchArgs(e.Args);

            // Cek single instance sebelum membuat UI atau menjalankan server OPC
            if (!TryAcquireSingleInstance())
            {
                // Jika dibuka manual oleh user (Start Menu / Desktop), langsung munculkan UI instance yang sudah jalan di tray tanpa popup mengganggu
                if (!isComAutoLaunch)
                {
                    SignalExistingInstanceToShow();
                }

                Shutdown(0);
                return;
            }

            base.OnStartup(e);

            DispatcherUnhandledException += (sender, args) =>
            {
                ReportFatalError("UI Error", args.Exception);
                args.Handled = true;
            };

            AppDomain.CurrentDomain.UnhandledException += (sender, args) =>
            {
                Exception ex = args.ExceptionObject as Exception;
                ReportFatalError("Unhandled Error", ex);
            };

            try
            {
                OpcRegistryHelper.InitializeComSecurity();
                MainWindow mainWindow = new MainWindow();
                MainWindow = mainWindow;

                if (isComAutoLaunch)
                {
                    // Diluncurkan otomatis oleh Windows COM (OPC DA Client):
                    // langsung jalan diam-diam di System Tray tanpa memunculkan jendela
                    mainWindow.Hide();
                }
                else
                {
                    mainWindow.Show();
                }

                StartShowSignalListener(mainWindow);
            }
            catch (Exception ex)
            {
                ReportFatalError("Startup Error", ex);
                ReleaseSingleInstance();
                Shutdown(1);
            }
        }

        private static bool IsComLaunchArgs(string[] args)
        {
            if (args == null || args.Length == 0)
            {
                return false;
            }

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (string.IsNullOrWhiteSpace(arg))
                {
                    continue;
                }

                string clean = arg.Trim();
                if (string.Equals(clean, "--com-launch", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(clean, "-Embedding", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(clean, "/Embedding", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private bool TryAcquireSingleInstance()
        {
            bool createdNew = false;

            try
            {
                _singleInstanceMutex = new Mutex(true, SingleInstanceMutexName, out createdNew);
            }
            catch (UnauthorizedAccessException)
            {
                // Mutex sudah dimiliki oleh proses/user lain di mesin ini
                return false;
            }
            catch
            {
                // Fallback ke Local namespace jika Global namespace dibatasi
                _singleInstanceMutex = new Mutex(true, @"Local\NWOPC_SingleInstance_7E9C4B12-6A38-4D5F-A1E2-8C4F0B7D3E91", out createdNew);
            }

            if (!createdNew)
            {
                if (_singleInstanceMutex != null)
                {
                    _singleInstanceMutex.Dispose();
                    _singleInstanceMutex = null;
                }
                return false;
            }

            return true;
        }

        private static void SignalExistingInstanceToShow()
        {
            try
            {
                using (EventWaitHandle existingEvent = EventWaitHandle.OpenExisting(ShowWindowEventName))
                {
                    existingEvent.Set();
                }
            }
            catch
            {
                try
                {
                    using (EventWaitHandle localEvent = EventWaitHandle.OpenExisting(@"Local\NWOPC_ShowWindow_7E9C4B12-6A38-4D5F-A1E2-8C4F0B7D3E91"))
                    {
                        localEvent.Set();
                    }
                }
                catch
                {
                    // Abaikan jika event belum siap
                }
            }
        }

        private void StartShowSignalListener(MainWindow mainWindow)
        {
            try
            {
                _showWindowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowWindowEventName);
            }
            catch
            {
                try
                {
                    _showWindowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\NWOPC_ShowWindow_7E9C4B12-6A38-4D5F-A1E2-8C4F0B7D3E91");
                }
                catch
                {
                    return;
                }
            }

            _signalCts = new CancellationTokenSource();
            CancellationToken token = _signalCts.Token;

            Task.Run(() =>
            {
                WaitHandle[] handles = new WaitHandle[] { _showWindowEvent, token.WaitHandle };
                while (!token.IsCancellationRequested)
                {
                    int signaled = WaitHandle.WaitAny(handles);
                    if (signaled == 0 && !token.IsCancellationRequested)
                    {
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            if (mainWindow != null)
                            {
                                mainWindow.RestoreFromTray();
                            }
                        }));
                    }
                    else
                    {
                        break;
                    }
                }
            });
        }

        protected override void OnExit(ExitEventArgs e)
        {
            ReleaseSingleInstance();
            base.OnExit(e);
        }

        private void ReleaseSingleInstance()
        {
            try
            {
                if (_signalCts != null)
                {
                    _signalCts.Cancel();
                    _signalCts.Dispose();
                    _signalCts = null;
                }
            }
            catch
            {
                // Abaikan error saat menutup listener
            }

            try
            {
                if (_showWindowEvent != null)
                {
                    _showWindowEvent.Dispose();
                    _showWindowEvent = null;
                }
            }
            catch
            {
                // Abaikan error dispose event
            }

            try
            {
                if (_singleInstanceMutex != null)
                {
                    _singleInstanceMutex.ReleaseMutex();
                    _singleInstanceMutex.Dispose();
                    _singleInstanceMutex = null;
                }
            }
            catch
            {
                // Abaikan error saat melepas mutex
            }
        }

        private static void ReportFatalError(string title, Exception ex)
        {
            string details = "Unknown error.";
            string shortMsg = "Unknown error.";
            if (ex != null)
            {
                details = ex.ToString();
                shortMsg = ex.Message;
            }

            try
            {
                string dataDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data");
                if (!Directory.Exists(dataDir))
                {
                    Directory.CreateDirectory(dataDir);
                }
                string logPath = Path.Combine(dataDir, "error.log");
                File.AppendAllText(logPath, "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + title + "\r\n" + details + "\r\n\r\n");
            }
            catch
            {
                // Abaikan jika gagal menulis file log
            }

            MessageBox.Show(
                title + ":\n\n" + shortMsg + "\n\nFull details saved to data\\error.log",
                "NWOPC Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}

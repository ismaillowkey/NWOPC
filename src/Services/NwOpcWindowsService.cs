using System;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.ServiceProcess;
using NWOPC.Data;
using NWOPC.Models;
using NWOPC.OpcDa;
using NWOPC.OpcUa;

namespace NWOPC.Services
{
    public sealed class NwOpcWindowsService : ServiceBase
    {
        private SqliteRepository _repository;
        private PlcRuntimeManager _runtimeManager;
        private OpcDaServerEngine _opcDaEngine;
        private OpcUaServerEngine _opcUaEngine;
        private NwOpcPipeServer _pipeServer;

        public NwOpcWindowsService()
        {
            ServiceName = NwOpcIpcConstants.WindowsServiceName;
            CanStop = true;
            CanPauseAndContinue = false;
            AutoLog = true;
        }

        protected override void OnStart(string[] args)
        {
            OpcRegistryHelper.InitializeComSecurity();

            _repository = new SqliteRepository();
            _runtimeManager = new PlcRuntimeManager(_repository);

            _opcDaEngine = new OpcDaServerEngine(_runtimeManager);
            _opcDaEngine.ServiceName = NwOpcIpcConstants.WindowsServiceName;

            _opcUaEngine = new OpcUaServerEngine(_runtimeManager);
            _pipeServer = new NwOpcPipeServer(_repository, _runtimeManager, _opcDaEngine, _opcUaEngine);

            _pipeServer.Start();
            _runtimeManager.StartRuntime();
            _opcDaEngine.StartServer();

            OpcUaSettings uaSettings = _repository.GetOpcUaSettings();
            if (uaSettings.Enabled && uaSettings.AutoStart)
            {
                _ = _opcUaEngine.StartServerAsync(uaSettings);
            }
        }

        protected override void OnStop()
        {
            try
            {
                if (_pipeServer != null)
                {
                    _pipeServer.Dispose();
                    _pipeServer = null;
                }
            }
            catch { }

            try
            {
                if (_opcUaEngine != null)
                {
                    _opcUaEngine.Dispose();
                    _opcUaEngine = null;
                }
            }
            catch { }

            try
            {
                if (_opcDaEngine != null)
                {
                    _opcDaEngine.Dispose();
                    _opcDaEngine = null;
                }
            }
            catch { }

            try
            {
                if (_runtimeManager != null)
                {
                    _runtimeManager.Dispose();
                    _runtimeManager = null;
                }
            }
            catch { }
        }
    }

    public static class WindowsServiceController
    {
        public static bool IsCurrentProcessAdmin()
        {
            try
            {
                WindowsIdentity identity = WindowsIdentity.GetCurrent();
                WindowsPrincipal principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        public static bool IsServiceInstalled()
        {
            try
            {
                ServiceController[] services = ServiceController.GetServices();
                for (int i = 0; i < services.Length; i++)
                {
                    if (string.Equals(services[i].ServiceName, NwOpcIpcConstants.WindowsServiceName, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        public static string GetServiceStatusText()
        {
            try
            {
                if (!IsServiceInstalled())
                {
                    return "Not Installed";
                }

                using (ServiceController sc = new ServiceController(NwOpcIpcConstants.WindowsServiceName))
                {
                    return sc.Status.ToString();
                }
            }
            catch (Exception ex)
            {
                return "Unknown (" + ex.Message + ")";
            }
        }

        public static bool IsServiceRunning()
        {
            try
            {
                if (!IsServiceInstalled())
                {
                    return false;
                }

                using (ServiceController sc = new ServiceController(NwOpcIpcConstants.WindowsServiceName))
                {
                    return sc.Status == ServiceControllerStatus.Running;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool EnableWindowsServiceMode(string exePath, out string error)
        {
            if (IsCurrentProcessAdmin())
            {
                return ExecuteEnableServiceInternal(exePath, out error);
            }

            return RunElevatedSelf("--service-enable", exePath, out error);
        }

        public static bool DisableWindowsServiceMode(string exePath, out string error)
        {
            if (IsCurrentProcessAdmin())
            {
                return ExecuteDisableServiceInternal(exePath, out error);
            }

            return RunElevatedSelf("--service-disable", exePath, out error);
        }

        public static bool StopServiceOnly(string exePath, out string error)
        {
            if (IsCurrentProcessAdmin())
            {
                return ExecuteStopServiceOnlyInternal(out error);
            }

            return RunElevatedSelf("--service-stop", exePath, out error);
        }

        public static bool ExecuteStopServiceOnlyInternal(out string error)
        {
            error = string.Empty;
            try
            {
                if (IsServiceInstalled())
                {
                    using (ServiceController sc = new ServiceController(NwOpcIpcConstants.WindowsServiceName))
                    {
                        if (sc.Status == ServiceControllerStatus.Running || sc.Status == ServiceControllerStatus.StartPending)
                        {
                            sc.Stop();
                            sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
                        }
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static bool ExecuteEnableServiceInternal(string exePath, out string error)
        {
            error = string.Empty;
            try
            {
                if (string.IsNullOrEmpty(exePath))
                {
                    exePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "NWOPC.exe");
                }

                string binPathArg = "\\\"" + exePath + "\\\" --service";
                if (!IsServiceInstalled())
                {
                    string scOut;
                    if (!RunSc("create " + NwOpcIpcConstants.WindowsServiceName + " binPath= \"" + binPathArg + "\" start= auto DisplayName= \"" + NwOpcIpcConstants.WindowsServiceDisplayName + "\"", out scOut))
                    {
                        error = "Failed to create Windows Service: " + scOut;
                        return false;
                    }
                }
                else
                {
                    string scOut;
                    if (!RunSc("config " + NwOpcIpcConstants.WindowsServiceName + " binPath= \"" + binPathArg + "\" start= auto", out scOut))
                    {
                        error = "Failed to configure Windows Service: " + scOut;
                        return false;
                    }
                }

                string regErr;
                OpcRegistryHelper.RegisterServer(exePath, out regErr, NwOpcIpcConstants.WindowsServiceName);

                using (ServiceController sc = new ServiceController(NwOpcIpcConstants.WindowsServiceName))
                {
                    if (sc.Status != ServiceControllerStatus.Running && sc.Status != ServiceControllerStatus.StartPending)
                    {
                        sc.Start();
                    }
                    sc.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(15));
                }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static bool ExecuteDisableServiceInternal(string exePath, out string error)
        {
            error = string.Empty;
            try
            {
                if (string.IsNullOrEmpty(exePath))
                {
                    exePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "NWOPC.exe");
                }

                if (IsServiceInstalled())
                {
                    using (ServiceController sc = new ServiceController(NwOpcIpcConstants.WindowsServiceName))
                    {
                        if (sc.Status == ServiceControllerStatus.Running || sc.Status == ServiceControllerStatus.StartPending)
                        {
                            sc.Stop();
                            sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(15));
                        }
                    }

                    string scOut;
                    RunSc("config " + NwOpcIpcConstants.WindowsServiceName + " start= demand", out scOut);
                }

                string regErr;
                OpcRegistryHelper.RegisterServer(exePath, out regErr, null);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static bool RunElevatedSelf(string flag, string exePath, out string error)
        {
            error = string.Empty;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exePath;
                psi.Arguments = flag;
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                psi.WindowStyle = ProcessWindowStyle.Hidden;

                using (Process proc = Process.Start(psi))
                {
                    if (proc == null)
                    {
                        error = "Failed to start elevated process.";
                        return false;
                    }

                    proc.WaitForExit(30000);
                    if (proc.ExitCode != 0)
                    {
                        error = "Elevated service setup failed (exit code " + proc.ExitCode + ").";
                        return false;
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static bool RunSc(string arguments, out string output)
        {
            output = string.Empty;
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = "sc.exe";
            psi.Arguments = arguments;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;

            using (Process proc = Process.Start(psi))
            {
                string stdout = proc.StandardOutput.ReadToEnd();
                string stderr = proc.StandardError.ReadToEnd();
                proc.WaitForExit(10000);
                output = (stdout + " " + stderr).Trim();
                return proc.ExitCode == 0;
            }
        }
    }
}

using System;
using System.Windows;
using System.Windows.Media;
using NWOPC.Data;
using NWOPC.Models;
using NWOPC.OpcUa;
using NWOPC.Services;

namespace NWOPC.Windows
{
    public partial class OpcUaSettingWindow : Window
    {
        private readonly SqliteRepository _repository;
        private readonly OpcUaServerEngine _uaEngine;
        private readonly NwOpcPipeClient _pipeClient;
        private readonly OpcUaSettings _settings;

        public OpcUaSettingWindow(SqliteRepository repository, OpcUaServerEngine uaEngine, NwOpcPipeClient pipeClient = null)
        {
            InitializeComponent();
            _repository = repository;
            _uaEngine = uaEngine;
            _pipeClient = pipeClient;
            _settings = _repository.GetOpcUaSettings();

            ChkEnabled.IsChecked = _settings.Enabled;
            ChkAutoStart.IsChecked = _settings.AutoStart;
            TxtPort.Text = _settings.Port.ToString();
            TxtEndpointPath.Text = _settings.EndpointPath;

            ChkAllowAnonymous.IsChecked = _settings.AllowAnonymous;
            ChkAllowUserName.IsChecked = _settings.AllowUserName;
            TxtAuthUsername.Text = _settings.AuthUsername;
            TxtAuthPassword.Password = _settings.AuthPassword ?? string.Empty;
            ChkSecurityNone.IsChecked = _settings.AllowSecurityNone;
            ChkSecuritySignEncrypt.IsChecked = _settings.AllowSecuritySignAndEncrypt;
            ChkAutoAcceptCerts.IsChecked = _settings.AutoAcceptUntrustedCerts;
            UpdateCredentialsPanelVisibility();

            RefreshServerStatus();
        }

        private void ChkAllowUserName_Changed(object sender, RoutedEventArgs e)
        {
            UpdateCredentialsPanelVisibility();
        }

        private void UpdateCredentialsPanelVisibility()
        {
            if (PanelUserCredentials == null)
            {
                return;
            }

            if (ChkAllowUserName.IsChecked == true)
            {
                PanelUserCredentials.Visibility = Visibility.Visible;
            }
            else
            {
                PanelUserCredentials.Visibility = Visibility.Collapsed;
            }
        }

        private void RefreshServerStatus()
        {
            bool isRunning = false;
            int clientCount = 0;
            int activePort = 0;
            string activeEndpoint = string.Empty;
            string networkEndpoint = string.Empty;

            if (_pipeClient != null)
            {
                PipeResponse resp = _pipeClient.Send("GetSnapshot");
                if (resp != null && resp.Success && resp.Snapshot != null)
                {
                    isRunning = resp.Snapshot.OpcUaIsRunning;
                    clientCount = resp.Snapshot.OpcUaClientCount;
                    activePort = resp.Snapshot.OpcUaActivePort;
                    activeEndpoint = resp.Snapshot.OpcUaActiveEndpoint ?? string.Empty;
                    networkEndpoint = resp.Snapshot.OpcUaNetworkEndpoint ?? string.Empty;
                }
            }
            else if (_uaEngine != null)
            {
                isRunning = _uaEngine.IsRunning;
                clientCount = _uaEngine.ClientCount;
                activePort = _uaEngine.ActivePort;
                activeEndpoint = _uaEngine.ActiveEndpoint;
                networkEndpoint = _uaEngine.NetworkEndpoint;
            }

            if (isRunning)
            {
                DotStatus.Fill = new SolidColorBrush(Color.FromRgb(22, 163, 74));
                TxtStatus.Text = "OPC UA SERVER: RUNNING";
                TxtStatus.Foreground = new SolidColorBrush(Color.FromRgb(21, 128, 61));
                TxtClients.Text = "Active Sessions: " + clientCount + "   |   Port: " + activePort;
                TxtLocalEndpoint.Text = activeEndpoint;
                TxtNetworkEndpoint.Text = networkEndpoint;
                BtnToggleServer.Content = "Stop Server";
                BtnToggleServer.Style = (Style)FindResource("DangerButtonStyle");
            }
            else
            {
                DotStatus.Fill = new SolidColorBrush(Color.FromRgb(220, 38, 38));
                TxtStatus.Text = "OPC UA SERVER: STOPPED";
                TxtStatus.Foreground = new SolidColorBrush(Color.FromRgb(185, 28, 28));
                TxtClients.Text = "Active Sessions: 0";
                TxtLocalEndpoint.Text = "opc.tcp://localhost:" + TxtPort.Text.Trim() + "/" + TxtEndpointPath.Text.Trim().TrimStart('/');
                TxtNetworkEndpoint.Text = "(Server stopped)";
                BtnToggleServer.Content = "Start Server";
                BtnToggleServer.Style = (Style)FindResource("SuccessButtonStyle");
            }
        }

        private bool TrySaveSettingsFromUi()
        {
            int port;
            if (!int.TryParse(TxtPort.Text.Trim(), out port) || port < 1024 || port > 65535)
            {
                ModernMessageBox.Show("TCP Port must be between 1024 and 65535.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtPort.Focus();
                return false;
            }

            string path = TxtEndpointPath.Text.Trim().TrimStart('/');
            if (string.IsNullOrWhiteSpace(path))
            {
                path = "nwopc";
            }

            bool allowAnon = (ChkAllowAnonymous.IsChecked == true);
            bool allowUser = (ChkAllowUserName.IsChecked == true);
            if (!allowAnon && !allowUser)
            {
                ModernMessageBox.Show("Select at least one authentication method (Anonymous or Username & Password).", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            string authUser = (TxtAuthUsername.Text ?? string.Empty).Trim();
            string authPass = TxtAuthPassword.Password ?? string.Empty;
            if (allowUser && string.IsNullOrWhiteSpace(authUser))
            {
                ModernMessageBox.Show("Username cannot be empty when Username & Password authentication is enabled.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtAuthUsername.Focus();
                return false;
            }

            bool secNone = (ChkSecurityNone.IsChecked == true);
            bool secSign = (ChkSecuritySignEncrypt.IsChecked == true);
            if (!secNone && !secSign)
            {
                ModernMessageBox.Show("Select at least one security policy (None or Basic256Sha256).", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            _settings.Enabled = (ChkEnabled.IsChecked == true);
            _settings.AutoStart = (ChkAutoStart.IsChecked == true);
            _settings.Port = port;
            _settings.EndpointPath = path;
            _settings.AllowAnonymous = allowAnon;
            _settings.AllowUserName = allowUser;
            _settings.AuthUsername = authUser;
            _settings.AuthPassword = authPass;
            _settings.AllowSecurityNone = secNone;
            _settings.AllowSecuritySignAndEncrypt = secSign;
            _settings.AutoAcceptUntrustedCerts = (ChkAutoAcceptCerts.IsChecked == true);

            _repository.SaveOpcUaSettings(_settings);
            return true;
        }

        private async void BtnToggleServer_Click(object sender, RoutedEventArgs e)
        {
            if (!TrySaveSettingsFromUi())
            {
                return;
            }

            BtnToggleServer.IsEnabled = false;
            try
            {
                if (_pipeClient != null)
                {
                    bool currentlyRunning = string.Equals(Convert.ToString(BtnToggleServer.Content), "Stop Server", StringComparison.OrdinalIgnoreCase);
                    if (currentlyRunning)
                    {
                        _pipeClient.Send("StopOpcUa");
                    }
                    else
                    {
                        _pipeClient.Send("StartOpcUa");
                    }
                }
                else if (_uaEngine != null)
                {
                    if (_uaEngine.IsRunning)
                    {
                        _uaEngine.StopServer();
                    }
                    else
                    {
                        await _uaEngine.StartServerAsync(_settings);
                    }
                }
            }
            finally
            {
                BtnToggleServer.IsEnabled = true;
                RefreshServerStatus();
            }
        }

        private async void BtnApplyRestart_Click(object sender, RoutedEventArgs e)
        {
            if (!TrySaveSettingsFromUi())
            {
                return;
            }

            BtnApplyRestart.IsEnabled = false;
            try
            {
                if (_pipeClient != null)
                {
                    _pipeClient.Send("RestartOpcUa");
                }
                else if (_uaEngine != null)
                {
                    if (_settings.Enabled)
                    {
                        await _uaEngine.RestartServerAsync(_settings);
                    }
                    else
                    {
                        _uaEngine.StopServer();
                    }
                }
                ModernMessageBox.Show("OPC UA Server settings applied.", "OPC UA Setting", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            finally
            {
                BtnApplyRestart.IsEnabled = true;
                RefreshServerStatus();
            }
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            if (!TrySaveSettingsFromUi())
            {
                return;
            }
            ModernMessageBox.Show("OPC UA Server settings saved.", "Saved", MessageBoxButton.OK, MessageBoxImage.Information);
            Close();
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void BtnCopyLocal_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(TxtLocalEndpoint.Text))
            {
                Clipboard.SetText(TxtLocalEndpoint.Text);
            }
        }

        private void BtnCopyNet_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrWhiteSpace(TxtNetworkEndpoint.Text))
            {
                Clipboard.SetText(TxtNetworkEndpoint.Text);
            }
        }
    }
}

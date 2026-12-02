using System;
using System.Windows;
using System.Windows.Media;
using NWOPC.Data;
using NWOPC.Models;
using NWOPC.OpcUa;

namespace NWOPC.Windows
{
    public partial class OpcUaSettingWindow : Window
    {
        private readonly SqliteRepository _repository;
        private readonly OpcUaServerEngine _uaEngine;
        private readonly OpcUaSettings _settings;

        public OpcUaSettingWindow(SqliteRepository repository, OpcUaServerEngine uaEngine)
        {
            InitializeComponent();
            _repository = repository;
            _uaEngine = uaEngine;
            _settings = _repository.GetOpcUaSettings();

            ChkEnabled.IsChecked = _settings.Enabled;
            ChkAutoStart.IsChecked = _settings.AutoStart;
            TxtPort.Text = _settings.Port.ToString();
            TxtEndpointPath.Text = _settings.EndpointPath;

            RefreshServerStatus();
        }

        private void RefreshServerStatus()
        {
            if (_uaEngine != null && _uaEngine.IsRunning)
            {
                DotStatus.Fill = new SolidColorBrush(Color.FromRgb(22, 163, 74));
                TxtStatus.Text = "OPC UA SERVER: RUNNING";
                TxtStatus.Foreground = new SolidColorBrush(Color.FromRgb(21, 128, 61));
                TxtClients.Text = "Active Sessions: " + _uaEngine.ClientCount + "   |   Port: " + _uaEngine.ActivePort;
                TxtLocalEndpoint.Text = _uaEngine.ActiveEndpoint;
                TxtNetworkEndpoint.Text = _uaEngine.NetworkEndpoint;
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
                MessageBox.Show("TCP Port must be between 1024 and 65535.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtPort.Focus();
                return false;
            }

            string path = TxtEndpointPath.Text.Trim().TrimStart('/');
            if (string.IsNullOrWhiteSpace(path))
            {
                path = "nwopc";
            }

            _settings.Enabled = (ChkEnabled.IsChecked == true);
            _settings.AutoStart = (ChkAutoStart.IsChecked == true);
            _settings.Port = port;
            _settings.EndpointPath = path;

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
                if (_uaEngine.IsRunning)
                {
                    _uaEngine.StopServer();
                }
                else
                {
                    await _uaEngine.StartServerAsync(_settings.Port, _settings.EndpointPath);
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
                if (_settings.Enabled)
                {
                    await _uaEngine.RestartServerAsync(_settings.Port, _settings.EndpointPath);
                }
                else
                {
                    _uaEngine.StopServer();
                }
                MessageBox.Show("OPC UA Server settings applied.", "OPC UA Setting", MessageBoxButton.OK, MessageBoxImage.Information);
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
            MessageBox.Show("OPC UA Server settings saved.", "Saved", MessageBoxButton.OK, MessageBoxImage.Information);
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

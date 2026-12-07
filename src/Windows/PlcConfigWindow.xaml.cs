using System;
using System.Windows;
using System.Windows.Controls;
using NWOPC.Models;
using NWPLC.PlcLib.Omron;

namespace NWOPC.Windows
{
    public partial class PlcConfigWindow : Window
    {
        private readonly Func<string, int, bool> _isDuplicateName;
        private bool _isInitializing = true;

        public PlcDeviceConfig Config { get; private set; }

        public PlcConfigWindow(PlcDeviceConfig existingConfig, Func<string, int, bool> isDuplicateName)
        {
            InitializeComponent();
            _isDuplicateName = isDuplicateName;

            if (existingConfig != null)
            {
                Config = existingConfig.Clone();
                Title = "Edit PLC Device";
                TxtHeader.Text = "Edit PLC Device";
            }
            else
            {
                Config = new PlcDeviceConfig();
                Title = "Add PLC Device";
                TxtHeader.Text = "Add PLC Device";
            }

            LoadConfigToControls();
            _isInitializing = false;
            UpdateDynamicPanels();
        }

        private void LoadConfigToControls()
        {
            TxtName.Text = Config.Name;

            string brandName = PlcConnectionTypeHelper.GetBrandName(Config.ConnectionType);
            if (string.Equals(brandName, "Modbus", StringComparison.OrdinalIgnoreCase))
            {
                CmbBrand.SelectedIndex = 1;
            }
            else if (string.Equals(brandName, "Haiwell", StringComparison.OrdinalIgnoreCase))
            {
                CmbBrand.SelectedIndex = 2;
            }
            else if (string.Equals(brandName, "Mitsubishi", StringComparison.OrdinalIgnoreCase))
            {
                CmbBrand.SelectedIndex = 3;
            }
            else if (string.Equals(brandName, "IDEC", StringComparison.OrdinalIgnoreCase))
            {
                CmbBrand.SelectedIndex = 4;
            }
            else if (string.Equals(brandName, "Keyence", StringComparison.OrdinalIgnoreCase))
            {
                CmbBrand.SelectedIndex = 5;
            }
            else
            {
                CmbBrand.SelectedIndex = 0;
            }

            PopulatePlcTypesForSelectedBrand();

            string targetType = PlcConnectionTypeHelper.ToDisplayName(Config.ConnectionType);
            for (int i = 0; i < CmbType.Items.Count; i++)
            {
                string itemText = Convert.ToString(CmbType.Items[i]);
                if (string.Equals(itemText, targetType, StringComparison.OrdinalIgnoreCase))
                {
                    CmbType.SelectedIndex = i;
                    break;
                }
            }
            if (CmbType.SelectedIndex < 0 && CmbType.Items.Count > 0)
            {
                CmbType.SelectedIndex = 0;
            }

            // Omron FINS
            TxtIp.Text = Config.IpAddress;
            TxtPort.Text = Config.Port.ToString();
            TxtDestNode.Text = Config.DestinationNode.ToString();
            TxtSrcNode.Text = Config.SourceNode.ToString();

            // Omron USB
            TxtUsbPath.Text = Config.UsbDevicePath;
            TxtUsbDestNode.Text = Config.DestinationNode.ToString();
            TxtUsbSrcNode.Text = Config.SourceNode.ToString();

            // Modbus TCP
            if (Config.ConnectionType == PlcConnectionType.ModbusTcp)
            {
                TxtModbusIp.Text = Config.IpAddress;
                TxtModbusPort.Text = Config.Port.ToString();
            }
            else
            {
                TxtModbusIp.Text = "127.0.0.1";
                TxtModbusPort.Text = "502";
            }
            TxtModbusSlaveId.Text = Config.DefaultSlaveId.ToString();
            ChkZeroBased.IsChecked = Config.ZeroBasedAddressing;

            // Haiwell TCP
            if (Config.ConnectionType == PlcConnectionType.HaiwellTcp)
            {
                TxtHaiwellIp.Text = Config.IpAddress;
                TxtHaiwellPort.Text = Config.Port.ToString();
                TxtHaiwellStationId.Text = Config.DefaultSlaveId.ToString();
            }
            else
            {
                TxtHaiwellIp.Text = "192.168.1.111";
                TxtHaiwellPort.Text = "502";
                TxtHaiwellStationId.Text = "1";
            }

            // Mitsubishi Ethernet
            if (PlcConnectionTypeHelper.IsMitsubishiEthernet(Config.ConnectionType))
            {
                TxtMitsuIp.Text = Config.IpAddress;
                TxtMitsuPort.Text = Config.Port.ToString();
            }
            else
            {
                TxtMitsuIp.Text = "192.168.0.10";
                TxtMitsuPort.Text = "5007";
            }

            // Mitsubishi Simulator
            if (PlcConnectionTypeHelper.IsMitsubishiSimulator(Config.ConnectionType))
            {
                TxtMitsuLogicalStation.Text = Config.DefaultSlaveId.ToString();
            }
            else
            {
                TxtMitsuLogicalStation.Text = "1";
            }

            // IDEC
            if (PlcConnectionTypeHelper.IsIdec(Config.ConnectionType))
            {
                TxtIdecIp.Text = Config.IpAddress;
                TxtIdecPort.Text = Config.Port.ToString();
                TxtIdecStationId.Text = Config.DefaultSlaveId.ToString();
            }
            else
            {
                TxtIdecIp.Text = "192.168.0.1";
                TxtIdecPort.Text = "502";
                TxtIdecStationId.Text = "1";
            }

            // Keyence
            if (PlcConnectionTypeHelper.IsKeyence(Config.ConnectionType))
            {
                TxtKeyenceIp.Text = Config.IpAddress;
                TxtKeyencePort.Text = Config.Port.ToString();
            }
            else
            {
                TxtKeyenceIp.Text = "192.168.0.10";
                TxtKeyencePort.Text = "8501";
            }

            // Omron Model
            string modelStr = Config.PlcModel.ToString();
            for (int j = 0; j < CmbModel.Items.Count; j++)
            {
                ComboBoxItem item = CmbModel.Items[j] as ComboBoxItem;
                if (item != null && string.Equals(Convert.ToString(item.Content), modelStr, StringComparison.OrdinalIgnoreCase))
                {
                    CmbModel.SelectedIndex = j;
                    break;
                }
            }
            if (CmbModel.SelectedIndex < 0)
            {
                CmbModel.SelectedIndex = 0;
            }

            TxtConnectTimeout.Text = Config.ConnectTimeoutMs.ToString();
            TxtReceiveTimeout.Text = Config.ReceiveTimeoutMs.ToString();
            TxtRetryCount.Text = Config.RetryCount.ToString();
            ChkIsActive.IsChecked = Config.IsActive;
        }

        private void PopulatePlcTypesForSelectedBrand()
        {
            CmbType.Items.Clear();

            ComboBoxItem brandItem = CmbBrand.SelectedItem as ComboBoxItem;
            string brand = "Omron";
            if (brandItem != null && brandItem.Content != null)
            {
                brand = Convert.ToString(brandItem.Content);
            }

            if (string.Equals(brand, "Modbus", StringComparison.OrdinalIgnoreCase))
            {
                CmbType.Items.Add("Modbus TCP");
            }
            else if (string.Equals(brand, "Haiwell", StringComparison.OrdinalIgnoreCase))
            {
                CmbType.Items.Add("Haiwell TCP");
            }
            else if (string.Equals(brand, "Mitsubishi", StringComparison.OrdinalIgnoreCase))
            {
                CmbType.Items.Add("Mitsubishi FX5U (MC 3E TCP)");
                CmbType.Items.Add("Mitsubishi FX3U (MC 1E TCP)");
                CmbType.Items.Add("Mitsubishi MELSEC-Q (QJ71E71 TCP)");
                CmbType.Items.Add("Mitsubishi MELSEC-Q (QJ71E71 UDP)");
                CmbType.Items.Add("Mitsubishi GX Simulator2");
                CmbType.Items.Add("Mitsubishi GX Simulator3");
            }
            else if (string.Equals(brand, "IDEC", StringComparison.OrdinalIgnoreCase))
            {
                CmbType.Items.Add("IDEC MicroSmart FC6A TCP");
                CmbType.Items.Add("IDEC MicroSmart 5A TCP");
                CmbType.Items.Add("IDEC Micro3 TCP");
            }
            else if (string.Equals(brand, "Keyence", StringComparison.OrdinalIgnoreCase))
            {
                CmbType.Items.Add("Keyence KV Upper Link TCP");
                CmbType.Items.Add("Keyence KV Upper Link UDP");
            }
            else
            {
                CmbType.Items.Add("Omron FINS TCP");
                CmbType.Items.Add("Omron FINS UDP");
                CmbType.Items.Add("Omron USB");
                CmbType.Items.Add("Omron CX Simulator");
            }

            if (CmbType.Items.Count > 0)
            {
                CmbType.SelectedIndex = 0;
            }
        }

        private void CmbBrand_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_isInitializing)
            {
                PopulatePlcTypesForSelectedBrand();
                UpdateDynamicPanels();
            }
        }

        private void CmbType_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing)
            {
                return;
            }

            PlcConnectionType connType = GetSelectedConnectionType();
            if (connType == PlcConnectionType.MitsubishiFx5u)
            {
                if (string.Equals(TxtMitsuPort.Text.Trim(), "5000", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(TxtMitsuPort.Text))
                {
                    TxtMitsuPort.Text = "5007";
                }
            }
            else if (connType == PlcConnectionType.MitsubishiFx3u ||
                     connType == PlcConnectionType.MitsubishiMelsecQTcp ||
                     connType == PlcConnectionType.MitsubishiMelsecQUdp)
            {
                if (string.Equals(TxtMitsuPort.Text.Trim(), "5007", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(TxtMitsuPort.Text))
                {
                    TxtMitsuPort.Text = "5000";
                }
            }

            UpdateDynamicPanels();
        }

        private void UpdateDynamicPanels()
        {
            if (PanelFins == null || PanelUsb == null || PanelSim == null || PanelModbus == null ||
                PanelHaiwell == null || PanelMitsubishiEth == null || PanelMitsubishiSim == null ||
                PanelIdec == null || PanelKeyence == null)
            {
                return;
            }

            PanelFins.Visibility = Visibility.Collapsed;
            PanelUsb.Visibility = Visibility.Collapsed;
            PanelSim.Visibility = Visibility.Collapsed;
            PanelModbus.Visibility = Visibility.Collapsed;
            PanelHaiwell.Visibility = Visibility.Collapsed;
            PanelMitsubishiEth.Visibility = Visibility.Collapsed;
            PanelMitsubishiSim.Visibility = Visibility.Collapsed;
            PanelIdec.Visibility = Visibility.Collapsed;
            PanelKeyence.Visibility = Visibility.Collapsed;

            PlcConnectionType connType = GetSelectedConnectionType();
            if (connType == PlcConnectionType.OmronFinsTcp || connType == PlcConnectionType.OmronFinsUdp)
            {
                TxtConnGroupTitle.Text = "FINS Network Parameters";
                PanelFins.Visibility = Visibility.Visible;
                return;
            }

            if (connType == PlcConnectionType.OmronUsb)
            {
                TxtConnGroupTitle.Text = "Omron USB Direct Parameters";
                PanelUsb.Visibility = Visibility.Visible;
                return;
            }

            if (connType == PlcConnectionType.ModbusTcp)
            {
                TxtConnGroupTitle.Text = "Modbus TCP Parameters";
                PanelModbus.Visibility = Visibility.Visible;
                return;
            }

            if (connType == PlcConnectionType.HaiwellTcp)
            {
                TxtConnGroupTitle.Text = "Haiwell TCP Parameters";
                PanelHaiwell.Visibility = Visibility.Visible;
                return;
            }

            if (PlcConnectionTypeHelper.IsMitsubishiEthernet(connType))
            {
                TxtConnGroupTitle.Text = PlcConnectionTypeHelper.ToDisplayName(connType) + " Parameters";
                PanelMitsubishiEth.Visibility = Visibility.Visible;
                return;
            }

            if (PlcConnectionTypeHelper.IsMitsubishiSimulator(connType))
            {
                TxtConnGroupTitle.Text = PlcConnectionTypeHelper.ToDisplayName(connType);
                if (connType == PlcConnectionType.MitsubishiGxSimulator2)
                {
                    TxtMitsuSimInfo.Text = "Automatically attaches to the running Mitsubishi GX Simulator2 process on this PC. No IP address is required.";
                }
                else
                {
                    TxtMitsuSimInfo.Text = "Automatically attaches to the running Mitsubishi GX Simulator3 process on this PC. No IP address is required.";
                }
                PanelMitsubishiSim.Visibility = Visibility.Visible;
                return;
            }

            if (PlcConnectionTypeHelper.IsIdec(connType))
            {
                TxtConnGroupTitle.Text = PlcConnectionTypeHelper.ToDisplayName(connType) + " Parameters";
                PanelIdec.Visibility = Visibility.Visible;
                return;
            }

            if (PlcConnectionTypeHelper.IsKeyence(connType))
            {
                TxtConnGroupTitle.Text = PlcConnectionTypeHelper.ToDisplayName(connType) + " Parameters";
                PanelKeyence.Visibility = Visibility.Visible;
                return;
            }

            TxtConnGroupTitle.Text = "Omron CX Simulator";
            PanelSim.Visibility = Visibility.Visible;
        }

        private PlcConnectionType GetSelectedConnectionType()
        {
            string displayName = Convert.ToString(CmbType.SelectedItem) ?? "Omron FINS TCP";
            return PlcConnectionTypeHelper.FromDisplayName(displayName);
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            string name = TxtName.Text.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                ModernMessageBox.Show("PLC Name cannot be empty.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtName.Focus();
                return;
            }

            if (_isDuplicateName != null && _isDuplicateName(name, Config.Id))
            {
                ModernMessageBox.Show("PLC Name '" + name + "' already exists. Please use a different name.", "Duplicate PLC Name", MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtName.Focus();
                return;
            }

            PlcConnectionType connType = GetSelectedConnectionType();

            if (connType == PlcConnectionType.OmronFinsTcp || connType == PlcConnectionType.OmronFinsUdp)
            {
                if (string.IsNullOrWhiteSpace(TxtIp.Text))
                {
                    ModernMessageBox.Show("IP Address cannot be empty.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtIp.Focus();
                    return;
                }

                int port;
                if (!int.TryParse(TxtPort.Text.Trim(), out port) || port < 1 || port > 65535)
                {
                    ModernMessageBox.Show("Port must be a valid number between 1 and 65535.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtPort.Focus();
                    return;
                }

                byte destNode;
                if (!byte.TryParse(TxtDestNode.Text.Trim(), out destNode))
                {
                    ModernMessageBox.Show("Destination Node must be between 0 and 255.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtDestNode.Focus();
                    return;
                }

                byte srcNode;
                if (!byte.TryParse(TxtSrcNode.Text.Trim(), out srcNode))
                {
                    ModernMessageBox.Show("Source Node must be between 0 and 255.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtSrcNode.Focus();
                    return;
                }

                Config.IpAddress = TxtIp.Text.Trim();
                Config.Port = port;
                Config.DestinationNode = destNode;
                Config.SourceNode = srcNode;

                ComboBoxItem modelItem = CmbModel.SelectedItem as ComboBoxItem;
                string modelStr = "CPSeries";
                if (modelItem != null && modelItem.Content != null)
                {
                    modelStr = Convert.ToString(modelItem.Content);
                }

                OmronPlcModel parsedModel;
                if (Enum.TryParse<OmronPlcModel>(modelStr, true, out parsedModel))
                {
                    Config.PlcModel = parsedModel;
                }
                else
                {
                    Config.PlcModel = OmronPlcModel.CPSeries;
                }
            }
            else if (connType == PlcConnectionType.OmronUsb)
            {
                byte destNode;
                if (!byte.TryParse(TxtUsbDestNode.Text.Trim(), out destNode))
                {
                    ModernMessageBox.Show("Destination Node must be between 0 and 255.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtUsbDestNode.Focus();
                    return;
                }

                byte srcNode;
                if (!byte.TryParse(TxtUsbSrcNode.Text.Trim(), out srcNode))
                {
                    ModernMessageBox.Show("Source Node must be between 0 and 255.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtUsbSrcNode.Focus();
                    return;
                }

                Config.UsbDevicePath = TxtUsbPath.Text.Trim();
                Config.DestinationNode = destNode;
                Config.SourceNode = srcNode;
            }
            else if (connType == PlcConnectionType.ModbusTcp)
            {
                if (string.IsNullOrWhiteSpace(TxtModbusIp.Text))
                {
                    ModernMessageBox.Show("IP Address cannot be empty.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtModbusIp.Focus();
                    return;
                }

                int port;
                if (!int.TryParse(TxtModbusPort.Text.Trim(), out port) || port < 1 || port > 65535)
                {
                    ModernMessageBox.Show("Port must be a valid number between 1 and 65535.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtModbusPort.Focus();
                    return;
                }

                byte slaveId;
                if (!byte.TryParse(TxtModbusSlaveId.Text.Trim(), out slaveId) || slaveId < 1 || slaveId > 247)
                {
                    ModernMessageBox.Show("Default Slave ID must be between 1 and 247.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtModbusSlaveId.Focus();
                    return;
                }

                Config.IpAddress = TxtModbusIp.Text.Trim();
                Config.Port = port;
                Config.DefaultSlaveId = slaveId;
                Config.ZeroBasedAddressing = ChkZeroBased.IsChecked == true;
            }
            else if (connType == PlcConnectionType.HaiwellTcp)
            {
                if (string.IsNullOrWhiteSpace(TxtHaiwellIp.Text))
                {
                    ModernMessageBox.Show("IP Address cannot be empty.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtHaiwellIp.Focus();
                    return;
                }

                int port;
                if (!int.TryParse(TxtHaiwellPort.Text.Trim(), out port) || port < 1 || port > 65535)
                {
                    ModernMessageBox.Show("Port must be a valid number between 1 and 65535.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtHaiwellPort.Focus();
                    return;
                }

                byte stationId;
                if (!byte.TryParse(TxtHaiwellStationId.Text.Trim(), out stationId) || stationId < 1 || stationId > 247)
                {
                    ModernMessageBox.Show("Station ID must be between 1 and 247.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtHaiwellStationId.Focus();
                    return;
                }

                Config.IpAddress = TxtHaiwellIp.Text.Trim();
                Config.Port = port;
                Config.DefaultSlaveId = stationId;
            }
            else if (PlcConnectionTypeHelper.IsMitsubishiEthernet(connType))
            {
                if (string.IsNullOrWhiteSpace(TxtMitsuIp.Text))
                {
                    ModernMessageBox.Show("IP Address cannot be empty.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtMitsuIp.Focus();
                    return;
                }

                int port;
                if (!int.TryParse(TxtMitsuPort.Text.Trim(), out port) || port < 1 || port > 65535)
                {
                    ModernMessageBox.Show("Port must be a valid number between 1 and 65535.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtMitsuPort.Focus();
                    return;
                }

                Config.IpAddress = TxtMitsuIp.Text.Trim();
                Config.Port = port;
            }
            else if (PlcConnectionTypeHelper.IsMitsubishiSimulator(connType))
            {
                byte logicalStation;
                if (!byte.TryParse(TxtMitsuLogicalStation.Text.Trim(), out logicalStation) || logicalStation < 1)
                {
                    ModernMessageBox.Show("Logical Station must be a valid number between 1 and 255.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtMitsuLogicalStation.Focus();
                    return;
                }

                Config.DefaultSlaveId = logicalStation;
            }
            else if (PlcConnectionTypeHelper.IsIdec(connType))
            {
                if (string.IsNullOrWhiteSpace(TxtIdecIp.Text))
                {
                    ModernMessageBox.Show("IP Address cannot be empty.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtIdecIp.Focus();
                    return;
                }

                int port;
                if (!int.TryParse(TxtIdecPort.Text.Trim(), out port) || port < 1 || port > 65535)
                {
                    ModernMessageBox.Show("Port must be a valid number between 1 and 65535.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtIdecPort.Focus();
                    return;
                }

                byte stationId;
                if (!byte.TryParse(TxtIdecStationId.Text.Trim(), out stationId) || stationId < 1 || stationId > 247)
                {
                    ModernMessageBox.Show("Station ID must be between 1 and 247.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtIdecStationId.Focus();
                    return;
                }

                Config.IpAddress = TxtIdecIp.Text.Trim();
                Config.Port = port;
                Config.DefaultSlaveId = stationId;
            }
            else if (PlcConnectionTypeHelper.IsKeyence(connType))
            {
                if (string.IsNullOrWhiteSpace(TxtKeyenceIp.Text))
                {
                    ModernMessageBox.Show("IP Address cannot be empty.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtKeyenceIp.Focus();
                    return;
                }

                int port;
                if (!int.TryParse(TxtKeyencePort.Text.Trim(), out port) || port < 1 || port > 65535)
                {
                    ModernMessageBox.Show("Port must be a valid number between 1 and 65535.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtKeyencePort.Focus();
                    return;
                }

                Config.IpAddress = TxtKeyenceIp.Text.Trim();
                Config.Port = port;
            }

            int connectTimeout;
            if (!int.TryParse(TxtConnectTimeout.Text.Trim(), out connectTimeout) || connectTimeout < 200)
            {
                connectTimeout = 3000;
            }

            int receiveTimeout;
            if (!int.TryParse(TxtReceiveTimeout.Text.Trim(), out receiveTimeout) || receiveTimeout < 200)
            {
                receiveTimeout = 3000;
            }

            int retryCount;
            if (!int.TryParse(TxtRetryCount.Text.Trim(), out retryCount) || retryCount < 1)
            {
                retryCount = 3;
            }

            Config.Name = name;
            Config.ConnectionType = connType;
            Config.ConnectTimeoutMs = connectTimeout;
            Config.ReceiveTimeoutMs = receiveTimeout;
            Config.RetryCount = retryCount;
            Config.AutoReconnect = true;
            Config.IsActive = ChkIsActive.IsChecked == true;

            DialogResult = true;
            Close();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}

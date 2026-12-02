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

            string brand = PlcConnectionTypeHelper.GetBrandName(Config.ConnectionType);
            if (string.Equals(brand, "Modbus", StringComparison.OrdinalIgnoreCase))
            {
                CmbBrand.SelectedIndex = 1;
            }
            else
            {
                CmbBrand.SelectedIndex = 0;
            }

            PopulatePlcTypesForSelectedBrand();

            string displayType = PlcConnectionTypeHelper.ToDisplayName(Config.ConnectionType);
            for (int i = 0; i < CmbType.Items.Count; i++)
            {
                string itemText = Convert.ToString(CmbType.Items[i]);
                if (string.Equals(itemText, displayType, StringComparison.OrdinalIgnoreCase))
                {
                    CmbType.SelectedIndex = i;
                    break;
                }
            }
            if (CmbType.SelectedIndex < 0 && CmbType.Items.Count > 0)
            {
                CmbType.SelectedIndex = 0;
            }

            // Omron FINS fields
            TxtIp.Text = Config.IpAddress;
            TxtPort.Text = Config.Port.ToString();
            TxtDestNode.Text = Config.DestinationNode.ToString();
            TxtSrcNode.Text = Config.SourceNode.ToString();

            // Omron USB fields
            TxtUsbPath.Text = Config.UsbDevicePath;
            TxtUsbDestNode.Text = Config.DestinationNode.ToString();
            TxtUsbSrcNode.Text = Config.SourceNode.ToString();

            // Modbus TCP fields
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

            string modelStr = Config.PlcModel.ToString();
            for (int i = 0; i < CmbModel.Items.Count; i++)
            {
                ComboBoxItem item = CmbModel.Items[i] as ComboBoxItem;
                if (item != null && string.Equals(Convert.ToString(item.Content), modelStr, StringComparison.OrdinalIgnoreCase))
                {
                    CmbModel.SelectedIndex = i;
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
            string brandName = "Omron";
            if (brandItem != null && brandItem.Content != null)
            {
                brandName = Convert.ToString(brandItem.Content);
            }

            if (string.Equals(brandName, "Modbus", StringComparison.OrdinalIgnoreCase))
            {
                CmbType.Items.Add("Modbus TCP");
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
            if (_isInitializing)
            {
                return;
            }

            PopulatePlcTypesForSelectedBrand();
            UpdateDynamicPanels();
        }

        private void CmbType_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing)
            {
                return;
            }

            UpdateDynamicPanels();
        }

        private void UpdateDynamicPanels()
        {
            if (PanelFins == null || PanelUsb == null || PanelSim == null || PanelModbus == null)
            {
                return;
            }

            PlcConnectionType selectedType = GetSelectedConnectionType();
            if (selectedType == PlcConnectionType.OmronFinsTcp || selectedType == PlcConnectionType.OmronFinsUdp)
            {
                TxtConnGroupTitle.Text = "FINS Network Parameters";
                PanelFins.Visibility = Visibility.Visible;
                PanelUsb.Visibility = Visibility.Collapsed;
                PanelSim.Visibility = Visibility.Collapsed;
                PanelModbus.Visibility = Visibility.Collapsed;
            }
            else if (selectedType == PlcConnectionType.OmronUsb)
            {
                TxtConnGroupTitle.Text = "Omron USB Direct Parameters";
                PanelFins.Visibility = Visibility.Collapsed;
                PanelUsb.Visibility = Visibility.Visible;
                PanelSim.Visibility = Visibility.Collapsed;
                PanelModbus.Visibility = Visibility.Collapsed;
            }
            else if (selectedType == PlcConnectionType.ModbusTcp)
            {
                TxtConnGroupTitle.Text = "Modbus TCP Parameters";
                PanelFins.Visibility = Visibility.Collapsed;
                PanelUsb.Visibility = Visibility.Collapsed;
                PanelSim.Visibility = Visibility.Collapsed;
                PanelModbus.Visibility = Visibility.Visible;
            }
            else
            {
                TxtConnGroupTitle.Text = "Omron CX Simulator";
                PanelFins.Visibility = Visibility.Collapsed;
                PanelUsb.Visibility = Visibility.Collapsed;
                PanelSim.Visibility = Visibility.Visible;
                PanelModbus.Visibility = Visibility.Collapsed;
            }
        }

        private PlcConnectionType GetSelectedConnectionType()
        {
            string text = Convert.ToString(CmbType.SelectedItem) ?? "Omron FINS TCP";
            return PlcConnectionTypeHelper.FromDisplayName(text);
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            string name = TxtName.Text.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                MessageBox.Show("PLC Name cannot be empty.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtName.Focus();
                return;
            }

            if (_isDuplicateName != null && _isDuplicateName(name, Config.Id))
            {
                MessageBox.Show("PLC Name '" + name + "' already exists. Please use a different name.", "Duplicate PLC Name", MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtName.Focus();
                return;
            }

            PlcConnectionType connType = GetSelectedConnectionType();

            if (connType == PlcConnectionType.OmronFinsTcp || connType == PlcConnectionType.OmronFinsUdp)
            {
                if (string.IsNullOrWhiteSpace(TxtIp.Text))
                {
                    MessageBox.Show("IP Address cannot be empty.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtIp.Focus();
                    return;
                }

                int port;
                if (!int.TryParse(TxtPort.Text.Trim(), out port) || port < 1 || port > 65535)
                {
                    MessageBox.Show("Port must be a valid number between 1 and 65535.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtPort.Focus();
                    return;
                }

                byte destNode;
                if (!byte.TryParse(TxtDestNode.Text.Trim(), out destNode))
                {
                    MessageBox.Show("Destination Node must be between 0 and 255.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtDestNode.Focus();
                    return;
                }

                byte srcNode;
                if (!byte.TryParse(TxtSrcNode.Text.Trim(), out srcNode))
                {
                    MessageBox.Show("Source Node must be between 0 and 255.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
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
                if (Enum.TryParse(modelStr, true, out parsedModel))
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
                    MessageBox.Show("Destination Node must be between 0 and 255.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtUsbDestNode.Focus();
                    return;
                }

                byte srcNode;
                if (!byte.TryParse(TxtUsbSrcNode.Text.Trim(), out srcNode))
                {
                    MessageBox.Show("Source Node must be between 0 and 255.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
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
                    MessageBox.Show("IP Address cannot be empty.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtModbusIp.Focus();
                    return;
                }

                int port;
                if (!int.TryParse(TxtModbusPort.Text.Trim(), out port) || port < 1 || port > 65535)
                {
                    MessageBox.Show("Port must be a valid number between 1 and 65535.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtModbusPort.Focus();
                    return;
                }

                byte slaveId;
                if (!byte.TryParse(TxtModbusSlaveId.Text.Trim(), out slaveId) || slaveId < 1 || slaveId > 247)
                {
                    MessageBox.Show("Default Slave ID must be between 1 and 247.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtModbusSlaveId.Focus();
                    return;
                }

                Config.IpAddress = TxtModbusIp.Text.Trim();
                Config.Port = port;
                Config.DefaultSlaveId = slaveId;
                Config.ZeroBasedAddressing = (ChkZeroBased.IsChecked == true);
            }

            int connTo;
            if (!int.TryParse(TxtConnectTimeout.Text.Trim(), out connTo) || connTo < 200)
            {
                connTo = 3000;
            }

            int recvTo;
            if (!int.TryParse(TxtReceiveTimeout.Text.Trim(), out recvTo) || recvTo < 200)
            {
                recvTo = 3000;
            }

            int retryCount;
            if (!int.TryParse(TxtRetryCount.Text.Trim(), out retryCount) || retryCount < 1)
            {
                retryCount = 3;
            }

            Config.Name = name;
            Config.ConnectionType = connType;
            Config.ConnectTimeoutMs = connTo;
            Config.ReceiveTimeoutMs = recvTo;
            Config.RetryCount = retryCount;
            Config.AutoReconnect = true;
            Config.IsActive = (ChkIsActive.IsChecked == true);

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

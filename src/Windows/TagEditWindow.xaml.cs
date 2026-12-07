using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using NWOPC.Models;
using NWPLC;

namespace NWOPC.Windows
{
    public partial class TagEditWindow : Window
    {
        private readonly Func<string, int, bool> _isDuplicateTagName;
        private readonly bool _isModbusPlc;

        public OpcTagItem TagItem { get; private set; }

        public TagEditWindow(
            int plcId,
            string plcName,
            PlcConnectionType plcType,
            byte defaultSlaveId,
            List<TagGroupConfig> tagGroups,
            int defaultTagGroupId,
            OpcTagItem existingTag,
            Func<string, int, bool> isDuplicateTagName)
        {
            InitializeComponent();
            _isDuplicateTagName = isDuplicateTagName;
            _isModbusPlc = PlcConnectionTypeHelper.IsModbus(plcType);

            if (tagGroups != null)
            {
                for (int i = 0; i < tagGroups.Count; i++)
                {
                    CmbTagGroup.Items.Add(tagGroups[i]);
                }
            }

            string[] types = Enum.GetNames(typeof(OpcDataType));
            for (int i = 0; i < types.Length; i++)
            {
                CmbDataType.Items.Add(types[i]);
            }

            if (existingTag != null)
            {
                TagItem = existingTag.Clone();
                Title = "Edit OPC Tag";
                TxtHeader.Text = "Edit OPC Tag";
            }
            else
            {
                TagItem = new OpcTagItem();
                TagItem.PlcId = plcId;
                TagItem.PlcName = plcName;
                TagItem.TagGroupId = defaultTagGroupId;
                TagItem.SlaveId = defaultSlaveId;
                if (_isModbusPlc)
                {
                    TagItem.Address = "40001";
                    TagItem.DataType = OpcDataType.Int16;
                }
                else if (PlcConnectionTypeHelper.IsHaiwell(plcType))
                {
                    TagItem.Address = "V0";
                    TagItem.DataType = OpcDataType.Int16;
                }
                else if (PlcConnectionTypeHelper.IsMitsubishi(plcType))
                {
                    TagItem.Address = "D0";
                    TagItem.DataType = OpcDataType.Int16;
                }
                else if (PlcConnectionTypeHelper.IsIdec(plcType))
                {
                    TagItem.Address = "D0";
                    TagItem.DataType = OpcDataType.Int16;
                }
                else if (PlcConnectionTypeHelper.IsKeyence(plcType))
                {
                    TagItem.Address = "DM0";
                    TagItem.DataType = OpcDataType.Int16;
                }
                Title = "Add New OPC Tag";
                TxtHeader.Text = "Add New OPC Tag";
            }

            if (_isModbusPlc)
            {
                PanelModbusSlave.Visibility = Visibility.Visible;
                TxtSlaveId.Text = TagItem.SlaveId.ToString();
                TxtAddressHint.Text = "Modbus Examples: 40001, 4x1, 3x1, 0x1, 1x1, 4x1.0";
            }
            else if (PlcConnectionTypeHelper.IsHaiwell(plcType))
            {
                PanelModbusSlave.Visibility = Visibility.Collapsed;
                TxtAddressHint.Text = "Haiwell Examples: X0, Y0, M0, V0, V100, AI0, AQ0, T0, C0";
            }
            else if (PlcConnectionTypeHelper.IsMitsubishi(plcType))
            {
                PanelModbusSlave.Visibility = Visibility.Collapsed;
                TxtAddressHint.Text = "Mitsubishi Examples: X0, Y0, M0, D0, D100, W0, R0, B0";
            }
            else if (PlcConnectionTypeHelper.IsIdec(plcType))
            {
                PanelModbusSlave.Visibility = Visibility.Collapsed;
                TxtAddressHint.Text = "IDEC Examples: I0, Q0, M0, D0, D100, T0, C0, R0";
            }
            else if (PlcConnectionTypeHelper.IsKeyence(plcType))
            {
                PanelModbusSlave.Visibility = Visibility.Collapsed;
                TxtAddressHint.Text = "Keyence Examples: R0, MR0, LR0, B0, DM0, DM100, EM0, W0";
            }
            else
            {
                PanelModbusSlave.Visibility = Visibility.Collapsed;
                TxtAddressHint.Text = "Omron Examples: 0.00, 100.01, D100, W0.00, H10";
            }

            SelectTagGroupInCombo(TagItem.TagGroupId);
            TxtTagName.Text = TagItem.TagName;
            TxtAddress.Text = TagItem.Address;
            CmbDataType.SelectedItem = TagItem.DataType.ToString();
            if (CmbDataType.SelectedIndex < 0)
            {
                CmbDataType.SelectedIndex = 0;
            }

            SelectByteOrderInCombo(TagItem.ByteOrder);
            SelectStringFormatInCombo(TagItem.StringFormat);
            if (TagItem.AllowWrite)
            {
                CmbAccessMode.SelectedIndex = 0;
            }
            else
            {
                CmbAccessMode.SelectedIndex = 1;
            }
            TxtStringLength.Text = TagItem.StringLength.ToString();
            TxtPollingMs.Text = TagItem.PollingMs.ToString();
            TxtDescription.Text = TagItem.Description;
            ChkActive.IsChecked = TagItem.IsActive;

            UpdateDynamicTypeOptions();
        }

        private void SelectByteOrderInCombo(EndianFormat byteOrder)
        {
            string targetTag = byteOrder.ToString();
            for (int i = 0; i < CmbByteOrder.Items.Count; i++)
            {
                ComboBoxItem item = CmbByteOrder.Items[i] as ComboBoxItem;
                if (item != null && string.Equals(Convert.ToString(item.Tag), targetTag, StringComparison.OrdinalIgnoreCase))
                {
                    CmbByteOrder.SelectedIndex = i;
                    return;
                }
            }
            CmbByteOrder.SelectedIndex = 0; // Default: ABCD
        }

        private void SelectTagGroupInCombo(int tagGroupId)
        {
            for (int i = 0; i < CmbTagGroup.Items.Count; i++)
            {
                TagGroupConfig grp = CmbTagGroup.Items[i] as TagGroupConfig;
                if (grp != null && grp.Id == tagGroupId)
                {
                    CmbTagGroup.SelectedIndex = i;
                    return;
                }
            }

            if (CmbTagGroup.Items.Count > 0)
            {
                CmbTagGroup.SelectedIndex = 0;
            }
        }

        private void SelectStringFormatInCombo(StringDataFormat format)
        {
            string targetTag = format.ToString();
            for (int i = 0; i < CmbStringFormat.Items.Count; i++)
            {
                ComboBoxItem item = CmbStringFormat.Items[i] as ComboBoxItem;
                if (item != null && string.Equals(Convert.ToString(item.Tag), targetTag, StringComparison.OrdinalIgnoreCase))
                {
                    CmbStringFormat.SelectedIndex = i;
                    return;
                }
            }
            CmbStringFormat.SelectedIndex = 1; // Default: 1 Register = 2 Character (Non Swap)
        }

        private void CmbDataType_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateDynamicTypeOptions();
        }

        private void UpdateDynamicTypeOptions()
        {
            if (PanelStringOptions == null || PanelByteOrder == null)
            {
                return;
            }

            string selectedDt = Convert.ToString(CmbDataType.SelectedItem) ?? string.Empty;

            if (string.Equals(selectedDt, "String", StringComparison.OrdinalIgnoreCase))
            {
                PanelStringOptions.Visibility = Visibility.Visible;
            }
            else
            {
                PanelStringOptions.Visibility = Visibility.Collapsed;
            }

            bool needsByteOrder =
                string.Equals(selectedDt, "Int32", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(selectedDt, "UInt32", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(selectedDt, "Float", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(selectedDt, "Double", StringComparison.OrdinalIgnoreCase);

            if (needsByteOrder)
            {
                PanelByteOrder.Visibility = Visibility.Visible;
            }
            else
            {
                PanelByteOrder.Visibility = Visibility.Collapsed;
            }
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            string tagName = TxtTagName.Text.Trim();
            string address = TxtAddress.Text.Trim();

            if (string.IsNullOrWhiteSpace(tagName))
            {
                ModernMessageBox.Show("Tag Name cannot be empty.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtTagName.Focus();
                return;
            }

            if (string.IsNullOrWhiteSpace(address))
            {
                ModernMessageBox.Show("PLC Address cannot be empty.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtAddress.Focus();
                return;
            }

            if (_isDuplicateTagName != null && _isDuplicateTagName(tagName, TagItem.Id))
            {
                ModernMessageBox.Show("Tag Name '" + tagName + "' already exists in this PLC.", "Duplicate Tag", MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtTagName.Focus();
                return;
            }

            int pollingMs;
            if (!int.TryParse(TxtPollingMs.Text.Trim(), out pollingMs) || pollingMs < 20 || pollingMs > 60000)
            {
                ModernMessageBox.Show("Polling (ms) must be a number between 20 and 60000.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtPollingMs.Focus();
                return;
            }

            string dtStr = Convert.ToString(CmbDataType.SelectedItem) ?? "Bool";
            OpcDataType parsedDt;
            if (!Enum.TryParse(dtStr, true, out parsedDt))
            {
                parsedDt = OpcDataType.Bool;
            }

            if (parsedDt == OpcDataType.Int32 ||
                parsedDt == OpcDataType.UInt32 ||
                parsedDt == OpcDataType.Float ||
                parsedDt == OpcDataType.Double)
            {
                ComboBoxItem boItem = CmbByteOrder.SelectedItem as ComboBoxItem;
                string boTag = "ABCD";
                if (boItem != null && boItem.Tag != null)
                {
                    boTag = Convert.ToString(boItem.Tag);
                }

                EndianFormat parsedBo;
                if (Enum.TryParse(boTag, true, out parsedBo))
                {
                    TagItem.ByteOrder = parsedBo;
                }
                else
                {
                    TagItem.ByteOrder = EndianFormat.ABCD;
                }
            }

            if (parsedDt == OpcDataType.String)
            {
                int strLen;
                if (!int.TryParse(TxtStringLength.Text.Trim(), out strLen) || strLen < 1 || strLen > 255)
                {
                    ModernMessageBox.Show("String Length must be a number between 1 and 255.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtStringLength.Focus();
                    return;
                }

                ComboBoxItem sfItem = CmbStringFormat.SelectedItem as ComboBoxItem;
                string sfTag = "OneRegisterIs2CharacterNonSwap";
                if (sfItem != null && sfItem.Tag != null)
                {
                    sfTag = Convert.ToString(sfItem.Tag);
                }

                StringDataFormat parsedSf;
                if (Enum.TryParse(sfTag, true, out parsedSf))
                {
                    TagItem.StringFormat = parsedSf;
                }
                else
                {
                    TagItem.StringFormat = StringDataFormat.OneRegisterIs2CharacterNonSwap;
                }

                TagItem.StringLength = (ushort)strLen;
            }

            if (_isModbusPlc)
            {
                byte slaveId;
                if (!byte.TryParse(TxtSlaveId.Text.Trim(), out slaveId) || slaveId < 1 || slaveId > 247)
                {
                    ModernMessageBox.Show("Slave ID must be a number between 1 and 247.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                    TxtSlaveId.Focus();
                    return;
                }
                TagItem.SlaveId = slaveId;
            }

            TagGroupConfig selectedGroup = CmbTagGroup.SelectedItem as TagGroupConfig;
            if (selectedGroup != null)
            {
                TagItem.TagGroupId = selectedGroup.Id;
                TagItem.TagGroupName = selectedGroup.Name;
            }

            TagItem.TagName = tagName;
            TagItem.Address = address;
            TagItem.DataType = parsedDt;
            TagItem.PollingMs = pollingMs;
            TagItem.Description = TxtDescription.Text.Trim();
            TagItem.IsActive = (ChkActive.IsChecked == true);

            ComboBoxItem accessItem = CmbAccessMode.SelectedItem as ComboBoxItem;
            if (accessItem != null && string.Equals(Convert.ToString(accessItem.Tag), "False", StringComparison.OrdinalIgnoreCase))
            {
                TagItem.AllowWrite = false;
            }
            else
            {
                TagItem.AllowWrite = true;
            }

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

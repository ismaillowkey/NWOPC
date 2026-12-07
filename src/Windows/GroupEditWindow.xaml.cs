using System;
using System.Windows;

namespace NWOPC.Windows
{
    public partial class GroupEditWindow : Window
    {
        private readonly Func<string, int, bool> _isDuplicateName;
        private readonly int _excludeGroupId;

        public string GroupName { get; private set; }

        public GroupEditWindow(string existingName, int excludeGroupId, Func<string, int, bool> isDuplicateName)
        {
            InitializeComponent();
            _isDuplicateName = isDuplicateName;
            _excludeGroupId = excludeGroupId;

            if (!string.IsNullOrWhiteSpace(existingName))
            {
                Title = "Rename Group";
                TxtHeader.Text = "Rename PLC Group";
                TxtGroupName.Text = existingName;
            }
            else
            {
                Title = "Add Group";
                TxtHeader.Text = "Add PLC Group";
            }

            Loaded += (s, e) =>
            {
                TxtGroupName.Focus();
                TxtGroupName.SelectAll();
            };
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            string name = TxtGroupName.Text.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                ModernMessageBox.Show("Group Name cannot be empty.", "Validation", MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtGroupName.Focus();
                return;
            }

            if (_isDuplicateName != null && _isDuplicateName(name, _excludeGroupId))
            {
                ModernMessageBox.Show("Group Name '" + name + "' already exists.", "Duplicate Group Name", MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtGroupName.Focus();
                return;
            }

            GroupName = name;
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

using System;
using System.Windows;
using System.Windows.Media;
using NWOPC.Services;

namespace NWOPC.Windows
{
    public partial class ExecutionModeWindow : Window
    {
        public bool SelectedWindowsServiceMode { get; private set; }

        public ExecutionModeWindow(bool currentIsServiceMode)
        {
            InitializeComponent();
            SelectedWindowsServiceMode = currentIsServiceMode;

            if (currentIsServiceMode)
            {
                RbWindowsService.IsChecked = true;
            }
            else
            {
                RbStandalone.IsChecked = true;
            }

            RefreshStatus();
        }

        private void RefreshStatus()
        {
            string status = WindowsServiceController.GetServiceStatusText();
            TxtSvcStatus.Text = NwOpcIpcConstants.WindowsServiceName + ": " + status;

            if (string.Equals(status, "Running", StringComparison.OrdinalIgnoreCase))
            {
                DotSvcStatus.Fill = new SolidColorBrush(Color.FromRgb(22, 163, 74));
                BtnStopService.Visibility = Visibility.Visible;
            }
            else if (string.Equals(status, "Stopped", StringComparison.OrdinalIgnoreCase))
            {
                DotSvcStatus.Fill = new SolidColorBrush(Color.FromRgb(217, 119, 6));
                BtnStopService.Visibility = Visibility.Collapsed;
            }
            else
            {
                DotSvcStatus.Fill = new SolidColorBrush(Color.FromRgb(148, 163, 184));
                BtnStopService.Visibility = Visibility.Collapsed;
            }
        }

        private void BtnStopService_Click(object sender, RoutedEventArgs e)
        {
            string exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
            string err;
            if (!WindowsServiceController.StopServiceOnly(exePath, out err))
            {
                ModernMessageBox.Show("Failed to stop Windows Service:\n\n" + err, "Stop Service", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            RefreshStatus();
        }

        private void BtnRefresh_Click(object sender, RoutedEventArgs e)
        {
            RefreshStatus();
        }

        private void BtnApply_Click(object sender, RoutedEventArgs e)
        {
            SelectedWindowsServiceMode = (RbWindowsService.IsChecked == true);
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

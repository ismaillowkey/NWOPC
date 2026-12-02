using System.Windows;

namespace NWOPC.Windows
{
    public partial class AboutWindow : Window
    {
        public AboutWindow()
        {
            InitializeComponent();
            TxtVersion.Text = "Version " + AppVersionInfo.VersionString;
        }

        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}

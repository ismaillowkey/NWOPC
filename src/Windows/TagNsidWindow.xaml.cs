using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;

namespace NWOPC.Windows
{
    public partial class TagNsidWindow : Window
    {
        private readonly string _nodeIdText;

        public TagNsidWindow(string tagName, string address, string nodeIdText)
        {
            InitializeComponent();
            _nodeIdText = nodeIdText ?? string.Empty;

            TxtTagSubtitle.Text = tagName + "  •  Address: " + address;
            TxtNodeId.Text = _nodeIdText;
        }

        private void BtnCopy_Click(object sender, RoutedEventArgs e)
        {
            bool copied = TryCopyTextToClipboard(_nodeIdText);
            if (copied)
            {
                TxtCopyStatus.Text = "Copied to clipboard: " + _nodeIdText;
                TxtCopyStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#15803D"));
            }
            else
            {
                // Fallback: seleksi teks di TextBox agar user tetap bisa tekan Ctrl+C
                TxtNodeId.Focus();
                TxtNodeId.SelectAll();
                TxtCopyStatus.Text = "Clipboard is busy by another app. Press Ctrl+C to copy.";
                TxtCopyStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#B45309"));
            }
        }

        private static bool TryCopyTextToClipboard(string text)
        {
            // Retry beberapa kali karena Windows Clipboard bisa sedang dikunci sesaat oleh aplikasi lain (RDP, Snipping Tool, dll)
            for (int attempt = 0; attempt < 10; attempt++)
            {
                try
                {
                    System.Windows.Forms.Clipboard.SetDataObject(text, true, 5, 40);
                    return true;
                }
                catch (ExternalException)
                {
                    Thread.Sleep(50);
                }
                catch
                {
                    break;
                }
            }

            try
            {
                Clipboard.SetDataObject(text, false);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}

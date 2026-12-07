using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace NWOPC.Windows
{
    public partial class ModernMessageBox : Window
    {
        private MessageBoxButton _buttonMode;

        public MessageBoxResult Result { get; private set; }

        public ModernMessageBox()
        {
            InitializeComponent();
            Result = MessageBoxResult.None;
        }

        public static MessageBoxResult Show(string messageBoxText)
        {
            return Show(null, messageBoxText, "NWOPC", MessageBoxButton.OK, MessageBoxImage.None);
        }

        public static MessageBoxResult Show(string messageBoxText, string caption)
        {
            return Show(null, messageBoxText, caption, MessageBoxButton.OK, MessageBoxImage.None);
        }

        public static MessageBoxResult Show(string messageBoxText, string caption, MessageBoxButton button)
        {
            return Show(null, messageBoxText, caption, button, MessageBoxImage.None);
        }

        public static MessageBoxResult Show(string messageBoxText, string caption, MessageBoxButton button, MessageBoxImage icon)
        {
            return Show(null, messageBoxText, caption, button, icon);
        }

        public static MessageBoxResult Show(Window owner, string messageBoxText, string caption, MessageBoxButton button, MessageBoxImage icon)
        {
            if (Application.Current == null || Application.Current.Dispatcher.HasShutdownStarted)
            {
                return MessageBox.Show(messageBoxText, caption, button, icon);
            }

            if (!Application.Current.Dispatcher.CheckAccess())
            {
                return Application.Current.Dispatcher.Invoke(() => ShowInternal(owner, messageBoxText, caption, button, icon));
            }

            return ShowInternal(owner, messageBoxText, caption, button, icon);
        }

        private static MessageBoxResult ShowInternal(Window owner, string messageBoxText, string caption, MessageBoxButton button, MessageBoxImage icon)
        {
            ModernMessageBox dialog = new ModernMessageBox();
            dialog.Configure(messageBoxText, caption, button, icon);

            Window resolvedOwner = ResolveVisibleOwner(owner);
            if (resolvedOwner != null && resolvedOwner != dialog)
            {
                dialog.Owner = resolvedOwner;
                dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                dialog.Topmost = true;
            }

            dialog.ShowDialog();
            return dialog.Result;
        }

        private static Window ResolveVisibleOwner(Window requestedOwner)
        {
            if (requestedOwner != null && requestedOwner.IsVisible)
            {
                return requestedOwner;
            }

            if (Application.Current == null)
            {
                return null;
            }

            foreach (Window win in Application.Current.Windows)
            {
                if (win != null && win.IsVisible && win.IsActive && !(win is ModernMessageBox))
                {
                    return win;
                }
            }

            foreach (Window win in Application.Current.Windows)
            {
                if (win != null && win.IsVisible && !(win is ModernMessageBox))
                {
                    return win;
                }
            }

            return null;
        }

        private void Configure(string messageBoxText, string caption, MessageBoxButton button, MessageBoxImage icon)
        {
            _buttonMode = button;

            if (string.IsNullOrWhiteSpace(caption))
            {
                TxtTitle.Text = "NWOPC";
            }
            else
            {
                TxtTitle.Text = caption;
            }

            TxtMessage.Text = messageBoxText ?? string.Empty;

            ConfigureIcon(icon);
            ConfigureButtons(button);
        }

        private void ConfigureIcon(MessageBoxImage icon)
        {
            if (icon == MessageBoxImage.None)
            {
                IconBadge.Visibility = Visibility.Collapsed;
                return;
            }

            IconBadge.Visibility = Visibility.Visible;

            if (icon == MessageBoxImage.Error || icon == MessageBoxImage.Hand || icon == MessageBoxImage.Stop)
            {
                IconBadge.Background = new SolidColorBrush(Color.FromRgb(0xFE, 0xE2, 0xE2));
                IconPath.Stroke = new SolidColorBrush(Color.FromRgb(0xDC, 0x26, 0x26));
                IconPath.Data = Geometry.Parse("M 4,4 L 14,14 M 14,4 L 4,14");
            }
            else if (icon == MessageBoxImage.Warning || icon == MessageBoxImage.Exclamation)
            {
                IconBadge.Background = new SolidColorBrush(Color.FromRgb(0xFE, 0xF3, 0xC7));
                IconPath.Stroke = new SolidColorBrush(Color.FromRgb(0xD9, 0x77, 0x06));
                IconPath.Data = Geometry.Parse("M 9,2 L 17,16 L 1,16 Z M 9,7.5 L 9,11.5 M 9,13.8 L 9,14.1");
            }
            else if (icon == MessageBoxImage.Question)
            {
                IconBadge.Background = new SolidColorBrush(Color.FromRgb(0xEF, 0xF6, 0xFF));
                IconPath.Stroke = new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xEB));
                IconPath.Data = Geometry.Parse("M 6.5,6.5 C 6.5,4.8 7.8,3.5 9.5,3.5 C 11.2,3.5 12.5,4.7 12.5,6.2 C 12.5,7.8 10.2,8.4 9.5,9.8 L 9.5,11 M 9.5,13.8 L 9.5,14.1");
            }
            else
            {
                // Information / Asterisk
                IconBadge.Background = new SolidColorBrush(Color.FromRgb(0xEF, 0xF6, 0xFF));
                IconPath.Stroke = new SolidColorBrush(Color.FromRgb(0x25, 0x63, 0xEB));
                IconPath.Data = Geometry.Parse("M 9,3.5 L 9,3.8 M 9,7 L 9,14.5");
            }
        }

        private void ConfigureButtons(MessageBoxButton button)
        {
            BtnOk.Visibility = Visibility.Collapsed;
            BtnCancel.Visibility = Visibility.Collapsed;
            BtnYes.Visibility = Visibility.Collapsed;
            BtnNo.Visibility = Visibility.Collapsed;

            if (button == MessageBoxButton.OK)
            {
                BtnOk.Visibility = Visibility.Visible;
                BtnOk.IsDefault = true;
                BtnOk.IsCancel = true;
                Result = MessageBoxResult.OK;
            }
            else if (button == MessageBoxButton.OKCancel)
            {
                BtnCancel.Visibility = Visibility.Visible;
                BtnCancel.IsCancel = true;

                BtnOk.Visibility = Visibility.Visible;
                BtnOk.IsDefault = true;

                Result = MessageBoxResult.Cancel;
            }
            else if (button == MessageBoxButton.YesNo)
            {
                BtnNo.Visibility = Visibility.Visible;
                BtnNo.IsCancel = true;

                BtnYes.Visibility = Visibility.Visible;
                BtnYes.IsDefault = true;

                Result = MessageBoxResult.No;
            }
            else if (button == MessageBoxButton.YesNoCancel)
            {
                BtnCancel.Visibility = Visibility.Visible;
                BtnCancel.IsCancel = true;

                BtnNo.Visibility = Visibility.Visible;

                BtnYes.Visibility = Visibility.Visible;
                BtnYes.IsDefault = true;

                Result = MessageBoxResult.Cancel;
            }
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                DragMove();
            }
        }

        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            Result = MessageBoxResult.OK;
            Close();
        }

        private void BtnYes_Click(object sender, RoutedEventArgs e)
        {
            Result = MessageBoxResult.Yes;
            Close();
        }

        private void BtnNo_Click(object sender, RoutedEventArgs e)
        {
            Result = MessageBoxResult.No;
            Close();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            Result = MessageBoxResult.Cancel;
            Close();
        }

        private void BtnCloseX_Click(object sender, RoutedEventArgs e)
        {
            CloseWithDefaultCancelResult();
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                CloseWithDefaultCancelResult();
            }
        }

        private void CloseWithDefaultCancelResult()
        {
            if (_buttonMode == MessageBoxButton.OK)
            {
                Result = MessageBoxResult.OK;
            }
            else if (_buttonMode == MessageBoxButton.YesNo)
            {
                Result = MessageBoxResult.No;
            }
            else
            {
                Result = MessageBoxResult.Cancel;
            }

            Close();
        }
    }
}

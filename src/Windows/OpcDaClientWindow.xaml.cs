using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NWOPC.OpcDa;

namespace NWOPC.Windows
{
    public sealed class OpcDaBrowseNodeVm
    {
        public string Name { get; private set; }
        public string ItemId { get; private set; }
        public bool IsBranch { get; private set; }
        public ObservableCollection<OpcDaBrowseNodeVm> Children { get; } = new ObservableCollection<OpcDaBrowseNodeVm>();

        public string IconText
        {
            get
            {
                if (IsBranch)
                {
                    return "\ud83d\udcc1";
                }
                return "\ud83c\udff7\ufe0f";
            }
        }

        public FontWeight LabelWeight
        {
            get
            {
                if (IsBranch)
                {
                    return FontWeights.SemiBold;
                }
                return FontWeights.Normal;
            }
        }

        public Brush LabelColor
        {
            get
            {
                if (IsBranch)
                {
                    return new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1E293B"));
                }
                return new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1D4ED8"));
            }
        }

        public OpcDaBrowseNodeVm(string name, string itemId, bool isBranch)
        {
            Name = name;
            ItemId = itemId;
            IsBranch = isBranch;
        }
    }

    public sealed class OpcDaWatchRowVm : INotifyPropertyChanged
    {
        private static readonly Brush GreenBg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#DCFCE7"));
        private static readonly Brush GreenFg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#15803D"));
        private static readonly Brush GreenDot = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#16A34A"));

        private static readonly Brush AmberBg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FEF3C7"));
        private static readonly Brush AmberFg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#B45309"));
        private static readonly Brush AmberDot = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#D97706"));

        private static readonly Brush RedBg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#FEE2E2"));
        private static readonly Brush RedFg = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#B91C1C"));
        private static readonly Brush RedDot = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#EF4444"));

        private string _valueText = "-";
        private string _qualityText = "Bad";
        private Brush _qualityBg = RedBg;
        private Brush _qualityFg = RedFg;
        private Brush _qualityDot = RedDot;
        private string _timestampText = "-";

        public OpcDaClientItem Model { get; private set; }
        public string ItemId => Model.ItemId;
        public string DataTypeText => OpcDaClientEngine.FormatVariantTypeName(Model.CanonicalDataType);

        public string ValueText
        {
            get { return _valueText; }
            private set { _valueText = value; OnPropertyChanged(); }
        }

        public string QualityText
        {
            get { return _qualityText; }
            private set { _qualityText = value; OnPropertyChanged(); }
        }

        public Brush QualityBg
        {
            get { return _qualityBg; }
            private set { _qualityBg = value; OnPropertyChanged(); }
        }

        public Brush QualityFg
        {
            get { return _qualityFg; }
            private set { _qualityFg = value; OnPropertyChanged(); }
        }

        public Brush QualityDot
        {
            get { return _qualityDot; }
            private set { _qualityDot = value; OnPropertyChanged(); }
        }

        public string TimestampText
        {
            get { return _timestampText; }
            private set { _timestampText = value; OnPropertyChanged(); }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public OpcDaWatchRowVm(OpcDaClientItem model)
        {
            Model = model;
        }

        public void RefreshFromModel()
        {
            if (Model.LastValue == null)
            {
                ValueText = string.Empty;
            }
            else if (Model.LastValue is IFormattable formattable)
            {
                ValueText = formattable.ToString(null, CultureInfo.InvariantCulture);
            }
            else
            {
                ValueText = Convert.ToString(Model.LastValue);
            }

            string qText = OpcDaClientEngine.FormatQualityText(Model.LastQuality);
            QualityText = qText;
            if (string.Equals(qText, "Good", StringComparison.OrdinalIgnoreCase))
            {
                QualityBg = GreenBg;
                QualityFg = GreenFg;
                QualityDot = GreenDot;
            }
            else if (string.Equals(qText, "Uncertain", StringComparison.OrdinalIgnoreCase))
            {
                QualityBg = AmberBg;
                QualityFg = AmberFg;
                QualityDot = AmberDot;
            }
            else
            {
                QualityBg = RedBg;
                QualityFg = RedFg;
                QualityDot = RedDot;
            }

            if (Model.LastTimestamp != DateTime.MinValue)
            {
                TimestampText = Model.LastTimestamp.ToString("HH:mm:ss.fff");
            }
            else
            {
                TimestampText = "-";
            }
        }

        private void OnPropertyChanged([CallerMemberName] string propName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
        }
    }

    public partial class OpcDaClientWindow : Window
    {
        private readonly OpcDaClientEngine _client = new OpcDaClientEngine();
        private readonly ObservableCollection<OpcDaBrowseNodeVm> _browseRoots = new ObservableCollection<OpcDaBrowseNodeVm>();
        private readonly ObservableCollection<OpcDaWatchRowVm> _watchRows = new ObservableCollection<OpcDaWatchRowVm>();
        private readonly ObservableCollection<ClientEventLogRowVm> _eventLogs = new ObservableCollection<ClientEventLogRowVm>();
        private readonly DispatcherTimer _pollTimer;

        private CancellationTokenSource _operationCts;
        private bool _isBusy = false;
        private bool _isPolling = false;
        private bool _isClosing = false;

        public OpcDaClientWindow()
        {
            InitializeComponent();
            Title = "NWOPC v" + AppVersionInfo.VersionString + " — OPC DA Classic Client";
            TrvBrowse.ItemsSource = _browseRoots;
            DgWatch.ItemsSource = _watchRows;
            DgEventLog.ItemsSource = _eventLogs;

            _pollTimer = new DispatcherTimer();
            _pollTimer.Interval = TimeSpan.FromMilliseconds(500);
            _pollTimer.Tick += PollTimer_Tick;

            Loaded += OpcDaClientWindow_Loaded;
            AppendEventLog("OPC DA Classic Client ready.", false);
        }

        private void AppendEventLog(string message, bool isError)
        {
            ClientEventLogRowVm row = new ClientEventLogRowVm(message, isError);
            _eventLogs.Add(row);
            if (_eventLogs.Count > 300)
            {
                _eventLogs.RemoveAt(0);
            }
            DgEventLog.ScrollIntoView(row);
        }

        private void BtnClearLog_Click(object sender, RoutedEventArgs e)
        {
            _eventLogs.Clear();
        }

        private async void OpcDaClientWindow_Loaded(object sender, RoutedEventArgs e)
        {
            await LoadLocalServersAsync();
        }

        private void ShowProgressOverlay(string title, string detail, bool allowCancel)
        {
            _isBusy = true;
            TxtProgressTitle.Text = title;
            TxtProgressDetail.Text = detail;
            if (allowCancel)
            {
                BtnCancelProgress.Visibility = Visibility.Visible;
                BtnCancelProgress.IsEnabled = true;
            }
            else
            {
                BtnCancelProgress.Visibility = Visibility.Collapsed;
            }
            OverlayProgress.Visibility = Visibility.Visible;
        }

        private void HideProgressOverlay()
        {
            OverlayProgress.Visibility = Visibility.Collapsed;
            _isBusy = false;
            if (_operationCts != null)
            {
                _operationCts.Dispose();
                _operationCts = null;
            }
        }

        private void BtnCancelProgress_Click(object sender, RoutedEventArgs e)
        {
            if (_operationCts != null && !_operationCts.IsCancellationRequested)
            {
                BtnCancelProgress.IsEnabled = false;
                TxtProgressDetail.Text = "Cancelling operation...";
                _operationCts.Cancel();
            }
        }

        private async Task LoadLocalServersAsync()
        {
            if (_isBusy)
            {
                return;
            }

            string previousText = CmbServers.Text;
            ShowProgressOverlay("Scanning OPC DA Servers...", "Searching local Windows Registry for registered OPC DA servers.", false);
            try
            {
                List<OpcDaServerInfo> servers = await Task.Run(() => OpcDaClientEngine.DiscoverLocalServers());
                if (_isClosing)
                {
                    return;
                }

                CmbServers.Items.Clear();
                int nwOpcIndex = -1;
                for (int i = 0; i < servers.Count; i++)
                {
                    CmbServers.Items.Add(servers[i].ProgId);
                    if (string.Equals(servers[i].ProgId, "NWOPC.DAServer", StringComparison.OrdinalIgnoreCase))
                    {
                        nwOpcIndex = i;
                    }
                }

                if (!string.IsNullOrWhiteSpace(previousText))
                {
                    CmbServers.Text = previousText;
                }
                else if (nwOpcIndex >= 0)
                {
                    CmbServers.SelectedIndex = nwOpcIndex;
                }
                else if (CmbServers.Items.Count > 0)
                {
                    CmbServers.SelectedIndex = 0;
                }
                else
                {
                    CmbServers.Text = "NWOPC.DAServer";
                }

                TxtStatusMessage.Text = "Found " + servers.Count + " local OPC DA server(s).";
                AppendEventLog("Scanned local OPC DA servers: found " + servers.Count + ".", false);
            }
            finally
            {
                HideProgressOverlay();
            }
        }

        private async void BtnRefreshServers_Click(object sender, RoutedEventArgs e)
        {
            await LoadLocalServersAsync();
        }

        private async void BtnConnectToggle_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy)
            {
                return;
            }

            if (_client.IsConnected)
            {
                await DisconnectFromServerAsync();
            }
            else
            {
                await ConnectToServerAsync();
            }
        }

        private async Task ConnectToServerAsync()
        {
            string progId = (CmbServers.Text ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(progId))
            {
                ModernMessageBox.Show(this, "Please select or type an OPC DA Server ProgID.", "Connect", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            _operationCts = new CancellationTokenSource();
            CancellationToken token = _operationCts.Token;
            ShowProgressOverlay("Connecting to OPC DA Server...", "Connecting to '" + progId + "' (timeout 12s). Click Cancel to abort.", true);

            bool connected = false;
            try
            {
                Task<Tuple<bool, string>> connectTask = Task.Run(() =>
                {
                    string error;
                    bool ok = _client.Connect(progId, out error);
                    return Tuple.Create(ok, error);
                });

                Task timeoutTask = Task.Delay(TimeSpan.FromSeconds(12), token);
                string connectError;
                if (await Task.WhenAny(connectTask, timeoutTask) != connectTask)
                {
                    if (!token.IsCancellationRequested)
                    {
                        connectError = "Connection timed out after 12 seconds. The target OPC DA server did not respond.";
                    }
                    else
                    {
                        connectError = "Connection cancelled by user.";
                    }

                    _ = connectTask.ContinueWith(t =>
                    {
                        if (t.Status == TaskStatus.RanToCompletion && t.Result != null && t.Result.Item1)
                        {
                            _client.Disconnect();
                        }
                    });
                }
                else
                {
                    Tuple<bool, string> res = await connectTask;
                    connected = res.Item1;
                    connectError = res.Item2;
                }

                if (_isClosing)
                {
                    return;
                }

                if (!connected)
                {
                    HideProgressOverlay();
                    TxtStatusMessage.Text = "Connection failed: " + connectError;
                    AppendEventLog("Connection to '" + progId + "' failed: " + connectError, true);
                    ModernMessageBox.Show(this, "Failed to connect to '" + progId + "'.\n\n" + connectError, "OPC DA Connect Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                AppendEventLog("Connected to OPC DA server: " + progId, false);
                UpdateConnectionUiState(true);
                TxtProgressTitle.Text = "Browsing Address Space...";
                TxtProgressDetail.Text = "Reading folders and tags from '" + progId + "'...";
                await BrowseServerAddressSpaceCoreAsync(token);

                if (!_isClosing && _client.IsConnected)
                {
                    _pollTimer.Start();
                }
            }
            finally
            {
                HideProgressOverlay();
            }
        }

        private async Task DisconnectFromServerAsync()
        {
            _pollTimer.Stop();
            ShowProgressOverlay("Disconnecting...", "Closing OPC DA server session cleanly.", false);
            try
            {
                await Task.Run(() =>
                {
                    _client.Disconnect();
                });
                _watchRows.Clear();
                _browseRoots.Clear();
                UpdateWatchCount();
                UpdateConnectionUiState(false);
                TxtStatusMessage.Text = "Disconnected.";
                AppendEventLog("Disconnected from OPC DA server.", false);
            }
            finally
            {
                HideProgressOverlay();
            }
        }

        private void UpdateConnectionUiState(bool connected)
        {
            if (connected)
            {
                BtnConnectToggle.Content = "Disconnect";
                CmbServers.IsEnabled = false;
                BtnRefreshServers.IsEnabled = false;
                BtnRebrowse.IsEnabled = true;
                BtnAddSelected.IsEnabled = true;
                BtnAddManual.IsEnabled = true;
                BadgeConnStatus.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#DCFCE7"));
                DotConnStatus.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#16A34A"));
                TxtConnStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#15803D"));
                TxtConnStatus.Text = "Connected";
            }
            else
            {
                BtnConnectToggle.Content = "Connect";
                CmbServers.IsEnabled = true;
                BtnRefreshServers.IsEnabled = true;
                BtnRebrowse.IsEnabled = false;
                BtnAddSelected.IsEnabled = false;
                BtnAddManual.IsEnabled = false;
                BadgeConnStatus.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F1F5F9"));
                DotConnStatus.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#94A3B8"));
                TxtConnStatus.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#64748B"));
                TxtConnStatus.Text = "Disconnected";
            }
        }

        private async Task BrowseServerAddressSpaceCoreAsync(CancellationToken token)
        {
            _browseRoots.Clear();
            Task<Tuple<List<OpcDaBrowseNode>, string>> browseTask = Task.Run(() =>
            {
                string error;
                List<OpcDaBrowseNode> nodes = _client.BrowseAddressSpace(out error);
                return Tuple.Create(nodes, error);
            });

            Task timeoutTask = Task.Delay(TimeSpan.FromSeconds(15), token);
            if (await Task.WhenAny(browseTask, timeoutTask) != browseTask)
            {
                if (token.IsCancellationRequested)
                {
                    TxtStatusMessage.Text = "Browse cancelled by user.";
                }
                else
                {
                    TxtStatusMessage.Text = "Browse timed out after 15 seconds. You can still add Item IDs manually.";
                }
                return;
            }

            Tuple<List<OpcDaBrowseNode>, string> res = await browseTask;
            if (_isClosing)
            {
                return;
            }

            List<OpcDaBrowseNode> rootNodes = res.Item1;
            string browseErr = res.Item2;
            int leafCount = 0;
            for (int i = 0; i < rootNodes.Count; i++)
            {
                OpcDaBrowseNodeVm vm = BuildBrowseVm(rootNodes[i], ref leafCount);
                _browseRoots.Add(vm);
            }

            if (!string.IsNullOrEmpty(browseErr))
            {
                TxtStatusMessage.Text = "Browse notice: " + browseErr;
                AppendEventLog("Browse notice: " + browseErr, true);
                return;
            }

            TxtStatusMessage.Text = "Connected to " + _client.ConnectedProgId + " — " + leafCount + " tag(s) discovered.";
            AppendEventLog("Browsed address space: " + leafCount + " tag(s) discovered.", false);
        }

        private static OpcDaBrowseNodeVm BuildBrowseVm(OpcDaBrowseNode node, ref int leafCount)
        {
            OpcDaBrowseNodeVm vm = new OpcDaBrowseNodeVm(node.Name, node.ItemId, node.IsBranch);
            if (!node.IsBranch)
            {
                leafCount++;
            }

            for (int i = 0; i < node.Children.Count; i++)
            {
                vm.Children.Add(BuildBrowseVm(node.Children[i], ref leafCount));
            }
            return vm;
        }

        private async void BtnRebrowse_Click(object sender, RoutedEventArgs e)
        {
            if (!_client.IsConnected || _isBusy)
            {
                return;
            }

            _operationCts = new CancellationTokenSource();
            ShowProgressOverlay("Browsing Address Space...", "Refreshing folders and tags from '" + _client.ConnectedProgId + "'...", true);
            try
            {
                await BrowseServerAddressSpaceCoreAsync(_operationCts.Token);
            }
            finally
            {
                HideProgressOverlay();
            }
        }

        private void BtnAddSelected_Click(object sender, RoutedEventArgs e)
        {
            OpcDaBrowseNodeVm node = TrvBrowse.SelectedItem as OpcDaBrowseNodeVm;
            if (node != null)
            {
                if (node.IsBranch)
                {
                    AddAllLeavesUnderBranch(node);
                }
                else
                {
                    AddItemToWatch(node.ItemId);
                }
            }
        }

        private void TrvBrowse_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            OpcDaBrowseNodeVm node = TrvBrowse.SelectedItem as OpcDaBrowseNodeVm;
            if (node != null && !node.IsBranch)
            {
                AddItemToWatch(node.ItemId);
            }
        }

        private void BtnAddManual_Click(object sender, RoutedEventArgs e)
        {
            string itemId = (TxtManualItemId.Text ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(itemId))
            {
                AddItemToWatch(itemId);
                TxtManualItemId.Clear();
            }
        }

        private void AddAllLeavesUnderBranch(OpcDaBrowseNodeVm branch)
        {
            for (int i = 0; i < branch.Children.Count; i++)
            {
                OpcDaBrowseNodeVm child = branch.Children[i];
                if (child.IsBranch)
                {
                    AddAllLeavesUnderBranch(child);
                }
                else
                {
                    AddItemToWatch(child.ItemId);
                }
            }
        }

        private void AddItemToWatch(string itemId)
        {
            if (!_client.IsConnected || string.IsNullOrWhiteSpace(itemId))
            {
                return;
            }

            for (int i = 0; i < _watchRows.Count; i++)
            {
                if (string.Equals(_watchRows[i].ItemId, itemId, StringComparison.OrdinalIgnoreCase))
                {
                    TxtStatusMessage.Text = "Item '" + itemId + "' is already in the Watch Table.";
                    return;
                }
            }

            OpcDaClientItem addedItem;
            string error;
            if (!_client.AddItem(itemId, out addedItem, out error))
            {
                AppendEventLog("Failed to add item '" + itemId + "': " + error, true);
                ModernMessageBox.Show(this, "Unable to add item '" + itemId + "'.\n\n" + error, "Add Item Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            OpcDaWatchRowVm row = new OpcDaWatchRowVm(addedItem);
            _watchRows.Add(row);
            UpdateWatchCount();
            ReadAllWatchRowsOnce();
            TxtStatusMessage.Text = "Added '" + itemId + "' to Watch Table.";
            AppendEventLog("Added item '" + itemId + "' to Watch Table.", false);
        }

        private async void PollTimer_Tick(object sender, EventArgs e)
        {
            await ReadAllWatchRowsOnceAsync();
        }

        private async Task ReadAllWatchRowsOnceAsync()
        {
            if (!_client.IsConnected || _watchRows.Count == 0 || _isPolling || _isBusy || _isClosing)
            {
                return;
            }

            _isPolling = true;
            try
            {
                List<OpcDaWatchRowVm> snapshotRows = new List<OpcDaWatchRowVm>(_watchRows);
                List<OpcDaClientItem> items = new List<OpcDaClientItem>(snapshotRows.Count);
                for (int i = 0; i < snapshotRows.Count; i++)
                {
                    items.Add(snapshotRows[i].Model);
                }

                Tuple<bool, string> res = await Task.Run(() =>
                {
                    string error;
                    bool ok = _client.ReadItems(items, out error);
                    return Tuple.Create(ok, error);
                });

                if (_isClosing)
                {
                    return;
                }

                if (res.Item1)
                {
                    for (int i = 0; i < snapshotRows.Count; i++)
                    {
                        snapshotRows[i].RefreshFromModel();
                    }
                }
                else if (!string.IsNullOrEmpty(res.Item2))
                {
                    TxtStatusMessage.Text = "Read warning: " + res.Item2;
                    AppendEventLog("Read warning: " + res.Item2, true);
                }
            }
            finally
            {
                _isPolling = false;
            }
        }

        private void ReadAllWatchRowsOnce()
        {
            _ = ReadAllWatchRowsOnceAsync();
        }

        private void DgWatchRow_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            DataGridRow row = sender as DataGridRow;
            if (row != null)
            {
                row.IsSelected = true;
                row.Focus();
            }
        }

        private void CtxWatchWrite_Click(object sender, RoutedEventArgs e)
        {
            WriteWatchRow(DgWatch.SelectedItem as OpcDaWatchRowVm);
        }

        private void CtxWatchRemove_Click(object sender, RoutedEventArgs e)
        {
            RemoveWatchRow(DgWatch.SelectedItem as OpcDaWatchRowVm);
        }

        private void BtnWriteRow_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            if (btn == null)
            {
                return;
            }

            WriteWatchRow(btn.DataContext as OpcDaWatchRowVm);
        }

        private void WriteWatchRow(OpcDaWatchRowVm row)
        {
            if (row == null || row.Model == null)
            {
                return;
            }

            string resultValue;
            if (ShowWriteValueDialog(row.ItemId, row.DataTypeText, row.ValueText, out resultValue))
            {
                string error;
                if (!_client.WriteItem(row.Model, resultValue, out error))
                {
                    AppendEventLog("Write failed for '" + row.ItemId + "': " + error, true);
                    ModernMessageBox.Show(this, "Write failed for '" + row.ItemId + "'.\n\n" + error, "Write Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                string okMsg = "Wrote '" + resultValue + "' to " + row.ItemId + ".";
                TxtStatusMessage.Text = okMsg;
                AppendEventLog(okMsg, false);
                ReadAllWatchRowsOnce();
            }
        }

        private bool ShowWriteValueDialog(string itemId, string dataType, string currentValue, out string resultValue)
        {
            resultValue = string.Empty;

            Window dlg = new Window();
            dlg.Title = "Write Value";
            dlg.Width = 520;
            dlg.SizeToContent = SizeToContent.Height;
            dlg.ResizeMode = ResizeMode.NoResize;
            dlg.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            dlg.Owner = this;
            dlg.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F8FAFC"));
            dlg.FontFamily = new FontFamily("Segoe UI");

            StackPanel root = new StackPanel();
            root.Margin = new Thickness(16);

            TextBlock header = new TextBlock();
            header.Text = "Write OPC DA Tag Value";
            header.FontSize = 15;
            header.FontWeight = FontWeights.Bold;
            header.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0F172A"));
            root.Children.Add(header);

            TextBlock subtitle = new TextBlock();
            subtitle.Text = itemId + "  (" + dataType + ")";
            subtitle.FontSize = 12;
            subtitle.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#64748B"));
            subtitle.Margin = new Thickness(0, 4, 0, 12);
            subtitle.TextWrapping = TextWrapping.Wrap;
            root.Children.Add(subtitle);

            bool isBoolType = string.Equals(dataType, "Bool", StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(dataType, "Boolean", StringComparison.OrdinalIgnoreCase);

            TextBox txtVal = null;
            RadioButton rbOn = null;
            RadioButton rbOff = null;

            if (isBoolType)
            {
                string trimmed = (currentValue ?? string.Empty).Trim();
                bool isCurrentlyOn = string.Equals(trimmed, "True", StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(trimmed, "1", StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(trimmed, "ON", StringComparison.OrdinalIgnoreCase);

                Border boolBox = new Border();
                boolBox.Background = Brushes.White;
                boolBox.BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#CBD5E1"));
                boolBox.BorderThickness = new Thickness(1);
                boolBox.CornerRadius = new CornerRadius(6);
                boolBox.Padding = new Thickness(14, 10, 14, 10);
                boolBox.Margin = new Thickness(0, 0, 0, 14);

                StackPanel radioPanel = new StackPanel();
                radioPanel.Orientation = Orientation.Horizontal;

                rbOn = new RadioButton();
                rbOn.Content = "ON";
                rbOn.GroupName = "BoolWriteValue";
                rbOn.FontWeight = FontWeights.SemiBold;
                rbOn.Margin = new Thickness(0, 0, 28, 0);
                rbOn.IsChecked = isCurrentlyOn;

                rbOff = new RadioButton();
                rbOff.Content = "OFF";
                rbOff.GroupName = "BoolWriteValue";
                rbOff.FontWeight = FontWeights.SemiBold;
                rbOff.IsChecked = !isCurrentlyOn;

                radioPanel.Children.Add(rbOn);
                radioPanel.Children.Add(rbOff);
                boolBox.Child = radioPanel;
                root.Children.Add(boolBox);
            }
            else
            {
                txtVal = new TextBox();
                txtVal.Text = currentValue;
                txtVal.Style = (Style)FindResource("ModernTextBoxStyle");
                txtVal.Height = 32;
                txtVal.Margin = new Thickness(0, 0, 0, 14);
                root.Children.Add(txtVal);
            }

            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.HorizontalAlignment = HorizontalAlignment.Right;

            Button btnCancel = new Button();
            btnCancel.Content = "Cancel";
            btnCancel.Style = (Style)FindResource("SecondaryButtonStyle");
            btnCancel.Width = 84;
            btnCancel.Height = 32;
            btnCancel.Margin = new Thickness(0, 0, 8, 0);
            btnCancel.IsCancel = true;

            Button btnWrite = new Button();
            btnWrite.Content = "Write";
            btnWrite.Style = (Style)FindResource("PrimaryButtonStyle");
            btnWrite.Width = 84;
            btnWrite.Height = 32;
            btnWrite.IsDefault = true;
            btnWrite.Click += (s, args) =>
            {
                dlg.DialogResult = true;
                dlg.Close();
            };

            buttons.Children.Add(btnCancel);
            buttons.Children.Add(btnWrite);
            root.Children.Add(buttons);

            dlg.Content = root;
            dlg.Loaded += (s, args) =>
            {
                if (txtVal != null)
                {
                    txtVal.Focus();
                    txtVal.SelectAll();
                }
            };

            if (dlg.ShowDialog() == true)
            {
                if (isBoolType)
                {
                    if (rbOn != null && rbOn.IsChecked == true)
                    {
                        resultValue = "true";
                    }
                    else
                    {
                        resultValue = "false";
                    }
                }
                else if (txtVal != null)
                {
                    resultValue = txtVal.Text;
                }
                return true;
            }

            return false;
        }

        private void BtnRemoveRow_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            if (btn == null)
            {
                return;
            }

            RemoveWatchRow(btn.DataContext as OpcDaWatchRowVm);
        }

        private void RemoveWatchRow(OpcDaWatchRowVm row)
        {
            if (row != null)
            {
                _client.RemoveItem(row.Model.ServerHandle);
                _watchRows.Remove(row);
                UpdateWatchCount();
            }
        }

        private void BtnClearAll_Click(object sender, RoutedEventArgs e)
        {
            for (int i = 0; i < _watchRows.Count; i++)
            {
                _client.RemoveItem(_watchRows[i].Model.ServerHandle);
            }
            _watchRows.Clear();
            UpdateWatchCount();
        }

        private void CmbPollRate_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_pollTimer == null)
            {
                return;
            }

            ComboBoxItem item = CmbPollRate.SelectedItem as ComboBoxItem;
            if (item != null && item.Tag != null)
            {
                int ms;
                if (int.TryParse(Convert.ToString(item.Tag), out ms) && ms >= 100)
                {
                    _pollTimer.Interval = TimeSpan.FromMilliseconds(ms);
                }
            }
        }

        private void UpdateWatchCount()
        {
            TxtWatchCount.Text = "(" + _watchRows.Count + " items)";
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            _isClosing = true;
            _pollTimer.Stop();
            if (_operationCts != null)
            {
                try
                {
                    _operationCts.Cancel();
                }
                catch
                {
                }
            }
            _client.Dispose();
            base.OnClosing(e);
        }
    }
}

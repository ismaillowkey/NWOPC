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
using NWOPC.OpcUa;

namespace NWOPC.Windows
{
    public sealed class OpcUaBrowseNodeVm
    {
        public string Name { get; private set; }
        public string NodeIdString { get; private set; }
        public bool IsBranch { get; private set; }
        public ObservableCollection<OpcUaBrowseNodeVm> Children { get; } = new ObservableCollection<OpcUaBrowseNodeVm>();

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

        public OpcUaBrowseNodeVm(string name, string nodeIdString, bool isBranch)
        {
            Name = name;
            NodeIdString = nodeIdString;
            IsBranch = isBranch;
        }
    }

    public sealed class OpcUaWatchRowVm : INotifyPropertyChanged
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

        public OpcUaClientItem Model { get; private set; }
        public string NodeIdString => Model.NodeIdString;
        public string DataTypeText => Model.DataTypeName;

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

        public OpcUaWatchRowVm(OpcUaClientItem model)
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

            string qText = OpcUaClientEngine.FormatStatusText(Model.LastStatus);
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

    public sealed class ClientEventLogRowVm
    {
        private static readonly Brush NormalBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0F172A"));
        private static readonly Brush ErrorBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#DC2626"));

        public string TimeText { get; set; }
        public string LevelText { get; set; }
        public string Message { get; set; }
        public Brush TextColor { get; set; }

        public ClientEventLogRowVm(string message, bool isError)
        {
            TimeText = DateTime.Now.ToString("HH:mm:ss.fff");
            if (isError)
            {
                LevelText = "ERROR";
                TextColor = ErrorBrush;
            }
            else
            {
                LevelText = "INFO";
                TextColor = NormalBrush;
            }
            Message = message ?? string.Empty;
        }
    }

    public partial class OpcUaClientWindow : Window
    {
        private readonly OpcUaClientEngine _client = new OpcUaClientEngine();
        private readonly ObservableCollection<OpcUaBrowseNodeVm> _browseRoots = new ObservableCollection<OpcUaBrowseNodeVm>();
        private readonly ObservableCollection<OpcUaWatchRowVm> _watchRows = new ObservableCollection<OpcUaWatchRowVm>();
        private readonly ObservableCollection<ClientEventLogRowVm> _eventLogs = new ObservableCollection<ClientEventLogRowVm>();
        private readonly DispatcherTimer _pollTimer;

        private CancellationTokenSource _operationCts;
        private bool _isBusy = false;
        private bool _isPolling = false;
        private bool _isClosing = false;

        public OpcUaClientWindow()
        {
            InitializeComponent();
            Title = "NWOPC v" + AppVersionInfo.VersionString + " — OPC UA Client";
            TrvBrowse.ItemsSource = _browseRoots;
            DgWatch.ItemsSource = _watchRows;
            DgEventLog.ItemsSource = _eventLogs;

            _client.OnLog = (msg, isErr) =>
            {
                Dispatcher.BeginInvoke(new Action(() => AppendEventLog(msg, isErr)));
            };

            _client.PromptTrustCertificate = HandleTrustCertificatePrompt;

            _pollTimer = new DispatcherTimer();
            _pollTimer.Interval = TimeSpan.FromMilliseconds(500);
            _pollTimer.Tick += PollTimer_Tick;

            AppendEventLog("OPC UA Client ready.", false);
        }

        private bool HandleTrustCertificatePrompt(OpcUaCertPromptInfo info)
        {
            if (_isClosing)
            {
                return false;
            }

            bool accepted = false;
            Dispatcher.Invoke(() =>
            {
                string message =
                    "The OPC UA Server presented an untrusted certificate:\n\n" +
                    "Subject: " + info.Subject + "\n" +
                    "Issuer: " + info.Issuer + "\n" +
                    "Thumbprint: " + info.Thumbprint + "\n" +
                    "Valid: " + info.NotBefore.ToString("yyyy-MM-dd") + " to " + info.NotAfter.ToString("yyyy-MM-dd") + "\n\n" +
                    "Reason: " + info.ValidationError + "\n\n" +
                    "Do you want to trust this certificate and continue connecting?";

                MessageBoxResult res = ModernMessageBox.Show(
                    this,
                    message,
                    "Trust Server Certificate",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

                accepted = (res == MessageBoxResult.Yes);
            });

            return accepted;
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

        private void CmbAuthType_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (PanelUserAuth == null)
            {
                return;
            }

            ComboBoxItem item = CmbAuthType.SelectedItem as ComboBoxItem;
            string tag = item != null ? Convert.ToString(item.Tag) : "Anonymous";
            if (string.Equals(tag, "Username", StringComparison.OrdinalIgnoreCase))
            {
                PanelUserAuth.Visibility = Visibility.Visible;
            }
            else
            {
                PanelUserAuth.Visibility = Visibility.Collapsed;
            }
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
            string host = (TxtHost.Text ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(host))
            {
                ModernMessageBox.Show(this, "Host / IP cannot be empty.", "Connect", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            int port = 4840;
            if (!host.StartsWith("opc.tcp://", StringComparison.OrdinalIgnoreCase))
            {
                if (!int.TryParse((TxtPort.Text ?? string.Empty).Trim(), out port) || port < 1 || port > 65535)
                {
                    ModernMessageBox.Show(this, "Port must be a valid number between 1 and 65535.", "Connect", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }

            string path = (TxtPath.Text ?? string.Empty).Trim();
            string endpointUrl = OpcUaClientEngine.BuildEndpointUrl(host, port, path);

            ComboBoxItem secItem = CmbSecurity.SelectedItem as ComboBoxItem;
            string secTag = secItem != null ? Convert.ToString(secItem.Tag) : "Auto";
            bool useSecurity = !string.Equals(secTag, "None", StringComparison.OrdinalIgnoreCase);

            ComboBoxItem authItem = CmbAuthType.SelectedItem as ComboBoxItem;
            string authTag = authItem != null ? Convert.ToString(authItem.Tag) : "Anonymous";
            bool useUsername = string.Equals(authTag, "Username", StringComparison.OrdinalIgnoreCase);
            string username = TxtUsername.Text ?? string.Empty;
            string password = TxtPassword.Password ?? string.Empty;

            if (useUsername && string.IsNullOrWhiteSpace(username))
            {
                ModernMessageBox.Show(this, "Username cannot be empty when Username authentication is selected.", "Connect", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            _operationCts = new CancellationTokenSource();
            CancellationToken token = _operationCts.Token;
            ShowProgressOverlay("Connecting to OPC UA Server...", "Connecting to '" + endpointUrl + "'...", true);

            try
            {
                Tuple<bool, string> res = await _client.ConnectAsync(endpointUrl, useSecurity, useUsername, username, password, token);

                if (_isClosing)
                {
                    return;
                }

                if (!res.Item1 &&
                    string.Equals(secTag, "Auto", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrEmpty(res.Item2) &&
                    res.Item2.IndexOf("BadCertificateUntrusted", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    res.Item2.IndexOf("remote host", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    HideProgressOverlay();
                    MessageBoxResult retryNone = ModernMessageBox.Show(
                        this,
                        "The remote OPC UA Server rejected this client's certificate (BadCertificateUntrusted).\n\n" +
                        "To use Sign & Encrypt, trust the 'NWOPC OPC UA Client' certificate on the server.\n\n" +
                        "Do you want to retry connecting without encryption (Security: None)?",
                        "Certificate Rejected by Server",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);

                    if (retryNone == MessageBoxResult.Yes)
                    {
                        _operationCts = new CancellationTokenSource();
                        token = _operationCts.Token;
                        ShowProgressOverlay("Connecting (Security: None)...", "Connecting to '" + endpointUrl + "'...", true);
                        res = await _client.ConnectAsync(endpointUrl, false, useUsername, username, password, token);
                    }
                }

                if (_isClosing)
                {
                    return;
                }

                if (!res.Item1)
                {
                    HideProgressOverlay();
                    TxtStatusMessage.Text = "Connection failed: " + res.Item2;
                    ModernMessageBox.Show(this, "Failed to connect to '" + endpointUrl + "'.\n\n" + res.Item2, "OPC UA Connect Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                UpdateConnectionUiState(true);
                TxtProgressTitle.Text = "Browsing Address Space...";
                TxtProgressDetail.Text = "Reading folders and tags from '" + endpointUrl + "'...";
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
            ShowProgressOverlay("Disconnecting...", "Closing OPC UA session cleanly.", false);
            try
            {
                await Task.Run(() => _client.Disconnect());
                _watchRows.Clear();
                _browseRoots.Clear();
                UpdateWatchCount();
                UpdateConnectionUiState(false);
                TxtStatusMessage.Text = "Disconnected.";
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
                TxtHost.IsEnabled = false;
                TxtPort.IsEnabled = false;
                TxtPath.IsEnabled = false;
                CmbSecurity.IsEnabled = false;
                CmbAuthType.IsEnabled = false;
                TxtUsername.IsEnabled = false;
                TxtPassword.IsEnabled = false;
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
                TxtHost.IsEnabled = true;
                TxtPort.IsEnabled = true;
                TxtPath.IsEnabled = true;
                CmbSecurity.IsEnabled = true;
                CmbAuthType.IsEnabled = true;
                TxtUsername.IsEnabled = true;
                TxtPassword.IsEnabled = true;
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
            Task<Tuple<List<OpcUaBrowseNode>, string>> browseTask = Task.Run(() =>
            {
                string error;
                List<OpcUaBrowseNode> nodes = _client.BrowseAddressSpace(out error);
                return Tuple.Create(nodes, error);
            });

            Task timeoutTask = Task.Delay(TimeSpan.FromSeconds(15), token);
            if (await Task.WhenAny(browseTask, timeoutTask) != browseTask)
            {
                string msg;
                if (token.IsCancellationRequested)
                {
                    msg = "Browse cancelled by user.";
                }
                else
                {
                    msg = "Browse timed out after 15 seconds.";
                }
                TxtStatusMessage.Text = msg;
                AppendEventLog(msg, true);
                return;
            }

            Tuple<List<OpcUaBrowseNode>, string> res = await browseTask;
            if (_isClosing)
            {
                return;
            }

            List<OpcUaBrowseNode> rootNodes = res.Item1;
            string browseErr = res.Item2;
            int leafCount = 0;
            for (int i = 0; i < rootNodes.Count; i++)
            {
                OpcUaBrowseNodeVm vm = BuildBrowseVm(rootNodes[i], ref leafCount);
                _browseRoots.Add(vm);
            }

            if (!string.IsNullOrEmpty(browseErr))
            {
                TxtStatusMessage.Text = "Browse notice: " + browseErr;
                AppendEventLog("Browse error: " + browseErr, true);
                return;
            }

            string okMsg = "Connected to " + _client.ConnectedEndpoint + " — " + leafCount + " tag(s) discovered.";
            TxtStatusMessage.Text = okMsg;
            AppendEventLog("Browsed address space: " + leafCount + " tag(s) discovered.", false);
        }

        private static OpcUaBrowseNodeVm BuildBrowseVm(OpcUaBrowseNode node, ref int leafCount)
        {
            OpcUaBrowseNodeVm vm = new OpcUaBrowseNodeVm(node.Name, node.NodeIdString, node.IsBranch);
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
            ShowProgressOverlay("Browsing Address Space...", "Refreshing folders and tags from '" + _client.ConnectedEndpoint + "'...", true);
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
            OpcUaBrowseNodeVm node = TrvBrowse.SelectedItem as OpcUaBrowseNodeVm;
            if (node != null)
            {
                if (node.IsBranch)
                {
                    AddAllLeavesUnderBranch(node);
                }
                else
                {
                    AddItemToWatch(node.NodeIdString);
                }
            }
        }

        private void TrvBrowse_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            OpcUaBrowseNodeVm node = TrvBrowse.SelectedItem as OpcUaBrowseNodeVm;
            if (node != null && !node.IsBranch)
            {
                AddItemToWatch(node.NodeIdString);
            }
        }

        private void BtnAddManual_Click(object sender, RoutedEventArgs e)
        {
            string nodeId = (TxtManualNodeId.Text ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(nodeId))
            {
                AddItemToWatch(nodeId);
                TxtManualNodeId.Clear();
            }
        }

        private void AddAllLeavesUnderBranch(OpcUaBrowseNodeVm branch)
        {
            for (int i = 0; i < branch.Children.Count; i++)
            {
                OpcUaBrowseNodeVm child = branch.Children[i];
                if (child.IsBranch)
                {
                    AddAllLeavesUnderBranch(child);
                }
                else
                {
                    AddItemToWatch(child.NodeIdString);
                }
            }
        }

        private void AddItemToWatch(string nodeIdString)
        {
            if (!_client.IsConnected || string.IsNullOrWhiteSpace(nodeIdString))
            {
                return;
            }

            for (int i = 0; i < _watchRows.Count; i++)
            {
                if (string.Equals(_watchRows[i].NodeIdString, nodeIdString, StringComparison.OrdinalIgnoreCase))
                {
                    TxtStatusMessage.Text = "Node '" + nodeIdString + "' is already in the Watch Table.";
                    return;
                }
            }

            OpcUaClientItem addedItem;
            string error;
            if (!_client.AddItem(nodeIdString, out addedItem, out error))
            {
                AppendEventLog("Failed to add '" + nodeIdString + "': " + error, true);
                ModernMessageBox.Show(this, "Unable to add node '" + nodeIdString + "'.\n\n" + error, "Add Node Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            OpcUaWatchRowVm row = new OpcUaWatchRowVm(addedItem);
            row.RefreshFromModel();
            _watchRows.Add(row);
            UpdateWatchCount();
            TxtStatusMessage.Text = "Added '" + nodeIdString + "' to Watch Table.";
            AppendEventLog("Added node '" + nodeIdString + "' to Watch Table.", false);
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
                List<OpcUaWatchRowVm> snapshotRows = new List<OpcUaWatchRowVm>(_watchRows);
                List<OpcUaClientItem> items = new List<OpcUaClientItem>(snapshotRows.Count);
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
                    TxtStatusMessage.Text = "Read error: " + res.Item2;
                    AppendEventLog("Read error: " + res.Item2, true);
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
            WriteWatchRow(DgWatch.SelectedItem as OpcUaWatchRowVm);
        }

        private void CtxWatchRemove_Click(object sender, RoutedEventArgs e)
        {
            RemoveWatchRow(DgWatch.SelectedItem as OpcUaWatchRowVm);
        }

        private void BtnWriteRow_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            if (btn == null)
            {
                return;
            }

            WriteWatchRow(btn.DataContext as OpcUaWatchRowVm);
        }

        private void WriteWatchRow(OpcUaWatchRowVm row)
        {
            if (row == null || row.Model == null)
            {
                return;
            }

            string resultValue;
            if (ShowWriteValueDialog(row.NodeIdString, row.DataTypeText, row.ValueText, out resultValue))
            {
                string error;
                if (!_client.WriteItem(row.Model, resultValue, out error))
                {
                    AppendEventLog("Write failed for '" + row.NodeIdString + "': " + error, true);
                    ModernMessageBox.Show(this, "Write failed for '" + row.NodeIdString + "'.\n\n" + error, "Write Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                string okMsg = "Wrote '" + resultValue + "' to " + row.NodeIdString + ".";
                TxtStatusMessage.Text = okMsg;
                AppendEventLog(okMsg, false);
                ReadAllWatchRowsOnce();
            }
        }

        private bool ShowWriteValueDialog(string nodeIdString, string dataType, string currentValue, out string resultValue)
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
            header.Text = "Write OPC UA Tag Value";
            header.FontSize = 15;
            header.FontWeight = FontWeights.Bold;
            header.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#0F172A"));
            root.Children.Add(header);

            TextBlock subtitle = new TextBlock();
            subtitle.Text = nodeIdString + "  (" + dataType + ")";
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

            RemoveWatchRow(btn.DataContext as OpcUaWatchRowVm);
        }

        private void RemoveWatchRow(OpcUaWatchRowVm row)
        {
            if (row != null)
            {
                _watchRows.Remove(row);
                UpdateWatchCount();
            }
        }

        private void BtnClearAll_Click(object sender, RoutedEventArgs e)
        {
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

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using NWOPC.Data;
using NWOPC.Models;
using NWOPC.OpcDa;
using NWOPC.OpcUa;
using NWOPC.Services;
using NWOPC.Windows;
using WinForms = System.Windows.Forms;

namespace NWOPC
{
    public partial class MainWindow : Window
    {
        private readonly SqliteRepository _repository;
        private readonly PlcRuntimeManager _runtimeManager;
        private readonly OpcDaServerEngine _opcDaEngine;
        private readonly OpcUaServerEngine _opcUaEngine;

        private readonly ObservableCollection<PlcGroupNodeVm> _groupViewModels = new ObservableCollection<PlcGroupNodeVm>();
        private readonly ObservableCollection<TagRowVm> _tagViewModels = new ObservableCollection<TagRowVm>();

        private int _selectedGroupId = -1;
        private int _selectedPlcId = -1;
        private int _selectedTagGroupId = -1;
        private bool _isTagGroupNodeSelected = false;
        private bool _isUpdatingTagGroupCombo = false;
        private bool _isRefreshingTree = false;
        private bool _isOpcDaRegistered = false;
        private bool _hasCheckedUpdateOnStartup = false;
        private bool _isCheckingUpdate = false;
        private string _availableUpdateUrl = UpdateCheckerService.ReleasesPageUrl;
        private DispatcherTimer _uiRefreshTimer;
        private DispatcherTimer _autoUpdateTimer;

        // System Tray
        private WinForms.NotifyIcon _trayIcon;
        private WinForms.ContextMenuStrip _trayMenu;
        private WinForms.ToolStripMenuItem _trayStartRuntime;
        private WinForms.ToolStripMenuItem _trayStopRuntime;
        private bool _allowRealExit = false;

        public MainWindow()
        {
            InitializeComponent();

            Title = "NWOPC v" + AppVersionInfo.VersionString + " — By Ismail Lowkey";
            TxtStatusBarVersion.Text = "NWOPC v" + AppVersionInfo.VersionString;

            _repository = new SqliteRepository();
            _runtimeManager = new PlcRuntimeManager(_repository);
            _opcDaEngine = new OpcDaServerEngine(_runtimeManager);
            _opcUaEngine = new OpcUaServerEngine(_runtimeManager);

            TrvGroups.ItemsSource = _groupViewModels;
            DgTags.ItemsSource = _tagViewModels;

            InitializeTrayIcon();
            CheckAndEnsureOpcDaRegistrationOnStartup();

            // Mulai OPC DA Server secara otomatis
            _opcDaEngine.StartServer();

            // Mulai OPC UA Server jika diaktifkan & auto-start
            OpcUaSettings uaSettings = _repository.GetOpcUaSettings();
            if (uaSettings.Enabled && uaSettings.AutoStart)
            {
                _ = _opcUaEngine.StartServerAsync(uaSettings.Port, uaSettings.EndpointPath);
            }

            RefreshPlcList();
            SelectFirstAvailablePlc();

            UpdateRuntimeMenuState();
            RefreshOpcDaBanner();

            _uiRefreshTimer = new DispatcherTimer();
            _uiRefreshTimer.Interval = TimeSpan.FromMilliseconds(250);
            _uiRefreshTimer.Tick += UiRefreshTimer_Tick;
            _uiRefreshTimer.Start();

            // Timer pengecekan update berkala setiap 30 menit (non-intrusive ke status bar bawah)
            _autoUpdateTimer = new DispatcherTimer();
            _autoUpdateTimer.Interval = TimeSpan.FromMinutes(30);
            _autoUpdateTimer.Tick += AutoUpdateTimer_Tick;
            if (MenuAutoCheckUpdate != null && MenuAutoCheckUpdate.IsChecked)
            {
                _autoUpdateTimer.Start();
            }

            Loaded += MainWindow_Loaded;
        }

        private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            if (_hasCheckedUpdateOnStartup)
            {
                return;
            }

            _hasCheckedUpdateOnStartup = true;
            await CheckForUpdatesAsync(isManualCheck: false);
        }

        private async void AutoUpdateTimer_Tick(object sender, EventArgs e)
        {
            await CheckForUpdatesAsync(isManualCheck: false);
        }

        private void MenuAutoCheckUpdate_Click(object sender, RoutedEventArgs e)
        {
            if (_autoUpdateTimer == null || MenuAutoCheckUpdate == null)
            {
                return;
            }

            if (MenuAutoCheckUpdate.IsChecked)
            {
                _autoUpdateTimer.Start();
            }
            else
            {
                _autoUpdateTimer.Stop();
            }
        }

        private void BorderUpdateNotification_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            OpenUrlInBrowser(_availableUpdateUrl);
        }

        private void InitializeTrayIcon()
        {
            _trayMenu = new WinForms.ContextMenuStrip();
            _trayMenu.Items.Add("Show NWOPC", null, (s, e) => Dispatcher.Invoke(RestoreFromTray));
            _trayMenu.Items.Add(new WinForms.ToolStripSeparator());

            _trayStartRuntime = new WinForms.ToolStripMenuItem("Start Runtime", null, (s, e) => Dispatcher.Invoke(() =>
            {
                _runtimeManager.StartRuntime();
                UpdateRuntimeMenuState();
                RefreshPlcStatusBindings();
            }));

            _trayStopRuntime = new WinForms.ToolStripMenuItem("Stop Runtime", null, (s, e) => Dispatcher.Invoke(() =>
            {
                _runtimeManager.StopRuntime();
                UpdateRuntimeMenuState();
                RefreshPlcStatusBindings();
            }));

            _trayMenu.Items.Add(_trayStartRuntime);
            _trayMenu.Items.Add(_trayStopRuntime);
            _trayMenu.Items.Add(new WinForms.ToolStripSeparator());
            _trayMenu.Items.Add("Exit", null, (s, e) => Dispatcher.Invoke(ExitFromTray));
            _trayMenu.Opening += (s, e) => UpdateRuntimeMenuState();

            _trayIcon = new WinForms.NotifyIcon();
            _trayIcon.Text = "NWOPC Server";
            _trayIcon.Icon = AppVersionInfo.LoadAppIcon();
            _trayIcon.ContextMenuStrip = _trayMenu;
            _trayIcon.Visible = true;
            _trayIcon.DoubleClick += (s, e) => Dispatcher.Invoke(RestoreFromTray);
        }

        private void HideToSystemTray()
        {
            if (_trayIcon != null)
            {
                _trayIcon.Visible = true;
            }
            Hide();
            if (_trayIcon != null)
            {
                _trayIcon.ShowBalloonTip(
                    1800,
                    "NWOPC",
                    "Running in system tray. Right-click the tray icon and choose Exit to close.",
                    WinForms.ToolTipIcon.Info);
            }
        }

        public void RestoreFromTray()
        {
            Show();
            WindowState = WindowState.Normal;
            Topmost = true;
            Topmost = false;
            Activate();
        }

        private void ExitFromTray()
        {
            _allowRealExit = true;
            Close();
        }

        #region Startup OPC DA Registration Check

        private void CheckAndEnsureOpcDaRegistrationOnStartup()
        {
            string exePath = GetCurrentExePath();
            bool alreadyRegistered = OpcRegistryHelper.IsServerRegistered(exePath);
            if (alreadyRegistered)
            {
                _isOpcDaRegistered = true;
                return;
            }

            string regErr;
            bool regOk = OpcRegistryHelper.RegisterServer(exePath, out regErr);
            _isOpcDaRegistered = OpcRegistryHelper.IsServerRegistered(exePath);

            if (!regOk || !_isOpcDaRegistered)
            {
                MessageBox.Show(
                    "OPC DA Server '" + OpcDaConstants.ProgId + "' is not registered in Windows Registry and automatic registration failed.\n\n" +
                    "Detail: " + regErr + "\n\n" +
                    "Please click 'Register in Windows' or run as Administrator.",
                    "OPC DA Registration Check",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        private static string GetCurrentExePath()
        {
            Process proc = Process.GetCurrentProcess();
            if (proc != null && proc.MainModule != null)
            {
                return proc.MainModule.FileName;
            }
            return string.Empty;
        }

        #endregion

        #region Menu Bar Handlers

        private void MenuLoadConfig_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog ofd = new OpenFileDialog();
            ofd.Title = "Load Configuration Database";
            ofd.Filter = "SQLite Database (*.db)|*.db|All Files (*.*)|*.*";
            ofd.InitialDirectory = _repository.DataFolderPath;

            if (ofd.ShowDialog(this) == true)
            {
                try
                {
                    _runtimeManager.StopAllPlcs();
                    _repository.LoadConfigBackup(ofd.FileName);
                    _runtimeManager.ReloadFromDatabase();

                    _selectedGroupId = -1;
                    _selectedPlcId = -1;
                    RefreshPlcList();
                    SelectFirstAvailablePlc();

                    MessageBox.Show("Configuration loaded successfully.", "Load Config", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Failed to load config: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void MenuSaveConfig_Click(object sender, RoutedEventArgs e)
        {
            SaveFileDialog sfd = new SaveFileDialog();
            sfd.Title = "Save Configuration Backup";
            sfd.Filter = "SQLite Database (*.db)|*.db";
            sfd.FileName = "nwopc_backup.db";
            sfd.InitialDirectory = _repository.DataFolderPath;

            if (sfd.ShowDialog(this) == true)
            {
                try
                {
                    _repository.SaveConfigBackup(sfd.FileName);
                    MessageBox.Show("Configuration saved to:\n" + sfd.FileName, "Save Config", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Failed to save config: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void MenuBackupData_Click(object sender, RoutedEventArgs e)
        {
            SaveFileDialog sfd = new SaveFileDialog();
            sfd.Title = "Backup Data (SQLite)";
            sfd.Filter = "SQLite Database (*.db)|*.db";
            sfd.FileName = "nwopc_backup_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".db";

            if (Directory.Exists(_repository.AutoBackupFolderPath))
            {
                sfd.InitialDirectory = _repository.AutoBackupFolderPath;
            }
            else
            {
                sfd.InitialDirectory = _repository.DataFolderPath;
            }

            if (sfd.ShowDialog(this) == true)
            {
                try
                {
                    _repository.SaveConfigBackup(sfd.FileName);
                    MessageBox.Show(
                        "Data backup saved successfully to:\n" + sfd.FileName +
                        "\n\nAuto-backup location:\n" + _repository.AutoBackupFilePath,
                        "Backup Data",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Backup failed: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void MenuRestoreData_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog ofd = new OpenFileDialog();
            ofd.Title = "Restore Data (SQLite)";
            ofd.Filter = "SQLite Database (*.db)|*.db|All Files (*.*)|*.*";

            if (Directory.Exists(_repository.AutoBackupFolderPath))
            {
                ofd.InitialDirectory = _repository.AutoBackupFolderPath;
            }
            else
            {
                ofd.InitialDirectory = _repository.DataFolderPath;
            }

            if (ofd.ShowDialog(this) == true)
            {
                MessageBoxResult confirm = MessageBox.Show(
                    "Restore data from:\n" + ofd.FileName + "\n\nCurrent local data will be replaced. Continue?",
                    "Confirm Restore Data",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (confirm != MessageBoxResult.Yes)
                {
                    return;
                }

                try
                {
                    _runtimeManager.StopAllPlcs();
                    _repository.LoadConfigBackup(ofd.FileName);
                    _runtimeManager.ReloadFromDatabase();

                    _selectedGroupId = -1;
                    _selectedPlcId = -1;
                    _selectedTagGroupId = -1;
                    _isTagGroupNodeSelected = false;
                    RefreshPlcList();
                    SelectFirstAvailablePlc();

                    MessageBox.Show("Data restored successfully.", "Restore Data", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Restore failed: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void MenuHideToTray_Click(object sender, RoutedEventArgs e)
        {
            HideToSystemTray();
        }

        private void MenuExit_Click(object sender, RoutedEventArgs e)
        {
            MessageBoxResult confirm = MessageBox.Show(
                "Are you sure you want to exit NWOPC?\n\nAll active PLC connections, OPC DA Server, and OPC UA Server will be completely stopped.",
                "Confirm Exit NWOPC",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (confirm == MessageBoxResult.Yes)
            {
                _allowRealExit = true;
                Close();
            }
        }

        private void MenuRuntime_SubmenuOpened(object sender, RoutedEventArgs e)
        {
            UpdateRuntimeMenuState();
        }

        private void MenuStartRuntime_Click(object sender, RoutedEventArgs e)
        {
            _runtimeManager.StartRuntime();
            UpdateRuntimeMenuState();
            RefreshPlcStatusBindings();
        }

        private void MenuStopRuntime_Click(object sender, RoutedEventArgs e)
        {
            _runtimeManager.StopRuntime();
            UpdateRuntimeMenuState();
            RefreshPlcStatusBindings();
        }

        private void UpdateRuntimeMenuState()
        {
            bool running = _runtimeManager.IsRuntimeRunning;

            if (running)
            {
                MenuStartRuntime.IsEnabled = false;
                MenuStopRuntime.IsEnabled = true;

                if (_trayStartRuntime != null)
                {
                    _trayStartRuntime.Enabled = false;
                }
                if (_trayStopRuntime != null)
                {
                    _trayStopRuntime.Enabled = true;
                }
            }
            else
            {
                MenuStartRuntime.IsEnabled = true;
                MenuStopRuntime.IsEnabled = false;

                if (_trayStartRuntime != null)
                {
                    _trayStartRuntime.Enabled = true;
                }
                if (_trayStopRuntime != null)
                {
                    _trayStopRuntime.Enabled = false;
                }
            }
        }

        private void MenuOpcUaSetting_Click(object sender, RoutedEventArgs e)
        {
            OpcUaSettingWindow win = new OpcUaSettingWindow(_repository, _opcUaEngine);
            win.Owner = this;
            win.ShowDialog();
        }

        private void MenuWhatsNew_Click(object sender, RoutedEventArgs e)
        {
            WhatsNewWindow win = new WhatsNewWindow();
            win.Owner = this;
            win.ShowDialog();
        }

        private void MenuSourceCode_Click(object sender, RoutedEventArgs e)
        {
            OpenUrlInBrowser(UpdateCheckerService.RepositoryUrl);
        }

        private void MenuAbout_Click(object sender, RoutedEventArgs e)
        {
            AboutWindow win = new AboutWindow();
            win.Owner = this;
            win.ShowDialog();
        }

        private async void MenuCheckForUpdate_Click(object sender, RoutedEventArgs e)
        {
            await CheckForUpdatesAsync(isManualCheck: true);
        }

        private async Task CheckForUpdatesAsync(bool isManualCheck)
        {
            if (_isCheckingUpdate)
            {
                return;
            }

            _isCheckingUpdate = true;
            if (MenuCheckForUpdate != null)
            {
                MenuCheckForUpdate.IsEnabled = false;
            }

            try
            {
                UpdateCheckResult result = await UpdateCheckerService.CheckForUpdateAsync();

                if (!result.IsSuccess)
                {
                    if (isManualCheck)
                    {
                        MessageBox.Show(
                            this,
                            "Unable to check for updates right now.\n\nDetails: " + result.ErrorMessage,
                            "Check for Update",
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                    }
                    return;
                }

                if (result.IsUpdateAvailable)
                {
                    _availableUpdateUrl = result.ReleaseUrl;

                    if (TxtUpdateNotification != null)
                    {
                        TxtUpdateNotification.Text = "Update available (v" + result.LatestVersion + "), click here to download";
                    }

                    if (BorderUpdateNotification != null)
                    {
                        BorderUpdateNotification.Visibility = Visibility.Visible;
                    }

                    // Pada check otomatis (startup & berkala 30 menit), cukup tampilkan notifikasi di status bar bawah tanpa popup memaksa
                    if (isManualCheck)
                    {
                        string message =
                            "A new version of NWOPC is available!\n\n" +
                            "Current Version : v" + result.CurrentVersion + "\n" +
                            "Latest Version  : v" + result.LatestVersion + "\n\n" +
                            "Would you like to open the GitHub Releases page to download it?";

                        MessageBoxResult answer = MessageBox.Show(
                            this,
                            message,
                            "Update Available",
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Information);

                        if (answer == MessageBoxResult.Yes)
                        {
                            OpenUrlInBrowser(result.ReleaseUrl);
                        }
                    }
                }
                else
                {
                    if (BorderUpdateNotification != null)
                    {
                        BorderUpdateNotification.Visibility = Visibility.Collapsed;
                    }

                    if (isManualCheck)
                    {
                        string upToDateMessage;
                        if (result.HasPublishedRelease)
                        {
                            upToDateMessage =
                                "You are already using the latest version of NWOPC.\n\n" +
                                "Current Version : v" + result.CurrentVersion + "\n" +
                                "Latest Version  : v" + result.LatestVersion;
                        }
                        else
                        {
                            upToDateMessage =
                                "You are using NWOPC v" + result.CurrentVersion + ".\n" +
                                "No newer release has been published on GitHub yet.";
                        }

                        MessageBox.Show(
                            this,
                            upToDateMessage,
                            "Check for Update",
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);
                    }
                }
            }
            finally
            {
                _isCheckingUpdate = false;
                if (MenuCheckForUpdate != null)
                {
                    MenuCheckForUpdate.IsEnabled = true;
                }
            }
        }

        private void OpenUrlInBrowser(string url)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = url;
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    this,
                    "Failed to open link: " + url + "\n\n" + ex.Message,
                    "Open Browser Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        #endregion

        #region Left Panel Group & PLC Management

        private void RefreshPlcList()
        {
            _isRefreshingTree = true;
            try
            {
                List<PlcGroupConfig> groups = _runtimeManager.GetGroupsSnapshot();
                List<PlcDeviceConfig> plcs = _runtimeManager.GetPlcsSnapshot();

                _groupViewModels.Clear();

                for (int i = 0; i < groups.Count; i++)
                {
                    PlcGroupNodeVm groupVm = new PlcGroupNodeVm(groups[i]);

                    for (int j = 0; j < plcs.Count; j++)
                    {
                        if (plcs[j].GroupId == groups[i].Id)
                        {
                            PlcListItemVm plcVm = new PlcListItemVm(plcs[j]);
                            List<TagGroupConfig> tagGroups = _runtimeManager.GetTagGroupsForPlc(plcs[j].Id);
                            for (int k = 0; k < tagGroups.Count; k++)
                            {
                                int count = _runtimeManager.GetTagsForPlcAndGroup(plcs[j].Id, tagGroups[k].Id).Count;
                                TagGroupNodeVm tgVm = new TagGroupNodeVm(tagGroups[k], plcs[j].GroupId, count);

                                // Auto-select Tag Group jika sedang aktif
                                if (_isTagGroupNodeSelected && tagGroups[k].Id == _selectedTagGroupId)
                                {
                                    tgVm.IsSelected = true;
                                }

                                plcVm.TagGroups.Add(tgVm);
                            }

                            if (!_isTagGroupNodeSelected && plcs[j].Id == _selectedPlcId)
                            {
                                plcVm.IsSelected = true;
                            }

                            groupVm.Plcs.Add(plcVm);
                        }
                    }

                    if (!_isTagGroupNodeSelected && _selectedPlcId <= 0 && groups[i].Id == _selectedGroupId)
                    {
                        groupVm.IsSelected = true;
                    }

                    groupVm.RefreshCountText();
                    _groupViewModels.Add(groupVm);
                }
            }
            finally
            {
                _isRefreshingTree = false;
            }
        }

        private void SelectFirstAvailablePlc()
        {
            for (int i = 0; i < _groupViewModels.Count; i++)
            {
                if (_groupViewModels[i].Plcs.Count > 0)
                {
                    _selectedGroupId = _groupViewModels[i].Id;
                    _selectedPlcId = _groupViewModels[i].Plcs[0].Id;
                    UpdateWorkstationForSelectedPlc();
                    return;
                }
            }

            if (_groupViewModels.Count > 0)
            {
                _selectedGroupId = _groupViewModels[0].Id;
            }
            else
            {
                _selectedGroupId = -1;
            }

            _selectedPlcId = -1;
            UpdateWorkstationForSelectedPlc();
        }

        private void RefreshPlcStatusBindings()
        {
            for (int i = 0; i < _groupViewModels.Count; i++)
            {
                PlcGroupNodeVm groupVm = _groupViewModels[i];
                for (int j = 0; j < groupVm.Plcs.Count; j++)
                {
                    PlcDeviceConfig latest = _runtimeManager.GetPlcById(groupVm.Plcs[j].Id);
                    if (latest != null)
                    {
                        groupVm.Plcs[j].SyncFromModel(latest);
                    }
                }
            }
        }

        private void TrvGroups_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            if (_isRefreshingTree)
            {
                return;
            }

            TagGroupNodeVm tagGroupVm = TrvGroups.SelectedItem as TagGroupNodeVm;
            if (tagGroupVm != null)
            {
                _selectedGroupId = tagGroupVm.PlcGroupId;
                _selectedPlcId = tagGroupVm.PlcId;
                _selectedTagGroupId = tagGroupVm.Id;
                _isTagGroupNodeSelected = true;
                UpdateWorkstationForSelectedPlc();
                return;
            }

            _isTagGroupNodeSelected = false;

            PlcListItemVm plcVm = TrvGroups.SelectedItem as PlcListItemVm;
            if (plcVm != null)
            {
                _selectedGroupId = plcVm.GroupId;
                _selectedPlcId = plcVm.Id;
                _selectedTagGroupId = -1;
                UpdateWorkstationForSelectedPlc();
                return;
            }

            PlcGroupNodeVm groupVm = TrvGroups.SelectedItem as PlcGroupNodeVm;
            if (groupVm != null)
            {
                _selectedGroupId = groupVm.Id;
                _selectedPlcId = -1;
                _selectedTagGroupId = -1;
                UpdateWorkstationForSelectedPlc();
                return;
            }

            _selectedPlcId = -1;
            _selectedTagGroupId = -1;
            UpdateWorkstationForSelectedPlc();
        }

        private void TrvGroups_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            DependencyObject source = e.OriginalSource as DependencyObject;
            while (source != null && !(source is TreeViewItem))
            {
                source = VisualTreeHelper.GetParent(source);
            }

            TreeViewItem item = source as TreeViewItem;
            if (item != null)
            {
                item.IsSelected = true;
                item.Focus();
            }
        }

        private void TrvGroups_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (_selectedPlcId > 0)
            {
                OpenEditSelectedPlcDialog();
            }
        }

        private void TreeContextMenu_Opened(object sender, RoutedEventArgs e)
        {
            bool isTagGroupSelected = (_isTagGroupNodeSelected && _selectedTagGroupId > 0);
            bool isPlcSelected = (!isTagGroupSelected && _selectedPlcId > 0);
            bool isPlcGroupSelected = (!isTagGroupSelected && !isPlcSelected && _selectedGroupId > 0);

            // Jika klik kanan Tag Group -> tampilkan HANYA Add Tag, Rename Group, Delete Group
            if (isTagGroupSelected)
            {
                CtxAddGroup.Visibility = Visibility.Collapsed;
                CtxAddPlc.Visibility = Visibility.Collapsed;
                CtxSepGroup.Visibility = Visibility.Collapsed;
                CtxRenameGroup.Visibility = Visibility.Collapsed;
                CtxDeleteGroup.Visibility = Visibility.Collapsed;
                CtxSepPlc.Visibility = Visibility.Collapsed;
                CtxAddTagGroupFromPlc.Visibility = Visibility.Collapsed;
                CtxAddTagFromPlc.Visibility = Visibility.Collapsed;
                CtxEditPlc.Visibility = Visibility.Collapsed;
                CtxStartStopPlc.Visibility = Visibility.Collapsed;
                CtxDeletePlc.Visibility = Visibility.Collapsed;

                CtxAddTagFromTagGroup.Visibility = Visibility.Visible;
                CtxRenameTagGroup.Visibility = Visibility.Visible;
                CtxDeleteTagGroup.Visibility = Visibility.Visible;
                return;
            }

            CtxAddTagFromTagGroup.Visibility = Visibility.Collapsed;
            CtxRenameTagGroup.Visibility = Visibility.Collapsed;
            CtxDeleteTagGroup.Visibility = Visibility.Collapsed;

            CtxAddGroup.Visibility = Visibility.Visible;
            CtxAddPlc.Visibility = Visibility.Visible;

            if (isPlcGroupSelected)
            {
                CtxRenameGroup.Visibility = Visibility.Visible;
                CtxDeleteGroup.Visibility = Visibility.Visible;
                CtxSepGroup.Visibility = Visibility.Visible;
            }
            else
            {
                CtxRenameGroup.Visibility = Visibility.Collapsed;
                CtxDeleteGroup.Visibility = Visibility.Collapsed;
                CtxSepGroup.Visibility = Visibility.Collapsed;
            }

            if (isPlcSelected)
            {
                CtxSepPlc.Visibility = Visibility.Visible;
                CtxAddTagGroupFromPlc.Visibility = Visibility.Visible;
                CtxAddTagFromPlc.Visibility = Visibility.Visible;
                CtxEditPlc.Visibility = Visibility.Visible;
                CtxStartStopPlc.Visibility = Visibility.Visible;
                CtxDeletePlc.Visibility = Visibility.Visible;

                if (_runtimeManager.IsPlcRunning(_selectedPlcId))
                {
                    CtxStartStopPlc.Header = "Stop PLC";
                }
                else
                {
                    CtxStartStopPlc.Header = "Start PLC";
                }
            }
            else
            {
                CtxSepPlc.Visibility = Visibility.Collapsed;
                CtxAddTagGroupFromPlc.Visibility = Visibility.Collapsed;
                CtxAddTagFromPlc.Visibility = Visibility.Collapsed;
                CtxEditPlc.Visibility = Visibility.Collapsed;
                CtxStartStopPlc.Visibility = Visibility.Collapsed;
                CtxDeletePlc.Visibility = Visibility.Collapsed;
            }
        }

        private void BtnAddGroup_Click(object sender, RoutedEventArgs e)
        {
            GroupEditWindow dlg = new GroupEditWindow(null, 0, (name, excludeId) => _repository.IsGroupNameExists(name, excludeId));
            dlg.Owner = this;

            if (dlg.ShowDialog() == true)
            {
                PlcGroupConfig created;
                string err;
                if (_runtimeManager.AddGroup(dlg.GroupName, out created, out err))
                {
                    _selectedGroupId = created.Id;
                    RefreshPlcList();
                }
                else
                {
                    MessageBox.Show(err, "Add Group Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void CtxRenameGroup_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedGroupId <= 0)
            {
                return;
            }

            PlcGroupConfig group = _runtimeManager.GetGroupById(_selectedGroupId);
            if (group == null)
            {
                return;
            }

            GroupEditWindow dlg = new GroupEditWindow(group.Name, group.Id, (name, excludeId) => _repository.IsGroupNameExists(name, excludeId));
            dlg.Owner = this;

            if (dlg.ShowDialog() == true)
            {
                string err;
                if (_runtimeManager.RenameGroup(group.Id, dlg.GroupName, out err))
                {
                    RefreshPlcList();
                }
                else
                {
                    MessageBox.Show(err, "Rename Group Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void CtxDeleteGroup_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedGroupId <= 0)
            {
                return;
            }

            PlcGroupConfig group = _runtimeManager.GetGroupById(_selectedGroupId);
            if (group == null)
            {
                return;
            }

            MessageBoxResult confirm = MessageBox.Show(
                "Delete group '" + group.Name + "' along with all PLCs and tags inside it?",
                "Confirm Delete Group",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (confirm == MessageBoxResult.Yes)
            {
                _runtimeManager.DeleteGroup(group.Id);
                _selectedGroupId = -1;
                _selectedPlcId = -1;
                RefreshPlcList();
                SelectFirstAvailablePlc();
            }
        }

        private void BtnAddPlc_Click(object sender, RoutedEventArgs e)
        {
            // Jika belum ada group sama sekali, otomatis create "Main Group"
            int targetGroupId = _selectedGroupId;
            if (targetGroupId <= 0 || _runtimeManager.GetGroupById(targetGroupId) == null)
            {
                PlcGroupConfig defaultGroup = _runtimeManager.EnsureDefaultGroup();
                targetGroupId = defaultGroup.Id;
                _selectedGroupId = targetGroupId;
            }

            PlcConfigWindow dlg = new PlcConfigWindow(null, (name, excludeId) => _repository.IsPlcNameExists(name, excludeId));
            dlg.Owner = this;

            if (dlg.ShowDialog() == true)
            {
                dlg.Config.GroupId = targetGroupId;
                string err;
                if (_runtimeManager.AddPlc(dlg.Config, out err))
                {
                    _selectedGroupId = dlg.Config.GroupId;
                    _selectedPlcId = dlg.Config.Id;
                    RefreshPlcList();
                    UpdateWorkstationForSelectedPlc();
                }
                else
                {
                    MessageBox.Show(err, "Add PLC Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void CtxEditPlc_Click(object sender, RoutedEventArgs e)
        {
            OpenEditSelectedPlcDialog();
        }

        private void OpenEditSelectedPlcDialog()
        {
            if (_selectedPlcId <= 0)
            {
                return;
            }

            PlcDeviceConfig existing = _runtimeManager.GetPlcById(_selectedPlcId);
            if (existing == null)
            {
                return;
            }

            PlcConfigWindow dlg = new PlcConfigWindow(existing, (name, excludeId) => _repository.IsPlcNameExists(name, excludeId));
            dlg.Owner = this;

            if (dlg.ShowDialog() == true)
            {
                string err;
                if (_runtimeManager.UpdatePlc(dlg.Config, out err))
                {
                    RefreshPlcList();
                    UpdateWorkstationForSelectedPlc();
                }
                else
                {
                    MessageBox.Show(err, "Edit PLC Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void CtxStartStopPlc_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedPlcId <= 0)
            {
                return;
            }

            if (_runtimeManager.IsPlcRunning(_selectedPlcId))
            {
                _runtimeManager.StopPlc(_selectedPlcId);
            }
            else
            {
                _runtimeManager.StartPlc(_selectedPlcId);
            }

            UpdateRuntimeMenuState();
            RefreshPlcStatusBindings();
        }

        private void CtxDeletePlc_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedPlcId <= 0)
            {
                return;
            }

            PlcDeviceConfig plc = _runtimeManager.GetPlcById(_selectedPlcId);
            if (plc == null)
            {
                return;
            }

            MessageBoxResult confirm = MessageBox.Show(
                "Delete PLC '" + plc.Name + "' and all of its tags?",
                "Confirm Delete",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm == MessageBoxResult.Yes)
            {
                _runtimeManager.DeletePlc(plc.Id);
                _selectedPlcId = -1;
                RefreshPlcList();
                SelectFirstAvailablePlc();
            }
        }

        #endregion

        #region Right Panel Workstation & Tag CRUD

        private void UpdateWorkstationForSelectedPlc()
        {
            PlcDeviceConfig plc = null;
            if (_selectedPlcId > 0)
            {
                plc = _runtimeManager.GetPlcById(_selectedPlcId);
            }

            if (plc == null)
            {
                TxtWorkstationTitle.Text = "OPC DA TAG WORKSTATION & ADDRESS MAPPING — No PLC Selected";
                CmbTagGroup.Items.Clear();
                CmbTagGroup.IsEnabled = false;
                BtnAddTagGroup.IsEnabled = false;
                BtnAddTag.IsEnabled = false;
                BtnExportCsv.IsEnabled = false;
                BtnImportCsv.IsEnabled = false;
                DgTags.Visibility = Visibility.Collapsed;
                EmptyStatePanel.Visibility = Visibility.Visible;
                _selectedTagGroupId = -1;
                _tagViewModels.Clear();
                return;
            }

            TxtWorkstationTitle.Text = "OPC DA TAG WORKSTATION & ADDRESS MAPPING — " + plc.Name + " (" + PlcConnectionTypeHelper.ToDisplayName(plc.ConnectionType) + ")";
            CmbTagGroup.IsEnabled = true;
            BtnAddTagGroup.IsEnabled = true;
            BtnAddTag.IsEnabled = true;
            BtnExportCsv.IsEnabled = true;
            BtnImportCsv.IsEnabled = true;
            DgTags.Visibility = Visibility.Visible;
            EmptyStatePanel.Visibility = Visibility.Collapsed;

            RefreshTagGroupComboForSelectedPlc();
            RebuildTagsList();
        }

        private void RefreshTagGroupComboForSelectedPlc()
        {
            _isUpdatingTagGroupCombo = true;
            try
            {
                CmbTagGroup.Items.Clear();
                List<TagGroupConfig> groups = _runtimeManager.GetTagGroupsForPlc(_selectedPlcId);

                int selectedIdx = -1;
                for (int i = 0; i < groups.Count; i++)
                {
                    CmbTagGroup.Items.Add(groups[i]);
                    if (groups[i].Id == _selectedTagGroupId)
                    {
                        selectedIdx = i;
                    }
                }

                if (selectedIdx < 0 && groups.Count > 0)
                {
                    selectedIdx = 0;
                }

                if (selectedIdx >= 0)
                {
                    CmbTagGroup.SelectedIndex = selectedIdx;
                    _selectedTagGroupId = groups[selectedIdx].Id;
                }
                else
                {
                    _selectedTagGroupId = -1;
                }
            }
            finally
            {
                _isUpdatingTagGroupCombo = false;
            }
        }

        private void CmbTagGroup_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isUpdatingTagGroupCombo)
            {
                return;
            }

            TagGroupConfig selected = CmbTagGroup.SelectedItem as TagGroupConfig;
            if (selected != null)
            {
                _selectedTagGroupId = selected.Id;
            }
            else
            {
                _selectedTagGroupId = -1;
            }

            RebuildTagsList();
        }

        private void BtnAddTagGroup_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedPlcId <= 0)
            {
                return;
            }

            GroupEditWindow dlg = new GroupEditWindow(
                null,
                0,
                (name, excludeId) => _repository.IsTagGroupNameExists(_selectedPlcId, name, excludeId));
            dlg.Owner = this;

            if (dlg.ShowDialog() == true)
            {
                TagGroupConfig created;
                string err;
                if (_runtimeManager.AddTagGroup(_selectedPlcId, dlg.GroupName, out created, out err))
                {
                    _selectedTagGroupId = created.Id;
                    _isTagGroupNodeSelected = true;
                    RefreshPlcList();
                    UpdateWorkstationForSelectedPlc();
                }
                else
                {
                    MessageBox.Show(err, "Add Tag Group Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void BtnRenameTagGroup_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedPlcId <= 0 || _selectedTagGroupId <= 0)
            {
                return;
            }

            TagGroupConfig grp = _runtimeManager.GetTagGroupById(_selectedTagGroupId);
            if (grp == null)
            {
                return;
            }

            GroupEditWindow dlg = new GroupEditWindow(
                grp.Name,
                grp.Id,
                (name, excludeId) => _repository.IsTagGroupNameExists(_selectedPlcId, name, excludeId));
            dlg.Owner = this;

            if (dlg.ShowDialog() == true)
            {
                string err;
                if (_runtimeManager.RenameTagGroup(grp.Id, dlg.GroupName, out err))
                {
                    RefreshPlcList();
                    RefreshTagGroupComboForSelectedPlc();
                    RebuildTagsList();
                }
                else
                {
                    MessageBox.Show(err, "Rename Tag Group Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void BtnDeleteTagGroup_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedPlcId <= 0 || _selectedTagGroupId <= 0)
            {
                return;
            }

            TagGroupConfig grp = _runtimeManager.GetTagGroupById(_selectedTagGroupId);
            if (grp == null)
            {
                return;
            }

            MessageBoxResult confirm = MessageBox.Show(
                "Delete Tag Group '" + grp.Name + "' and all tags inside it?",
                "Confirm Delete Tag Group",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (confirm == MessageBoxResult.Yes)
            {
                _runtimeManager.DeleteTagGroup(grp.Id);
                _selectedTagGroupId = -1;
                _isTagGroupNodeSelected = false;
                RefreshPlcList();
                RefreshTagGroupComboForSelectedPlc();
                RebuildTagsList();
            }
        }

        private void RebuildTagsList()
        {
            _tagViewModels.Clear();
            if (_selectedPlcId <= 0)
            {
                return;
            }

            List<OpcTagItem> tags;
            if (_selectedTagGroupId > 0)
            {
                tags = _runtimeManager.GetTagsForPlcAndGroup(_selectedPlcId, _selectedTagGroupId);
            }
            else
            {
                tags = _runtimeManager.GetTagsForPlc(_selectedPlcId);
            }

            PlcDeviceConfig selectedPlc = _runtimeManager.GetPlcById(_selectedPlcId);
            bool isModbus = (selectedPlc != null && PlcConnectionTypeHelper.IsModbus(selectedPlc.ConnectionType));

            for (int i = 0; i < tags.Count; i++)
            {
                _tagViewModels.Add(new TagRowVm(tags[i], isModbus));
            }
        }

        private void BtnAddTag_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedPlcId <= 0)
            {
                return;
            }

            PlcDeviceConfig plc = _runtimeManager.GetPlcById(_selectedPlcId);
            if (plc == null)
            {
                return;
            }

            // Jika PLC ini belum memiliki Tag Group sama sekali, otomatis create "Main Group"
            List<TagGroupConfig> tagGroups = _runtimeManager.GetTagGroupsForPlc(plc.Id);
            if (tagGroups.Count == 0)
            {
                TagGroupConfig mainGroup = _runtimeManager.EnsureDefaultTagGroupForPlc(plc.Id);
                _selectedTagGroupId = mainGroup.Id;
                RefreshTagGroupComboForSelectedPlc();
                tagGroups = _runtimeManager.GetTagGroupsForPlc(plc.Id);
            }

            int defaultGroupId = _selectedTagGroupId;
            if (defaultGroupId <= 0 && tagGroups.Count > 0)
            {
                defaultGroupId = tagGroups[0].Id;
            }

            TagEditWindow dlg = new TagEditWindow(
                plc.Id,
                plc.Name,
                plc.ConnectionType,
                plc.DefaultSlaveId,
                tagGroups,
                defaultGroupId,
                null,
                (tagName, excludeId) => _repository.IsTagNameExists(plc.Id, tagName, excludeId));
            dlg.Owner = this;

            if (dlg.ShowDialog() == true)
            {
                string err;
                if (_runtimeManager.AddTag(dlg.TagItem, out err))
                {
                    _selectedTagGroupId = dlg.TagItem.TagGroupId;
                    _isTagGroupNodeSelected = true;
                    RefreshPlcList();
                    UpdateWorkstationForSelectedPlc();
                }
                else
                {
                    MessageBox.Show(err, "Add Tag Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void BtnEditTagRow_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            if (btn == null)
            {
                return;
            }

            TagRowVm vm = btn.DataContext as TagRowVm;
            if (vm == null || vm.Model == null)
            {
                return;
            }

            OpcTagItem tag = vm.Model;
            PlcDeviceConfig plc = _runtimeManager.GetPlcById(tag.PlcId);
            PlcConnectionType plcType = PlcConnectionType.OmronFinsTcp;
            byte defaultSlave = 1;
            if (plc != null)
            {
                plcType = plc.ConnectionType;
                defaultSlave = plc.DefaultSlaveId;
            }

            List<TagGroupConfig> tagGroups = _runtimeManager.GetTagGroupsForPlc(tag.PlcId);
            if (tagGroups.Count == 0)
            {
                _runtimeManager.EnsureDefaultTagGroupForPlc(tag.PlcId);
                tagGroups = _runtimeManager.GetTagGroupsForPlc(tag.PlcId);
            }

            TagEditWindow dlg = new TagEditWindow(
                tag.PlcId,
                tag.PlcName,
                plcType,
                defaultSlave,
                tagGroups,
                tag.TagGroupId,
                tag,
                (tagName, excludeId) => _repository.IsTagNameExists(tag.PlcId, tagName, excludeId));
            dlg.Owner = this;

            if (dlg.ShowDialog() == true)
            {
                string err;
                if (_runtimeManager.UpdateTag(dlg.TagItem, out err))
                {
                    _selectedTagGroupId = dlg.TagItem.TagGroupId;
                    RefreshPlcList();
                    RefreshTagGroupComboForSelectedPlc();
                    RebuildTagsList();
                }
                else
                {
                    MessageBox.Show(err, "Edit Tag Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void BtnDeleteTagRow_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            if (btn == null)
            {
                return;
            }

            TagRowVm vm = btn.DataContext as TagRowVm;
            if (vm == null || vm.Model == null)
            {
                return;
            }

            MessageBoxResult confirm = MessageBox.Show(
                "Delete tag '" + vm.Model.TagName + "'?",
                "Confirm Delete",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm == MessageBoxResult.Yes)
            {
                _runtimeManager.DeleteTag(vm.Model.Id);
                RefreshPlcList();
                RebuildTagsList();
            }
        }

        private void BtnExportCsv_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedPlcId <= 0)
            {
                return;
            }

            PlcDeviceConfig plc = _runtimeManager.GetPlcById(_selectedPlcId);
            if (plc == null)
            {
                return;
            }

            SaveFileDialog sfd = new SaveFileDialog();
            sfd.Title = "Export Tags to CSV";
            sfd.Filter = "CSV Files (*.csv)|*.csv";
            sfd.FileName = plc.Name + "_tags.csv";

            if (sfd.ShowDialog(this) == true)
            {
                try
                {
                    string csv = _runtimeManager.ExportPlcTagsCsv(plc.Id);
                    File.WriteAllText(sfd.FileName, csv);
                    MessageBox.Show("Tags exported successfully.", "Export CSV", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Export failed: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void BtnImportCsv_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedPlcId <= 0)
            {
                return;
            }

            OpenFileDialog ofd = new OpenFileDialog();
            ofd.Title = "Import Tags from CSV";
            ofd.Filter = "CSV Files (*.csv)|*.csv|All Files (*.*)|*.*";

            if (ofd.ShowDialog(this) == true)
            {
                try
                {
                    string content = File.ReadAllText(ofd.FileName);
                    int count = _runtimeManager.ImportPlcTagsCsv(_selectedPlcId, content);
                    RebuildTagsList();
                    MessageBox.Show("Imported " + count + " tags.", "Import CSV", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Import failed: " + ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        #endregion

        #region OPC DA Banner & Live Refresh

        private void BtnRegisterCom_Click(object sender, RoutedEventArgs e)
        {
            string exePath = GetCurrentExePath();
            string err;
            bool ok = OpcRegistryHelper.RegisterServer(exePath, out err);
            _isOpcDaRegistered = OpcRegistryHelper.IsServerRegistered(exePath);
            RefreshOpcDaBanner();

            if (ok)
            {
                MessageBox.Show(
                    "OPC DA Server '" + OpcDaConstants.ProgId + "' registered in Windows Registry.\n" +
                    "CLSID: {" + OpcDaConstants.CLSID_NwOpcDa.ToString().ToUpperInvariant() + "}",
                    "Register in Windows",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show("Registration failed: " + err, "Register Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void RefreshOpcDaBanner()
        {
            int totalTags = _runtimeManager.GetAllTagsSnapshot().Count;

            if (_opcDaEngine.IsRunning)
            {
                DotOpcDaStatus.Fill = new SolidColorBrush(Color.FromRgb(22, 163, 74));
                TxtOpcDaStatus.Text = "OPC DA SERVER: RUNNING";
                TxtOpcDaStatus.Foreground = new SolidColorBrush(Color.FromRgb(21, 128, 61));
            }
            else
            {
                DotOpcDaStatus.Fill = new SolidColorBrush(Color.FromRgb(220, 38, 38));
                TxtOpcDaStatus.Text = "OPC DA SERVER: STARTING";
                TxtOpcDaStatus.Foreground = new SolidColorBrush(Color.FromRgb(185, 28, 28));
            }

            if (_isOpcDaRegistered)
            {
                BtnRegisterCom.Visibility = Visibility.Collapsed;
            }
            else
            {
                BtnRegisterCom.Visibility = Visibility.Visible;
                BtnRegisterCom.Content = "Register in Windows";
                BtnRegisterCom.Style = (Style)FindResource("SlateButtonStyle");
            }

            TxtProgId.Text = OpcDaConstants.ProgId;
            TxtClsid.Text = "{" + OpcDaConstants.CLSID_NwOpcDa.ToString().ToUpperInvariant() + "}";
            TxtActiveClients.Text = _opcDaEngine.ClientCount.ToString();
            TxtTotalTags.Text = totalTags.ToString();
        }

        private void UiRefreshTimer_Tick(object sender, EventArgs e)
        {
            RefreshOpcDaBanner();
            RefreshPlcStatusBindings();

            for (int i = 0; i < _tagViewModels.Count; i++)
            {
                _tagViewModels[i].SyncLiveValues();
            }
        }

        #endregion

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!_allowRealExit)
            {
                e.Cancel = true;
                HideToSystemTray();
                return;
            }

            if (_uiRefreshTimer != null)
            {
                _uiRefreshTimer.Stop();
            }

            if (_autoUpdateTimer != null)
            {
                _autoUpdateTimer.Stop();
            }

            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }

            _opcUaEngine.Dispose();
            _opcDaEngine.Dispose();
            _runtimeManager.Dispose();

            base.OnClosing(e);
        }
    }

    #region WPF ViewModels

    public class PlcGroupNodeVm : INotifyPropertyChanged
    {
        public int Id { get; private set; }
        public ObservableCollection<PlcListItemVm> Plcs { get; } = new ObservableCollection<PlcListItemVm>();

        private bool _isSelected;
        public bool IsSelected
        {
            get { return _isSelected; }
            set { if (_isSelected != value) { _isSelected = value; OnPropertyChanged(); } }
        }

        private string _name;
        public string Name
        {
            get { return _name; }
            set { if (_name != value) { _name = value; OnPropertyChanged(); } }
        }

        private string _plcCountText;
        public string PlcCountText
        {
            get { return _plcCountText; }
            set { if (_plcCountText != value) { _plcCountText = value; OnPropertyChanged(); } }
        }

        public PlcGroupNodeVm(PlcGroupConfig config)
        {
            Id = config.Id;
            Name = config.Name;
            RefreshCountText();
        }

        public void RefreshCountText()
        {
            PlcCountText = Plcs.Count + " PLC";
        }

        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    public class PlcListItemVm : INotifyPropertyChanged
    {
        private static readonly Brush GreenBg = new SolidColorBrush(Color.FromRgb(220, 252, 231));
        private static readonly Brush GreenFg = new SolidColorBrush(Color.FromRgb(21, 128, 61));
        private static readonly Brush GreenDot = new SolidColorBrush(Color.FromRgb(22, 163, 74));

        private static readonly Brush RedBg = new SolidColorBrush(Color.FromRgb(254, 226, 226));
        private static readonly Brush RedFg = new SolidColorBrush(Color.FromRgb(185, 28, 28));
        private static readonly Brush RedDot = new SolidColorBrush(Color.FromRgb(220, 38, 38));

        private static readonly Brush GrayBg = new SolidColorBrush(Color.FromRgb(241, 245, 249));
        private static readonly Brush GrayFg = new SolidColorBrush(Color.FromRgb(71, 85, 105));
        private static readonly Brush GrayDot = new SolidColorBrush(Color.FromRgb(100, 116, 139));

        public int Id { get; private set; }
        public int GroupId { get; private set; }
        public ObservableCollection<TagGroupNodeVm> TagGroups { get; } = new ObservableCollection<TagGroupNodeVm>();

        private bool _isSelected;
        public bool IsSelected
        {
            get { return _isSelected; }
            set { if (_isSelected != value) { _isSelected = value; OnPropertyChanged(); } }
        }

        private string _name;
        public string Name
        {
            get { return _name; }
            set { if (_name != value) { _name = value; OnPropertyChanged(); } }
        }

        private string _subtitle;
        public string Subtitle
        {
            get { return _subtitle; }
            set { if (_subtitle != value) { _subtitle = value; OnPropertyChanged(); } }
        }

        private string _statusText;
        public string StatusText
        {
            get { return _statusText; }
            set { if (_statusText != value) { _statusText = value; OnPropertyChanged(); } }
        }

        private Brush _statusBg;
        public Brush StatusBg
        {
            get { return _statusBg; }
            set { if (_statusBg != value) { _statusBg = value; OnPropertyChanged(); } }
        }

        private Brush _statusFg;
        public Brush StatusFg
        {
            get { return _statusFg; }
            set { if (_statusFg != value) { _statusFg = value; OnPropertyChanged(); } }
        }

        private Brush _statusDot;
        public Brush StatusDot
        {
            get { return _statusDot; }
            set { if (_statusDot != value) { _statusDot = value; OnPropertyChanged(); } }
        }

        public PlcListItemVm(PlcDeviceConfig config)
        {
            Id = config.Id;
            GroupId = config.GroupId;
            SyncFromModel(config);
        }

        public void SyncFromModel(PlcDeviceConfig config)
        {
            Name = config.Name;

            if (config.ConnectionType == PlcConnectionType.OmronFinsTcp)
            {
                Subtitle = "FINS TCP • " + config.IpAddress + ":" + config.Port;
            }
            else if (config.ConnectionType == PlcConnectionType.OmronFinsUdp)
            {
                Subtitle = "FINS UDP • " + config.IpAddress + ":" + config.Port;
            }
            else if (config.ConnectionType == PlcConnectionType.OmronUsb)
            {
                string path = config.UsbDevicePath;
                if (string.IsNullOrWhiteSpace(path))
                {
                    path = "Auto-detect";
                }
                Subtitle = "USB • " + path;
            }
            else if (config.ConnectionType == PlcConnectionType.ModbusTcp)
            {
                Subtitle = "Modbus TCP • " + config.IpAddress + ":" + config.Port;
            }
            else
            {
                Subtitle = "Omron CX Simulator";
            }

            if (!config.IsRunning)
            {
                StatusText = "Stopped";
                StatusBg = GrayBg;
                StatusFg = GrayFg;
                StatusDot = GrayDot;
            }
            else if (config.IsConnected)
            {
                StatusText = "Online";
                StatusBg = GreenBg;
                StatusFg = GreenFg;
                StatusDot = GreenDot;
            }
            else
            {
                StatusText = "Offline";
                StatusBg = RedBg;
                StatusFg = RedFg;
                StatusDot = RedDot;
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    public class TagGroupNodeVm : INotifyPropertyChanged
    {
        public int Id { get; private set; }
        public int PlcId { get; private set; }
        public int PlcGroupId { get; private set; }

        private bool _isSelected;
        public bool IsSelected
        {
            get { return _isSelected; }
            set { if (_isSelected != value) { _isSelected = value; OnPropertyChanged(); } }
        }

        private string _name;
        public string Name
        {
            get { return _name; }
            set { if (_name != value) { _name = value; OnPropertyChanged(); } }
        }

        private string _tagCountText;
        public string TagCountText
        {
            get { return _tagCountText; }
            set { if (_tagCountText != value) { _tagCountText = value; OnPropertyChanged(); } }
        }

        public TagGroupNodeVm(TagGroupConfig config, int plcGroupId, int tagCount)
        {
            Id = config.Id;
            PlcId = config.PlcId;
            PlcGroupId = plcGroupId;
            Name = config.Name;
            TagCountText = tagCount + " tag";
        }

        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    public class TagRowVm : INotifyPropertyChanged
    {
        private static readonly Brush GoodBg = new SolidColorBrush(Color.FromRgb(220, 252, 231));
        private static readonly Brush GoodFg = new SolidColorBrush(Color.FromRgb(21, 128, 61));
        private static readonly Brush GoodDot = new SolidColorBrush(Color.FromRgb(22, 163, 74));

        private static readonly Brush BadBg = new SolidColorBrush(Color.FromRgb(254, 226, 226));
        private static readonly Brush BadFg = new SolidColorBrush(Color.FromRgb(185, 28, 28));
        private static readonly Brush BadDot = new SolidColorBrush(Color.FromRgb(220, 38, 38));

        private static readonly Brush OffBg = new SolidColorBrush(Color.FromRgb(241, 245, 249));
        private static readonly Brush OffFg = new SolidColorBrush(Color.FromRgb(71, 85, 105));
        private static readonly Brush OffDot = new SolidColorBrush(Color.FromRgb(100, 116, 139));

        public OpcTagItem Model { get; private set; }
        private readonly bool _isModbus;

        public string TagName { get { return Model.TagName; } }
        public string Address
        {
            get
            {
                if (_isModbus)
                {
                    return "ID:" + Model.SlaveId + "  " + Model.Address;
                }
                return Model.Address;
            }
        }
        public string DataTypeText
        {
            get
            {
                if (Model.DataType == OpcDataType.String)
                {
                    return "String[" + Model.StringLength + "]";
                }
                if (Model.DataType == OpcDataType.Int32 ||
                    Model.DataType == OpcDataType.UInt32 ||
                    Model.DataType == OpcDataType.Float ||
                    Model.DataType == OpcDataType.Double)
                {
                    return Model.DataType.ToString() + " (" + Model.ByteOrder.ToString() + ")";
                }
                return Model.DataType.ToString();
            }
        }
        public string PollingText { get { return Model.PollingMs + " ms"; } }
        public string Description { get { return Model.Description; } }

        private string _valueText;
        public string ValueText
        {
            get { return _valueText; }
            set { if (_valueText != value) { _valueText = value; OnPropertyChanged(); } }
        }

        private string _quality;
        public string Quality
        {
            get { return _quality; }
            set { if (_quality != value) { _quality = value; OnPropertyChanged(); } }
        }

        private Brush _qualityBg;
        public Brush QualityBg
        {
            get { return _qualityBg; }
            set { if (_qualityBg != value) { _qualityBg = value; OnPropertyChanged(); } }
        }

        private Brush _qualityFg;
        public Brush QualityFg
        {
            get { return _qualityFg; }
            set { if (_qualityFg != value) { _qualityFg = value; OnPropertyChanged(); } }
        }

        private Brush _qualityDot;
        public Brush QualityDot
        {
            get { return _qualityDot; }
            set { if (_qualityDot != value) { _qualityDot = value; OnPropertyChanged(); } }
        }

        private string _lastUpdatedText;
        public string LastUpdatedText
        {
            get { return _lastUpdatedText; }
            set { if (_lastUpdatedText != value) { _lastUpdatedText = value; OnPropertyChanged(); } }
        }

        public TagRowVm(OpcTagItem model, bool isModbus)
        {
            Model = model;
            _isModbus = isModbus;
            SyncLiveValues();
        }

        public void SyncLiveValues()
        {
            string valStr = "---";
            if (Model.Value != null)
            {
                valStr = Convert.ToString(Model.Value);
            }
            ValueText = valStr;

            string q = Model.Quality;
            if (string.IsNullOrWhiteSpace(q))
            {
                q = "Offline";
            }
            Quality = q;

            if (string.Equals(q, "Good", StringComparison.OrdinalIgnoreCase))
            {
                QualityBg = GoodBg;
                QualityFg = GoodFg;
                QualityDot = GoodDot;
            }
            else if (string.Equals(q, "Bad", StringComparison.OrdinalIgnoreCase))
            {
                QualityBg = BadBg;
                QualityFg = BadFg;
                QualityDot = BadDot;
            }
            else
            {
                QualityBg = OffBg;
                QualityFg = OffFg;
                QualityDot = OffDot;
            }

            LastUpdatedText = Model.Timestamp.ToString("HH:mm:ss.fff");
        }

        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    #endregion
}

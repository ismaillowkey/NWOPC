using System.Windows;

namespace NWOPC.Windows
{
    public partial class WhatsNewWindow : Window
    {
        public WhatsNewWindow()
        {
            InitializeComponent();
            TxtTitle.Text = "What's New in NWOPC v" + AppVersionInfo.VersionString;
            TxtNotes.Text =
                "Version 0.7.2\r\n" +
                "--------------------------------------------------\r\n" +
                "- Added Dual-Mode Execution (Standalone GUI vs Windows Service) via Setting -> Execution Mode, with top-right mode badge, Stop Service controls, and full backwards compatibility.\r\n" +
                "- Added OPC UA Client under OPC DA Client -> OPC DA Client UA with certificate trust prompt, Event Log, and Bool ON/OFF write controls.\r\n" +
                "- Added OPC UA Server Authentication (Anonymous / Username & Password) and Security Policy settings.\r\n" +
                "- Added Read & Write / Read Only tag access control, Move to Group, table row context menu, and modern UI styling.\r\n" +
                "- Improved NSIS installer to stop, update binary path, and restart NWOPCService automatically during upgrades, and faster non-blocking UI startup.\r\n" +
                "\r\n" +
                "Version 0.7.1\r\n" +
                "--------------------------------------------------\r\n" +
                "- Added built-in OPC DA Client Classic and OPC DA Client UA (Menu -> OPC DA Client) running in isolated child processes, complete with Event Log, Bool ON/OFF radio buttons, and certificate trust prompt.\r\n" +
                "- Added Dual-Mode Execution (Standalone GUI vs Windows Service) via Setting -> Execution Mode, keeping full backwards compatibility with existing installations.\r\n" +
                "- Added OPC UA Server Authentication (Anonymous / Username & Password) and Security Policy settings in Setting -> OPC UA Server Setting.\r\n" +
                "- Added Read & Write / Read Only access control per tag, enforced across PLC Runtime, OPC DA Server, and OPC UA Server.\r\n" +
                "- Added Move to Group on PLC right-click menu, right-click context menu on table rows, tray Exit confirmation, and modern UI styling for dialogs, menus, and controls.\r\n" +
                "- Improved SCADA compatibility: OPC UA write error reporting, OPC DA IOPCAsyncIO2 callbacks, COM registration verification, and write priority over polling.\r\n" +
                "\r\n" +
                "Version 0.6.3\r\n" +
                "--------------------------------------------------\r\n" +
                "- Fixed CLIPBRD_E_CANT_OPEN error when clicking Copy on the OPC UA NodeId (NSID) popup by adding automatic clipboard retry.\r\n" +
                "\r\n" +
                "Version 0.6.2\r\n" +
                "--------------------------------------------------\r\n" +
                "- Upgraded OPC UA Address Space to permanent Numeric NodeIds derived from SQLite database IDs (immune to group/PLC/tag renames).\r\n" +
                "- In-place OPC UA node updates keep active client subscriptions alive when renaming or moving tags/groups.\r\n" +
                "- Added 'NSID' button on every tag row with a one-click Copy popup showing the exact OPC UA NodeId.\r\n" +
                "- Added 'Feedback / Report Bug' tab to the top menu bar.\r\n" +
                "\r\n" +
                "Version 0.6.1\r\n" +
                "--------------------------------------------------\r\n" +
                "- Added Haiwell brand support: Haiwell TCP (IP, Port 502, Station ID).\r\n" +
                "- Added Mitsubishi brand support: FX5U (MC 3E TCP), FX3U (MC 1E TCP), MELSEC-Q (QJ71E71 TCP & UDP), GX Simulator2, and GX Simulator3.\r\n" +
                "- Added IDEC brand support: MicroSmart FC6A TCP, MicroSmart 5A TCP, and Micro3 TCP.\r\n" +
                "- Added Keyence brand support: KV Upper Link TCP & UDP (Port 8501).\r\n" +
                "- Added periodic 30-minute background update check option (Setting -> Auto Check Update) with non-intrusive bottom status bar notification.\r\n" +
                "\r\n" +
                "Version 0.5.7\r\n" +
                "--------------------------------------------------\r\n" +
                "- Added automatic update check on startup via GitHub Releases (ismaillowkey/NWOPC).\r\n" +
                "- Added 'Check for Update' item to the top menu bar.\r\n" +
                "- Added 'Source Code' submenu under About linking directly to the GitHub repository.\r\n" +
                "\r\n" +
                "Version 0.5.6\r\n" +
                "--------------------------------------------------\r\n" +
                "- Upgraded OPC DA Server browsing to full Hierarchical Address Space (PLC Group -> PLC Device -> Tag Group -> Tag), matching OPC UA.\r\n" +
                "- Safe path segment tracking for PLC names containing dots (e.g., hostnames/IPs) during OPC DA browsing.\r\n" +
                "- Added backward-compatible hierarchical & legacy Item ID resolution for OPC DA clients.\r\n" +
                "\r\n" +
                "Version 0.5.5\r\n" +
                "--------------------------------------------------\r\n" +
                "- Added Double (64-bit) data type and Byte Order selector (ABCD, CDAB, BADC, DCBA) for Int32, UInt32, Float, and Double across all PLCs.\r\n" +
                "- Unified red active selection highlight across all TreeView levels (PLC Group, PLC Device, and Tag Group) with auto-select on add.\r\n" +
                "- Centralized SQLite database storage to C:\\ProgramData\\NWPLC\\nwopc.db for both Installer and Portable modes.\r\n" +
                "- Updated launcher script to automatically prompt Run as Administrator (UAC) on Option [1].\r\n" +
                "\r\n" +
                "Version 0.5.1\r\n" +
                "--------------------------------------------------\r\n" +
                "- Added Modbus brand support (Modbus TCP via NWModbusTcp) with IP, Port 502, Default Slave ID, and Zero-Based Addressing.\r\n" +
                "- Added per-tag Slave ID (1 - 247) and Modbus address format (40001, 4x1, 3x1, 0x1, 1x1, 4x1.0) in Add/Edit Tag.\r\n" +
                "- Fixed OPC UA Address Space hierarchy: Objects -> NWOPC -> PLC Group -> PLC Device -> Tag Group -> Tag.\r\n" +
                "- All PLC Groups, PLCs, and Tag Groups are now immediately visible and auto-refreshed in OPC UA.\r\n" +
                "\r\n" +
                "Version 0.4.3\r\n" +
                "--------------------------------------------------\r\n" +
                "- Added Windows NSIS Installer support (Start Menu NWOPC + Uninstall NWOPC, excludes SQLite data files).\r\n" +
                "- Fixed native SQLite.Interop.dll packaging on publish and added writable data folder permissions.\r\n" +
                "- Added Run as Administrator manifest (requireAdministrator) for full Program Files & COM HKLM access.\r\n" +
                "- Auto-launch by Windows COM (OPC DA Client) now starts silently in System Tray.\r\n" +
                "- Manual launch from Start Menu / Desktop immediately brings the existing Tray window to front.\r\n" +
                "- Placed Menu Bar above the NW OPC PLC hero banner.\r\n" +
                "\r\n" +
                "Version 0.4.2\r\n" +
                "--------------------------------------------------\r\n" +
                "- Added NW OPC PLC hero banner, soft card shadows, CSV button icons, and PLC empty-state illustration.\r\n" +
                "- Redesigned full-width TreeView with folder icons, chevrons, and clean selection highlights.\r\n" +
                "- Enforced global single-instance lock (even if folder is copied or executable is renamed).\r\n" +
                "- Added Start Runtime & Stop Runtime actions to System Tray right-click menu.\r\n" +
                "- Added confirmation prompt on File -> Exit and kept OPC DA Server always running.\r\n" +
                "- Updated application icon from logo.png and cleaned up OPC DA banner layout.\r\n" +
                "\r\n" +
                "Version 0.4.1\r\n" +
                "--------------------------------------------------\r\n" +
                "- Added hierarchical PLC Groups (default 'Main Group', auto-created when adding PLC if none exist).\r\n" +
                "- Added per-PLC Tag Groups (default 'Main Group', auto-created when adding Tag if none exist).\r\n" +
                "- Added right-click context menus on Tag Groups (Add Tag, Rename Group, Delete Group).\r\n" +
                "- Added automatic SQLite backup to C:\\ProgramData\\NWPLC\\nwopc_backup.db on every change.\r\n" +
                "- Added File -> Backup Data and Restore Data menu options with auto-restore on fresh install.\r\n" +
                "\r\n" +
                "Version 0.3.1\r\n" +
                "--------------------------------------------------\r\n" +
                "- Rebranded application and server to NWOPC with OPC DA ProgID: NWOPC.DAServer.\r\n" +
                "- Automatic cleanup of legacy OPC DA COM registry entries on registration.\r\n" +
                "- Added persistent OPC UA certificate backup and auto-restore via ProgramData & Windows Certificate Store.\r\n" +
                "- Added Brand selector (Omron) in Add/Edit PLC dialog and always-on Auto Reconnect.\r\n" +
                "- Added 3 NWPLC String formats (1 Reg = 1 Char, 2 Char Non-Swap, 2 Char Swap) with configurable Length.\r\n" +
                "- Close button now auto-minimizes to System Tray (exit only via Tray right-click -> Exit).\r\n" +
                "\r\n" +
                "Version 0.2.0\r\n" +
                "--------------------------------------------------\r\n" +
                "- Redesigned modern user interface with crisp typography, rounded cards, and pill badges.\r\n" +
                "- Added Runtime menu (Start Runtime / Stop Runtime) with automatic state enable/disable.\r\n" +
                "- Stop Runtime stops all PLC devices and releases Omron USB handles for CX-Programmer upload/download.\r\n" +
                "- Added per-tag Polling (ms) setting (default 100 ms) stored in SQLite and displayed in tag table.\r\n" +
                "- Applied official NWOPC application logo and icon.\r\n" +
                "\r\n" +
                "Version 0.1.1\r\n" +
                "--------------------------------------------------\r\n" +
                "- Multi-PLC Omron management (FINS TCP, FINS UDP, USB, CX Simulator).\r\n" +
                "- Unique PLC name validation and SQLite storage inside data folder.\r\n" +
                "- Built-in OPC DA Classic Server with startup registration check.\r\n" +
                "- Built-in OPC UA Server with configurable port and endpoint.\r\n" +
                "- Full automatic tag synchronization to OPC DA & OPC UA on Add/Edit/Delete.\r\n" +
                "- CSV Tag Import/Export, Config Backup/Restore, and Hide to System Tray.";
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}

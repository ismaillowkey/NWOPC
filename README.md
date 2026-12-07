# NWOPC ⚡

> **Multi-PLC OPC DA Classic & OPC UA Server**  
> *Developed by **Ismail Lowkey** | Version: **v0.7.2***

[![Platform](https://img.shields.io/badge/Platform-Windows%20x86%20%7C%20x64-0078D6.svg)](https://github.com/ismaillowkey/NWOPC)
[![.NET Framework](https://img.shields.io/badge/.NET%20Framework-4.7.2-512BD4.svg)](https://dotnet.microsoft.com)
[![Protocol](https://img.shields.io/badge/Protocol-OPC%20DA%20%7C%20OPC%20UA-C4151C.svg)](https://github.com/ismaillowkey/NWOPC)
[![PLC](https://img.shields.io/badge/PLC-Omron%20%7C%20Modbus%20%7C%20Haiwell%20%7C%20Mitsubishi%20%7C%20IDEC%20%7C%20Keyence-4C1.svg)](https://github.com/ismaillowkey/NWOPC)
[![License](https://img.shields.io/badge/License-MIT-555555.svg)](https://github.com/ismaillowkey/NWOPC/blob/main/LICENSE)
[![Support](https://img.shields.io/badge/Support-Saweria-yellow.svg)](https://saweria.co/ismaillowkey)

---

## 📥 Download Latest Installer

Download the latest setup installer from the [GitHub Releases](https://github.com/ismaillowkey/NWOPC/releases) page:

| File | Platform | Download Link |
| :--- | :--- | :--- |
| **NWOPC (Setup Installer)** | Windows 7 / 8 / 10 / 11 (32-bit / 64-bit) | [Download Setup (.exe)](https://github.com/ismaillowkey/NWOPC/releases/latest) |

> 🔄 **Auto Update Notification**:  
> NWOPC includes a **Check for Update** menu and non-intrusive background update checks on startup and every 30 minutes (toggleable under **Setting**), displaying a clickable notification in the bottom status bar when a new version is available.

---

**NWOPC** is a Windows desktop **Multi-PLC OPC DA Classic & OPC UA Server** application built in C# WPF and powered by the `NWPLC` communication library. It bridges industrial PLCs to SCADA, HMI, and OPC clients with a unified hierarchical address space, centralized SQLite storage, and zero-hassle runtime management.

---

## 📸 Screenshots

### Main Dashboard & Live Tag Workstation
![NWOPC Main Dashboard](docs/screenshots/main-dashboard.jpg)

### Add / Configure PLC Device (Omron & Modbus)
![Add PLC Device](docs/screenshots/add-plc-device.jpg)

### Add / Edit OPC Tag — Numeric Data Types & Byte Order
![Add OPC Tag Byte Order](docs/screenshots/add-tag-byte-order.jpg)

### Add / Edit OPC Tag — String Format & Length
![Add OPC Tag String](docs/screenshots/add-tag-string.jpg)

---

## Features

### Supported PLC Brands & Protocols
- **Omron**
  - FINS TCP
  - FINS UDP
  - Omron USB (direct cable connection)
  - Omron CX-Simulator
- **Modbus**
  - Modbus TCP (configurable IP, Port `502`, Default Slave ID, per-tag Slave ID `1–247`, and Zero-Based Addressing)
- **Haiwell**
  - Haiwell TCP (configurable IP, Port `502`, Station ID `1–247`)
- **Mitsubishi**
  - Mitsubishi FX5U (MC 3E Binary TCP, Port `5007`)
  - Mitsubishi FX3U (MC 1E Binary TCP, Port `5000`)
  - Mitsubishi MELSEC-Q QJ71E71 (MC 3E Binary TCP & UDP, Port `5000`)
  - Mitsubishi GX Simulator2 & GX Simulator3
- **IDEC**
  - IDEC MicroSmart FC6A TCP, MicroSmart 5A TCP, and Micro3 TCP (Port `502`, Station ID `1–247`)
- **Keyence**
  - Keyence KV Upper Link TCP & UDP (Port `8501`)

### Built-in OPC Servers
- **OPC DA Classic Server**
  - **ProgID**: `NWOPC.DAServer`
  - **CLSID**: `{7E9C4B12-6A38-4D5F-A1E2-8C4F0B7D3E91}`
  - Full **Hierarchical Address Space** (`OPC_NS_HIERARCHICAL`): `PLC Group -> PLC Device -> Tag Group -> Tag`
  - Automatic Windows COM registration on startup and silent System Tray launch when started by an external OPC DA client (e.g., MatrikonOPC Explorer, OPC Expert, SCADA)
- **OPC UA Server**
  - Configurable port and endpoint via **Setting -> OPC UA Setting**
  - Full 4-level hierarchy: `Objects -> NWOPC -> PLC Group -> PLC Device -> Tag Group -> Tag`
  - Live auto-refresh whenever groups, PLCs, tag groups, or tags are added, edited, or deleted
  - Persistent server certificate stored in `C:\ProgramData\NWOPC\pki` with automatic backup/restore via Windows Certificate Store (`CurrentUser\My`)

- **Built-in OPC DA Classic Client**
  - Accessible via **OPC DA Client -> OPC DA Classic Client**, launched in an isolated child process (`--opc-da-client`) so it never interferes with the main server
  - Auto-discovers local OPC DA 1.0/2.0/3.0 servers, browses hierarchical & flat address spaces, monitors live values/quality/timestamps, and writes tag values directly

### Tag & Data Type Support
- **Data Types**: `Bool`, `Int16`, `UInt16`, `Int32`, `UInt32`, `Float`, `Double` (64-bit), and `String`
- **Byte Order (Endianness)**: `ABCD`, `CDAB`, `BADC`, `DCBA` for `Int32`, `UInt32`, `Float`, and `Double`
- **String Formats**: 3 NWPLC string formats (`1 Reg = 1 Char`, `2 Char Non-Swap`, `2 Char Swap`) with configurable character length
- **Per-Tag Polling**: Customizable polling interval per tag (default `100 ms`)
- **Bulk Management**: CSV Tag Export & Import

### Storage, Runtime & Desktop Integration
- **Centralized SQLite Database**: Stored at `C:\ProgramData\NWPLC\nwopc.db` (shared consistently across both Installer and Portable deployments)
- **Automatic Backup**: Transaction-safe auto-backup to `C:\ProgramData\NWPLC\nwopc_backup.db` on every write, plus manual **File -> Backup Data** and **Restore Data**
- **Runtime Control**: Start/Stop runtime from the menu bar or System Tray. Stopping runtime cleanly disconnects all PLCs and releases Omron USB handles so CX-Programmer can upload/download without conflict
- **Single-Instance & System Tray**: Enforces a global single-instance lock; closing the window minimizes to System Tray, and re-launching brings the existing window to the foreground

---

## Project Structure

```text
NWOPC/
├── NWOPC.sln              # Visual Studio / .NET solution
├── installer.nsi          # NSIS Modern UI 2 Windows Installer script
├── run_or_publish.bat     # Interactive build, run, publish & installer helper
├── lib/                   # Required PLC & runtime libraries (NWPLC.dll, etc.)
└── src/
    ├── NWOPC.csproj       # WPF application project (x86)
    ├── app.manifest       # UAC requireAdministrator manifest
    ├── Data/              # SQLite repository & auto-migration
    ├── Models/            # PLC, Group, Tag, and OPC UA configuration models
    ├── OpcDa/             # OPC DA Classic COM server & hierarchical engine
    ├── OpcUa/             # OPC UA server engine & node manager
    ├── Services/          # Multi-PLC runtime manager & polling engine
    ├── Windows/           # Configuration, Tag Editor, Settings & About dialogs
    └── picture/           # Application icon and branding assets
```

---

## Building & Running

### Prerequisites
- Windows (x86/x64)
- .NET SDK (with .NET Framework 4.7.2 targeting pack / developer pack)
- [NSIS](https://nsis.sourceforge.io/) (`makensis.exe`) *(optional, only required to build the Windows Installer)*
- Administrator privileges (required for HKLM OPC DA COM registration, USB access, and CX-Simulator integration)

### Quick Start via Helper Script
Double-click or run `run_or_publish.bat` from the repository root:
- `[1] Run NWOPC` — Builds Debug and launches `NWOPC.exe` with Administrator elevation (UAC)
- `[2] Publish NWOPC (Release)` — Publishes a clean Release build to `publish/`
- `[3] Create Windows Installer (NSIS)` — Publishes Release and compiles `publish\SetupNWOPC_v<VERSION>_x86.exe`

### Build via CLI
```powershell
dotnet build NWOPC.sln -c Release
```

---

## Author

Created by **Ismail Lowkey**.

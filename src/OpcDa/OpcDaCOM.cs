using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using Microsoft.Win32;

namespace NWOPC.OpcDa
{
    public static class OpcDaConstants
    {
        public static readonly Guid CLSID_NwOpcDa = new Guid("7E9C4B12-6A38-4D5F-A1E2-8C4F0B7D3E91");
        public static readonly Guid CATID_OPCDAServer10 = new Guid("63D5F430-CFE4-11d1-B2C8-0060083BA1FB");
        public static readonly Guid CATID_OPCDAServer20 = new Guid("63D5F432-CFE4-11d1-B2C8-0060083BA1FB");

        public const string ProgId = "NWOPC.DAServer";
        public const string ServerDescription = "NWOPC DA Server";

        public const short OPC_QUALITY_BAD = 0x00;
        public const short OPC_QUALITY_GOOD = 0xC0;

        public const int S_OK = 0;
        public const int S_FALSE = 1;
        public const int E_FAIL = unchecked((int)0x80004005);
        public const int E_NOTIMPL = unchecked((int)0x80004001);
        public const int E_INVALIDARG = unchecked((int)0x80070057);
        public const int E_OUTOFMEMORY = unchecked((int)0x8007000E);
        public const int OPC_E_INVALIDHANDLE = unchecked((int)0xC0040001);
        public const int OPC_E_UNKNOWNITEMID = unchecked((int)0xC0040007);
        public const int OPC_E_BADTYPE = unchecked((int)0xC0040004);
        public const int OPC_E_BADRIGHTS = unchecked((int)0xC0040006);
    }

    public enum OPCSERVERSTATE
    {
        OPC_STATUS_RUNNING = 1,
        OPC_STATUS_FAILED = 2,
        OPC_STATUS_NOCONFIG = 3,
        OPC_STATUS_SUSPENDED = 4,
        OPC_STATUS_TEST = 5,
        OPC_STATUS_COMM_FAULT = 6
    }

    public enum OPCDATASOURCE
    {
        OPC_DS_CACHE = 1,
        OPC_DS_DEVICE = 2
    }

    public enum OPCNAMESPACETYPE
    {
        OPC_NS_HIERARCHICAL = 1,
        OPC_NS_FLAT = 2
    }

    public enum OPCBROWSEDIRECTION
    {
        OPC_BROWSE_UP = 1,
        OPC_BROWSE_DOWN = 2,
        OPC_BROWSE_TO = 3
    }

    public enum OPCBROWSETYPE
    {
        OPC_BRANCH = 1,
        OPC_LEAF = 2,
        OPC_FLAT = 3
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct OPCSERVERSTATUS
    {
        public System.Runtime.InteropServices.ComTypes.FILETIME ftStartTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME ftCurrentTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME ftLastUpdateTime;
        public OPCSERVERSTATE dwServerState;
        public int dwGroupCount;
        public int dwBandWidth;
        public short wMajorVersion;
        public short wMinorVersion;
        public short wBuildNumber;
        public short wReserved;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string szVendorInfo;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct OPCITEMDEF
    {
        [MarshalAs(UnmanagedType.LPWStr)]
        public string szAccessPath;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string szItemID;
        public int bActive;
        public int hClient;
        public int dwBlobSize;
        public IntPtr pBlob;
        public short vtRequestedDataType;
        public short wReserved;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct OPCITEMRESULT
    {
        public int hServer;
        public short vtCanonicalDataType;
        public short wReserved;
        public int dwAccessRights;
        public int dwBlobSize;
        public IntPtr pBlob;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct OPCITEMSTATE
    {
        public int hClient;
        public System.Runtime.InteropServices.ComTypes.FILETIME ftTimeStamp;
        public short wQuality;
        public short wReserved;
        [MarshalAs(UnmanagedType.Struct)]
        public object vDataValue;
    }

    [ComImport]
    [Guid("00000001-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IClassFactory
    {
        [PreserveSig]
        int CreateInstance(IntPtr pUnkOuter, [In] ref Guid riid, out IntPtr ppvObject);
        [PreserveSig]
        int LockServer([MarshalAs(UnmanagedType.Bool)] bool fLock);
    }

    [ComImport]
    [Guid("39c13a4d-011e-11d0-9675-0020afd8adb3")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IOPCServer
    {
        [PreserveSig]
        int AddGroup(
            [MarshalAs(UnmanagedType.LPWStr)] string szName,
            [MarshalAs(UnmanagedType.Bool)] bool bActive,
            int dwRequestedUpdateRate,
            int hClientGroup,
            IntPtr pTimeBias,
            IntPtr pPercentDeadband,
            int dwLCID,
            out int phServerGroup,
            out int pRevisedUpdateRate,
            [In] ref Guid riid,
            [MarshalAs(UnmanagedType.IUnknown)] out object ppUnk);

        [PreserveSig]
        int GetErrorString(int dwError, int dwLocale, [MarshalAs(UnmanagedType.LPWStr)] out string ppString);

        [PreserveSig]
        int GetGroupByName([MarshalAs(UnmanagedType.LPWStr)] string szName, [In] ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppUnk);

        [PreserveSig]
        int GetStatus(out IntPtr ppServerStatus);

        [PreserveSig]
        int RemoveGroup(int hServerGroup, [MarshalAs(UnmanagedType.Bool)] bool bForce);

        [PreserveSig]
        int CreateGroupEnumerator(int dwScope, [In] ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppUnk);
    }

    [ComImport]
    [Guid("F31DFDE2-07B6-11d2-B2D8-0060083BA1FB")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IOPCCommon
    {
        [PreserveSig]
        int SetLocaleID(int dwLcid);
        [PreserveSig]
        int GetLocaleID(out int pdwLcid);
        [PreserveSig]
        int QueryAvailableLocaleIDs(out int pdwCount, out IntPtr pdwLcid);
        [PreserveSig]
        int GetErrorString(int dwError, [MarshalAs(UnmanagedType.LPWStr)] out string ppString);
        [PreserveSig]
        int SetClientName([MarshalAs(UnmanagedType.LPWStr)] string szName);
    }

    [ComImport]
    [Guid("39c13a50-011e-11d0-9675-0020afd8adb3")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IOPCGroupStateMgt
    {
        [PreserveSig]
        int GetState(
            out int pUpdateRate,
            [MarshalAs(UnmanagedType.Bool)] out bool pActive,
            [MarshalAs(UnmanagedType.LPWStr)] out string ppName,
            out int pTimeBias,
            out float pPercentDeadband,
            out int pLCID,
            out int phClientGroup,
            out int phServerGroup);

        [PreserveSig]
        int SetState(
            IntPtr pRequestedUpdateRate,
            out int pRevisedUpdateRate,
            IntPtr pActive,
            IntPtr pTimeBias,
            IntPtr pPercentDeadband,
            IntPtr pLCID,
            IntPtr phClientGroup);

        [PreserveSig]
        int SetName([MarshalAs(UnmanagedType.LPWStr)] string szName);

        [PreserveSig]
        int CloneGroup([MarshalAs(UnmanagedType.LPWStr)] string szName, [In] ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppUnk);
    }

    [ComImport]
    [Guid("39c13a54-011e-11d0-9675-0020afd8adb3")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IOPCItemMgt
    {
        [PreserveSig]
        int AddItems(int dwCount, IntPtr pItemArray, out IntPtr ppAddResults, out IntPtr ppErrors);

        [PreserveSig]
        int ValidateItems(int dwCount, IntPtr pItemArray, [MarshalAs(UnmanagedType.Bool)] bool bBlobUpdate, out IntPtr ppValidationResults, out IntPtr ppErrors);

        [PreserveSig]
        int RemoveItems(int dwCount, IntPtr phServer, out IntPtr ppErrors);

        [PreserveSig]
        int SetActiveState(int dwCount, IntPtr phServer, [MarshalAs(UnmanagedType.Bool)] bool bActive, out IntPtr ppErrors);

        [PreserveSig]
        int SetClientHandles(int dwCount, IntPtr phServer, IntPtr phClient, out IntPtr ppErrors);

        [PreserveSig]
        int SetDatatypes(int dwCount, IntPtr phServer, IntPtr pRequestedDatatypes, out IntPtr ppErrors);

        [PreserveSig]
        int CreateEnumerator([In] ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppUnk);
    }

    [ComImport]
    [Guid("39c13a52-011e-11d0-9675-0020afd8adb3")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IOPCSyncIO
    {
        [PreserveSig]
        int Read(OPCDATASOURCE dwSource, int dwCount, IntPtr phServer, out IntPtr ppItemValues, out IntPtr ppErrors);

        [PreserveSig]
        int Write(int dwCount, IntPtr phServer, IntPtr pItemValues, out IntPtr ppErrors);
    }

    [ComImport]
    [Guid("39c13a71-011e-11d0-9675-0020afd8adb3")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IOPCAsyncIO2
    {
        [PreserveSig]
        int Read(int dwCount, IntPtr phServer, int dwTransactionID, out int pdwCancelID, out IntPtr ppErrors);

        [PreserveSig]
        int Write(int dwCount, IntPtr phServer, IntPtr pItemValues, int dwTransactionID, out int pdwCancelID, out IntPtr ppErrors);

        [PreserveSig]
        int Refresh2(OPCDATASOURCE dwSource, int dwTransactionID, out int pdwCancelID);

        [PreserveSig]
        int Cancel2(int dwCancelID);

        [PreserveSig]
        int SetEnable([MarshalAs(UnmanagedType.Bool)] bool bEnable);

        [PreserveSig]
        int GetEnable([MarshalAs(UnmanagedType.Bool)] out bool pbEnable);
    }

    [ComImport]
    [Guid("39c13a70-011e-11d0-9675-0020afd8adb3")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IOPCDataCallback
    {
        [PreserveSig]
        int OnDataChange(
            int dwTransid, int hGroup, int hrMasterquality, int hrMastererror, int dwCount,
            IntPtr phClientItems, IntPtr pvValues, IntPtr pwQualities, IntPtr pftTimeStamps, IntPtr pErrors);

        [PreserveSig]
        int OnReadComplete(
            int dwTransid, int hGroup, int hrMasterquality, int hrMastererror, int dwCount,
            IntPtr phClientItems, IntPtr pvValues, IntPtr pwQualities, IntPtr pftTimeStamps, IntPtr pErrors);

        [PreserveSig]
        int OnWriteComplete(int dwTransid, int hGroup, int hrMastererr, int dwCount, IntPtr pClienthandles, IntPtr pErrors);

        [PreserveSig]
        int OnCancelComplete(int dwTransid, int hGroup);
    }

    [ComImport]
    [Guid("00000101-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IEnumString
    {
        [PreserveSig]
        int Next(int celt, IntPtr rgelt, IntPtr pceltFetched);
        [PreserveSig]
        int Skip(int celt);
        [PreserveSig]
        int Reset();
        [PreserveSig]
        int Clone(out IEnumString ppenum);
    }

    [ComImport]
    [Guid("39C13A4F-011E-11D0-9675-0020AFD8ADB3")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IOPCBrowseServerAddressSpace
    {
        [PreserveSig]
        int QueryOrganization(out OPCNAMESPACETYPE pNameSpaceType);
        [PreserveSig]
        int ChangeBrowsePosition(OPCBROWSEDIRECTION dwBrowseDirection, [MarshalAs(UnmanagedType.LPWStr)] string szString);
        [PreserveSig]
        int BrowseOPCItemIDs(
            OPCBROWSETYPE dwBrowseFilterType,
            [MarshalAs(UnmanagedType.LPWStr)] string szFilterCriteria,
            short vtDataTypeFilter,
            int dwAccessRightsFilter,
            out IEnumString ppIEnumString);
        [PreserveSig]
        int GetItemID([MarshalAs(UnmanagedType.LPWStr)] string szItemDataID, [MarshalAs(UnmanagedType.LPWStr)] out string szItemID);
        [PreserveSig]
        int BrowseAccessPaths([MarshalAs(UnmanagedType.LPWStr)] string szItemID, out IEnumString ppIEnumString);
    }

    [ComImport]
    [Guid("39c13a72-011e-11d0-9675-0020afd8adb3")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IOPCItemProperties
    {
        [PreserveSig]
        int QueryAvailableProperties(
            [MarshalAs(UnmanagedType.LPWStr)] string szItemID,
            out int pdwCount,
            out IntPtr ppPropertyIDs,
            out IntPtr ppDescriptions,
            out IntPtr ppvtDataTypes);

        [PreserveSig]
        int GetItemProperties(
            [MarshalAs(UnmanagedType.LPWStr)] string szItemID,
            int dwCount,
            IntPtr pdwPropertyIDs,
            out IntPtr ppvData,
            out IntPtr ppErrors);

        [PreserveSig]
        int LookupItemIDs(
            [MarshalAs(UnmanagedType.LPWStr)] string szItemID,
            int dwCount,
            IntPtr pdwPropertyIDs,
            out IntPtr ppszNewItemIDs,
            out IntPtr ppErrors);
    }

    [ComImport]
    [Guid("B196B284-BAB4-101A-B69C-00AA00341D07")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IConnectionPointContainer
    {
        [PreserveSig]
        int EnumConnectionPoints(out IntPtr ppEnum);
        [PreserveSig]
        int FindConnectionPoint([In] ref Guid riid, out IConnectionPoint ppCP);
    }

    [ComImport]
    [Guid("B196B286-BAB4-101A-B69C-00AA00341D07")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IConnectionPoint
    {
        [PreserveSig]
        int GetConnectionInterface(out Guid pIID);
        [PreserveSig]
        int GetConnectionPointContainer(out IConnectionPointContainer ppCPC);
        [PreserveSig]
        int Advise([MarshalAs(UnmanagedType.IUnknown)] object pUnkSink, out int pdwCookie);
        [PreserveSig]
        int Unadvise(int dwCookie);
        [PreserveSig]
        int EnumConnections(out IntPtr ppEnum);
    }

    public static class OpcRegistryHelper
    {
        [DllImport("oleaut32.dll")]
        public static extern int VariantClear(IntPtr pvarg);

        [DllImport("ole32.dll")]
        public static extern int CoInitializeSecurity(
            IntPtr pSecDesc,
            int cAuthSvc,
            IntPtr asAuthSvc,
            IntPtr pReserved1,
            uint dwAuthnLevel,
            uint dwImpLevel,
            IntPtr pAuthInfo,
            uint dwCapabilities,
            IntPtr pReserved3);

        [DllImport("ole32.dll")]
        public static extern int CoRegisterClassObject(
            [In] ref Guid rclsid,
            [MarshalAs(UnmanagedType.IUnknown)] object pUnk,
            int dwClsContext,
            int flags,
            out int lpdwRegister);

        [DllImport("ole32.dll")]
        public static extern int CoRevokeClassObject(int dwRegister);

        public const int CLSCTX_LOCAL_SERVER = 4;
        public const int CLSCTX_REMOTE_SERVER = 16;
        public const int REGCLS_MULTIPLEUSE = 1;

        public static void InitializeComSecurity()
        {
            try
            {
                CoInitializeSecurity(IntPtr.Zero, -1, IntPtr.Zero, IntPtr.Zero, 1, 3, IntPtr.Zero, 0, IntPtr.Zero);
            }
            catch
            {
                // Abaikan jika sudah diinisialisasi oleh runtime
            }
        }

        public static bool RegisterServer(string exePath, out string error)
        {
            return RegisterServer(exePath, out error, null);
        }

        public static bool RegisterServer(string exePath, out string error, string serviceName)
        {
            error = string.Empty;
            try
            {
                if (string.IsNullOrEmpty(exePath))
                {
                    exePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "NWOPC.exe");
                }

                string clsidStr = "{" + OpcDaConstants.CLSID_NwOpcDa.ToString().ToUpperInvariant() + "}";

                // 1. Registrasi di HKCU
                try
                {
                    using (RegistryKey root = Registry.CurrentUser.OpenSubKey(@"Software\Classes", true))
                    {
                        if (root != null)
                        {
                            RegisterInClassesKey(root, clsidStr, exePath, serviceName);
                        }
                    }
                }
                catch
                {
                    // Abaikan jika akses registry terbatas
                }

                // 2. Registrasi di HKLM 32-bit (penting untuk OpcEnum dan client OPC DA 32-bit)
                try
                {
                    using (RegistryKey hklm32 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32).OpenSubKey(@"Software\Classes", true))
                    {
                        if (hklm32 != null)
                        {
                            RegisterInClassesKey(hklm32, clsidStr, exePath, serviceName);
                        }
                    }
                }
                catch
                {
                    // Memerlukan hak Administrator untuk HKLM
                }

                // 3. Registrasi di HKLM 64-bit
                try
                {
                    using (RegistryKey hklm64 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"Software\Classes", true))
                    {
                        if (hklm64 != null)
                        {
                            RegisterInClassesKey(hklm64, clsidStr, exePath, serviceName);
                        }
                    }
                }
                catch
                {
                    // Memerlukan hak Administrator untuk HKLM
                }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static void RegisterInClassesKey(RegistryKey classesKey, string clsidStr, string exePath, string serviceName)
        {
            // Bersihkan ProgID lama agar tidak dobel di daftar OPC DA Client
            try { classesKey.DeleteSubKeyTree("NWOPC-Omron", false); } catch { }
            try { classesKey.DeleteSubKeyTree("NWOPC", false); } catch { }
            try { classesKey.DeleteSubKeyTree(@"AppID\NWOPC-Omron.exe", false); } catch { }

            using (RegistryKey progIdKey = classesKey.CreateSubKey(OpcDaConstants.ProgId))
            {
                progIdKey.SetValue("", OpcDaConstants.ServerDescription);
                using (RegistryKey clsidKey = progIdKey.CreateSubKey("CLSID"))
                {
                    clsidKey.SetValue("", clsidStr);
                }
                using (RegistryKey opcKey = progIdKey.CreateSubKey("OPC"))
                {
                    opcKey.SetValue("", "");
                }
            }

            using (RegistryKey clsidMain = classesKey.CreateSubKey(@"CLSID\" + clsidStr))
            {
                clsidMain.SetValue("", OpcDaConstants.ServerDescription);
                clsidMain.SetValue("AppID", clsidStr);

                using (RegistryKey progIdKey = clsidMain.CreateSubKey("ProgID"))
                {
                    progIdKey.SetValue("", OpcDaConstants.ProgId);
                }

                using (RegistryKey localServerKey = clsidMain.CreateSubKey("LocalServer32"))
                {
                    // Sertakan argumen --com-launch agar saat di-auto-launch oleh Windows COM,
                    // NWOPC langsung berjalan diam-diam di System Tray tanpa mengganggu layar
                    localServerKey.SetValue("", "\"" + exePath + "\" --com-launch");
                }

                using (RegistryKey catKey2 = clsidMain.CreateSubKey(@"Implemented Categories\{63D5F432-CFE4-11d1-B2C8-0060083BA1FB}"))
                {
                    catKey2.SetValue("", "");
                }
                using (RegistryKey catKey1 = clsidMain.CreateSubKey(@"Implemented Categories\{63D5F430-CFE4-11d1-B2C8-0060083BA1FB}"))
                {
                    catKey1.SetValue("", "");
                }
                using (RegistryKey catKey3 = clsidMain.CreateSubKey(@"Implemented Categories\{CC54E38A-DB8C-11d2-AB76-00805F77D1E1}"))
                {
                    catKey3.SetValue("", "");
                }
            }

            using (RegistryKey appKey = classesKey.CreateSubKey(@"AppID\" + clsidStr))
            {
                appKey.SetValue("", OpcDaConstants.ServerDescription);
                appKey.SetValue("AuthenticationLevel", 1, RegistryValueKind.DWord);
                if (!string.IsNullOrWhiteSpace(serviceName))
                {
                    try { appKey.DeleteValue("RunAs", false); } catch { }
                    appKey.SetValue("LocalService", serviceName);
                    appKey.SetValue("ServiceParameters", "--service");
                }
                else
                {
                    try { appKey.DeleteValue("LocalService", false); } catch { }
                    try { appKey.DeleteValue("ServiceParameters", false); } catch { }
                    appKey.SetValue("RunAs", "Interactive User");
                }
            }

            string exeName = Path.GetFileName(exePath);
            if (!string.IsNullOrEmpty(exeName))
            {
                using (RegistryKey exeAppKey = classesKey.CreateSubKey(@"AppID\" + exeName))
                {
                    exeAppKey.SetValue("AppID", clsidStr);
                }
            }
        }

        /// <summary>
        /// Memeriksa apakah OPC DA Server NWOPC-Omron sudah terdaftar di Windows Registry
        /// dan menunjuk ke executable saat ini.
        /// </summary>
        public static bool IsServerRegistered(string expectedExePath)
        {
            try
            {
                string clsidStr = "{" + OpcDaConstants.CLSID_NwOpcDa.ToString().ToUpperInvariant() + "}";
                string normalizedExpected = string.Empty;
                if (!string.IsNullOrWhiteSpace(expectedExePath))
                {
                    normalizedExpected = expectedExePath.Trim().Trim('"');
                }

                // Cek di HKCU terlebih dahulu
                if (IsRegisteredInRoot(Registry.CurrentUser, @"Software\Classes\CLSID\" + clsidStr + @"\LocalServer32", normalizedExpected))
                {
                    return true;
                }

                // Cek di HKLM 32-bit
                using (RegistryKey hklm32 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32))
                {
                    if (IsRegisteredInRoot(hklm32, @"Software\Classes\CLSID\" + clsidStr + @"\LocalServer32", normalizedExpected))
                    {
                        return true;
                    }
                }

                // Cek di HKLM 64-bit
                using (RegistryKey hklm64 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                {
                    if (IsRegisteredInRoot(hklm64, @"Software\Classes\CLSID\" + clsidStr + @"\LocalServer32", normalizedExpected))
                    {
                        return true;
                    }
                }
            }
            catch
            {
                // Abaikan error akses registry saat pengecekan
            }

            return false;
        }

        private static bool IsRegisteredInRoot(RegistryKey root, string subKeyPath, string normalizedExpected)
        {
            if (root == null)
            {
                return false;
            }

            // Pastikan ProgID terbaru (NWOPC.DAServer) juga sudah terdaftar
            string progIdPath = OpcDaConstants.ProgId;
            if (subKeyPath.StartsWith(@"Software\Classes\", StringComparison.OrdinalIgnoreCase))
            {
                progIdPath = @"Software\Classes\" + OpcDaConstants.ProgId;
            }

            using (RegistryKey progIdKey = root.OpenSubKey(progIdPath, false))
            {
                if (progIdKey == null)
                {
                    return false;
                }
            }

            using (RegistryKey localServerKey = root.OpenSubKey(subKeyPath, false))
            {
                if (localServerKey == null)
                {
                    return false;
                }

                string val = Convert.ToString(localServerKey.GetValue("")) ?? string.Empty;
                if (string.IsNullOrWhiteSpace(val))
                {
                    return false;
                }

                if (string.IsNullOrEmpty(normalizedExpected))
                {
                    return true;
                }

                string expectedCommand = "\"" + normalizedExpected + "\" --com-launch";
                return string.Equals(val.Trim(), expectedCommand, StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}

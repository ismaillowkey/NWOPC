using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace NWOPC.OpcDa
{
    public sealed class OpcDaServerInfo
    {
        public string ProgId { get; set; }
        public string Clsid { get; set; }
        public string Description { get; set; }

        public override string ToString()
        {
            if (!string.IsNullOrWhiteSpace(Description) && !string.Equals(Description, ProgId, StringComparison.OrdinalIgnoreCase))
            {
                return ProgId + "  (" + Description + ")";
            }
            return ProgId;
        }
    }

    public sealed class OpcDaBrowseNode
    {
        public string Name { get; set; }
        public string ItemId { get; set; }
        public bool IsBranch { get; set; }
        public List<OpcDaBrowseNode> Children { get; } = new List<OpcDaBrowseNode>();
    }

    public sealed class OpcDaClientItem
    {
        public int ClientHandle { get; set; }
        public int ServerHandle { get; set; }
        public string ItemId { get; set; }
        public short CanonicalDataType { get; set; }
        public int AccessRights { get; set; }
        public object LastValue { get; set; }
        public short LastQuality { get; set; }
        public DateTime LastTimestamp { get; set; }
        public string LastError { get; set; }
    }

    /// <summary>
    /// Engine OPC DA Classic Client berbasis COM Interop murni (tanpa SDK pihak ketiga).
    /// Berjalan di proses terpisah (--opc-da-client) agar tidak pernah mengganggu server utama NWOPC.
    /// </summary>
    public sealed class OpcDaClientEngine : IDisposable
    {
        private static readonly string[] OpcDaCategoryGuids = new string[]
        {
            "{63D5F430-CFE4-11d1-B2C8-0060083BA1FB}", // OPC DA 1.0
            "{63D5F432-CFE4-11d1-B2C8-0060083BA1FB}", // OPC DA 2.0
            "{CC603642-66D7-48f1-B69A-B625E73652D7}"  // OPC DA 3.0
        };

        private static readonly Guid IID_IOPCItemMgt = new Guid("39c13a54-011e-11d0-9675-0020afd8adb3");

        private readonly object _comLock = new object();
        private IOPCServer _server;
        private IOPCBrowseServerAddressSpace _browser;
        private object _groupObj;
        private IOPCItemMgt _itemMgt;
        private IOPCSyncIO _syncIo;
        private int _serverGroupHandle;
        private int _nextClientHandle = 1;
        private bool _isConnected;
        private string _connectedProgId = string.Empty;

        [DllImport("oleaut32.dll")]
        private static extern int VariantClear(IntPtr pvarg);

        public bool IsConnected
        {
            get { return _isConnected; }
        }

        public string ConnectedProgId
        {
            get { return _connectedProgId; }
        }

        public static List<OpcDaServerInfo> DiscoverLocalServers()
        {
            Dictionary<string, OpcDaServerInfo> found = new Dictionary<string, OpcDaServerInfo>(StringComparer.OrdinalIgnoreCase);

            try
            {
                using (RegistryKey hkcu = Registry.CurrentUser.OpenSubKey(@"Software\Classes\CLSID", false))
                {
                    ScanClsidKeyForOpcServers(hkcu, found);
                }
            }
            catch
            {
                // Abaikan jika gagal membaca HKCU
            }

            try
            {
                using (RegistryKey hklm32 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32).OpenSubKey(@"Software\Classes\CLSID", false))
                {
                    ScanClsidKeyForOpcServers(hklm32, found);
                }
            }
            catch
            {
                // Abaikan jika gagal membaca HKLM 32-bit
            }

            try
            {
                using (RegistryKey hklm64 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64).OpenSubKey(@"Software\Classes\CLSID", false))
                {
                    ScanClsidKeyForOpcServers(hklm64, found);
                }
            }
            catch
            {
                // Abaikan jika gagal membaca HKLM 64-bit
            }

            List<OpcDaServerInfo> list = new List<OpcDaServerInfo>(found.Values);
            list.Sort((a, b) => string.Compare(a.ProgId, b.ProgId, StringComparison.OrdinalIgnoreCase));
            return list;
        }

        private static void ScanClsidKeyForOpcServers(RegistryKey clsidRoot, Dictionary<string, OpcDaServerInfo> found)
        {
            if (clsidRoot == null)
            {
                return;
            }

            string[] subKeyNames = clsidRoot.GetSubKeyNames();
            for (int i = 0; i < subKeyNames.Length; i++)
            {
                string clsidName = subKeyNames[i];
                try
                {
                    using (RegistryKey clsidKey = clsidRoot.OpenSubKey(clsidName, false))
                    {
                        if (clsidKey == null)
                        {
                            continue;
                        }

                        if (!HasOpcDaCategory(clsidKey))
                        {
                            continue;
                        }

                        string progId = ReadSubKeyDefaultString(clsidKey, "ProgID");
                        if (string.IsNullOrWhiteSpace(progId))
                        {
                            progId = ReadSubKeyDefaultString(clsidKey, "VersionIndependentProgID");
                        }

                        if (string.IsNullOrWhiteSpace(progId))
                        {
                            continue;
                        }

                        string desc = Convert.ToString(clsidKey.GetValue(string.Empty)) ?? string.Empty;
                        if (!found.ContainsKey(progId))
                        {
                            OpcDaServerInfo info = new OpcDaServerInfo();
                            info.ProgId = progId.Trim();
                            info.Clsid = clsidName;
                            info.Description = desc.Trim();
                            found[progId] = info;
                        }
                    }
                }
                catch
                {
                    // Lewati entri registry yang tidak bisa diakses
                }
            }
        }

        private static bool HasOpcDaCategory(RegistryKey clsidKey)
        {
            using (RegistryKey cats = clsidKey.OpenSubKey("Implemented Categories", false))
            {
                if (cats == null)
                {
                    return false;
                }

                string[] catNames = cats.GetSubKeyNames();
                for (int i = 0; i < catNames.Length; i++)
                {
                    for (int j = 0; j < OpcDaCategoryGuids.Length; j++)
                    {
                        if (string.Equals(catNames[i], OpcDaCategoryGuids[j], StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        private static string ReadSubKeyDefaultString(RegistryKey parent, string subKeyName)
        {
            using (RegistryKey sub = parent.OpenSubKey(subKeyName, false))
            {
                if (sub == null)
                {
                    return string.Empty;
                }
                return Convert.ToString(sub.GetValue(string.Empty)) ?? string.Empty;
            }
        }

        public bool Connect(string progId, out string error)
        {
            error = string.Empty;
            lock (_comLock)
            {
                DisconnectInternal();

                if (string.IsNullOrWhiteSpace(progId))
                {
                    error = "ProgID cannot be empty.";
                    return false;
                }

                try
                {
                    Type serverType = Type.GetTypeFromProgID(progId.Trim(), true);
                    object rawServer = Activator.CreateInstance(serverType);
                    _server = rawServer as IOPCServer;
                    if (_server == null)
                    {
                        error = "COM server does not implement IOPCServer.";
                        ReleaseComObjectSafe(rawServer);
                        return false;
                    }

                    IOPCCommon common = _server as IOPCCommon;
                    if (common != null)
                    {
                        try
                        {
                            common.SetClientName("NWOPC DA Client");
                        }
                        catch
                        {
                            // Opsional
                        }
                    }

                    _browser = _server as IOPCBrowseServerAddressSpace;

                    Guid riid = IID_IOPCItemMgt;
                    int revisedRate;
                    int hr = _server.AddGroup(
                        "NWOPC_Client_WatchGroup",
                        true,
                        500,
                        1,
                        IntPtr.Zero,
                        IntPtr.Zero,
                        0,
                        out _serverGroupHandle,
                        out revisedRate,
                        ref riid,
                        out _groupObj);

                    if (hr < 0 || _groupObj == null)
                    {
                        error = "AddGroup failed (HRESULT 0x" + hr.ToString("X8") + ").";
                        DisconnectInternal();
                        return false;
                    }

                    _itemMgt = _groupObj as IOPCItemMgt;
                    _syncIo = _groupObj as IOPCSyncIO;
                    if (_itemMgt == null || _syncIo == null)
                    {
                        error = "OPC Group does not implement IOPCItemMgt / IOPCSyncIO.";
                        DisconnectInternal();
                        return false;
                    }

                    _isConnected = true;
                    _connectedProgId = progId.Trim();
                    return true;
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    DisconnectInternal();
                    return false;
                }
            }
        }

        public void Disconnect()
        {
            lock (_comLock)
            {
                DisconnectInternal();
            }
        }

        private void DisconnectInternal()
        {
            _isConnected = false;
            _connectedProgId = string.Empty;

            if (_server != null && _serverGroupHandle != 0)
            {
                try
                {
                    _server.RemoveGroup(_serverGroupHandle, true);
                }
                catch
                {
                    // Abaikan error saat disconnect
                }
            }

            _serverGroupHandle = 0;
            _itemMgt = null;
            _syncIo = null;
            _browser = null;

            ReleaseComObjectSafe(_groupObj);
            _groupObj = null;

            ReleaseComObjectSafe(_server);
            _server = null;
        }

        public List<OpcDaBrowseNode> BrowseAddressSpace(out string error)
        {
            error = string.Empty;
            List<OpcDaBrowseNode> roots = new List<OpcDaBrowseNode>();

            lock (_comLock)
            {
                if (!_isConnected || _server == null)
                {
                    error = "Not connected to an OPC DA Server.";
                    return roots;
                }

                if (_browser == null)
                {
                    error = "This OPC DA Server does not support IOPCBrowseServerAddressSpace.";
                    return roots;
                }

                try
                {
                    OPCNAMESPACETYPE nsType;
                    int hr = _browser.QueryOrganization(out nsType);
                    if (hr < 0)
                    {
                        nsType = OPCNAMESPACETYPE.OPC_NS_HIERARCHICAL;
                    }

                    if (nsType == OPCNAMESPACETYPE.OPC_NS_FLAT)
                    {
                        List<string> flatNames = ReadBrowseNames(OPCBROWSETYPE.OPC_FLAT);
                        for (int i = 0; i < flatNames.Count; i++)
                        {
                            OpcDaBrowseNode leaf = new OpcDaBrowseNode();
                            leaf.Name = flatNames[i];
                            leaf.ItemId = flatNames[i];
                            leaf.IsBranch = false;
                            roots.Add(leaf);
                        }
                    }
                    else
                    {
                        MoveBrowserToRoot();
                        BrowseHierarchicalChildren(roots, 0);
                    }
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                }
            }

            return roots;
        }

        private void MoveBrowserToRoot()
        {
            int hr = _browser.ChangeBrowsePosition(OPCBROWSEDIRECTION.OPC_BROWSE_TO, string.Empty);
            if (hr == OpcDaConstants.S_OK)
            {
                return;
            }

            for (int guard = 0; guard < 16; guard++)
            {
                int upHr = _browser.ChangeBrowsePosition(OPCBROWSEDIRECTION.OPC_BROWSE_UP, string.Empty);
                if (upHr != OpcDaConstants.S_OK)
                {
                    break;
                }
            }
        }

        private void BrowseHierarchicalChildren(List<OpcDaBrowseNode> targetList, int depth)
        {
            if (depth > 8)
            {
                return;
            }

            // 1. Ambil semua folder (Branch) di posisi saat ini
            List<string> branches = ReadBrowseNames(OPCBROWSETYPE.OPC_BRANCH);
            for (int i = 0; i < branches.Count; i++)
            {
                string branchName = branches[i];
                OpcDaBrowseNode branchNode = new OpcDaBrowseNode();
                branchNode.Name = branchName;
                branchNode.ItemId = string.Empty;
                branchNode.IsBranch = true;

                int downHr = _browser.ChangeBrowsePosition(OPCBROWSEDIRECTION.OPC_BROWSE_DOWN, branchName);
                if (downHr == OpcDaConstants.S_OK)
                {
                    BrowseHierarchicalChildren(branchNode.Children, depth + 1);
                    _browser.ChangeBrowsePosition(OPCBROWSEDIRECTION.OPC_BROWSE_UP, string.Empty);
                }

                targetList.Add(branchNode);
            }

            // 2. Ambil semua tag (Leaf) di posisi saat ini
            List<string> leaves = ReadBrowseNames(OPCBROWSETYPE.OPC_LEAF);
            for (int i = 0; i < leaves.Count; i++)
            {
                string leafName = leaves[i];
                string fullItemId = leafName;
                try
                {
                    string resolved;
                    int idHr = _browser.GetItemID(leafName, out resolved);
                    if (idHr == OpcDaConstants.S_OK && !string.IsNullOrWhiteSpace(resolved))
                    {
                        fullItemId = resolved;
                    }
                }
                catch
                {
                    // Fallback ke leafName
                }

                OpcDaBrowseNode leafNode = new OpcDaBrowseNode();
                leafNode.Name = leafName;
                leafNode.ItemId = fullItemId;
                leafNode.IsBranch = false;
                targetList.Add(leafNode);
            }
        }

        private List<string> ReadBrowseNames(OPCBROWSETYPE browseType)
        {
            List<string> result = new List<string>();
            IEnumString enumStr = null;

            try
            {
                int hr = _browser.BrowseOPCItemIDs(browseType, string.Empty, 0, 0, out enumStr);
                if (hr < 0 || enumStr == null)
                {
                    return result;
                }

                const int batchSize = 64;
                IntPtr rgelt = Marshal.AllocCoTaskMem(IntPtr.Size * batchSize);
                IntPtr pceltFetched = Marshal.AllocCoTaskMem(sizeof(int));

                try
                {
                    while (true)
                    {
                        Marshal.WriteInt32(pceltFetched, 0);
                        int nextHr = enumStr.Next(batchSize, rgelt, pceltFetched);
                        int fetched = Marshal.ReadInt32(pceltFetched);

                        for (int i = 0; i < fetched; i++)
                        {
                            IntPtr strPtr = Marshal.ReadIntPtr(rgelt, i * IntPtr.Size);
                            if (strPtr != IntPtr.Zero)
                            {
                                string name = Marshal.PtrToStringUni(strPtr);
                                Marshal.FreeCoTaskMem(strPtr);
                                if (!string.IsNullOrEmpty(name))
                                {
                                    result.Add(name);
                                }
                            }
                        }

                        if (nextHr != OpcDaConstants.S_OK || fetched == 0)
                        {
                            break;
                        }
                    }
                }
                finally
                {
                    Marshal.FreeCoTaskMem(rgelt);
                    Marshal.FreeCoTaskMem(pceltFetched);
                }
            }
            catch
            {
                // Abaikan error enumerasi parsial
            }
            finally
            {
                ReleaseComObjectSafe(enumStr);
            }

            return result;
        }

        public bool AddItem(string itemId, out OpcDaClientItem addedItem, out string error)
        {
            addedItem = null;
            error = string.Empty;

            lock (_comLock)
            {
                if (!_isConnected || _itemMgt == null)
                {
                    error = "Not connected to an OPC DA Server.";
                    return false;
                }

                int clientHandle = _nextClientHandle;
                _nextClientHandle++;

                OPCITEMDEF def = new OPCITEMDEF();
                def.szAccessPath = string.Empty;
                def.szItemID = itemId;
                def.bActive = 1;
                def.hClient = clientHandle;
                def.dwBlobSize = 0;
                def.pBlob = IntPtr.Zero;
                def.vtRequestedDataType = 0; // VT_EMPTY (canonical type)
                def.wReserved = 0;

                int defSize = Marshal.SizeOf(typeof(OPCITEMDEF));
                IntPtr pDef = Marshal.AllocCoTaskMem(defSize);
                IntPtr pResults = IntPtr.Zero;
                IntPtr pErrors = IntPtr.Zero;

                try
                {
                    Marshal.StructureToPtr(def, pDef, false);
                    int hr = _itemMgt.AddItems(1, pDef, out pResults, out pErrors);

                    int itemErr = hr;
                    if (pErrors != IntPtr.Zero)
                    {
                        itemErr = Marshal.ReadInt32(pErrors);
                    }

                    if (hr < 0 || itemErr < 0 || pResults == IntPtr.Zero)
                    {
                        error = "AddItems failed for '" + itemId + "' (HRESULT 0x" + itemErr.ToString("X8") + ").";
                        return false;
                    }

                    OPCITEMRESULT res = (OPCITEMRESULT)Marshal.PtrToStructure(pResults, typeof(OPCITEMRESULT));
                    if (res.pBlob != IntPtr.Zero)
                    {
                        Marshal.FreeCoTaskMem(res.pBlob);
                    }

                    addedItem = new OpcDaClientItem();
                    addedItem.ClientHandle = clientHandle;
                    addedItem.ServerHandle = res.hServer;
                    addedItem.ItemId = itemId;
                    addedItem.CanonicalDataType = res.vtCanonicalDataType;
                    addedItem.AccessRights = res.dwAccessRights;
                    addedItem.LastQuality = OpcDaConstants.OPC_QUALITY_BAD;
                    return true;
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    return false;
                }
                finally
                {
                    Marshal.DestroyStructure(pDef, typeof(OPCITEMDEF));
                    Marshal.FreeCoTaskMem(pDef);
                    if (pResults != IntPtr.Zero)
                    {
                        Marshal.FreeCoTaskMem(pResults);
                    }
                    if (pErrors != IntPtr.Zero)
                    {
                        Marshal.FreeCoTaskMem(pErrors);
                    }
                }
            }
        }

        public void RemoveItem(int serverHandle)
        {
            lock (_comLock)
            {
                if (!_isConnected || _itemMgt == null || serverHandle == 0)
                {
                    return;
                }

                IntPtr pHandle = Marshal.AllocCoTaskMem(sizeof(int));
                IntPtr pErrors = IntPtr.Zero;
                try
                {
                    Marshal.WriteInt32(pHandle, serverHandle);
                    _itemMgt.RemoveItems(1, pHandle, out pErrors);
                }
                catch
                {
                    // Abaikan error remove item
                }
                finally
                {
                    Marshal.FreeCoTaskMem(pHandle);
                    if (pErrors != IntPtr.Zero)
                    {
                        Marshal.FreeCoTaskMem(pErrors);
                    }
                }
            }
        }

        public bool ReadItems(List<OpcDaClientItem> items, out string error)
        {
            error = string.Empty;
            if (items == null || items.Count == 0)
            {
                return true;
            }

            lock (_comLock)
            {
                if (!_isConnected || _syncIo == null)
                {
                    error = "Not connected.";
                    return false;
                }

                int count = items.Count;
                IntPtr pHandles = Marshal.AllocCoTaskMem(sizeof(int) * count);
                IntPtr pItemValues = IntPtr.Zero;
                IntPtr pErrors = IntPtr.Zero;

                try
                {
                    for (int i = 0; i < count; i++)
                    {
                        Marshal.WriteInt32(pHandles, i * sizeof(int), items[i].ServerHandle);
                    }

                    int hr = _syncIo.Read(OPCDATASOURCE.OPC_DS_CACHE, count, pHandles, out pItemValues, out pErrors);
                    if (hr < 0)
                    {
                        error = "Sync Read failed (HRESULT 0x" + hr.ToString("X8") + ").";
                        return false;
                    }

                    int stateSize = Marshal.SizeOf(typeof(OPCITEMSTATE));
                    for (int i = 0; i < count; i++)
                    {
                        int itemErr = 0;
                        if (pErrors != IntPtr.Zero)
                        {
                            itemErr = Marshal.ReadInt32(pErrors, i * sizeof(int));
                        }

                        if (pItemValues != IntPtr.Zero)
                        {
                            IntPtr statePtr = new IntPtr(pItemValues.ToInt64() + (long)i * stateSize);
                            OPCITEMSTATE state = (OPCITEMSTATE)Marshal.PtrToStructure(statePtr, typeof(OPCITEMSTATE));

                            if (itemErr >= 0)
                            {
                                items[i].LastValue = state.vDataValue;
                                items[i].LastQuality = state.wQuality;
                                items[i].LastTimestamp = FileTimeToLocalDateTime(state.ftTimeStamp);
                                items[i].LastError = string.Empty;
                            }
                            else
                            {
                                items[i].LastQuality = OpcDaConstants.OPC_QUALITY_BAD;
                                items[i].LastError = "0x" + itemErr.ToString("X8");
                            }

                            Marshal.DestroyStructure(statePtr, typeof(OPCITEMSTATE));
                        }
                    }

                    return true;
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    return false;
                }
                finally
                {
                    Marshal.FreeCoTaskMem(pHandles);
                    if (pItemValues != IntPtr.Zero)
                    {
                        Marshal.FreeCoTaskMem(pItemValues);
                    }
                    if (pErrors != IntPtr.Zero)
                    {
                        Marshal.FreeCoTaskMem(pErrors);
                    }
                }
            }
        }

        public bool WriteItem(OpcDaClientItem item, string rawValueText, out string error)
        {
            error = string.Empty;
            if (item == null)
            {
                error = "Invalid item.";
                return false;
            }

            object typedValue;
            if (!TryConvertWriteValue(item.CanonicalDataType, rawValueText, out typedValue, out error))
            {
                return false;
            }

            lock (_comLock)
            {
                if (!_isConnected || _syncIo == null)
                {
                    error = "Not connected.";
                    return false;
                }

                IntPtr pHandle = Marshal.AllocCoTaskMem(sizeof(int));
                IntPtr pVariant = Marshal.AllocCoTaskMem(24);
                IntPtr pErrors = IntPtr.Zero;

                try
                {
                    Marshal.WriteInt32(pHandle, item.ServerHandle);
                    Marshal.GetNativeVariantForObject(typedValue, pVariant);

                    int hr = _syncIo.Write(1, pHandle, pVariant, out pErrors);
                    int itemErr = hr;
                    if (pErrors != IntPtr.Zero)
                    {
                        itemErr = Marshal.ReadInt32(pErrors);
                    }

                    if (hr < 0 || itemErr < 0)
                    {
                        error = "Write failed (HRESULT 0x" + itemErr.ToString("X8") + ").";
                        return false;
                    }

                    return true;
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    return false;
                }
                finally
                {
                    VariantClear(pVariant);
                    Marshal.FreeCoTaskMem(pVariant);
                    Marshal.FreeCoTaskMem(pHandle);
                    if (pErrors != IntPtr.Zero)
                    {
                        Marshal.FreeCoTaskMem(pErrors);
                    }
                }
            }
        }

        private static bool TryConvertWriteValue(short vt, string rawText, out object converted, out string error)
        {
            converted = null;
            error = string.Empty;
            string text = (rawText ?? string.Empty).Trim();

            try
            {
                if (vt == 11) // VT_BOOL
                {
                    if (string.Equals(text, "1", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(text, "true", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(text, "on", StringComparison.OrdinalIgnoreCase))
                    {
                        converted = true;
                        return true;
                    }
                    if (string.Equals(text, "0", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(text, "false", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(text, "off", StringComparison.OrdinalIgnoreCase))
                    {
                        converted = false;
                        return true;
                    }
                    error = "Invalid Boolean value. Use True/False or 1/0.";
                    return false;
                }
                else if (vt == 2) // VT_I2
                {
                    converted = short.Parse(text, CultureInfo.InvariantCulture);
                    return true;
                }
                else if (vt == 18) // VT_UI2
                {
                    converted = ushort.Parse(text, CultureInfo.InvariantCulture);
                    return true;
                }
                else if (vt == 3) // VT_I4
                {
                    converted = int.Parse(text, CultureInfo.InvariantCulture);
                    return true;
                }
                else if (vt == 19) // VT_UI4
                {
                    converted = uint.Parse(text, CultureInfo.InvariantCulture);
                    return true;
                }
                else if (vt == 4) // VT_R4
                {
                    converted = float.Parse(text, CultureInfo.InvariantCulture);
                    return true;
                }
                else if (vt == 5) // VT_R8
                {
                    converted = double.Parse(text, CultureInfo.InvariantCulture);
                    return true;
                }
                else if (vt == 17) // VT_UI1
                {
                    converted = byte.Parse(text, CultureInfo.InvariantCulture);
                    return true;
                }
                else if (vt == 16) // VT_I1
                {
                    converted = sbyte.Parse(text, CultureInfo.InvariantCulture);
                    return true;
                }
                else
                {
                    // VT_BSTR atau tipe dinamis lainnya
                    converted = rawText ?? string.Empty;
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = "Invalid value for type " + FormatVariantTypeName(vt) + ": " + ex.Message;
                return false;
            }
        }

        public static string FormatVariantTypeName(short vt)
        {
            if (vt == 11) return "Bool";
            if (vt == 2) return "Int16";
            if (vt == 18) return "UInt16";
            if (vt == 3) return "Int32";
            if (vt == 19) return "UInt32";
            if (vt == 4) return "Float";
            if (vt == 5) return "Double";
            if (vt == 8) return "String";
            if (vt == 17) return "Byte";
            if (vt == 16) return "SByte";
            if (vt == 0) return "Variant";
            return "VT(" + vt + ")";
        }

        public static string FormatQualityText(short quality)
        {
            int major = quality & 0xC0;
            if (major == 0xC0)
            {
                return "Good";
            }
            else if (major == 0x40)
            {
                return "Uncertain";
            }
            return "Bad";
        }

        private static DateTime FileTimeToLocalDateTime(System.Runtime.InteropServices.ComTypes.FILETIME ft)
        {
            try
            {
                long ticks = (((long)ft.dwHighDateTime) << 32) | (uint)ft.dwLowDateTime;
                if (ticks <= 0)
                {
                    return DateTime.Now;
                }
                return DateTime.FromFileTimeUtc(ticks).ToLocalTime();
            }
            catch
            {
                return DateTime.Now;
            }
        }

        private static void ReleaseComObjectSafe(object comObj)
        {
            if (comObj == null)
            {
                return;
            }

            try
            {
                if (Marshal.IsComObject(comObj))
                {
                    Marshal.FinalReleaseComObject(comObj);
                }
            }
            catch
            {
                // Abaikan error release COM
            }
        }

        public void Dispose()
        {
            Disconnect();
        }
    }
}

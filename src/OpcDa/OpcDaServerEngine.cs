using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using NWOPC.Models;
using NWOPC.Services;

namespace NWOPC.OpcDa
{
    /// <summary>
    /// OPC DA Classic Server Engine dengan ProgID "NWOPC-Omron".
    /// Mengekspos seluruh tag dari semua PLC dalam format PlcName.TagName.
    /// </summary>
    public class OpcDaServerEngine : IClassFactory, IOPCServer, IOPCCommon, IOPCBrowseServerAddressSpace, IOPCItemProperties, IDisposable
    {
        private readonly PlcRuntimeManager _runtimeManager;
        private int _comCookie = 0;
        private Timer _callbackTimer;
        private bool _isRunning = false;
        private DateTime _startTime = DateTime.UtcNow;
        private readonly List<OpcGroupInstance> _groups = new List<OpcGroupInstance>();
        private readonly List<string> _browsePath = new List<string>();
        private readonly object _lock = new object();
        private int _nextGroupHandle = 1;

        public bool IsRunning
        {
            get { return _isRunning; }
        }

        public int ClientCount
        {
            get
            {
                lock (_lock)
                {
                    return _groups.Count;
                }
            }
        }

        public event Action<string> OnLog;
        public event Action OnStateChanged;

        public OpcDaServerEngine(PlcRuntimeManager runtimeManager)
        {
            _runtimeManager = runtimeManager;
            if (_runtimeManager != null)
            {
                _runtimeManager.OnTagsCollectionChanged += OnTagsCollectionChanged;
            }
        }

        private void OnTagsCollectionChanged()
        {
            List<OpcGroupInstance> groupsSnapshot;
            lock (_lock)
            {
                groupsSnapshot = new List<OpcGroupInstance>(_groups);
            }

            for (int i = 0; i < groupsSnapshot.Count; i++)
            {
                groupsSnapshot[i].SyncWithCurrentTags();
            }

            OnStateChanged?.Invoke();
        }

        public string ServiceName { get; set; }

        public void StartServer()
        {
            if (_isRunning)
            {
                return;
            }

            try
            {
                string exePath = string.Empty;
                Process currentProc = Process.GetCurrentProcess();
                if (currentProc != null && currentProc.MainModule != null)
                {
                    exePath = currentProc.MainModule.FileName;
                }

                string regErr;
                OpcRegistryHelper.RegisterServer(exePath, out regErr, ServiceName);

                Guid clsid = OpcDaConstants.CLSID_NwOpcDa;
                int hr = OpcRegistryHelper.CoRegisterClassObject(
                    ref clsid,
                    this,
                    OpcRegistryHelper.CLSCTX_LOCAL_SERVER | OpcRegistryHelper.CLSCTX_REMOTE_SERVER,
                    OpcRegistryHelper.REGCLS_MULTIPLEUSE,
                    out _comCookie);

                if (hr < 0 || _comCookie == 0)
                {
                    _comCookie = 0;
                    _isRunning = false;
                    Log("Failed to register OPC DA COM ClassObject (HR: 0x" + hr.ToString("X8") + ").");
                    OnStateChanged?.Invoke();
                    return;
                }

                _startTime = DateTime.UtcNow;
                _isRunning = true;

                _callbackTimer = new Timer(CallbackLoop, null, 100, 100);

                Log("OPC DA Server started. ProgID: " + OpcDaConstants.ProgId + " (HR: 0x" + hr.ToString("X8") + ")");
                OnStateChanged?.Invoke();
            }
            catch (Exception ex)
            {
                _comCookie = 0;
                _isRunning = false;
                Log("Failed to start OPC DA Server: " + ex.Message);
                OnStateChanged?.Invoke();
            }
        }

        public void StopServer()
        {
            if (!_isRunning)
            {
                return;
            }

            try
            {
                if (_callbackTimer != null)
                {
                    _callbackTimer.Dispose();
                    _callbackTimer = null;
                }

                if (_comCookie != 0)
                {
                    OpcRegistryHelper.CoRevokeClassObject(_comCookie);
                    _comCookie = 0;
                }

                _isRunning = false;
                Log("OPC DA Server stopped.");
                OnStateChanged?.Invoke();
            }
            catch (Exception ex)
            {
                Log("Error stopping OPC DA Server: " + ex.Message);
            }
        }

        private void CallbackLoop(object state)
        {
            try
            {
                List<OpcGroupInstance> groupsSnapshot;
                lock (_lock)
                {
                    groupsSnapshot = new List<OpcGroupInstance>(_groups);
                }

                DateTime nowUtc = DateTime.UtcNow;
                for (int i = 0; i < groupsSnapshot.Count; i++)
                {
                    OpcGroupInstance group = groupsSnapshot[i];
                    int minRate = group.UpdateRate;
                    if (minRate < 50)
                    {
                        minRate = 50;
                    }

                    if (group.IsActive && (nowUtc - group.LastCallbackTime).TotalMilliseconds >= minRate)
                    {
                        group.LastCallbackTime = nowUtc;
                        OpcGroupInstance capturedGroup = group;
                        ThreadPool.QueueUserWorkItem(_ => capturedGroup.SendNotification(0, false));
                    }
                }
            }
            catch
            {
                // Abaikan error sementara pada siklus callback
            }
        }

        public OpcTagItem FindTag(string identifier)
        {
            return _runtimeManager.FindTagByIdentifier(identifier);
        }

        public bool WriteTagToPlc(OpcTagItem tag, object value)
        {
            string err;
            bool ok = _runtimeManager.WriteTagValue(tag, value, out err);
            if (!ok && !string.IsNullOrEmpty(err))
            {
                Log("Write error on " + tag.FullItemId + ": " + err);
            }
            return ok;
        }

        #region IClassFactory

        public int CreateInstance(IntPtr pUnkOuter, ref Guid riid, out IntPtr ppvObject)
        {
            ppvObject = IntPtr.Zero;
            if (pUnkOuter != IntPtr.Zero)
            {
                return unchecked((int)0x80040110);
            }

            IntPtr pUnk = Marshal.GetIUnknownForObject(this);
            int hr = Marshal.QueryInterface(pUnk, ref riid, out ppvObject);
            Marshal.Release(pUnk);

            if (hr == 0)
            {
                Log("COM Client connected with interface: " + riid.ToString());
                OnStateChanged?.Invoke();
            }
            return hr;
        }

        public int LockServer(bool fLock)
        {
            return OpcDaConstants.S_OK;
        }

        #endregion

        #region IOPCServer

        public int AddGroup(
            string szName,
            bool bActive,
            int dwRequestedUpdateRate,
            int hClientGroup,
            IntPtr pTimeBias,
            IntPtr pPercentDeadband,
            int dwLCID,
            out int phServerGroup,
            out int pRevisedUpdateRate,
            ref Guid riid,
            out object ppUnk)
        {
            lock (_lock)
            {
                int hServer = _nextGroupHandle++;
                phServerGroup = hServer;

                if (dwRequestedUpdateRate < 100)
                {
                    pRevisedUpdateRate = 100;
                }
                else
                {
                    pRevisedUpdateRate = dwRequestedUpdateRate;
                }

                OpcGroupInstance group = new OpcGroupInstance(this, szName, bActive, pRevisedUpdateRate, hClientGroup, hServer);
                _groups.Add(group);

                ppUnk = group;
                Log("OPC Client created group: '" + szName + "' (Handle: " + hServer + ")");
                OnStateChanged?.Invoke();
                return OpcDaConstants.S_OK;
            }
        }

        public int GetErrorString(int dwError, int dwLocale, out string ppString)
        {
            uint code = (uint)dwError;
            if (code == 0)
            {
                ppString = "The operation completed successfully.";
            }
            else if (code == 0xC0040001)
            {
                ppString = "The value of the handle is invalid.";
            }
            else if (code == 0xC0040004)
            {
                ppString = "The data type is invalid.";
            }
            else if (code == 0xC0040007)
            {
                ppString = "The item ID is not found in the server address space.";
            }
            else
            {
                ppString = "OPC Status Code: 0x" + dwError.ToString("X8");
            }
            return OpcDaConstants.S_OK;
        }

        public int GetGroupByName(string szName, ref Guid riid, out object ppUnk)
        {
            lock (_lock)
            {
                for (int i = 0; i < _groups.Count; i++)
                {
                    if (string.Equals(_groups[i].Name, szName, StringComparison.OrdinalIgnoreCase))
                    {
                        ppUnk = _groups[i];
                        return OpcDaConstants.S_OK;
                    }
                }
            }
            ppUnk = null;
            return OpcDaConstants.E_FAIL;
        }

        public int GetStatus(out IntPtr ppServerStatus)
        {
            ppServerStatus = IntPtr.Zero;
            try
            {
                OPCSERVERSTATUS status = new OPCSERVERSTATUS();
                status.szVendorInfo = "NWOPC";
                status.wMajorVersion = (short)AppVersionInfo.Major;
                status.wMinorVersion = (short)AppVersionInfo.Minor;
                status.wBuildNumber = (short)AppVersionInfo.Build;

                if (_isRunning)
                {
                    status.dwServerState = OPCSERVERSTATE.OPC_STATUS_RUNNING;
                }
                else
                {
                    status.dwServerState = OPCSERVERSTATE.OPC_STATUS_NOCONFIG;
                }

                status.dwGroupCount = ClientCount;
                status.dwBandWidth = 0;

                DateTime start = _startTime;
                if (start <= DateTime.MinValue)
                {
                    start = DateTime.UtcNow;
                }

                long startFt = start.ToFileTime();
                status.ftStartTime.dwLowDateTime = (int)(startFt & 0xFFFFFFFF);
                status.ftStartTime.dwHighDateTime = (int)(startFt >> 32);

                long curFt = DateTime.UtcNow.ToFileTime();
                status.ftCurrentTime.dwLowDateTime = (int)(curFt & 0xFFFFFFFF);
                status.ftCurrentTime.dwHighDateTime = (int)(curFt >> 32);
                status.ftLastUpdateTime = status.ftCurrentTime;

                ppServerStatus = Marshal.AllocCoTaskMem(Marshal.SizeOf(typeof(OPCSERVERSTATUS)));
                Marshal.StructureToPtr(status, ppServerStatus, false);
                return OpcDaConstants.S_OK;
            }
            catch (Exception ex)
            {
                Log("GetStatus error: " + ex.Message);
                return OpcDaConstants.E_FAIL;
            }
        }

        public int RemoveGroup(int hServerGroup, bool bForce)
        {
            lock (_lock)
            {
                for (int i = 0; i < _groups.Count; i++)
                {
                    if (_groups[i].ServerHandle == hServerGroup)
                    {
                        _groups.RemoveAt(i);
                        Log("OPC Group " + hServerGroup + " removed.");
                        OnStateChanged?.Invoke();
                        return OpcDaConstants.S_OK;
                    }
                }
            }
            return OpcDaConstants.OPC_E_INVALIDHANDLE;
        }

        public int CreateGroupEnumerator(int dwScope, ref Guid riid, out object ppUnk)
        {
            ppUnk = null;
            return OpcDaConstants.E_NOTIMPL;
        }

        #endregion

        #region IOPCCommon

        public int SetLocaleID(int dwLcid)
        {
            return OpcDaConstants.S_OK;
        }

        public int GetLocaleID(out int pdwLcid)
        {
            pdwLcid = 0x0409;
            return OpcDaConstants.S_OK;
        }

        public int QueryAvailableLocaleIDs(out int pdwCount, out IntPtr pdwLcid)
        {
            pdwCount = 1;
            pdwLcid = Marshal.AllocCoTaskMem(4);
            Marshal.WriteInt32(pdwLcid, 0x0409);
            return OpcDaConstants.S_OK;
        }

        public int GetErrorString(int dwError, out string ppString)
        {
            ppString = "Error " + dwError;
            return OpcDaConstants.S_OK;
        }

        public int SetClientName(string szName)
        {
            Log("OPC Client Name: " + szName);
            return OpcDaConstants.S_OK;
        }

        #endregion

        #region IOPCBrowseServerAddressSpace

        public int QueryOrganization(out OPCNAMESPACETYPE pNameSpaceType)
        {
            // Gunakan Hierarchical agar Matrikon / OPC Expert menampilkan folder:
            // PLC Group -> PLC Device -> Tag Group -> Tag
            pNameSpaceType = OPCNAMESPACETYPE.OPC_NS_HIERARCHICAL;
            return OpcDaConstants.S_OK;
        }

        public int ChangeBrowsePosition(OPCBROWSEDIRECTION dwBrowseDirection, string szString)
        {
            lock (_lock)
            {
                if (dwBrowseDirection == OPCBROWSEDIRECTION.OPC_BROWSE_UP)
                {
                    if (_browsePath.Count == 0)
                    {
                        return OpcDaConstants.E_FAIL;
                    }
                    _browsePath.RemoveAt(_browsePath.Count - 1);
                    return OpcDaConstants.S_OK;
                }
                else if (dwBrowseDirection == OPCBROWSEDIRECTION.OPC_BROWSE_DOWN)
                {
                    if (string.IsNullOrWhiteSpace(szString))
                    {
                        return OpcDaConstants.E_INVALIDARG;
                    }

                    List<string> validBranches = GetChildBranchesAtCurrentPath();
                    for (int i = 0; i < validBranches.Count; i++)
                    {
                        if (string.Equals(validBranches[i], szString, StringComparison.OrdinalIgnoreCase))
                        {
                            _browsePath.Add(validBranches[i]);
                            return OpcDaConstants.S_OK;
                        }
                    }

                    return OpcDaConstants.E_INVALIDARG;
                }
                else if (dwBrowseDirection == OPCBROWSEDIRECTION.OPC_BROWSE_TO)
                {
                    if (string.IsNullOrEmpty(szString))
                    {
                        _browsePath.Clear();
                        return OpcDaConstants.S_OK;
                    }

                    // Coba cocokkan langsung path relatif atau absolut
                    _browsePath.Clear();
                    List<PlcGroupConfig> groups = _runtimeManager.GetGroupsSnapshot();
                    for (int i = 0; i < groups.Count; i++)
                    {
                        if (string.Equals(groups[i].Name, szString, StringComparison.OrdinalIgnoreCase))
                        {
                            _browsePath.Add(groups[i].Name);
                            return OpcDaConstants.S_OK;
                        }
                    }

                    return OpcDaConstants.E_INVALIDARG;
                }

                return OpcDaConstants.E_INVALIDARG;
            }
        }

        public int BrowseOPCItemIDs(
            OPCBROWSETYPE dwBrowseFilterType,
            string szFilterCriteria,
            short vtDataTypeFilter,
            int dwAccessRightsFilter,
            out IEnumString ppIEnumString)
        {
            List<string> names = new List<string>();

            lock (_lock)
            {
                if (dwBrowseFilterType == OPCBROWSETYPE.OPC_BRANCH)
                {
                    List<string> branches = GetChildBranchesAtCurrentPath();
                    for (int i = 0; i < branches.Count; i++)
                    {
                        if (MatchesBrowseFilter(branches[i], szFilterCriteria))
                        {
                            names.Add(branches[i]);
                        }
                    }
                }
                else if (dwBrowseFilterType == OPCBROWSETYPE.OPC_LEAF)
                {
                    List<string> leaves = GetChildLeavesAtCurrentPath();
                    for (int i = 0; i < leaves.Count; i++)
                    {
                        if (MatchesBrowseFilter(leaves[i], szFilterCriteria))
                        {
                            names.Add(leaves[i]);
                        }
                    }
                }
                else
                {
                    // OPC_FLAT: kembalikan seluruh ItemID penuh dari semua tag
                    List<OpcTagItem> allTags = _runtimeManager.GetAllTagsSnapshot();
                    for (int i = 0; i < allTags.Count; i++)
                    {
                        string fullId = _runtimeManager.BuildHierarchicalItemId(allTags[i]);
                        if (MatchesBrowseFilter(fullId, szFilterCriteria))
                        {
                            names.Add(fullId);
                        }
                    }
                }
            }

            ppIEnumString = new OpcEnumString(names);
            return OpcDaConstants.S_OK;
        }

        private List<string> GetChildBranchesAtCurrentPath()
        {
            List<string> result = new List<string>();

            if (_browsePath.Count == 0)
            {
                // Level 0 (Root): daftar PLC Group
                List<PlcGroupConfig> groups = _runtimeManager.GetGroupsSnapshot();
                for (int i = 0; i < groups.Count; i++)
                {
                    result.Add(groups[i].Name);
                }
            }
            else if (_browsePath.Count == 1)
            {
                // Level 1 (di dalam PLC Group): daftar PLC Device
                PlcGroupConfig group = FindGroupByName(_browsePath[0]);
                if (group != null)
                {
                    List<PlcDeviceConfig> plcs = _runtimeManager.GetPlcsSnapshot();
                    for (int i = 0; i < plcs.Count; i++)
                    {
                        if (plcs[i].GroupId == group.Id)
                        {
                            result.Add(plcs[i].Name);
                        }
                    }
                }
            }
            else if (_browsePath.Count == 2)
            {
                // Level 2 (di dalam PLC Device): daftar Tag Group
                PlcDeviceConfig plc = FindPlcByGroupAndName(_browsePath[0], _browsePath[1]);
                if (plc != null)
                {
                    List<TagGroupConfig> tagGroups = _runtimeManager.GetTagGroupsForPlc(plc.Id);
                    for (int i = 0; i < tagGroups.Count; i++)
                    {
                        result.Add(tagGroups[i].Name);
                    }
                }
            }

            return result;
        }

        private List<string> GetChildLeavesAtCurrentPath()
        {
            List<string> result = new List<string>();

            if (_browsePath.Count == 3)
            {
                // Level 3 (di dalam Tag Group): daftar Tag
                PlcDeviceConfig plc = FindPlcByGroupAndName(_browsePath[0], _browsePath[1]);
                if (plc != null)
                {
                    List<TagGroupConfig> tagGroups = _runtimeManager.GetTagGroupsForPlc(plc.Id);
                    for (int i = 0; i < tagGroups.Count; i++)
                    {
                        if (string.Equals(tagGroups[i].Name, _browsePath[2], StringComparison.OrdinalIgnoreCase))
                        {
                            List<OpcTagItem> tags = _runtimeManager.GetTagsForPlcAndGroup(plc.Id, tagGroups[i].Id);
                            for (int t = 0; t < tags.Count; t++)
                            {
                                result.Add(tags[t].TagName);
                            }
                            break;
                        }
                    }
                }
            }

            return result;
        }

        private PlcGroupConfig FindGroupByName(string groupName)
        {
            List<PlcGroupConfig> groups = _runtimeManager.GetGroupsSnapshot();
            for (int i = 0; i < groups.Count; i++)
            {
                if (string.Equals(groups[i].Name, groupName, StringComparison.OrdinalIgnoreCase))
                {
                    return groups[i];
                }
            }
            return null;
        }

        private PlcDeviceConfig FindPlcByGroupAndName(string groupName, string plcName)
        {
            PlcGroupConfig group = FindGroupByName(groupName);
            if (group == null)
            {
                return null;
            }

            List<PlcDeviceConfig> plcs = _runtimeManager.GetPlcsSnapshot();
            for (int i = 0; i < plcs.Count; i++)
            {
                if (plcs[i].GroupId == group.Id && string.Equals(plcs[i].Name, plcName, StringComparison.OrdinalIgnoreCase))
                {
                    return plcs[i];
                }
            }
            return null;
        }

        private static bool MatchesBrowseFilter(string candidate, string filterCriteria)
        {
            if (string.IsNullOrEmpty(filterCriteria) || filterCriteria == "*")
            {
                return true;
            }

            string cleanFilter = filterCriteria.Replace("*", string.Empty);
            if (string.IsNullOrEmpty(cleanFilter))
            {
                return true;
            }

            return candidate.IndexOf(cleanFilter, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public int GetItemID(string szItemDataID, out string szItemID)
        {
            lock (_lock)
            {
                string leaf = szItemDataID ?? string.Empty;
                if (_browsePath.Count == 0)
                {
                    szItemID = leaf;
                }
                else if (string.IsNullOrEmpty(leaf))
                {
                    szItemID = string.Join(".", _browsePath.ToArray());
                }
                else
                {
                    szItemID = string.Join(".", _browsePath.ToArray()) + "." + leaf;
                }
            }
            return OpcDaConstants.S_OK;
        }

        public int BrowseAccessPaths(string szItemID, out IEnumString ppIEnumString)
        {
            ppIEnumString = null;
            return OpcDaConstants.E_NOTIMPL;
        }

        #endregion

        #region IOPCItemProperties

        public int QueryAvailableProperties(
            string szItemID,
            out int pdwCount,
            out IntPtr ppPropertyIDs,
            out IntPtr ppDescriptions,
            out IntPtr ppvtDataTypes)
        {
            OpcTagItem tag = FindTag(szItemID);
            if (tag == null)
            {
                pdwCount = 0;
                ppPropertyIDs = IntPtr.Zero;
                ppDescriptions = IntPtr.Zero;
                ppvtDataTypes = IntPtr.Zero;
                return OpcDaConstants.OPC_E_UNKNOWNITEMID;
            }

            int[] propIDs = { 1, 2, 3, 4, 5, 6 };
            string[] propDescs = { "Item Canonical DataType", "Item Value", "Item Quality", "Item Timestamp", "Item Access Rights", "Server Scan Rate" };
            short[] propTypes = { 2, 12, 2, 7, 3, 4 };

            pdwCount = propIDs.Length;
            ppPropertyIDs = Marshal.AllocCoTaskMem(pdwCount * 4);
            ppDescriptions = Marshal.AllocCoTaskMem(pdwCount * IntPtr.Size);
            ppvtDataTypes = Marshal.AllocCoTaskMem(pdwCount * 2);

            for (int i = 0; i < pdwCount; i++)
            {
                Marshal.WriteInt32(ppPropertyIDs, i * 4, propIDs[i]);
                IntPtr strPtr = Marshal.StringToCoTaskMemUni(propDescs[i]);
                Marshal.WriteIntPtr(ppDescriptions, i * IntPtr.Size, strPtr);
                Marshal.WriteInt16(ppvtDataTypes, i * 2, propTypes[i]);
            }

            return OpcDaConstants.S_OK;
        }

        public int GetItemProperties(
            string szItemID,
            int dwCount,
            IntPtr pdwPropertyIDs,
            out IntPtr ppvData,
            out IntPtr ppErrors)
        {
            ppvData = Marshal.AllocCoTaskMem(dwCount * 16);
            ppErrors = Marshal.AllocCoTaskMem(dwCount * 4);

            OpcTagItem tag = FindTag(szItemID);

            for (int i = 0; i < dwCount; i++)
            {
                int propID = Marshal.ReadInt32(pdwPropertyIDs, i * 4);
                IntPtr pVar = (IntPtr)((long)ppvData + i * 16);

                if (tag == null)
                {
                    Marshal.GetNativeVariantForObject(null, pVar);
                    Marshal.WriteInt32(ppErrors, i * 4, OpcDaConstants.OPC_E_UNKNOWNITEMID);
                    continue;
                }

                object val = null;
                if (propID == 1)
                {
                    val = OpcGroupInstance.GetVarType(tag.DataType);
                }
                else if (propID == 2)
                {
                    val = tag.Value;
                }
                else if (propID == 3)
                {
                    val = tag.QualityCode;
                }
                else if (propID == 4)
                {
                    val = tag.Timestamp.ToString("yyyy-MM-dd HH:mm:ss");
                }
                else if (propID == 5)
                {
                    if (tag.AllowWrite)
                    {
                        val = 3;
                    }
                    else
                    {
                        val = 1;
                    }
                }
                else if (propID == 6)
                {
                    val = 100.0f;
                }

                if (val != null)
                {
                    Marshal.GetNativeVariantForObject(val, pVar);
                    Marshal.WriteInt32(ppErrors, i * 4, OpcDaConstants.S_OK);
                }
                else
                {
                    Marshal.GetNativeVariantForObject(null, pVar);
                    Marshal.WriteInt32(ppErrors, i * 4, OpcDaConstants.E_INVALIDARG);
                }
            }

            return OpcDaConstants.S_OK;
        }

        public int LookupItemIDs(string szItemID, int dwCount, IntPtr pdwPropertyIDs, out IntPtr ppszNewItemIDs, out IntPtr ppErrors)
        {
            ppszNewItemIDs = IntPtr.Zero;
            ppErrors = IntPtr.Zero;
            return OpcDaConstants.E_NOTIMPL;
        }

        #endregion

        private void Log(string msg)
        {
            OnLog?.Invoke("[OPC DA] " + DateTime.Now.ToString("HH:mm:ss") + " " + msg);
        }

        public void Dispose()
        {
            if (_runtimeManager != null)
            {
                _runtimeManager.OnTagsCollectionChanged -= OnTagsCollectionChanged;
            }
            StopServer();
        }
    }

    public class OpcGroupInstance : IOPCGroupStateMgt, IOPCItemMgt, IOPCSyncIO, IOPCAsyncIO2, IConnectionPointContainer, IConnectionPoint
    {
        private readonly OpcDaServerEngine _server;
        public string Name { get; private set; }
        public bool IsActive { get; private set; }
        public int UpdateRate { get; private set; }
        public int ClientHandle { get; private set; }
        public int ServerHandle { get; private set; }
        private bool _asyncEnabled = true;
        public DateTime LastCallbackTime { get; set; } = DateTime.MinValue;

        private readonly Dictionary<int, OpcGroupItemEntry> _items = new Dictionary<int, OpcGroupItemEntry>();
        private readonly Dictionary<int, object> _callbacks = new Dictionary<int, object>();
        private readonly object _lock = new object();
        private int _nextItemHandle = 1000;
        private int _nextCallbackCookie = 1;
        private int _nextCancelId = 1;
        private readonly HashSet<int> _pendingCancelIds = new HashSet<int>();

        private sealed class AsyncWriteRequestItem
        {
            public int ClientHandle { get; set; }
            public OpcTagItem Tag { get; set; }
            public object Value { get; set; }
        }

        public class OpcGroupItemEntry
        {
            public int ServerHandle { get; set; }
            public int ClientHandle { get; set; }
            public string RequestedItemId { get; set; }
            public OpcTagItem Tag { get; set; }
            public bool IsActive { get; set; }
        }

        public void SyncWithCurrentTags()
        {
            lock (_lock)
            {
                foreach (OpcGroupItemEntry entry in _items.Values)
                {
                    string lookupId = entry.RequestedItemId;
                    if (string.IsNullOrWhiteSpace(lookupId) && entry.Tag != null)
                    {
                        lookupId = entry.Tag.FullItemId;
                    }

                    OpcTagItem latest = _server.FindTag(lookupId);
                    if (latest != null)
                    {
                        entry.Tag = latest;
                    }
                    else if (entry.Tag != null)
                    {
                        entry.Tag.Quality = "Offline";
                        entry.Tag.QualityCode = OpcDaConstants.OPC_QUALITY_BAD;
                        entry.Tag.Value = "---";
                    }
                }
            }

            ThreadPool.QueueUserWorkItem(_ => SendNotification(0, true));
        }

        public OpcGroupInstance(OpcDaServerEngine server, string name, bool active, int updateRate, int clientHandle, int serverHandle)
        {
            _server = server;
            if (string.IsNullOrEmpty(name))
            {
                Name = "Group_" + serverHandle;
            }
            else
            {
                Name = name;
            }
            IsActive = active;
            UpdateRate = updateRate;
            ClientHandle = clientHandle;
            ServerHandle = serverHandle;
        }

        #region IOPCGroupStateMgt

        public int GetState(out int pUpdateRate, out bool pActive, out string ppName, out int pTimeBias, out float pPercentDeadband, out int pLCID, out int phClientGroup, out int phServerGroup)
        {
            pUpdateRate = UpdateRate;
            pActive = IsActive;
            ppName = Name;
            pTimeBias = 0;
            pPercentDeadband = 0.0f;
            pLCID = 0x0409;
            phClientGroup = ClientHandle;
            phServerGroup = ServerHandle;
            return OpcDaConstants.S_OK;
        }

        public int SetState(IntPtr pRequestedUpdateRate, out int pRevisedUpdateRate, IntPtr pActive, IntPtr pTimeBias, IntPtr pPercentDeadband, IntPtr pLCID, IntPtr phClientGroup)
        {
            if (pRequestedUpdateRate != IntPtr.Zero)
            {
                int reqRate = Marshal.ReadInt32(pRequestedUpdateRate);
                if (reqRate < 100)
                {
                    UpdateRate = 100;
                }
                else
                {
                    UpdateRate = reqRate;
                }
            }
            pRevisedUpdateRate = UpdateRate;
            if (pActive != IntPtr.Zero)
            {
                IsActive = Marshal.ReadInt32(pActive) != 0;
            }
            return OpcDaConstants.S_OK;
        }

        public int SetName(string szName)
        {
            Name = szName;
            return OpcDaConstants.S_OK;
        }

        public int CloneGroup(string szName, ref Guid riid, out object ppUnk)
        {
            ppUnk = null;
            return OpcDaConstants.E_NOTIMPL;
        }

        #endregion

        #region IOPCItemMgt

        public int AddItems(int dwCount, IntPtr pItemArray, out IntPtr ppAddResults, out IntPtr ppErrors)
        {
            int structSize = Marshal.SizeOf(typeof(OPCITEMDEF));
            int resSize = Marshal.SizeOf(typeof(OPCITEMRESULT));

            ppAddResults = Marshal.AllocCoTaskMem(dwCount * resSize);
            ppErrors = Marshal.AllocCoTaskMem(dwCount * 4);

            lock (_lock)
            {
                for (int i = 0; i < dwCount; i++)
                {
                    IntPtr pCurrent = (IntPtr)((long)pItemArray + i * structSize);
                    OPCITEMDEF def = (OPCITEMDEF)Marshal.PtrToStructure(pCurrent, typeof(OPCITEMDEF));

                    OpcTagItem tag = _server.FindTag(def.szItemID);
                    OPCITEMRESULT res = new OPCITEMRESULT();

                    if (tag != null)
                    {
                        int hItem = _nextItemHandle++;
                        OpcGroupItemEntry entry = new OpcGroupItemEntry();
                        entry.ServerHandle = hItem;
                        entry.ClientHandle = def.hClient;
                        entry.RequestedItemId = def.szItemID;
                        entry.Tag = tag;
                        entry.IsActive = def.bActive != 0;
                        _items[hItem] = entry;

                        res.hServer = hItem;
                        res.vtCanonicalDataType = GetVarType(tag.DataType);
                        if (tag.AllowWrite)
                        {
                            res.dwAccessRights = 3;
                        }
                        else
                        {
                            res.dwAccessRights = 1;
                        }

                        Marshal.StructureToPtr(res, (IntPtr)((long)ppAddResults + i * resSize), false);
                        Marshal.WriteInt32(ppErrors, i * 4, OpcDaConstants.S_OK);
                    }
                    else
                    {
                        res.hServer = 0;
                        Marshal.StructureToPtr(res, (IntPtr)((long)ppAddResults + i * resSize), false);
                        Marshal.WriteInt32(ppErrors, i * 4, OpcDaConstants.OPC_E_UNKNOWNITEMID);
                    }
                }
            }

            ThreadPool.QueueUserWorkItem(_ =>
            {
                Thread.Sleep(30);
                SendNotification(0, true);
            });

            return OpcDaConstants.S_OK;
        }

        public int ValidateItems(int dwCount, IntPtr pItemArray, bool bBlobUpdate, out IntPtr ppValidationResults, out IntPtr ppErrors)
        {
            int structSize = Marshal.SizeOf(typeof(OPCITEMDEF));
            int resSize = Marshal.SizeOf(typeof(OPCITEMRESULT));

            ppValidationResults = Marshal.AllocCoTaskMem(dwCount * resSize);
            ppErrors = Marshal.AllocCoTaskMem(dwCount * 4);

            lock (_lock)
            {
                for (int i = 0; i < dwCount; i++)
                {
                    IntPtr pCurrent = (IntPtr)((long)pItemArray + i * structSize);
                    OPCITEMDEF def = (OPCITEMDEF)Marshal.PtrToStructure(pCurrent, typeof(OPCITEMDEF));
                    OpcTagItem tag = _server.FindTag(def.szItemID);

                    OPCITEMRESULT res = new OPCITEMRESULT();
                    res.hServer = 0;
                    res.pBlob = IntPtr.Zero;
                    res.dwBlobSize = 0;

                    if (tag != null)
                    {
                        res.vtCanonicalDataType = GetVarType(tag.DataType);
                        if (tag.AllowWrite)
                        {
                            res.dwAccessRights = 3;
                        }
                        else
                        {
                            res.dwAccessRights = 1;
                        }
                        Marshal.StructureToPtr(res, (IntPtr)((long)ppValidationResults + i * resSize), false);
                        Marshal.WriteInt32(ppErrors, i * 4, OpcDaConstants.S_OK);
                    }
                    else
                    {
                        Marshal.StructureToPtr(res, (IntPtr)((long)ppValidationResults + i * resSize), false);
                        Marshal.WriteInt32(ppErrors, i * 4, OpcDaConstants.OPC_E_UNKNOWNITEMID);
                    }
                }
            }
            return OpcDaConstants.S_OK;
        }

        public int RemoveItems(int dwCount, IntPtr phServer, out IntPtr ppErrors)
        {
            ppErrors = Marshal.AllocCoTaskMem(dwCount * 4);
            lock (_lock)
            {
                for (int i = 0; i < dwCount; i++)
                {
                    int hServer = Marshal.ReadInt32(phServer, i * 4);
                    _items.Remove(hServer);
                    Marshal.WriteInt32(ppErrors, i * 4, OpcDaConstants.S_OK);
                }
            }
            return OpcDaConstants.S_OK;
        }

        public int SetActiveState(int dwCount, IntPtr phServer, bool bActive, out IntPtr ppErrors)
        {
            ppErrors = Marshal.AllocCoTaskMem(dwCount * 4);
            lock (_lock)
            {
                for (int i = 0; i < dwCount; i++)
                {
                    int hServer = Marshal.ReadInt32(phServer, i * 4);
                    OpcGroupItemEntry entry;
                    if (_items.TryGetValue(hServer, out entry))
                    {
                        entry.IsActive = bActive;
                    }
                    Marshal.WriteInt32(ppErrors, i * 4, OpcDaConstants.S_OK);
                }
            }
            return OpcDaConstants.S_OK;
        }

        public int SetClientHandles(int dwCount, IntPtr phServer, IntPtr phClient, out IntPtr ppErrors)
        {
            ppErrors = Marshal.AllocCoTaskMem(dwCount * 4);
            lock (_lock)
            {
                for (int i = 0; i < dwCount; i++)
                {
                    int hServer = Marshal.ReadInt32(phServer, i * 4);
                    int hClient = Marshal.ReadInt32(phClient, i * 4);
                    OpcGroupItemEntry entry;
                    if (_items.TryGetValue(hServer, out entry))
                    {
                        entry.ClientHandle = hClient;
                    }
                    Marshal.WriteInt32(ppErrors, i * 4, OpcDaConstants.S_OK);
                }
            }
            return OpcDaConstants.S_OK;
        }

        public int SetDatatypes(int dwCount, IntPtr phServer, IntPtr pRequestedDatatypes, out IntPtr ppErrors)
        {
            ppErrors = Marshal.AllocCoTaskMem(dwCount * 4);
            for (int i = 0; i < dwCount; i++)
            {
                Marshal.WriteInt32(ppErrors, i * 4, OpcDaConstants.S_OK);
            }
            return OpcDaConstants.S_OK;
        }

        public int CreateEnumerator(ref Guid riid, out object ppUnk)
        {
            ppUnk = null;
            return OpcDaConstants.E_NOTIMPL;
        }

        #endregion

        #region IOPCSyncIO

        public int Read(OPCDATASOURCE dwSource, int dwCount, IntPtr phServer, out IntPtr ppItemValues, out IntPtr ppErrors)
        {
            int stateSize = Marshal.SizeOf(typeof(OPCITEMSTATE));
            ppItemValues = Marshal.AllocCoTaskMem(dwCount * stateSize);
            ppErrors = Marshal.AllocCoTaskMem(dwCount * 4);

            long ftNow = DateTime.UtcNow.ToFileTime();
            System.Runtime.InteropServices.ComTypes.FILETIME ft = new System.Runtime.InteropServices.ComTypes.FILETIME();
            ft.dwLowDateTime = (int)(ftNow & 0xFFFFFFFF);
            ft.dwHighDateTime = (int)(ftNow >> 32);

            lock (_lock)
            {
                for (int i = 0; i < dwCount; i++)
                {
                    int hServer = Marshal.ReadInt32(phServer, i * 4);
                    IntPtr targetStatePtr = (IntPtr)((long)ppItemValues + i * stateSize);

                    OpcGroupItemEntry entry;
                    if (_items.TryGetValue(hServer, out entry))
                    {
                        OpcTagItem tag = entry.Tag;
                        OPCITEMSTATE state = new OPCITEMSTATE();
                        state.hClient = entry.ClientHandle;
                        state.ftTimeStamp = ft;
                        state.wQuality = tag.QualityCode;
                        state.wReserved = 0;

                        if (tag.QualityCode == OpcDaConstants.OPC_QUALITY_GOOD)
                        {
                            state.vDataValue = ConvertForVariant(tag.Value, tag.DataType);
                        }
                        else
                        {
                            state.vDataValue = GetDefaultVariant(tag.DataType);
                        }

                        Marshal.StructureToPtr(state, targetStatePtr, false);
                        Marshal.WriteInt32(ppErrors, i * 4, OpcDaConstants.S_OK);
                    }
                    else
                    {
                        OPCITEMSTATE state = new OPCITEMSTATE();
                        state.hClient = 0;
                        state.ftTimeStamp = ft;
                        state.wQuality = OpcDaConstants.OPC_QUALITY_BAD;
                        state.vDataValue = 0;
                        Marshal.StructureToPtr(state, targetStatePtr, false);
                        Marshal.WriteInt32(ppErrors, i * 4, OpcDaConstants.OPC_E_INVALIDHANDLE);
                    }
                }
            }
            return OpcDaConstants.S_OK;
        }

        public int Write(int dwCount, IntPtr phServer, IntPtr pItemValues, out IntPtr ppErrors)
        {
            ppErrors = Marshal.AllocCoTaskMem(dwCount * 4);

            lock (_lock)
            {
                for (int i = 0; i < dwCount; i++)
                {
                    int hServer = Marshal.ReadInt32(phServer, i * 4);
                    IntPtr pVal = (IntPtr)((long)pItemValues + i * 16);

                    OpcGroupItemEntry entry;
                    if (_items.TryGetValue(hServer, out entry))
                    {
                        if (entry.Tag != null && !entry.Tag.AllowWrite)
                        {
                            Marshal.WriteInt32(ppErrors, i * 4, OpcDaConstants.OPC_E_BADRIGHTS);
                            continue;
                        }

                        try
                        {
                            object val = Marshal.GetObjectForNativeVariant(pVal);
                            bool ok = _server.WriteTagToPlc(entry.Tag, val);
                            if (ok)
                            {
                                Marshal.WriteInt32(ppErrors, i * 4, OpcDaConstants.S_OK);
                            }
                            else
                            {
                                Marshal.WriteInt32(ppErrors, i * 4, OpcDaConstants.E_FAIL);
                            }
                        }
                        catch
                        {
                            Marshal.WriteInt32(ppErrors, i * 4, OpcDaConstants.OPC_E_BADTYPE);
                        }
                    }
                    else
                    {
                        Marshal.WriteInt32(ppErrors, i * 4, OpcDaConstants.OPC_E_INVALIDHANDLE);
                    }
                }
            }
            return OpcDaConstants.S_OK;
        }

        #endregion

        #region IOPCAsyncIO2

        public int Read(int dwCount, IntPtr phServer, int dwTransactionID, out int pdwCancelID, out IntPtr ppErrors)
        {
            int cancelId = Interlocked.Increment(ref _nextCancelId);
            pdwCancelID = cancelId;

            ppErrors = Marshal.AllocCoTaskMem(dwCount * 4);
            List<OpcGroupItemEntry> validItems = new List<OpcGroupItemEntry>();

            lock (_lock)
            {
                for (int i = 0; i < dwCount; i++)
                {
                    int hServer = Marshal.ReadInt32(phServer, i * 4);
                    OpcGroupItemEntry entry;
                    if (_items.TryGetValue(hServer, out entry))
                    {
                        validItems.Add(entry);
                        Marshal.WriteInt32(ppErrors, i * 4, OpcDaConstants.S_OK);
                    }
                    else
                    {
                        Marshal.WriteInt32(ppErrors, i * 4, OpcDaConstants.OPC_E_INVALIDHANDLE);
                    }
                }

                if (validItems.Count > 0)
                {
                    _pendingCancelIds.Add(cancelId);
                }
            }

            if (validItems.Count > 0)
            {
                ThreadPool.QueueUserWorkItem(_ => ProcessAsyncRead(cancelId, dwTransactionID, validItems));
            }
            return OpcDaConstants.S_OK;
        }

        public int Write(int dwCount, IntPtr phServer, IntPtr pItemValues, int dwTransactionID, out int pdwCancelID, out IntPtr ppErrors)
        {
            int cancelId = Interlocked.Increment(ref _nextCancelId);
            pdwCancelID = cancelId;

            ppErrors = Marshal.AllocCoTaskMem(dwCount * 4);
            List<AsyncWriteRequestItem> validRequests = new List<AsyncWriteRequestItem>();

            lock (_lock)
            {
                for (int i = 0; i < dwCount; i++)
                {
                    int hServer = Marshal.ReadInt32(phServer, i * 4);
                    IntPtr pVal = (IntPtr)((long)pItemValues + i * 16);

                    OpcGroupItemEntry entry;
                    if (_items.TryGetValue(hServer, out entry))
                    {
                        if (entry.Tag != null && !entry.Tag.AllowWrite)
                        {
                            Marshal.WriteInt32(ppErrors, i * 4, OpcDaConstants.OPC_E_BADRIGHTS);
                            continue;
                        }

                        try
                        {
                            object val = Marshal.GetObjectForNativeVariant(pVal);
                            AsyncWriteRequestItem req = new AsyncWriteRequestItem();
                            req.ClientHandle = entry.ClientHandle;
                            req.Tag = entry.Tag;
                            req.Value = val;
                            validRequests.Add(req);
                            Marshal.WriteInt32(ppErrors, i * 4, OpcDaConstants.S_OK);
                        }
                        catch
                        {
                            Marshal.WriteInt32(ppErrors, i * 4, OpcDaConstants.OPC_E_BADTYPE);
                        }
                    }
                    else
                    {
                        Marshal.WriteInt32(ppErrors, i * 4, OpcDaConstants.OPC_E_INVALIDHANDLE);
                    }
                }

                if (validRequests.Count > 0)
                {
                    _pendingCancelIds.Add(cancelId);
                }
            }

            if (validRequests.Count > 0)
            {
                ThreadPool.QueueUserWorkItem(_ => ProcessAsyncWrite(cancelId, dwTransactionID, validRequests));
            }
            return OpcDaConstants.S_OK;
        }

        public int Refresh2(OPCDATASOURCE dwSource, int dwTransactionID, out int pdwCancelID)
        {
            int cancelId = Interlocked.Increment(ref _nextCancelId);
            pdwCancelID = cancelId;

            lock (_lock)
            {
                _pendingCancelIds.Add(cancelId);
            }

            ThreadPool.QueueUserWorkItem(_ =>
            {
                if (!ConsumePendingTransaction(cancelId))
                {
                    SendCancelComplete(dwTransactionID);
                    return;
                }
                SendNotification(dwTransactionID, true);
            });
            return OpcDaConstants.S_OK;
        }

        public int Cancel2(int dwCancelID)
        {
            lock (_lock)
            {
                if (_pendingCancelIds.Remove(dwCancelID))
                {
                    return OpcDaConstants.S_OK;
                }
            }
            return OpcDaConstants.E_FAIL;
        }

        public int SetEnable(bool bEnable)
        {
            _asyncEnabled = bEnable;
            return OpcDaConstants.S_OK;
        }

        public int GetEnable(out bool pbEnable)
        {
            pbEnable = _asyncEnabled;
            return OpcDaConstants.S_OK;
        }

        #endregion

        #region IOPCDataCallback Dispatcher

        private bool ConsumePendingTransaction(int cancelId)
        {
            lock (_lock)
            {
                return _pendingCancelIds.Remove(cancelId);
            }
        }

        private List<IOPCDataCallback> GetRegisteredCallbacks()
        {
            List<IOPCDataCallback> sinks = new List<IOPCDataCallback>();
            lock (_lock)
            {
                if (_callbacks.Count == 0)
                {
                    return sinks;
                }
                foreach (object sinkObj in _callbacks.Values)
                {
                    IOPCDataCallback cb = sinkObj as IOPCDataCallback;
                    if (cb != null)
                    {
                        sinks.Add(cb);
                    }
                }
            }
            return sinks;
        }

        private void SendCancelComplete(int dwTransactionId)
        {
            List<IOPCDataCallback> sinks = GetRegisteredCallbacks();
            for (int i = 0; i < sinks.Count; i++)
            {
                try
                {
                    sinks[i].OnCancelComplete(dwTransactionId, ClientHandle);
                }
                catch
                {
                    // Abaikan error callback pada client yang sudah putus
                }
            }
        }

        private void ProcessAsyncRead(int cancelId, int dwTransactionId, List<OpcGroupItemEntry> items)
        {
            if (!ConsumePendingTransaction(cancelId))
            {
                SendCancelComplete(dwTransactionId);
                return;
            }

            DispatchItemsCallback(dwTransactionId, items, isReadComplete: true);
        }

        private void ProcessAsyncWrite(int cancelId, int dwTransactionId, List<AsyncWriteRequestItem> requests)
        {
            if (!ConsumePendingTransaction(cancelId))
            {
                SendCancelComplete(dwTransactionId);
                return;
            }

            List<IOPCDataCallback> sinks = GetRegisteredCallbacks();
            if (sinks.Count == 0 || requests == null || requests.Count == 0)
            {
                return;
            }

            int count = requests.Count;
            IntPtr pClients = Marshal.AllocCoTaskMem(count * 4);
            IntPtr pErrors = Marshal.AllocCoTaskMem(count * 4);
            int hrMasterErr = OpcDaConstants.S_OK;

            try
            {
                for (int i = 0; i < count; i++)
                {
                    AsyncWriteRequestItem req = requests[i];
                    Marshal.WriteInt32(pClients, i * 4, req.ClientHandle);

                    bool ok = _server.WriteTagToPlc(req.Tag, req.Value);
                    if (ok)
                    {
                        Marshal.WriteInt32(pErrors, i * 4, OpcDaConstants.S_OK);
                    }
                    else
                    {
                        Marshal.WriteInt32(pErrors, i * 4, OpcDaConstants.E_FAIL);
                        hrMasterErr = OpcDaConstants.S_FALSE;
                    }
                }

                for (int i = 0; i < sinks.Count; i++)
                {
                    try
                    {
                        sinks[i].OnWriteComplete(dwTransactionId, ClientHandle, hrMasterErr, count, pClients, pErrors);
                    }
                    catch
                    {
                        // Abaikan error callback pada client yang sudah putus
                    }
                }
            }
            finally
            {
                Marshal.FreeCoTaskMem(pClients);
                Marshal.FreeCoTaskMem(pErrors);
            }
        }

        public void SendNotification(int dwTransid, bool isRefresh)
        {
            if (!_asyncEnabled)
            {
                return;
            }
            if (!IsActive && !isRefresh)
            {
                return;
            }

            List<OpcGroupItemEntry> activeItems = new List<OpcGroupItemEntry>();
            lock (_lock)
            {
                foreach (OpcGroupItemEntry entry in _items.Values)
                {
                    if (entry.IsActive || isRefresh)
                    {
                        activeItems.Add(entry);
                    }
                }
            }

            DispatchItemsCallback(dwTransid, activeItems, isReadComplete: false);
        }

        private void DispatchItemsCallback(int dwTransid, List<OpcGroupItemEntry> items, bool isReadComplete)
        {
            if (items == null || items.Count == 0)
            {
                return;
            }

            List<IOPCDataCallback> sinks = GetRegisteredCallbacks();
            if (sinks.Count == 0)
            {
                return;
            }

            int count = items.Count;
            int variantSize = 16;
            int filetimeSize = 8;

            IntPtr pClients = Marshal.AllocCoTaskMem(count * 4);
            IntPtr pValues = Marshal.AllocCoTaskMem(count * variantSize);
            IntPtr pQualities = Marshal.AllocCoTaskMem(count * 2);
            IntPtr pTimeStamps = Marshal.AllocCoTaskMem(count * filetimeSize);
            IntPtr pErrors = Marshal.AllocCoTaskMem(count * 4);

            long ftNow = DateTime.UtcNow.ToFileTime();
            int hrMasterQuality = OpcDaConstants.S_OK;
            int hrMasterError = OpcDaConstants.S_OK;

            try
            {
                for (int i = 0; i < count; i++)
                {
                    OpcGroupItemEntry entry = items[i];
                    OpcTagItem tag = entry.Tag;

                    Marshal.WriteInt32(pClients, i * 4, entry.ClientHandle);

                    IntPtr pVar = (IntPtr)((long)pValues + i * variantSize);
                    for (int b = 0; b < variantSize; b++)
                    {
                        Marshal.WriteByte(pVar, b, 0);
                    }

                    object val;
                    if (tag.QualityCode == OpcDaConstants.OPC_QUALITY_GOOD)
                    {
                        val = ConvertForVariant(tag.Value, tag.DataType);
                    }
                    else
                    {
                        val = GetDefaultVariant(tag.DataType);
                    }

                    Marshal.GetNativeVariantForObject(val, pVar);

                    short q = tag.QualityCode;
                    Marshal.WriteInt16(pQualities, i * 2, q);
                    if (q != OpcDaConstants.OPC_QUALITY_GOOD)
                    {
                        hrMasterQuality = OpcDaConstants.S_FALSE;
                    }

                    Marshal.WriteInt32(pTimeStamps, i * filetimeSize, (int)(ftNow & 0xFFFFFFFF));
                    Marshal.WriteInt32(pTimeStamps, i * filetimeSize + 4, (int)(ftNow >> 32));
                    Marshal.WriteInt32(pErrors, i * 4, OpcDaConstants.S_OK);
                }

                for (int i = 0; i < sinks.Count; i++)
                {
                    try
                    {
                        if (isReadComplete)
                        {
                            sinks[i].OnReadComplete(dwTransid, ClientHandle, hrMasterQuality, hrMasterError, count, pClients, pValues, pQualities, pTimeStamps, pErrors);
                        }
                        else
                        {
                            sinks[i].OnDataChange(dwTransid, ClientHandle, hrMasterQuality, hrMasterError, count, pClients, pValues, pQualities, pTimeStamps, pErrors);
                        }
                    }
                    catch
                    {
                        // Abaikan error callback pada client yang sudah putus
                    }
                }
            }
            finally
            {
                for (int i = 0; i < count; i++)
                {
                    IntPtr pVar = (IntPtr)((long)pValues + i * variantSize);
                    OpcRegistryHelper.VariantClear(pVar);
                }
                Marshal.FreeCoTaskMem(pClients);
                Marshal.FreeCoTaskMem(pValues);
                Marshal.FreeCoTaskMem(pQualities);
                Marshal.FreeCoTaskMem(pTimeStamps);
                Marshal.FreeCoTaskMem(pErrors);
            }
        }

        #endregion

        #region IConnectionPointContainer & IConnectionPoint

        public int EnumConnectionPoints(out IntPtr ppEnum)
        {
            ppEnum = IntPtr.Zero;
            return OpcDaConstants.E_NOTIMPL;
        }

        public int FindConnectionPoint(ref Guid riid, out IConnectionPoint ppCP)
        {
            if (riid == new Guid("39c13a70-011e-11d0-9675-0020afd8adb3"))
            {
                ppCP = this;
                return OpcDaConstants.S_OK;
            }
            ppCP = null;
            return unchecked((int)0x80040200);
        }

        public int GetConnectionInterface(out Guid pIID)
        {
            pIID = new Guid("39c13a70-011e-11d0-9675-0020afd8adb3");
            return OpcDaConstants.S_OK;
        }

        public int GetConnectionPointContainer(out IConnectionPointContainer ppCPC)
        {
            ppCPC = this;
            return OpcDaConstants.S_OK;
        }

        public int Advise(object pUnkSink, out int pdwCookie)
        {
            lock (_lock)
            {
                pdwCookie = _nextCallbackCookie++;
                _callbacks[pdwCookie] = pUnkSink;
            }
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Thread.Sleep(50);
                SendNotification(0, true);
            });
            return OpcDaConstants.S_OK;
        }

        public int Unadvise(int dwCookie)
        {
            lock (_lock)
            {
                _callbacks.Remove(dwCookie);
                return OpcDaConstants.S_OK;
            }
        }

        public int EnumConnections(out IntPtr ppEnum)
        {
            ppEnum = IntPtr.Zero;
            return OpcDaConstants.E_NOTIMPL;
        }

        #endregion

        public static short GetVarType(OpcDataType dt)
        {
            if (dt == OpcDataType.Bool)
            {
                return 11; // VT_BOOL
            }
            else if (dt == OpcDataType.Int16)
            {
                return 2; // VT_I2
            }
            else if (dt == OpcDataType.UInt16)
            {
                return 18; // VT_UI2
            }
            else if (dt == OpcDataType.Int32)
            {
                return 3; // VT_I4
            }
            else if (dt == OpcDataType.UInt32)
            {
                return 19; // VT_UI4
            }
            else if (dt == OpcDataType.Float)
            {
                return 4; // VT_R4
            }
            else if (dt == OpcDataType.Double)
            {
                return 5; // VT_R8
            }
            return 8; // VT_BSTR
        }

        private static object ConvertForVariant(object val, OpcDataType dt)
        {
            if (val == null)
            {
                return GetDefaultVariant(dt);
            }

            try
            {
                if (dt == OpcDataType.Bool)
                {
                    return Convert.ToBoolean(val, CultureInfo.InvariantCulture);
                }
                else if (dt == OpcDataType.Int16)
                {
                    return Convert.ToInt16(val, CultureInfo.InvariantCulture);
                }
                else if (dt == OpcDataType.UInt16)
                {
                    return Convert.ToUInt16(val, CultureInfo.InvariantCulture);
                }
                else if (dt == OpcDataType.Int32)
                {
                    return Convert.ToInt32(val, CultureInfo.InvariantCulture);
                }
                else if (dt == OpcDataType.UInt32)
                {
                    return Convert.ToUInt32(val, CultureInfo.InvariantCulture);
                }
                else if (dt == OpcDataType.Float)
                {
                    return Convert.ToSingle(val, CultureInfo.InvariantCulture);
                }
                else if (dt == OpcDataType.Double)
                {
                    return Convert.ToDouble(val, CultureInfo.InvariantCulture);
                }
                else
                {
                    return Convert.ToString(val) ?? string.Empty;
                }
            }
            catch
            {
                return GetDefaultVariant(dt);
            }
        }

        private static object GetDefaultVariant(OpcDataType dt)
        {
            if (dt == OpcDataType.Bool)
            {
                return false;
            }
            else if (dt == OpcDataType.Int16)
            {
                return (short)0;
            }
            else if (dt == OpcDataType.UInt16)
            {
                return (ushort)0;
            }
            else if (dt == OpcDataType.Int32)
            {
                return 0;
            }
            else if (dt == OpcDataType.UInt32)
            {
                return (uint)0;
            }
            else if (dt == OpcDataType.Float)
            {
                return 0.0f;
            }
            else if (dt == OpcDataType.Double)
            {
                return 0.0d;
            }
            return string.Empty;
        }
    }

    public class OpcEnumString : IEnumString
    {
        private readonly List<string> _items;
        private int _index = 0;

        public OpcEnumString(List<string> items)
        {
            if (items == null)
            {
                _items = new List<string>();
            }
            else
            {
                _items = items;
            }
        }

        public int Next(int celt, IntPtr rgelt, IntPtr pceltFetched)
        {
            int fetched = 0;
            while (fetched < celt && _index < _items.Count)
            {
                IntPtr pStr = Marshal.StringToCoTaskMemUni(_items[_index]);
                Marshal.WriteIntPtr(rgelt, fetched * IntPtr.Size, pStr);
                _index++;
                fetched++;
            }

            if (pceltFetched != IntPtr.Zero)
            {
                Marshal.WriteInt32(pceltFetched, fetched);
            }

            if (fetched == celt)
            {
                return OpcDaConstants.S_OK;
            }
            return OpcDaConstants.S_FALSE;
        }

        public int Skip(int celt)
        {
            _index += celt;
            if (_index <= _items.Count)
            {
                return OpcDaConstants.S_OK;
            }
            _index = _items.Count;
            return OpcDaConstants.S_FALSE;
        }

        public int Reset()
        {
            _index = 0;
            return OpcDaConstants.S_OK;
        }

        public int Clone(out IEnumString ppenum)
        {
            OpcEnumString clone = new OpcEnumString(_items);
            clone._index = _index;
            ppenum = clone;
            return OpcDaConstants.S_OK;
        }
    }
}

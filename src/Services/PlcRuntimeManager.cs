using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NetToCXSim.Core;
using NWOPC.Data;
using NWOPC.Models;
using NWPLC;

namespace NWOPC.Services
{
    /// <summary>
    /// Mengelola lifecycle koneksi dan polling untuk semua PLC Omron menggunakan library NWPLC.
    /// </summary>
    public class PlcRuntimeManager : IDisposable
    {
        private readonly SqliteRepository _repository;
        private readonly object _syncLock = new object();

        private readonly List<PlcGroupConfig> _groups = new List<PlcGroupConfig>();
        private readonly List<PlcDeviceConfig> _plcs = new List<PlcDeviceConfig>();
        private readonly List<TagGroupConfig> _tagGroups = new List<TagGroupConfig>();
        private readonly List<OpcTagItem> _allTags = new List<OpcTagItem>();
        private readonly Dictionary<int, PlcWorkerContext> _workers = new Dictionary<int, PlcWorkerContext>();
        private int _nextServerHandle = 100;
        private volatile bool _isRuntimeRunning = true;

        public bool IsRuntimeRunning
        {
            get { return _isRuntimeRunning; }
        }

        public event Action<OpcTagItem> OnTagUpdated;
        public event Action<PlcDeviceConfig> OnPlcStateChanged;
        public event Action OnTagsCollectionChanged;
        public event Action<string> OnLog;

        private class PlcWorkerContext
        {
            public PlcDeviceConfig Config { get; set; }
            public PlcClientBase Client { get; set; }
            public CancellationTokenSource Cts { get; set; }
            public Task PollTask { get; set; }
            public readonly object ClientLock = new object();
            public int PendingWritesCount = 0;
            public readonly ManualResetEventSlim NoPendingWritesEvent = new ManualResetEventSlim(true);
        }

        public PlcRuntimeManager(SqliteRepository repository)
        {
            _repository = repository;
            ReloadFromDatabase();
        }

        public void ReloadFromDatabase()
        {
            StopAllPlcs();

            lock (_syncLock)
            {
                _groups.Clear();
                _plcs.Clear();
                _tagGroups.Clear();
                _allTags.Clear();

                List<PlcGroupConfig> dbGroups = _repository.GetAllGroups();
                for (int i = 0; i < dbGroups.Count; i++)
                {
                    _groups.Add(dbGroups[i]);
                }

                List<PlcDeviceConfig> dbPlcs = _repository.GetAllPlcs();
                for (int i = 0; i < dbPlcs.Count; i++)
                {
                    _plcs.Add(dbPlcs[i]);
                }

                List<TagGroupConfig> dbTagGroups = _repository.GetAllTagGroups();
                for (int i = 0; i < dbTagGroups.Count; i++)
                {
                    _tagGroups.Add(dbTagGroups[i]);
                }

                List<OpcTagItem> dbTags = _repository.GetAllTags();
                for (int i = 0; i < dbTags.Count; i++)
                {
                    dbTags[i].ServerHandle = _nextServerHandle++;
                    _allTags.Add(dbTags[i]);
                }
            }

            OnTagsCollectionChanged?.Invoke();
            if (_isRuntimeRunning)
            {
                StartAllActivePlcs();
            }
        }

        public List<PlcGroupConfig> GetGroupsSnapshot()
        {
            lock (_syncLock)
            {
                return new List<PlcGroupConfig>(_groups);
            }
        }

        public PlcGroupConfig GetGroupById(int groupId)
        {
            lock (_syncLock)
            {
                for (int i = 0; i < _groups.Count; i++)
                {
                    if (_groups[i].Id == groupId)
                    {
                        return _groups[i];
                    }
                }
            }
            return null;
        }

        /// <summary>
        /// Memastikan minimal ada 1 group ("Main Group"). Jika belum ada group sama sekali,
        /// otomatis membuat "Main Group" dan mengembalikannya.
        /// </summary>
        public PlcGroupConfig EnsureDefaultGroup()
        {
            lock (_syncLock)
            {
                if (_groups.Count > 0)
                {
                    return _groups[0];
                }
            }

            PlcGroupConfig mainGroup = new PlcGroupConfig();
            mainGroup.Name = "Main Group";
            _repository.InsertGroup(mainGroup);

            lock (_syncLock)
            {
                _groups.Add(mainGroup);
            }

            return mainGroup;
        }

        public bool AddGroup(string groupName, out PlcGroupConfig createdGroup, out string errorMessage)
        {
            createdGroup = null;
            errorMessage = string.Empty;

            if (string.IsNullOrWhiteSpace(groupName))
            {
                errorMessage = "Group Name cannot be empty.";
                return false;
            }

            string cleanName = groupName.Trim();
            if (_repository.IsGroupNameExists(cleanName))
            {
                errorMessage = "Group Name '" + cleanName + "' already exists.";
                return false;
            }

            PlcGroupConfig newGroup = new PlcGroupConfig();
            newGroup.Name = cleanName;
            _repository.InsertGroup(newGroup);

            lock (_syncLock)
            {
                _groups.Add(newGroup);
            }

            createdGroup = newGroup;
            OnTagsCollectionChanged?.Invoke();
            return true;
        }

        public bool RenameGroup(int groupId, string newName, out string errorMessage)
        {
            errorMessage = string.Empty;

            if (string.IsNullOrWhiteSpace(newName))
            {
                errorMessage = "Group Name cannot be empty.";
                return false;
            }

            string cleanName = newName.Trim();
            if (_repository.IsGroupNameExists(cleanName, groupId))
            {
                errorMessage = "Group Name '" + cleanName + "' already exists.";
                return false;
            }

            PlcGroupConfig group = GetGroupById(groupId);
            if (group == null)
            {
                errorMessage = "Group not found.";
                return false;
            }

            group.Name = cleanName;
            _repository.UpdateGroup(group);

            lock (_syncLock)
            {
                for (int i = 0; i < _plcs.Count; i++)
                {
                    if (_plcs[i].GroupId == groupId)
                    {
                        _plcs[i].GroupName = cleanName;
                    }
                }
            }

            OnTagsCollectionChanged?.Invoke();
            return true;
        }

        public void DeleteGroup(int groupId)
        {
            List<int> plcIdsInGroup = new List<int>();
            lock (_syncLock)
            {
                for (int i = 0; i < _plcs.Count; i++)
                {
                    if (_plcs[i].GroupId == groupId)
                    {
                        plcIdsInGroup.Add(_plcs[i].Id);
                    }
                }
            }

            for (int i = 0; i < plcIdsInGroup.Count; i++)
            {
                StopPlc(plcIdsInGroup[i]);
            }

            _repository.DeleteGroup(groupId);

            lock (_syncLock)
            {
                for (int i = _allTags.Count - 1; i >= 0; i--)
                {
                    if (plcIdsInGroup.Contains(_allTags[i].PlcId))
                    {
                        _allTags.RemoveAt(i);
                    }
                }

                for (int i = _tagGroups.Count - 1; i >= 0; i--)
                {
                    if (plcIdsInGroup.Contains(_tagGroups[i].PlcId))
                    {
                        _tagGroups.RemoveAt(i);
                    }
                }

                for (int i = _plcs.Count - 1; i >= 0; i--)
                {
                    if (_plcs[i].GroupId == groupId)
                    {
                        _plcs.RemoveAt(i);
                    }
                }

                for (int i = _groups.Count - 1; i >= 0; i--)
                {
                    if (_groups[i].Id == groupId)
                    {
                        _groups.RemoveAt(i);
                        break;
                    }
                }
            }

            OnTagsCollectionChanged?.Invoke();
        }

        public List<PlcDeviceConfig> GetPlcsSnapshot()
        {
            lock (_syncLock)
            {
                return new List<PlcDeviceConfig>(_plcs);
            }
        }

        public PlcDeviceConfig GetPlcById(int plcId)
        {
            lock (_syncLock)
            {
                for (int i = 0; i < _plcs.Count; i++)
                {
                    if (_plcs[i].Id == plcId)
                    {
                        return _plcs[i];
                    }
                }
            }
            return null;
        }

        public List<OpcTagItem> GetAllTagsSnapshot()
        {
            lock (_syncLock)
            {
                return new List<OpcTagItem>(_allTags);
            }
        }

        public List<OpcTagItem> GetTagsForPlc(int plcId)
        {
            List<OpcTagItem> result = new List<OpcTagItem>();
            lock (_syncLock)
            {
                for (int i = 0; i < _allTags.Count; i++)
                {
                    if (_allTags[i].PlcId == plcId)
                    {
                        result.Add(_allTags[i]);
                    }
                }
            }
            return result;
        }

        public List<OpcTagItem> GetTagsForPlcAndGroup(int plcId, int tagGroupId)
        {
            List<OpcTagItem> result = new List<OpcTagItem>();
            lock (_syncLock)
            {
                for (int i = 0; i < _allTags.Count; i++)
                {
                    if (_allTags[i].PlcId == plcId && _allTags[i].TagGroupId == tagGroupId)
                    {
                        result.Add(_allTags[i]);
                    }
                }
            }
            return result;
        }

        #region Tag Group Management

        public List<TagGroupConfig> GetTagGroupsForPlc(int plcId)
        {
            List<TagGroupConfig> result = new List<TagGroupConfig>();
            lock (_syncLock)
            {
                for (int i = 0; i < _tagGroups.Count; i++)
                {
                    if (_tagGroups[i].PlcId == plcId)
                    {
                        result.Add(_tagGroups[i]);
                    }
                }
            }
            return result;
        }

        public TagGroupConfig GetTagGroupById(int tagGroupId)
        {
            lock (_syncLock)
            {
                for (int i = 0; i < _tagGroups.Count; i++)
                {
                    if (_tagGroups[i].Id == tagGroupId)
                    {
                        return _tagGroups[i];
                    }
                }
            }
            return null;
        }

        /// <summary>
        /// Memastikan PLC memiliki minimal 1 Tag Group ("Main Group").
        /// Jika belum ada Tag Group sama sekali pada PLC ini, otomatis membuat "Main Group".
        /// </summary>
        public TagGroupConfig EnsureDefaultTagGroupForPlc(int plcId)
        {
            lock (_syncLock)
            {
                for (int i = 0; i < _tagGroups.Count; i++)
                {
                    if (_tagGroups[i].PlcId == plcId)
                    {
                        return _tagGroups[i];
                    }
                }
            }

            TagGroupConfig mainGroup = new TagGroupConfig();
            mainGroup.PlcId = plcId;
            mainGroup.Name = "Main Group";
            _repository.InsertTagGroup(mainGroup);

            lock (_syncLock)
            {
                _tagGroups.Add(mainGroup);
            }

            return mainGroup;
        }

        public bool AddTagGroup(int plcId, string groupName, out TagGroupConfig createdGroup, out string errorMessage)
        {
            createdGroup = null;
            errorMessage = string.Empty;

            if (string.IsNullOrWhiteSpace(groupName))
            {
                errorMessage = "Tag Group Name cannot be empty.";
                return false;
            }

            string cleanName = groupName.Trim();
            if (_repository.IsTagGroupNameExists(plcId, cleanName))
            {
                errorMessage = "Tag Group '" + cleanName + "' already exists in this PLC.";
                return false;
            }

            TagGroupConfig newGroup = new TagGroupConfig();
            newGroup.PlcId = plcId;
            newGroup.Name = cleanName;
            _repository.InsertTagGroup(newGroup);

            lock (_syncLock)
            {
                _tagGroups.Add(newGroup);
            }

            createdGroup = newGroup;
            OnTagsCollectionChanged?.Invoke();
            return true;
        }

        public bool RenameTagGroup(int tagGroupId, string newName, out string errorMessage)
        {
            errorMessage = string.Empty;

            if (string.IsNullOrWhiteSpace(newName))
            {
                errorMessage = "Tag Group Name cannot be empty.";
                return false;
            }

            TagGroupConfig group = GetTagGroupById(tagGroupId);
            if (group == null)
            {
                errorMessage = "Tag Group not found.";
                return false;
            }

            string cleanName = newName.Trim();
            if (_repository.IsTagGroupNameExists(group.PlcId, cleanName, tagGroupId))
            {
                errorMessage = "Tag Group '" + cleanName + "' already exists in this PLC.";
                return false;
            }

            group.Name = cleanName;
            _repository.UpdateTagGroup(group);

            lock (_syncLock)
            {
                for (int i = 0; i < _allTags.Count; i++)
                {
                    if (_allTags[i].TagGroupId == tagGroupId)
                    {
                        _allTags[i].TagGroupName = cleanName;
                    }
                }
            }

            OnTagsCollectionChanged?.Invoke();
            return true;
        }

        public void DeleteTagGroup(int tagGroupId)
        {
            _repository.DeleteTagGroup(tagGroupId);

            lock (_syncLock)
            {
                for (int i = _allTags.Count - 1; i >= 0; i--)
                {
                    if (_allTags[i].TagGroupId == tagGroupId)
                    {
                        _allTags.RemoveAt(i);
                    }
                }

                for (int i = _tagGroups.Count - 1; i >= 0; i--)
                {
                    if (_tagGroups[i].Id == tagGroupId)
                    {
                        _tagGroups.RemoveAt(i);
                        break;
                    }
                }
            }

            OnTagsCollectionChanged?.Invoke();
        }

        #endregion

        public string BuildHierarchicalItemId(OpcTagItem tag)
        {
            if (tag == null)
            {
                return string.Empty;
            }

            PlcDeviceConfig plc = GetPlcById(tag.PlcId);
            string plcGroupName = "Main Group";
            if (plc != null && !string.IsNullOrWhiteSpace(plc.GroupName))
            {
                plcGroupName = plc.GroupName;
            }

            string tagGroupName = tag.TagGroupName;
            if (string.IsNullOrWhiteSpace(tagGroupName))
            {
                tagGroupName = "Main Group";
            }

            return plcGroupName + "." + tag.PlcName + "." + tagGroupName + "." + tag.TagName;
        }

        public OpcTagItem FindTagByIdentifier(string identifier)
        {
            if (string.IsNullOrWhiteSpace(identifier))
            {
                return null;
            }

            string cleanId = identifier.Trim();

            lock (_syncLock)
            {
                // 1. Cari exact match berdasarkan hierarki penuh (PlcGroup.PlcName.TagGroup.TagName)
                for (int i = 0; i < _allTags.Count; i++)
                {
                    string hierId = BuildHierarchicalItemId(_allTags[i]);
                    if (string.Equals(hierId, cleanId, StringComparison.OrdinalIgnoreCase))
                    {
                        return _allTags[i];
                    }
                }

                // 2. Cari match berdasarkan PlcName.TagGroup.TagName
                for (int i = 0; i < _allTags.Count; i++)
                {
                    string plcTagGroupId = _allTags[i].PlcName + "." + _allTags[i].TagGroupName + "." + _allTags[i].TagName;
                    if (string.Equals(plcTagGroupId, cleanId, StringComparison.OrdinalIgnoreCase))
                    {
                        return _allTags[i];
                    }
                }

                // 3. Cari match berdasarkan FullItemId (PlcName.TagName)
                for (int i = 0; i < _allTags.Count; i++)
                {
                    if (string.Equals(_allTags[i].FullItemId, cleanId, StringComparison.OrdinalIgnoreCase))
                    {
                        return _allTags[i];
                    }
                }

                // 4. Fallback match berdasarkan TagName langsung
                for (int i = 0; i < _allTags.Count; i++)
                {
                    if (string.Equals(_allTags[i].TagName, cleanId, StringComparison.OrdinalIgnoreCase))
                    {
                        return _allTags[i];
                    }
                }
            }

            return null;
        }

        #region PLC Management

        public bool AddPlc(PlcDeviceConfig config, out string errorMessage)
        {
            errorMessage = string.Empty;

            if (config == null || string.IsNullOrWhiteSpace(config.Name))
            {
                errorMessage = "PLC Name cannot be empty.";
                return false;
            }

            config.Name = config.Name.Trim();

            if (_repository.IsPlcNameExists(config.Name))
            {
                errorMessage = "PLC Name '" + config.Name + "' already exists. Duplicate PLC names are not allowed.";
                return false;
            }

            // Pastikan PLC masuk ke group yang valid; jika belum ada group sama sekali, otomatis buat "Main Group"
            PlcGroupConfig targetGroup = null;
            if (config.GroupId > 0)
            {
                targetGroup = GetGroupById(config.GroupId);
            }
            if (targetGroup == null)
            {
                targetGroup = EnsureDefaultGroup();
            }

            config.GroupId = targetGroup.Id;
            config.GroupName = targetGroup.Name;

            _repository.InsertPlc(config);

            lock (_syncLock)
            {
                _plcs.Add(config);
            }

            if (config.IsActive && _isRuntimeRunning)
            {
                StartPlc(config.Id);
            }

            OnPlcStateChanged?.Invoke(config);
            OnTagsCollectionChanged?.Invoke();
            return true;
        }

        public bool UpdatePlc(PlcDeviceConfig updatedConfig, out string errorMessage)
        {
            errorMessage = string.Empty;

            if (updatedConfig == null || string.IsNullOrWhiteSpace(updatedConfig.Name))
            {
                errorMessage = "PLC Name cannot be empty.";
                return false;
            }

            updatedConfig.Name = updatedConfig.Name.Trim();

            if (_repository.IsPlcNameExists(updatedConfig.Name, updatedConfig.Id))
            {
                errorMessage = "PLC Name '" + updatedConfig.Name + "' already exists. Duplicate PLC names are not allowed.";
                return false;
            }

            bool wasRunning = IsPlcRunning(updatedConfig.Id);
            StopPlc(updatedConfig.Id);

            _repository.UpdatePlc(updatedConfig);

            PlcDeviceConfig existing = GetPlcById(updatedConfig.Id);
            if (existing != null)
            {
                lock (_syncLock)
                {
                    existing.Name = updatedConfig.Name;
                    existing.ConnectionType = updatedConfig.ConnectionType;
                    existing.IpAddress = updatedConfig.IpAddress;
                    existing.Port = updatedConfig.Port;
                    existing.DestinationNode = updatedConfig.DestinationNode;
                    existing.SourceNode = updatedConfig.SourceNode;
                    existing.PlcModel = updatedConfig.PlcModel;
                    existing.UsbDevicePath = updatedConfig.UsbDevicePath;
                    existing.DefaultSlaveId = updatedConfig.DefaultSlaveId;
                    existing.ZeroBasedAddressing = updatedConfig.ZeroBasedAddressing;
                    existing.ConnectTimeoutMs = updatedConfig.ConnectTimeoutMs;
                    existing.ReceiveTimeoutMs = updatedConfig.ReceiveTimeoutMs;
                    existing.RetryCount = updatedConfig.RetryCount;
                    existing.AutoReconnect = updatedConfig.AutoReconnect;
                    existing.PollingIntervalMs = updatedConfig.PollingIntervalMs;
                    existing.IsActive = updatedConfig.IsActive;

                    // Perbarui PlcName pada semua tag milik PLC ini
                    for (int i = 0; i < _allTags.Count; i++)
                    {
                        if (_allTags[i].PlcId == existing.Id)
                        {
                            _allTags[i].PlcName = existing.Name;
                        }
                    }
                }

                if (_isRuntimeRunning && (existing.IsActive || wasRunning))
                {
                    if (existing.IsActive)
                    {
                        StartPlc(existing.Id);
                    }
                }

                OnPlcStateChanged?.Invoke(existing);
                OnTagsCollectionChanged?.Invoke();
            }

            return true;
        }

        public bool MovePlcToGroup(int plcId, int targetGroupId, out string errorMessage)
        {
            errorMessage = string.Empty;

            PlcDeviceConfig plc = GetPlcById(plcId);
            if (plc == null)
            {
                errorMessage = "PLC not found.";
                return false;
            }

            PlcGroupConfig targetGroup = GetGroupById(targetGroupId);
            if (targetGroup == null)
            {
                errorMessage = "Target PLC Group not found.";
                return false;
            }

            if (plc.GroupId == targetGroup.Id)
            {
                return true;
            }

            PlcDeviceConfig copyForDb = plc.Clone();
            copyForDb.GroupId = targetGroup.Id;
            copyForDb.GroupName = targetGroup.Name;
            _repository.UpdatePlc(copyForDb);

            lock (_syncLock)
            {
                plc.GroupId = targetGroup.Id;
                plc.GroupName = targetGroup.Name;
            }

            Log("Moved PLC '" + plc.Name + "' to group '" + targetGroup.Name + "'.");
            OnPlcStateChanged?.Invoke(plc);
            OnTagsCollectionChanged?.Invoke();
            return true;
        }

        public void DeletePlc(int plcId)
        {
            StopPlc(plcId);
            _repository.DeletePlc(plcId);

            lock (_syncLock)
            {
                for (int i = _allTags.Count - 1; i >= 0; i--)
                {
                    if (_allTags[i].PlcId == plcId)
                    {
                        _allTags.RemoveAt(i);
                    }
                }

                for (int i = _tagGroups.Count - 1; i >= 0; i--)
                {
                    if (_tagGroups[i].PlcId == plcId)
                    {
                        _tagGroups.RemoveAt(i);
                    }
                }

                for (int i = _plcs.Count - 1; i >= 0; i--)
                {
                    if (_plcs[i].Id == plcId)
                    {
                        _plcs.RemoveAt(i);
                        break;
                    }
                }
            }

            OnTagsCollectionChanged?.Invoke();
        }

        #endregion

        #region Tag Management

        public bool AddTag(OpcTagItem tag, out string errorMessage)
        {
            errorMessage = string.Empty;

            if (tag == null || string.IsNullOrWhiteSpace(tag.TagName))
            {
                errorMessage = "Tag Name cannot be empty.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(tag.Address))
            {
                errorMessage = "PLC Address cannot be empty.";
                return false;
            }

            PlcDeviceConfig plc = GetPlcById(tag.PlcId);
            if (plc == null)
            {
                errorMessage = "Selected PLC was not found.";
                return false;
            }

            tag.TagName = tag.TagName.Trim();
            tag.Address = tag.Address.Trim();
            tag.PlcName = plc.Name;

            if (_repository.IsTagNameExists(tag.PlcId, tag.TagName))
            {
                errorMessage = "Tag Name '" + tag.TagName + "' already exists in PLC '" + plc.Name + "'.";
                return false;
            }

            // Pastikan Tag masuk ke Tag Group valid; jika PLC belum punya Tag Group sama sekali, otomatis buat "Main Group"
            TagGroupConfig targetTagGroup = null;
            if (tag.TagGroupId > 0)
            {
                targetTagGroup = GetTagGroupById(tag.TagGroupId);
            }
            if (targetTagGroup == null || targetTagGroup.PlcId != tag.PlcId)
            {
                targetTagGroup = EnsureDefaultTagGroupForPlc(tag.PlcId);
            }

            tag.TagGroupId = targetTagGroup.Id;
            tag.TagGroupName = targetTagGroup.Name;

            _repository.InsertTag(tag);

            lock (_syncLock)
            {
                tag.ServerHandle = _nextServerHandle++;
                _allTags.Add(tag);
            }

            OnTagsCollectionChanged?.Invoke();
            return true;
        }

        public bool UpdateTag(OpcTagItem updatedTag, out string errorMessage)
        {
            errorMessage = string.Empty;

            if (updatedTag == null || string.IsNullOrWhiteSpace(updatedTag.TagName))
            {
                errorMessage = "Tag Name cannot be empty.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(updatedTag.Address))
            {
                errorMessage = "PLC Address cannot be empty.";
                return false;
            }

            updatedTag.TagName = updatedTag.TagName.Trim();
            updatedTag.Address = updatedTag.Address.Trim();

            if (_repository.IsTagNameExists(updatedTag.PlcId, updatedTag.TagName, updatedTag.Id))
            {
                errorMessage = "Tag Name '" + updatedTag.TagName + "' already exists in this PLC.";
                return false;
            }

            TagGroupConfig targetTagGroup = GetTagGroupById(updatedTag.TagGroupId);
            if (targetTagGroup == null || targetTagGroup.PlcId != updatedTag.PlcId)
            {
                targetTagGroup = EnsureDefaultTagGroupForPlc(updatedTag.PlcId);
            }
            updatedTag.TagGroupId = targetTagGroup.Id;
            updatedTag.TagGroupName = targetTagGroup.Name;

            _repository.UpdateTag(updatedTag);

            lock (_syncLock)
            {
                for (int i = 0; i < _allTags.Count; i++)
                {
                    if (_allTags[i].Id == updatedTag.Id)
                    {
                        _allTags[i].TagGroupId = updatedTag.TagGroupId;
                        _allTags[i].TagGroupName = updatedTag.TagGroupName;
                        _allTags[i].TagName = updatedTag.TagName;
                        _allTags[i].Address = updatedTag.Address;
                        _allTags[i].SlaveId = updatedTag.SlaveId;
                        _allTags[i].DataType = updatedTag.DataType;
                        _allTags[i].ByteOrder = updatedTag.ByteOrder;
                        _allTags[i].StringFormat = updatedTag.StringFormat;
                        _allTags[i].StringLength = updatedTag.StringLength;
                        _allTags[i].PollingMs = updatedTag.PollingMs;
                        _allTags[i].Description = updatedTag.Description;
                        _allTags[i].IsActive = updatedTag.IsActive;
                        _allTags[i].AllowWrite = updatedTag.AllowWrite;
                        break;
                    }
                }
            }

            OnTagsCollectionChanged?.Invoke();
            return true;
        }

        public void DeleteTag(int tagId)
        {
            _repository.DeleteTag(tagId);

            lock (_syncLock)
            {
                for (int i = _allTags.Count - 1; i >= 0; i--)
                {
                    if (_allTags[i].Id == tagId)
                    {
                        _allTags.RemoveAt(i);
                        break;
                    }
                }
            }

            OnTagsCollectionChanged?.Invoke();
        }

        public string ExportPlcTagsCsv(int plcId)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("TagName,Address,DataType,PollingMs,Description,IsActive");

            List<OpcTagItem> tags = GetTagsForPlc(plcId);
            for (int i = 0; i < tags.Count; i++)
            {
                OpcTagItem t = tags[i];
                sb.AppendLine("\"" + EscapeCsv(t.TagName) + "\",\"" + EscapeCsv(t.Address) + "\",\"" + t.DataType.ToString() + "\",\"" + t.PollingMs.ToString() + "\",\"" + EscapeCsv(t.Description) + "\",\"" + t.IsActive.ToString() + "\"");
            }

            return sb.ToString();
        }

        public int ImportPlcTagsCsv(int plcId, string csvContent)
        {
            if (string.IsNullOrWhiteSpace(csvContent))
            {
                return 0;
            }

            PlcDeviceConfig plc = GetPlcById(plcId);
            if (plc == null)
            {
                return 0;
            }

            string[] lines = csvContent.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length <= 1)
            {
                return 0;
            }

            int importedCount = 0;
            for (int i = 1; i < lines.Length; i++)
            {
                string[] parts = lines[i].Split(',');
                if (parts.Length < 3)
                {
                    continue;
                }

                string name = parts[0].Trim('"', ' ');
                string addr = parts[1].Trim('"', ' ');
                string dtStr = parts[2].Trim('"', ' ');
                int pollingMs = 100;
                string desc = string.Empty;
                bool isActive = true;

                if (parts.Length >= 6)
                {
                    int parsedPoll;
                    if (int.TryParse(parts[3].Trim('"', ' '), out parsedPoll) && parsedPoll >= 20)
                    {
                        pollingMs = parsedPoll;
                    }
                    desc = parts[4].Trim('"', ' ');

                    bool parsedActive;
                    if (bool.TryParse(parts[5].Trim('"', ' '), out parsedActive))
                    {
                        isActive = parsedActive;
                    }
                }
                else
                {
                    if (parts.Length > 3)
                    {
                        desc = parts[3].Trim('"', ' ');
                    }
                    if (parts.Length > 4)
                    {
                        bool parsedActive;
                        if (bool.TryParse(parts[4].Trim('"', ' '), out parsedActive))
                        {
                            isActive = parsedActive;
                        }
                    }
                }

                OpcDataType dataType;
                if (!Enum.TryParse(dtStr, true, out dataType))
                {
                    dataType = OpcDataType.Bool;
                }

                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(addr))
                {
                    continue;
                }

                // Lewati jika duplikat nama tag pada PLC yang sama
                if (_repository.IsTagNameExists(plcId, name))
                {
                    continue;
                }

                OpcTagItem newTag = new OpcTagItem();
                newTag.PlcId = plcId;
                newTag.PlcName = plc.Name;
                newTag.TagName = name;
                newTag.Address = addr;
                newTag.DataType = dataType;
                newTag.PollingMs = pollingMs;
                newTag.Description = desc;
                newTag.IsActive = isActive;

                string err;
                if (AddTag(newTag, out err))
                {
                    importedCount++;
                }
            }

            return importedCount;
        }

        private static string EscapeCsv(string input)
        {
            if (string.IsNullOrEmpty(input))
            {
                return string.Empty;
            }
            return input.Replace("\"", "\"\"");
        }

        #endregion

        #region PLC Start / Stop / Polling

        public bool IsPlcRunning(int plcId)
        {
            lock (_syncLock)
            {
                return _workers.ContainsKey(plcId);
            }
        }

        public void StartRuntime()
        {
            _isRuntimeRunning = true;
            StartAllActivePlcs();
            Log("Runtime started.");
        }

        public void StopRuntime()
        {
            _isRuntimeRunning = false;
            StopAllPlcs();
            Log("Runtime stopped. All PLC devices and USB handles released.");
        }

        public void StartAllActivePlcs()
        {
            List<PlcDeviceConfig> snapshot = GetPlcsSnapshot();
            for (int i = 0; i < snapshot.Count; i++)
            {
                if (snapshot[i].IsActive)
                {
                    StartPlc(snapshot[i].Id);
                }
            }
        }

        public void StopAllPlcs()
        {
            List<int> runningIds = new List<int>();
            lock (_syncLock)
            {
                foreach (int key in _workers.Keys)
                {
                    runningIds.Add(key);
                }
            }

            for (int i = 0; i < runningIds.Count; i++)
            {
                StopPlc(runningIds[i]);
            }
        }

        public void StartPlc(int plcId)
        {
            PlcDeviceConfig config = GetPlcById(plcId);
            if (config == null)
            {
                return;
            }

            _isRuntimeRunning = true;

            lock (_syncLock)
            {
                if (_workers.ContainsKey(plcId))
                {
                    return;
                }

                PlcClientBase client = CreatePlcClient(config);
                PlcWorkerContext worker = new PlcWorkerContext();
                worker.Config = config;
                worker.Client = client;
                worker.Cts = new CancellationTokenSource();

                config.IsRunning = true;
                config.IsConnected = false;
                config.LastError = string.Empty;

                _workers[plcId] = worker;
                worker.PollTask = Task.Run(() => RunPlcPollingLoop(worker));
            }

            Log("Started PLC worker: " + config.Name + " (" + PlcConnectionTypeHelper.ToDisplayName(config.ConnectionType) + ")");
            OnPlcStateChanged?.Invoke(config);
        }

        public void StopPlc(int plcId)
        {
            PlcWorkerContext worker = null;
            PlcDeviceConfig config = GetPlcById(plcId);

            lock (_syncLock)
            {
                if (_workers.TryGetValue(plcId, out worker))
                {
                    _workers.Remove(plcId);
                }
            }

            if (worker != null)
            {
                try
                {
                    worker.Cts.Cancel();
                }
                catch
                {
                    // Abaikan error saat cancel
                }

                // Tunggu sebentar agar loop polling berhenti sebelum menutup koneksi & melepas handle USB
                try
                {
                    if (worker.PollTask != null && !worker.PollTask.IsCompleted)
                    {
                        worker.PollTask.Wait(1500);
                    }
                }
                catch
                {
                    // Abaikan error saat menunggu task berhenti
                }

                try
                {
                    lock (worker.ClientLock)
                    {
                        if (worker.Client != null)
                        {
                            worker.Client.Disconnect();

                            IDisposable disposableClient = worker.Client as IDisposable;
                            if (disposableClient != null)
                            {
                                disposableClient.Dispose();
                            }

                            worker.Client = null;
                        }
                    }
                }
                catch
                {
                    // Abaikan error saat disconnect / dispose
                }

                try
                {
                    worker.Cts.Dispose();
                }
                catch
                {
                    // Abaikan error dispose CancellationTokenSource
                }
            }

            if (config != null)
            {
                config.IsRunning = false;
                config.IsConnected = false;
                MarkPlcTagsOffline(plcId, "Stopped");
                Log("Stopped PLC worker: " + config.Name);
                OnPlcStateChanged?.Invoke(config);
            }
        }

        private PlcClientBase CreatePlcClient(PlcDeviceConfig config)
        {
            PlcClientBase client;

            if (config.ConnectionType == PlcConnectionType.OmronFinsTcp)
            {
                client = new NWOmronFinsTcp(
                    config.IpAddress,
                    config.Port,
                    config.DestinationNode,
                    config.SourceNode,
                    config.AutoReconnect,
                    config.PlcModel);
            }
            else if (config.ConnectionType == PlcConnectionType.OmronFinsUdp)
            {
                client = new NWOmronFinsUdp(
                    config.IpAddress,
                    config.Port,
                    config.DestinationNode,
                    config.SourceNode,
                    config.AutoReconnect,
                    config.PlcModel);
            }
            else if (config.ConnectionType == PlcConnectionType.OmronUsb)
            {
                if (string.IsNullOrWhiteSpace(config.UsbDevicePath))
                {
                    client = new NWOmronUsb(config.AutoReconnect);
                }
                else
                {
                    client = new NWOmronUsb(
                        config.UsbDevicePath,
                        config.DestinationNode,
                        config.SourceNode,
                        config.AutoReconnect);
                }
            }
            else if (config.ConnectionType == PlcConnectionType.ModbusTcp)
            {
                client = new NWModbusTcp(
                    config.IpAddress,
                    config.Port,
                    config.DefaultSlaveId,
                    config.ZeroBasedAddressing,
                    config.AutoReconnect);
            }
            else if (config.ConnectionType == PlcConnectionType.HaiwellTcp)
            {
                client = new NWHaiwellTcp(
                    config.IpAddress,
                    config.Port,
                    config.DefaultSlaveId,
                    config.AutoReconnect);
            }
            else if (config.ConnectionType == PlcConnectionType.MitsubishiFx5u)
            {
                client = new NWMitsubishiFX5UEthernet(
                    config.IpAddress,
                    config.Port,
                    config.AutoReconnect);
            }
            else if (config.ConnectionType == PlcConnectionType.MitsubishiFx3u)
            {
                client = new NWMitsubishiFX3UEthernet(
                    config.IpAddress,
                    config.Port,
                    config.AutoReconnect);
            }
            else if (config.ConnectionType == PlcConnectionType.MitsubishiMelsecQTcp)
            {
                client = new NWMitsubishiQJ71E71Ethernet(
                    config.IpAddress,
                    config.Port,
                    config.AutoReconnect,
                    false);
            }
            else if (config.ConnectionType == PlcConnectionType.MitsubishiMelsecQUdp)
            {
                client = new NWMitsubishiQJ71E71Ethernet(
                    config.IpAddress,
                    config.Port,
                    config.AutoReconnect,
                    true);
            }
            else if (config.ConnectionType == PlcConnectionType.MitsubishiGxSimulator2)
            {
                int logicalStation = 1;
                if (config.DefaultSlaveId > 0)
                {
                    logicalStation = config.DefaultSlaveId;
                }

                NetToGXSim2.Core.GxSimulatorEngine gxSim2 = new NetToGXSim2.Core.GxSimulatorEngine(logicalStation);
                gxSim2.AutoReconnect = config.AutoReconnect;
                client = gxSim2;
            }
            else if (config.ConnectionType == PlcConnectionType.MitsubishiGxSimulator3)
            {
                int logicalStation = 1;
                if (config.DefaultSlaveId > 0)
                {
                    logicalStation = config.DefaultSlaveId;
                }

                NetToGXSim3.Core.GxSimulatorEngine gxSim3 = new NetToGXSim3.Core.GxSimulatorEngine(logicalStation);
                gxSim3.AutoReconnect = config.AutoReconnect;
                client = gxSim3;
            }
            else if (config.ConnectionType == PlcConnectionType.IdecFc6aTcp)
            {
                client = new NWIdecFC6ATcp(
                    config.IpAddress,
                    config.Port,
                    config.DefaultSlaveId,
                    config.AutoReconnect);
            }
            else if (config.ConnectionType == PlcConnectionType.IdecMicroSmartTcp)
            {
                client = new NWIdecMicroSmartTcp(
                    config.IpAddress,
                    config.Port,
                    config.DefaultSlaveId,
                    config.AutoReconnect);
            }
            else if (config.ConnectionType == PlcConnectionType.IdecMicroTcp)
            {
                client = new NWIdecMicroTcp(
                    config.IpAddress,
                    config.Port,
                    config.DefaultSlaveId,
                    config.AutoReconnect);
            }
            else if (config.ConnectionType == PlcConnectionType.KeyenceTcp)
            {
                client = new NWKeyenceTcp(
                    config.IpAddress,
                    config.Port,
                    config.AutoReconnect);
            }
            else if (config.ConnectionType == PlcConnectionType.KeyenceUdp)
            {
                client = new NWKeyenceUdp(
                    config.IpAddress,
                    config.Port,
                    config.AutoReconnect);
            }
            else
            {
                OmronSimulatorEngine sim = new OmronSimulatorEngine();
                sim.AutoReconnect = config.AutoReconnect;
                client = sim;
            }

            if (config.ConnectTimeoutMs > 0)
            {
                client.ConnectTimeout = config.ConnectTimeoutMs;
            }

            if (config.ReceiveTimeoutMs > 0)
            {
                client.ReceiveTimeout = config.ReceiveTimeoutMs;
            }

            return client;
        }

        private void RunPlcPollingLoop(PlcWorkerContext worker)
        {
            PlcDeviceConfig config = worker.Config;
            CancellationToken token = worker.Cts.Token;

            while (!token.IsCancellationRequested)
            {
                try
                {
                    bool isConnected = false;
                    lock (worker.ClientLock)
                    {
                        if (worker.Client != null)
                        {
                            isConnected = worker.Client.IsConnected;
                        }
                    }

                    // Coba konek dengan mekanisme retry jika belum terhubung
                    if (!isConnected)
                    {
                        bool connectedNow = TryConnectWithRetry(worker, token);
                        if (config.IsConnected != connectedNow)
                        {
                            config.IsConnected = connectedNow;
                            OnPlcStateChanged?.Invoke(config);
                        }

                        if (!connectedNow)
                        {
                            MarkPlcTagsOffline(config.Id, "Offline");
                            WaitWithCancellation(1500, token);
                            continue;
                        }
                    }

                    // Baca semua tag aktif untuk PLC ini sesuai PollingMs masing-masing tag
                    List<OpcTagItem> plcTags = GetTagsForPlc(config.Id);
                    bool anyReadFailed = false;
                    DateTime cycleNowUtc = DateTime.UtcNow;

                    for (int i = 0; i < plcTags.Count; i++)
                    {
                        if (token.IsCancellationRequested)
                        {
                            break;
                        }

                        // Beri prioritas penuh pada perintah write dari SCADA sebelum membaca tag berikutnya
                        if (Volatile.Read(ref worker.PendingWritesCount) > 0)
                        {
                            try
                            {
                                worker.NoPendingWritesEvent.Wait(5000, token);
                            }
                            catch (OperationCanceledException)
                            {
                                break;
                            }
                        }

                        OpcTagItem tag = plcTags[i];
                        if (!tag.IsActive)
                        {
                            continue;
                        }

                        int tagPollMs = tag.PollingMs;
                        if (tagPollMs < 20)
                        {
                            tagPollMs = 100;
                        }

                        double elapsedMs = (cycleNowUtc - tag.LastPollUtc).TotalMilliseconds;
                        if (tag.LastPollUtc != DateTime.MinValue && elapsedMs < tagPollMs)
                        {
                            continue;
                        }

                        object liveVal;
                        bool readOk = TryReadTagWithRetry(worker, tag, out liveVal);
                        DateTime now = DateTime.Now;
                        tag.LastPollUtc = DateTime.UtcNow;

                        if (readOk)
                        {
                            tag.Value = liveVal;
                            tag.Quality = "Good";
                            tag.QualityCode = 0xC0;
                            tag.Timestamp = now;
                        }
                        else
                        {
                            anyReadFailed = true;
                            tag.Value = "---";
                            tag.Quality = "Offline";
                            tag.QualityCode = 0x00;
                            tag.Timestamp = now;
                        }

                        OnTagUpdated?.Invoke(tag);
                    }

                    // Periksa apakah koneksi terputus di tengah pembacaan
                    bool stillConnected = false;
                    lock (worker.ClientLock)
                    {
                        if (worker.Client != null)
                        {
                            stillConnected = worker.Client.IsConnected;
                        }
                    }

                    if (anyReadFailed && !stillConnected)
                    {
                        if (config.IsConnected)
                        {
                            config.IsConnected = false;
                            OnPlcStateChanged?.Invoke(config);
                        }
                    }

                    // Tidur singkat agar jadwal PollingMs per tag (default 100ms) tetap akurat
                    WaitWithCancellation(25, token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    config.LastError = ex.Message;
                    if (config.IsConnected)
                    {
                        config.IsConnected = false;
                        OnPlcStateChanged?.Invoke(config);
                    }
                    MarkPlcTagsOffline(config.Id, "Offline");
                    WaitWithCancellation(1000, token);
                }
            }
        }

        private bool TryConnectWithRetry(PlcWorkerContext worker, CancellationToken token)
        {
            int maxRetries = worker.Config.RetryCount;
            if (maxRetries < 1)
            {
                maxRetries = 1;
            }

            for (int attempt = 1; attempt <= maxRetries; attempt++)
            {
                if (token.IsCancellationRequested)
                {
                    return false;
                }

                try
                {
                    PlcResult res;
                    lock (worker.ClientLock)
                    {
                        res = worker.Client.Connect();
                    }

                    if (res != null && res.IsSuccess)
                    {
                        worker.Config.LastError = string.Empty;
                        Log("PLC '" + worker.Config.Name + "' connected.");
                        return true;
                    }
                    else
                    {
                        if (res != null && !string.IsNullOrEmpty(res.ErrorMessage))
                        {
                            worker.Config.LastError = res.ErrorMessage;
                        }
                        else
                        {
                            worker.Config.LastError = "Connection failed.";
                        }
                    }
                }
                catch (Exception ex)
                {
                    worker.Config.LastError = ex.Message;
                }

                if (attempt < maxRetries)
                {
                    WaitWithCancellation(300, token);
                }
            }

            return false;
        }

        private bool TryReadTagWithRetry(PlcWorkerContext worker, OpcTagItem tag, out object value)
        {
            value = null;

            int maxAttempts = worker.Config.RetryCount;
            if (maxAttempts < 1)
            {
                maxAttempts = 1;
            }

            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                if (worker.Cts != null && worker.Cts.IsCancellationRequested)
                {
                    return false;
                }

                if (Volatile.Read(ref worker.PendingWritesCount) > 0)
                {
                    try
                    {
                        CancellationToken waitToken = CancellationToken.None;
                        if (worker.Cts != null)
                        {
                            waitToken = worker.Cts.Token;
                        }
                        worker.NoPendingWritesEvent.Wait(5000, waitToken);
                    }
                    catch (OperationCanceledException)
                    {
                        return false;
                    }
                }

                try
                {
                    lock (worker.ClientLock)
                    {
                        if (worker.Client == null || !worker.Client.IsConnected)
                        {
                            return false;
                        }

                        if (ReadSingleTagInternal(worker.Client, worker.Config, tag, out value))
                        {
                            return true;
                        }
                    }
                }
                catch
                {
                    // Coba ulang sesuai batas retry
                }
            }

            return false;
        }

        private static bool ReadSingleTagInternal(PlcClientBase client, PlcDeviceConfig plcConfig, OpcTagItem tag, out object value)
        {
            value = null;

            byte? slaveIdParam = null;
            if (plcConfig != null && PlcConnectionTypeHelper.IsModbus(plcConfig.ConnectionType))
            {
                slaveIdParam = tag.SlaveId;
            }

            if (tag.DataType == OpcDataType.Bool)
            {
                PlcResult<bool> res = client.ReadBool(tag.Address, slaveIdParam);
                if (res != null && res.IsSuccess)
                {
                    value = res.Data;
                    return true;
                }
                return false;
            }
            else if (tag.DataType == OpcDataType.Int16)
            {
                PlcResult<short> res = client.ReadInt16(tag.Address, slaveIdParam);
                if (res != null && res.IsSuccess)
                {
                    value = res.Data;
                    return true;
                }
                return false;
            }
            else if (tag.DataType == OpcDataType.UInt16)
            {
                PlcResult<ushort> res = client.ReadUInt16(tag.Address, slaveIdParam);
                if (res != null && res.IsSuccess)
                {
                    value = res.Data;
                    return true;
                }
                return false;
            }
            else if (tag.DataType == OpcDataType.Int32)
            {
                PlcResult<int> res = client.ReadInt32(tag.Address, slaveIdParam, tag.ByteOrder);
                if (res != null && res.IsSuccess)
                {
                    value = res.Data;
                    return true;
                }
                return false;
            }
            else if (tag.DataType == OpcDataType.UInt32)
            {
                PlcResult<uint> res = client.ReadUInt32(tag.Address, slaveIdParam, tag.ByteOrder);
                if (res != null && res.IsSuccess)
                {
                    value = res.Data;
                    return true;
                }
                return false;
            }
            else if (tag.DataType == OpcDataType.Float)
            {
                PlcResult<float> res = client.ReadFloat(tag.Address, slaveIdParam, tag.ByteOrder);
                if (res != null && res.IsSuccess)
                {
                    value = res.Data;
                    return true;
                }
                return false;
            }
            else if (tag.DataType == OpcDataType.Double)
            {
                PlcResult<double> res = client.ReadDouble(tag.Address, slaveIdParam, tag.ByteOrder);
                if (res != null && res.IsSuccess)
                {
                    value = res.Data;
                    return true;
                }
                return false;
            }
            else if (tag.DataType == OpcDataType.String)
            {
                ushort charLen = tag.StringLength;
                if (charLen < 1)
                {
                    charLen = 16;
                }

                PlcResult<string> res = client.ReadString(tag.Address, charLen, tag.StringFormat, slaveIdParam);
                if (res != null && res.IsSuccess)
                {
                    value = res.Data ?? string.Empty;
                    return true;
                }
                return false;
            }

            return false;
        }

        public bool WriteTagValue(OpcTagItem tag, object rawValue, out string errorMessage)
        {
            errorMessage = string.Empty;

            if (tag == null)
            {
                errorMessage = "Tag is null.";
                return false;
            }

            if (!tag.AllowWrite)
            {
                errorMessage = "Tag '" + tag.TagName + "' is configured as Read Only.";
                return false;
            }

            PlcWorkerContext worker = null;
            lock (_syncLock)
            {
                _workers.TryGetValue(tag.PlcId, out worker);
            }

            if (worker == null)
            {
                errorMessage = "PLC '" + tag.PlcName + "' is currently stopped.";
                return false;
            }

            Interlocked.Increment(ref worker.PendingWritesCount);
            worker.NoPendingWritesEvent.Reset();
            try
            {
                lock (worker.ClientLock)
                {
                    if (worker.Client == null || !worker.Client.IsConnected)
                    {
                        errorMessage = "PLC '" + tag.PlcName + "' is offline.";
                        return false;
                    }

                    PlcResult writeRes = null;
                    object typedValue = rawValue;

                    byte? slaveIdParam = null;
                    if (worker.Config != null && PlcConnectionTypeHelper.IsModbus(worker.Config.ConnectionType))
                    {
                        slaveIdParam = tag.SlaveId;
                    }

                    if (tag.DataType == OpcDataType.Bool)
                    {
                        bool bVal = ParseBoolValue(rawValue);
                        typedValue = bVal;
                        writeRes = worker.Client.WriteBool(tag.Address, bVal, slaveIdParam);
                    }
                    else if (tag.DataType == OpcDataType.Int16)
                    {
                        short sVal = Convert.ToInt16(rawValue, CultureInfo.InvariantCulture);
                        typedValue = sVal;
                        writeRes = worker.Client.WriteInt16(tag.Address, sVal, slaveIdParam);
                    }
                    else if (tag.DataType == OpcDataType.UInt16)
                    {
                        ushort uVal = Convert.ToUInt16(rawValue, CultureInfo.InvariantCulture);
                        typedValue = uVal;
                        writeRes = worker.Client.WriteUInt16(tag.Address, uVal, slaveIdParam);
                    }
                    else if (tag.DataType == OpcDataType.Int32)
                    {
                        int iVal = Convert.ToInt32(rawValue, CultureInfo.InvariantCulture);
                        typedValue = iVal;
                        writeRes = worker.Client.WriteInt32(tag.Address, iVal, slaveIdParam, tag.ByteOrder);
                    }
                    else if (tag.DataType == OpcDataType.UInt32)
                    {
                        uint uiVal = Convert.ToUInt32(rawValue, CultureInfo.InvariantCulture);
                        typedValue = uiVal;
                        writeRes = worker.Client.WriteUInt32(tag.Address, uiVal, slaveIdParam, tag.ByteOrder);
                    }
                    else if (tag.DataType == OpcDataType.Float)
                    {
                        float fVal = Convert.ToSingle(rawValue, CultureInfo.InvariantCulture);
                        typedValue = fVal;
                        writeRes = worker.Client.WriteFloat(tag.Address, fVal, slaveIdParam, tag.ByteOrder);
                    }
                    else if (tag.DataType == OpcDataType.Double)
                    {
                        double dVal = Convert.ToDouble(rawValue, CultureInfo.InvariantCulture);
                        typedValue = dVal;
                        writeRes = worker.Client.WriteDouble(tag.Address, dVal, slaveIdParam, tag.ByteOrder);
                    }
                    else if (tag.DataType == OpcDataType.String)
                    {
                        string strVal = Convert.ToString(rawValue) ?? string.Empty;
                        ushort charLen = tag.StringLength;
                        if (charLen < 1)
                        {
                            charLen = 16;
                        }
                        typedValue = strVal;
                        writeRes = worker.Client.WriteString(tag.Address, strVal, charLen, tag.StringFormat, slaveIdParam);
                    }

                    if (writeRes != null && writeRes.IsSuccess)
                    {
                        tag.Value = typedValue;
                        tag.Quality = "Good";
                        tag.QualityCode = 0xC0;
                        tag.Timestamp = DateTime.Now;
                        OnTagUpdated?.Invoke(tag);
                        return true;
                    }
                    else
                    {
                        if (writeRes != null && !string.IsNullOrEmpty(writeRes.ErrorMessage))
                        {
                            errorMessage = writeRes.ErrorMessage;
                        }
                        else
                        {
                            errorMessage = "Write failed on PLC.";
                        }
                        return false;
                    }
                }
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
            finally
            {
                if (Interlocked.Decrement(ref worker.PendingWritesCount) <= 0)
                {
                    worker.NoPendingWritesEvent.Set();
                }
            }
        }

        private static bool ParseBoolValue(object rawValue)
        {
            if (rawValue is bool)
            {
                return (bool)rawValue;
            }

            string text = Convert.ToString(rawValue, CultureInfo.InvariantCulture);
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            text = text.Trim();
            if (text == "1" || string.Equals(text, "true", StringComparison.OrdinalIgnoreCase) || string.Equals(text, "on", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return false;
        }

        private void MarkPlcTagsOffline(int plcId, string qualityLabel)
        {
            List<OpcTagItem> plcTags = GetTagsForPlc(plcId);
            DateTime now = DateTime.Now;

            for (int i = 0; i < plcTags.Count; i++)
            {
                OpcTagItem tag = plcTags[i];
                tag.Value = "---";
                tag.Quality = qualityLabel;
                tag.QualityCode = 0x00;
                tag.Timestamp = now;
                OnTagUpdated?.Invoke(tag);
            }
        }

        private static void WaitWithCancellation(int milliseconds, CancellationToken token)
        {
            try
            {
                Task.Delay(milliseconds, token).Wait(token);
            }
            catch
            {
                // Abaikan saat dibatalkan
            }
        }

        private void Log(string msg)
        {
            OnLog?.Invoke("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + msg);
        }

        public void Dispose()
        {
            StopAllPlcs();
        }

        #endregion
    }
}

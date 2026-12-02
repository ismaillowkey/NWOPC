using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using NWOPC.Models;
using NWOPC.Services;
using Opc.Ua;
using Opc.Ua.Configuration;
using Opc.Ua.Server;

namespace NWOPC.OpcUa
{
    /// <summary>
    /// OPC UA Server Engine untuk NWOPC-Omron.
    /// Mengekspos semua PLC sebagai sub-folder di bawah folder NWOPC-Omron.
    /// </summary>
    public sealed class OpcUaServerEngine : StandardServer, IDisposable
    {
        private readonly PlcRuntimeManager _runtimeManager;
        private ApplicationInstance _appInstance;
        private NwOpcNodeManager _nodeManager;
        private ISessionManager _sessionManager;

        private volatile bool _isRunning = false;
        private int _activePort = 48400;
        private string _endpointPath = "nwopc";
        private string _portCollisionNotice = string.Empty;

        public const string CertificateSubjectName = "CN=NWOPC OPC UA Server, O=NWOPC";

        public event Action<string> OnLog;
        public event Action OnStateChanged;

        public bool IsRunning
        {
            get { return _isRunning; }
        }

        public int ActivePort
        {
            get { return _activePort; }
        }

        public string EndpointPath
        {
            get { return _endpointPath; }
        }

        public string PortCollisionNotice
        {
            get { return _portCollisionNotice; }
        }

        public string ActiveEndpoint
        {
            get { return "opc.tcp://localhost:" + _activePort + "/" + _endpointPath; }
        }

        public string NetworkEndpoint
        {
            get
            {
                string host = Dns.GetHostName();
                if (string.IsNullOrWhiteSpace(host))
                {
                    host = "localhost";
                }
                return "opc.tcp://" + host + ":" + _activePort + "/" + _endpointPath;
            }
        }

        public int ClientCount
        {
            get
            {
                if (!_isRunning)
                {
                    return 0;
                }

                try
                {
                    if (_sessionManager != null)
                    {
                        return _sessionManager.GetSessions().Count;
                    }
                    if (CurrentInstance != null && CurrentInstance.SessionManager != null)
                    {
                        return CurrentInstance.SessionManager.GetSessions().Count;
                    }
                }
                catch
                {
                    // Abaikan error saat membaca jumlah session
                }

                return 0;
            }
        }

        public OpcUaServerEngine(PlcRuntimeManager runtimeManager)
        {
            _runtimeManager = runtimeManager;
            if (_runtimeManager != null)
            {
                _runtimeManager.OnTagsCollectionChanged += OnTagsCollectionChanged;
                _runtimeManager.OnTagUpdated += SyncTagValue;
            }
        }

        private void OnTagsCollectionChanged()
        {
            if (_nodeManager != null && _isRunning)
            {
                _nodeManager.RefreshTagNodes();
            }
        }

        public void SyncTagValue(OpcTagItem tag)
        {
            if (_nodeManager != null && _isRunning)
            {
                _nodeManager.UpdateTagValue(tag);
            }
        }

        protected override MasterNodeManager CreateMasterNodeManager(IServerInternal server, ApplicationConfiguration configuration)
        {
            List<INodeManager> nodeManagers = new List<INodeManager>();
            _nodeManager = new NwOpcNodeManager(server, configuration, _runtimeManager);
            nodeManagers.Add(_nodeManager);
            return new MasterNodeManager(server, configuration, null, nodeManagers.ToArray());
        }

        protected override ISessionManager CreateSessionManager(IServerInternal server, ApplicationConfiguration configuration)
        {
            ISessionManager sessionManager = base.CreateSessionManager(server, configuration);
            _sessionManager = sessionManager;
            SessionManager sm = sessionManager as SessionManager;
            if (sm != null)
            {
                sm.ImpersonateUser += OnImpersonateUser;
            }
            return sessionManager;
        }

        private void OnImpersonateUser(ISession session, ImpersonateEventArgs args)
        {
            if (args.NewIdentity is AnonymousIdentityToken)
            {
                args.Identity = new UserIdentity(new AnonymousIdentityToken());
                return;
            }

            UserNameIdentityToken userNameToken = args.NewIdentity as UserNameIdentityToken;
            if (userNameToken != null)
            {
                args.Identity = new UserIdentity(userNameToken);
                return;
            }
        }

        public static bool IsPortAvailable(int port)
        {
            bool isAvailable = true;
            try
            {
                IPGlobalProperties ipGlobal = IPGlobalProperties.GetIPGlobalProperties();
                IPEndPoint[] tcpListeners = ipGlobal.GetActiveTcpListeners();
                for (int i = 0; i < tcpListeners.Length; i++)
                {
                    if (tcpListeners[i].Port == port)
                    {
                        isAvailable = false;
                        break;
                    }
                }

                if (isAvailable)
                {
                    TcpListener testListener = new TcpListener(IPAddress.Any, port);
                    try
                    {
                        testListener.Start();
                    }
                    finally
                    {
                        testListener.Stop();
                    }
                }
            }
            catch
            {
                isAvailable = false;
            }

            return isAvailable;
        }

        public async Task<bool> StartServerAsync(int requestedPort, string endpointPath)
        {
            if (_isRunning)
            {
                return true;
            }

            try
            {
                if (string.IsNullOrWhiteSpace(endpointPath))
                {
                    _endpointPath = "nwopc";
                }
                else
                {
                    _endpointPath = endpointPath.Trim().TrimStart('/');
                }

                int resolvedPort = requestedPort;
                bool portCollision = false;

                while (!IsPortAvailable(resolvedPort) && resolvedPort < 65535)
                {
                    portCollision = true;
                    resolvedPort++;
                }

                _activePort = resolvedPort;
                if (portCollision)
                {
                    _portCollisionNotice = "Port " + requestedPort + " was occupied. Switched to port " + _activePort + ".";
                }
                else
                {
                    _portCollisionNotice = string.Empty;
                }

                // Simpan PKI di ProgramData agar tetap bertahan meski folder aplikasi dihapus/diinstal ulang
                string pkiRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "NWOPC", "pki");
                if (!Directory.Exists(pkiRoot))
                {
                    Directory.CreateDirectory(pkiRoot);
                }

                // Pulihkan sertifikat persisten dari Windows Certificate Store jika file PKI lokal terhapus
                RestorePersistentCertificateFromWindowsStore(pkiRoot);

                string baseAddress = "opc.tcp://0.0.0.0:" + _activePort + "/" + _endpointPath;

                UserTokenPolicyCollection userTokenPolicies = new UserTokenPolicyCollection();
                userTokenPolicies.Add(new UserTokenPolicy(UserTokenType.Anonymous) { PolicyId = "Anonymous" });
                userTokenPolicies.Add(new UserTokenPolicy(UserTokenType.UserName) { PolicyId = "UserName" });

                ApplicationConfiguration appConfig = new ApplicationConfiguration
                {
                    ApplicationName = "NWOPC OPC UA Server",
                    ApplicationUri = "urn:" + Dns.GetHostName().ToLowerInvariant() + ":NWOPC:OPCUAServer",
                    ApplicationType = ApplicationType.Server,
                    ServerConfiguration = new ServerConfiguration
                    {
                        BaseAddresses = { baseAddress },
                        MinRequestThreadCount = 4,
                        MaxRequestThreadCount = 50,
                        MaxQueuedRequestCount = 1000,
                        DiagnosticsEnabled = false,
                        SecurityPolicies =
                        {
                            new ServerSecurityPolicy
                            {
                                SecurityMode = MessageSecurityMode.None,
                                SecurityPolicyUri = SecurityPolicies.None
                            },
                            new ServerSecurityPolicy
                            {
                                SecurityMode = MessageSecurityMode.SignAndEncrypt,
                                SecurityPolicyUri = SecurityPolicies.Basic256Sha256
                            }
                        },
                        UserTokenPolicies = userTokenPolicies
                    },
                    SecurityConfiguration = new SecurityConfiguration
                    {
                        ApplicationCertificate = new CertificateIdentifier
                        {
                            StoreType = CertificateStoreType.Directory,
                            StorePath = Path.Combine(pkiRoot, "own"),
                            SubjectName = CertificateSubjectName
                        },
                        AutoAcceptUntrustedCertificates = true,
                        RejectSHA1SignedCertificates = false,
                        MinimumCertificateKeySize = 1024,
                        TrustedPeerCertificates = new CertificateTrustList
                        {
                            StoreType = CertificateStoreType.Directory,
                            StorePath = Path.Combine(pkiRoot, "trusted")
                        },
                        TrustedIssuerCertificates = new CertificateTrustList
                        {
                            StoreType = CertificateStoreType.Directory,
                            StorePath = Path.Combine(pkiRoot, "issuer")
                        },
                        RejectedCertificateStore = new CertificateTrustList
                        {
                            StoreType = CertificateStoreType.Directory,
                            StorePath = Path.Combine(pkiRoot, "rejected")
                        }
                    },
                    TransportQuotas = new TransportQuotas
                    {
                        OperationTimeout = 15000,
                        MaxStringLength = 1048576,
                        MaxByteStringLength = 1048576,
                        MaxArrayLength = 65535,
                        MaxMessageSize = 4194304,
                        MaxBufferSize = 65535,
                        ChannelLifetime = 300000,
                        SecurityTokenLifetime = 3600000
                    }
                };

                await appConfig.ValidateAsync(ApplicationType.Server);

                if (appConfig.CertificateValidator != null)
                {
                    appConfig.CertificateValidator.CertificateValidation += (sender, eventArgs) =>
                    {
                        eventArgs.Accept = true;
                    };
                }

#pragma warning disable CS0618
                _appInstance = new ApplicationInstance
                {
                    ApplicationName = appConfig.ApplicationName,
                    ApplicationType = ApplicationType.Server,
                    ApplicationConfiguration = appConfig
                };
#pragma warning restore CS0618

                await _appInstance.CheckApplicationInstanceCertificatesAsync(true);

                // Backup sertifikat ke Windows Certificate Store agar thumbprint tetap sama walau folder sertifikat dihapus
                BackupPersistentCertificateToWindowsStore(pkiRoot);

                await _appInstance.StartAsync(this);

                _isRunning = true;
                Log("OPC UA Server started at " + ActiveEndpoint);
                OnStateChanged?.Invoke();
                return true;
            }
            catch (Exception ex)
            {
                _isRunning = false;
                Log("Failed to start OPC UA Server: " + ex.Message);
                OnStateChanged?.Invoke();
                return false;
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
                if (_appInstance != null)
                {
#pragma warning disable CS0618
                    _appInstance.Stop();
#pragma warning restore CS0618
                }
                _isRunning = false;
                Log("OPC UA Server stopped.");
                OnStateChanged?.Invoke();
            }
            catch (Exception ex)
            {
                Log("Error stopping OPC UA Server: " + ex.Message);
            }
        }

        public async Task<bool> RestartServerAsync(int newPort, string endpointPath)
        {
            StopServer();
            await Task.Delay(200);
            return await StartServerAsync(newPort, endpointPath);
        }

        #region Persistent Certificate Backup & Restore

        private void RestorePersistentCertificateFromWindowsStore(string pkiRoot)
        {
            try
            {
                string ownCertsDir = Path.Combine(pkiRoot, "own", "certs");
                string ownPrivateDir = Path.Combine(pkiRoot, "own", "private");

                bool certFileExists = false;
                if (Directory.Exists(ownCertsDir))
                {
                    string[] derFiles = Directory.GetFiles(ownCertsDir, "*.der");
                    if (derFiles.Length > 0)
                    {
                        certFileExists = true;
                    }
                }

                if (certFileExists)
                {
                    return;
                }

                X509Certificate2 matchedCert = FindCertificateInWindowsStore(StoreLocation.CurrentUser);
                if (matchedCert == null)
                {
                    matchedCert = FindCertificateInWindowsStore(StoreLocation.LocalMachine);
                }

                if (matchedCert != null)
                {
                    if (!Directory.Exists(ownCertsDir))
                    {
                        Directory.CreateDirectory(ownCertsDir);
                    }
                    if (!Directory.Exists(ownPrivateDir))
                    {
                        Directory.CreateDirectory(ownPrivateDir);
                    }

                    string derPath = Path.Combine(ownCertsDir, "NWOPC_OpcUa.der");
                    File.WriteAllBytes(derPath, matchedCert.Export(X509ContentType.Cert));

                    if (matchedCert.HasPrivateKey)
                    {
                        string pfxPath = Path.Combine(ownPrivateDir, "NWOPC_OpcUa.pfx");
                        byte[] pfxBytes = matchedCert.Export(X509ContentType.Pfx, string.Empty);
                        File.WriteAllBytes(pfxPath, pfxBytes);
                    }

                    Log("Restored persistent OPC UA certificate from Windows Store. Thumbprint: " + matchedCert.Thumbprint);
                }
            }
            catch (Exception ex)
            {
                Log("Warning: Could not restore certificate from Windows Store: " + ex.Message);
            }
        }

        private void BackupPersistentCertificateToWindowsStore(string pkiRoot)
        {
            try
            {
                string ownCertsDir = Path.Combine(pkiRoot, "own", "certs");
                string ownPrivateDir = Path.Combine(pkiRoot, "own", "private");

                if (!Directory.Exists(ownCertsDir))
                {
                    return;
                }

                string[] derFiles = Directory.GetFiles(ownCertsDir, "*.der");
                if (derFiles.Length == 0)
                {
                    return;
                }

                X509Certificate2 existingInStore = FindCertificateInWindowsStore(StoreLocation.CurrentUser);
                if (existingInStore != null)
                {
                    return;
                }

                X509Certificate2 certToSave = null;
                if (Directory.Exists(ownPrivateDir))
                {
                    string[] pfxFiles = Directory.GetFiles(ownPrivateDir, "*.pfx");
                    if (pfxFiles.Length > 0)
                    {
                        certToSave = new X509Certificate2(pfxFiles[0], string.Empty, X509KeyStorageFlags.Exportable | X509KeyStorageFlags.PersistKeySet);
                    }
                }

                if (certToSave == null)
                {
                    certToSave = new X509Certificate2(derFiles[0]);
                }

                using (X509Store store = new X509Store(StoreName.My, StoreLocation.CurrentUser))
                {
                    store.Open(OpenFlags.ReadWrite);
                    store.Add(certToSave);
                    store.Close();
                }

                Log("Saved persistent OPC UA certificate to Windows Store. Thumbprint: " + certToSave.Thumbprint);
            }
            catch (Exception ex)
            {
                Log("Warning: Could not save certificate to Windows Store: " + ex.Message);
            }
        }

        private static X509Certificate2 FindCertificateInWindowsStore(StoreLocation location)
        {
            try
            {
                using (X509Store store = new X509Store(StoreName.My, location))
                {
                    store.Open(OpenFlags.ReadOnly);
                    foreach (X509Certificate2 cert in store.Certificates)
                    {
                        if (cert.Subject.IndexOf("NWOPC OPC UA Server", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return cert;
                        }
                    }
                    store.Close();
                }
            }
            catch
            {
                // Abaikan error akses Windows Certificate Store
            }

            return null;
        }

        #endregion

        private void Log(string msg)
        {
            OnLog?.Invoke("[OPC UA] " + DateTime.Now.ToString("HH:mm:ss") + " " + msg);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_runtimeManager != null)
                {
                    _runtimeManager.OnTagsCollectionChanged -= OnTagsCollectionChanged;
                    _runtimeManager.OnTagUpdated -= SyncTagValue;
                }
                StopServer();
            }
            base.Dispose(disposing);
        }
    }

    public sealed class NwOpcNodeManager : CustomNodeManager2
    {
        public const string NamespaceUri = "http://nwopc.local/NWOPC";

        private readonly PlcRuntimeManager _runtimeManager;
        private readonly ConcurrentDictionary<string, FolderState> _folders = new ConcurrentDictionary<string, FolderState>(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<int, BaseDataVariableState> _tagNodesById = new ConcurrentDictionary<int, BaseDataVariableState>();
        private FolderState _rootFolder;

        public NwOpcNodeManager(IServerInternal server, ApplicationConfiguration configuration, PlcRuntimeManager runtimeManager)
            : base(server, configuration, NamespaceUri)
        {
            _runtimeManager = runtimeManager;
            SystemContext.NodeIdFactory = this;
        }

        public override void CreateAddressSpace(IDictionary<NodeId, IList<IReference>> externalReferences)
        {
            lock (Lock)
            {
                base.CreateAddressSpace(externalReferences);

                _rootFolder = CreateFolder(null, "NWOPC", "NWOPC", "NWOPC");
                _rootFolder.AddReference(ReferenceTypeIds.Organizes, true, ObjectIds.ObjectsFolder);

                IList<IReference> references;
                if (!externalReferences.TryGetValue(ObjectIds.ObjectsFolder, out references))
                {
                    references = new List<IReference>();
                    externalReferences[ObjectIds.ObjectsFolder] = references;
                }
                references.Add(new NodeStateReference(ReferenceTypeIds.Organizes, false, _rootFolder.NodeId));

                AddPredefinedNode(SystemContext, _rootFolder);
                RefreshTagNodes();
            }
        }

        /// <summary>
        /// Membangun ulang / menyinkronkan hierarki Address Space OPC UA secara penuh:
        /// Objects -> NWOPC -> PLC Group -> PLC Device -> Tag Group -> Tag
        /// </summary>
        public void RefreshTagNodes()
        {
            lock (Lock)
            {
                if (_rootFolder == null || _runtimeManager == null)
                {
                    return;
                }

                // 1. Bersihkan seluruh child node lama di bawah _rootFolder agar rename/delete/move 100% sinkron
                foreach (KeyValuePair<int, BaseDataVariableState> kvp in _tagNodesById)
                {
                    try
                    {
                        if (kvp.Value.Parent != null)
                        {
                            kvp.Value.Parent.RemoveChild(kvp.Value);
                        }
                        DeleteNode(SystemContext, kvp.Value.NodeId);
                    }
                    catch
                    {
                        // Abaikan jika node sudah dihapus
                    }
                }
                _tagNodesById.Clear();

                foreach (KeyValuePair<string, FolderState> kvp in _folders)
                {
                    try
                    {
                        if (kvp.Value.Parent != null)
                        {
                            kvp.Value.Parent.RemoveChild(kvp.Value);
                        }
                        DeleteNode(SystemContext, kvp.Value.NodeId);
                    }
                    catch
                    {
                        // Abaikan jika folder sudah dihapus
                    }
                }
                _folders.Clear();

                // 2. Bangun ulang hierarki lengkap: NWOPC -> PLC Group -> PLC Device -> Tag Group -> Tag
                List<PlcGroupConfig> plcGroups = _runtimeManager.GetGroupsSnapshot();
                List<PlcDeviceConfig> plcs = _runtimeManager.GetPlcsSnapshot();

                for (int i = 0; i < plcGroups.Count; i++)
                {
                    PlcGroupConfig plcGroup = plcGroups[i];
                    string plcGroupNodeId = "NWOPC." + plcGroup.Name;
                    FolderState plcGroupFolder = GetOrCreateFolder(_rootFolder, plcGroupNodeId, plcGroup.Name);

                    for (int j = 0; j < plcs.Count; j++)
                    {
                        PlcDeviceConfig plc = plcs[j];
                        if (plc.GroupId != plcGroup.Id)
                        {
                            continue;
                        }

                        string plcNodeId = plcGroupNodeId + "." + plc.Name;
                        FolderState plcFolder = GetOrCreateFolder(plcGroupFolder, plcNodeId, plc.Name);

                        List<TagGroupConfig> tagGroups = _runtimeManager.GetTagGroupsForPlc(plc.Id);
                        for (int k = 0; k < tagGroups.Count; k++)
                        {
                            TagGroupConfig tagGroup = tagGroups[k];
                            string tagGroupNodeId = plcNodeId + "." + tagGroup.Name;
                            FolderState tagGroupFolder = GetOrCreateFolder(plcFolder, tagGroupNodeId, tagGroup.Name);

                            List<OpcTagItem> tags = _runtimeManager.GetTagsForPlcAndGroup(plc.Id, tagGroup.Id);
                            for (int t = 0; t < tags.Count; t++)
                            {
                                CreateAndRegisterTagVariable(tagGroupFolder, tagGroupNodeId, tags[t]);
                            }
                        }
                    }
                }

                _rootFolder.ClearChangeMasks(SystemContext, true);
            }
        }

        private FolderState GetOrCreateFolder(FolderState parent, string nodeIdKey, string displayName)
        {
            FolderState existing;
            if (_folders.TryGetValue(nodeIdKey, out existing))
            {
                return existing;
            }

            FolderState folder = CreateFolder(parent, displayName, displayName, nodeIdKey);
            parent.AddChild(folder);
            AddPredefinedNode(SystemContext, folder);
            _folders[nodeIdKey] = folder;
            return folder;
        }

        private void CreateAndRegisterTagVariable(FolderState parent, string parentNodeId, OpcTagItem tag)
        {
            BaseDataVariableState variable = new BaseDataVariableState(parent);

            string nodeIdStr = parentNodeId + "." + tag.TagName;
            variable.SymbolicName = tag.TagName;
            variable.ReferenceTypeId = ReferenceTypeIds.Organizes;
            variable.TypeDefinitionId = VariableTypeIds.BaseDataVariableType;
            variable.NodeId = new NodeId(nodeIdStr, NamespaceIndex);
            variable.BrowseName = new QualifiedName(tag.TagName, NamespaceIndex);
            variable.DisplayName = new LocalizedText("en", tag.TagName);
            variable.Description = new LocalizedText("en", "Address: " + tag.Address + " (" + tag.DataType + ")");
            variable.WriteMask = AttributeWriteMask.DisplayName | AttributeWriteMask.Description;
            variable.UserWriteMask = AttributeWriteMask.DisplayName | AttributeWriteMask.Description;

            variable.DataType = MapDataTypeToOpcUa(tag.DataType);
            variable.ValueRank = ValueRanks.Scalar;
            variable.AccessLevel = AccessLevels.CurrentReadOrWrite;
            variable.UserAccessLevel = AccessLevels.CurrentReadOrWrite;
            variable.Historizing = false;

            variable.Value = ParseValueForOpcUa(tag.DataType, tag.Value);
            if (string.Equals(tag.Quality, "Good", StringComparison.OrdinalIgnoreCase))
            {
                variable.StatusCode = StatusCodes.Good;
            }
            else
            {
                variable.StatusCode = StatusCodes.BadWaitingForInitialData;
            }
            variable.Timestamp = DateTime.UtcNow;

            OpcTagItem capturedTag = tag;
            variable.OnSimpleWriteValue = (ISystemContext context, NodeState node, ref object val) =>
            {
                if (_runtimeManager != null)
                {
                    string err;
                    _runtimeManager.WriteTagValue(capturedTag, val, out err);
                }
                return ServiceResult.Good;
            };

            parent.AddChild(variable);
            parent.AddReference(ReferenceTypeIds.Organizes, false, variable.NodeId);
            variable.AddReference(ReferenceTypeIds.Organizes, true, parent.NodeId);

            AddPredefinedNode(SystemContext, variable);
            _tagNodesById[tag.Id] = variable;
        }

        public void UpdateTagValue(OpcTagItem tag)
        {
            if (tag == null)
            {
                return;
            }

            BaseDataVariableState variable;
            if (_tagNodesById.TryGetValue(tag.Id, out variable))
            {
                lock (Lock)
                {
                    variable.Value = ParseValueForOpcUa(tag.DataType, tag.Value);
                    if (string.Equals(tag.Quality, "Good", StringComparison.OrdinalIgnoreCase))
                    {
                        variable.StatusCode = StatusCodes.Good;
                    }
                    else
                    {
                        variable.StatusCode = StatusCodes.BadWaitingForInitialData;
                    }
                    variable.Timestamp = DateTime.UtcNow;
                    variable.ClearChangeMasks(SystemContext, true);
                }
            }
        }

        private FolderState CreateFolder(NodeState parent, string browseName, string displayName, string customNodeId)
        {
            FolderState folder = new FolderState(parent);
            folder.SymbolicName = browseName;
            folder.ReferenceTypeId = ReferenceTypeIds.Organizes;
            folder.TypeDefinitionId = ObjectTypeIds.FolderType;
            folder.NodeId = new NodeId(customNodeId, NamespaceIndex);
            folder.BrowseName = new QualifiedName(browseName, NamespaceIndex);
            folder.DisplayName = new LocalizedText("en", displayName);
            folder.WriteMask = AttributeWriteMask.None;
            folder.UserWriteMask = AttributeWriteMask.None;
            folder.EventNotifier = EventNotifiers.None;

            if (parent != null)
            {
                parent.AddReference(ReferenceTypeIds.Organizes, false, folder.NodeId);
                folder.AddReference(ReferenceTypeIds.Organizes, true, parent.NodeId);
            }

            return folder;
        }

        private static NodeId MapDataTypeToOpcUa(OpcDataType dataType)
        {
            if (dataType == OpcDataType.Bool)
            {
                return DataTypeIds.Boolean;
            }
            else if (dataType == OpcDataType.Int16)
            {
                return DataTypeIds.Int16;
            }
            else if (dataType == OpcDataType.UInt16)
            {
                return DataTypeIds.UInt16;
            }
            else if (dataType == OpcDataType.Int32)
            {
                return DataTypeIds.Int32;
            }
            else if (dataType == OpcDataType.UInt32)
            {
                return DataTypeIds.UInt32;
            }
            else if (dataType == OpcDataType.Float)
            {
                return DataTypeIds.Float;
            }
            else if (dataType == OpcDataType.Double)
            {
                return DataTypeIds.Double;
            }
            return DataTypeIds.String;
        }

        private static object ParseValueForOpcUa(OpcDataType dataType, object rawValue)
        {
            string strVal = string.Empty;
            if (rawValue != null)
            {
                strVal = Convert.ToString(rawValue, CultureInfo.InvariantCulture) ?? string.Empty;
            }

            if (dataType == OpcDataType.Bool)
            {
                bool b;
                if (bool.TryParse(strVal, out b))
                {
                    return b;
                }
                return strVal == "1";
            }
            else if (dataType == OpcDataType.Int16)
            {
                short s;
                if (short.TryParse(strVal, NumberStyles.Any, CultureInfo.InvariantCulture, out s))
                {
                    return s;
                }
                return (short)0;
            }
            else if (dataType == OpcDataType.UInt16)
            {
                ushort u;
                if (ushort.TryParse(strVal, NumberStyles.Any, CultureInfo.InvariantCulture, out u))
                {
                    return u;
                }
                return (ushort)0;
            }
            else if (dataType == OpcDataType.Int32)
            {
                int i;
                if (int.TryParse(strVal, NumberStyles.Any, CultureInfo.InvariantCulture, out i))
                {
                    return i;
                }
                return 0;
            }
            else if (dataType == OpcDataType.UInt32)
            {
                uint ui;
                if (uint.TryParse(strVal, NumberStyles.Any, CultureInfo.InvariantCulture, out ui))
                {
                    return ui;
                }
                return (uint)0;
            }
            else if (dataType == OpcDataType.Float)
            {
                float f;
                if (float.TryParse(strVal, NumberStyles.Any, CultureInfo.InvariantCulture, out f))
                {
                    return f;
                }
                return 0.0f;
            }
            else if (dataType == OpcDataType.Double)
            {
                double d;
                if (double.TryParse(strVal, NumberStyles.Any, CultureInfo.InvariantCulture, out d))
                {
                    return d;
                }
                return 0.0d;
            }

            return strVal;
        }
    }
}

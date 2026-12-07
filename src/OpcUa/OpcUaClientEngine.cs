using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Opc.Ua;
using Opc.Ua.Client;
using Opc.Ua.Configuration;

namespace NWOPC.OpcUa
{
    public sealed class OpcUaBrowseNode
    {
        public string Name { get; set; }
        public string NodeIdString { get; set; }
        public bool IsBranch { get; set; }
        public List<OpcUaBrowseNode> Children { get; } = new List<OpcUaBrowseNode>();
    }

    public sealed class OpcUaClientItem
    {
        public string NodeIdString { get; set; }
        public BuiltInType ValueType { get; set; }
        public string DataTypeName { get; set; }
        public object LastValue { get; set; }
        public StatusCode LastStatus { get; set; }
        public DateTime LastTimestamp { get; set; }
    }

    public sealed class OpcUaCertPromptInfo
    {
        public string Subject { get; set; }
        public string Issuer { get; set; }
        public string Thumbprint { get; set; }
        public DateTime NotBefore { get; set; }
        public DateTime NotAfter { get; set; }
        public string ValidationError { get; set; }
    }

    public sealed class OpcUaClientEngine : IDisposable
    {
        private readonly object _syncLock = new object();
        private ApplicationConfiguration _appConfig;
        private ISession _session;

        public bool IsConnected
        {
            get
            {
                lock (_syncLock)
                {
                    return _session != null && _session.Connected;
                }
            }
        }

        public string ConnectedEndpoint { get; private set; } = string.Empty;

        public Func<OpcUaCertPromptInfo, bool> PromptTrustCertificate { get; set; }
        public Action<string, bool> OnLog { get; set; }

        private void EmitLog(string message, bool isError)
        {
            OnLog?.Invoke(message, isError);
        }

        private async Task<ApplicationConfiguration> EnsureAppConfigAsync()
        {
            if (_appConfig != null)
            {
                return _appConfig;
            }

            string pkiRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "NWOPC",
                "pki-client");

            if (!Directory.Exists(pkiRoot))
            {
                Directory.CreateDirectory(pkiRoot);
            }

            ApplicationConfiguration config = new ApplicationConfiguration();
            config.ApplicationName = "NWOPC OPC UA Client";
            config.ApplicationUri = "urn:" + Utils.GetHostName() + ":NWOPC:Client";
            config.ProductUri = "urn:NWOPC:Client";
            config.ApplicationType = ApplicationType.Client;

            SecurityConfiguration sec = new SecurityConfiguration();
            sec.ApplicationCertificate = new CertificateIdentifier
            {
                StoreType = CertificateStoreType.Directory,
                StorePath = Path.Combine(pkiRoot, "own"),
                SubjectName = "CN=NWOPC OPC UA Client, O=NWOPC, DC=" + Utils.GetHostName()
            };
            sec.TrustedPeerCertificates = new CertificateTrustList
            {
                StoreType = CertificateStoreType.Directory,
                StorePath = Path.Combine(pkiRoot, "trusted")
            };
            sec.TrustedIssuerCertificates = new CertificateTrustList
            {
                StoreType = CertificateStoreType.Directory,
                StorePath = Path.Combine(pkiRoot, "issuer")
            };
            sec.RejectedCertificateStore = new CertificateTrustList
            {
                StoreType = CertificateStoreType.Directory,
                StorePath = Path.Combine(pkiRoot, "rejected")
            };
            sec.AutoAcceptUntrustedCertificates = false;
            sec.AddAppCertToTrustedStore = true;
            sec.RejectSHA1SignedCertificates = false;
            sec.MinimumCertificateKeySize = 1024;
            config.SecurityConfiguration = sec;

            config.TransportQuotas = new TransportQuotas
            {
                OperationTimeout = 15000,
                MaxStringLength = 1048576,
                MaxByteStringLength = 1048576,
                MaxArrayLength = 65535,
                MaxMessageSize = 4194304,
                MaxBufferSize = 65535,
                ChannelLifetime = 300000,
                SecurityTokenLifetime = 3600000
            };

            config.ClientConfiguration = new ClientConfiguration
            {
                DefaultSessionTimeout = 60000
            };

            await config.ValidateAsync(ApplicationType.Client).ConfigureAwait(false);

            ApplicationInstance app = new ApplicationInstance(config, null);
            await app.CheckApplicationInstanceCertificatesAsync(true).ConfigureAwait(false);

            config.CertificateValidator.CertificateValidation += OnCertificateValidation;

            _appConfig = config;
            return _appConfig;
        }

        private void OnCertificateValidation(CertificateValidator sender, CertificateValidationEventArgs e)
        {
            if (e.Accept)
            {
                return;
            }

            if (e.Certificate == null)
            {
                return;
            }

            bool isUntrustedError = e.Error != null &&
                (e.Error.StatusCode == StatusCodes.BadCertificateUntrusted ||
                 e.Error.StatusCode == StatusCodes.BadCertificateChainIncomplete);

            if (!isUntrustedError)
            {
                // Still prompt user on certificate mismatch/time/untrusted if PromptTrustCertificate is wired
                if (PromptTrustCertificate == null)
                {
                    return;
                }
            }

            if (PromptTrustCertificate == null)
            {
                return;
            }

            X509Certificate2 cert = e.Certificate;
            OpcUaCertPromptInfo info = new OpcUaCertPromptInfo();
            info.Subject = cert.Subject;
            info.Issuer = cert.Issuer;
            info.Thumbprint = cert.Thumbprint;
            info.NotBefore = cert.NotBefore;
            info.NotAfter = cert.NotAfter;
            if (e.Error != null)
            {
                info.ValidationError = e.Error.ToString();
            }
            else
            {
                info.ValidationError = "Untrusted certificate";
            }

            bool userTrusted = PromptTrustCertificate(info);
            if (userTrusted)
            {
                e.Accept = true;
                EmitLog("Trusted server certificate: " + cert.Subject + " (" + cert.Thumbprint + ")", false);

                try
                {
                    if (_appConfig != null && _appConfig.SecurityConfiguration != null && _appConfig.SecurityConfiguration.TrustedPeerCertificates != null)
                    {
                        using (ICertificateStore store = _appConfig.SecurityConfiguration.TrustedPeerCertificates.OpenStore())
                        {
                            store.AddAsync(cert).GetAwaiter().GetResult();
                        }
                    }
                }
                catch
                {
                    // Ignore store persistence failure; e.Accept is already true for this session
                }
            }
            else
            {
                e.Accept = false;
                EmitLog("Server certificate rejected by user: " + cert.Subject, true);
            }
        }

        public static string BuildEndpointUrl(string host, int port, string path)
        {
            string cleanHost = (host ?? string.Empty).Trim();
            if (cleanHost.StartsWith("opc.tcp://", StringComparison.OrdinalIgnoreCase))
            {
                return cleanHost;
            }

            if (string.IsNullOrWhiteSpace(cleanHost))
            {
                cleanHost = "localhost";
            }

            if (port < 1 || port > 65535)
            {
                port = 4840;
            }

            string cleanPath = (path ?? string.Empty).Trim().TrimStart('/');
            if (string.IsNullOrEmpty(cleanPath))
            {
                return "opc.tcp://" + cleanHost + ":" + port;
            }

            return "opc.tcp://" + cleanHost + ":" + port + "/" + cleanPath;
        }

        public async Task<Tuple<bool, string>> ConnectAsync(
            string endpointUrl,
            bool useSecurity,
            bool useUsernameAuth,
            string username,
            string password,
            CancellationToken token)
        {
            Disconnect();

            try
            {
                EmitLog("Initializing OPC UA client configuration...", false);
                ApplicationConfiguration config = await EnsureAppConfigAsync().ConfigureAwait(false);

                if (token.IsCancellationRequested)
                {
                    return Tuple.Create(false, "Connection cancelled by user.");
                }

                EmitLog("Discovering endpoint: " + endpointUrl, false);
                EndpointDescription selectedEndpoint = CoreClientUtils.SelectEndpoint(config, endpointUrl, useSecurity, 10000);
                EmitLog("Selected endpoint: " + selectedEndpoint.SecurityMode + " (" + selectedEndpoint.SecurityPolicyUri + ")", false);
                EndpointConfiguration endpointConfig = EndpointConfiguration.Create(config);
                ConfiguredEndpoint configuredEndpoint = new ConfiguredEndpoint(null, selectedEndpoint, endpointConfig);

                IUserIdentity identity;
                if (useUsernameAuth)
                {
                    identity = new UserIdentity(username ?? string.Empty, Encoding.UTF8.GetBytes(password ?? string.Empty));
                    EmitLog("Connecting with Username authentication (" + (username ?? string.Empty) + ")...", false);
                }
                else
                {
                    identity = new UserIdentity(new AnonymousIdentityToken());
                    EmitLog("Connecting with Anonymous authentication...", false);
                }

                if (token.IsCancellationRequested)
                {
                    return Tuple.Create(false, "Connection cancelled by user.");
                }

                ISession session = await Session.Create(
                    config,
                    configuredEndpoint,
                    false,
                    "NWOPC OPC UA Client",
                    60000,
                    identity,
                    null).ConfigureAwait(false);

                if (token.IsCancellationRequested)
                {
                    try { session.Close(); } catch { }
                    try { session.Dispose(); } catch { }
                    return Tuple.Create(false, "Connection cancelled by user.");
                }

                lock (_syncLock)
                {
                    _session = session;
                }

                ConnectedEndpoint = endpointUrl;
                string secMode = selectedEndpoint.SecurityMode.ToString();
                EmitLog("Connected to " + endpointUrl + " (Security: " + secMode + ")", false);
                return Tuple.Create(true, string.Empty);
            }
            catch (Exception ex)
            {
                string msg = ex.Message;
                EmitLog("Connection failed: " + msg, true);
                return Tuple.Create(false, msg);
            }
        }

        public void Disconnect()
        {
            ISession sessionToClose = null;
            lock (_syncLock)
            {
                sessionToClose = _session;
                _session = null;
            }

            if (sessionToClose != null)
            {
                try { sessionToClose.Close(); } catch { }
                try { sessionToClose.Dispose(); } catch { }
                EmitLog("Disconnected from " + ConnectedEndpoint, false);
            }

            ConnectedEndpoint = string.Empty;
        }

        public List<OpcUaBrowseNode> BrowseAddressSpace(out string error)
        {
            error = string.Empty;
            List<OpcUaBrowseNode> roots = new List<OpcUaBrowseNode>();

            ISession session;
            lock (_syncLock)
            {
                session = _session;
            }

            if (session == null || !session.Connected)
            {
                error = "Not connected to any OPC UA server.";
                return roots;
            }

            try
            {
                HashSet<string> visited = new HashSet<string>(StringComparer.Ordinal);
                BrowseRecursive(session, ObjectIds.ObjectsFolder, roots, visited, 0, 6);
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }

            return roots;
        }

        private static void BrowseRecursive(
            ISession session,
            NodeId parentId,
            List<OpcUaBrowseNode> targetList,
            HashSet<string> visited,
            int depth,
            int maxDepth)
        {
            if (depth > maxDepth)
            {
                return;
            }

            string parentKey = parentId.ToString();
            if (!visited.Add(parentKey))
            {
                return;
            }

            ReferenceDescriptionCollection refs;
            byte[] continuationPoint;
            session.Browse(
                null,
                null,
                parentId,
                0u,
                BrowseDirection.Forward,
                ReferenceTypeIds.HierarchicalReferences,
                true,
                (uint)(NodeClass.Object | NodeClass.Variable),
                out continuationPoint,
                out refs);

            while (refs != null && refs.Count > 0)
            {
                for (int i = 0; i < refs.Count; i++)
                {
                    ReferenceDescription rd = refs[i];
                    NodeId childNodeId = ExpandedNodeId.ToNodeId(rd.NodeId, session.NamespaceUris);
                    if (childNodeId == null)
                    {
                        continue;
                    }

                    // Skip standard OPC UA Server diagnostics node (i=2253) at root Objects level
                    if (depth == 0 && childNodeId == ObjectIds.Server)
                    {
                        continue;
                    }

                    bool isBranch = rd.NodeClass == NodeClass.Object;
                    string displayName = rd.DisplayName != null && !string.IsNullOrEmpty(rd.DisplayName.Text)
                        ? rd.DisplayName.Text
                        : (rd.BrowseName != null ? rd.BrowseName.Name : childNodeId.ToString());

                    OpcUaBrowseNode nodeVm = new OpcUaBrowseNode();
                    nodeVm.Name = displayName;
                    nodeVm.NodeIdString = childNodeId.ToString();
                    nodeVm.IsBranch = isBranch;

                    targetList.Add(nodeVm);

                    if (isBranch)
                    {
                        BrowseRecursive(session, childNodeId, nodeVm.Children, visited, depth + 1, maxDepth);
                    }
                }

                if (continuationPoint == null || continuationPoint.Length == 0)
                {
                    break;
                }

                session.BrowseNext(null, false, continuationPoint, out continuationPoint, out refs);
            }
        }

        public bool AddItem(string nodeIdText, out OpcUaClientItem item, out string error)
        {
            item = null;
            error = string.Empty;

            ISession session;
            lock (_syncLock)
            {
                session = _session;
            }

            if (session == null || !session.Connected)
            {
                error = "Not connected to OPC UA server.";
                return false;
            }

            try
            {
                NodeId nodeId = NodeId.Parse(nodeIdText);
                ReadValueIdCollection nodesToRead = new ReadValueIdCollection();
                nodesToRead.Add(new ReadValueId { NodeId = nodeId, AttributeId = Attributes.Value });
                nodesToRead.Add(new ReadValueId { NodeId = nodeId, AttributeId = Attributes.DataType });

                DataValueCollection results;
                DiagnosticInfoCollection diagInfos;
                session.Read(null, 0, TimestampsToReturn.Both, nodesToRead, out results, out diagInfos);

                if (results == null || results.Count < 1)
                {
                    error = "Empty read response from server.";
                    return false;
                }

                DataValue valDv = results[0];
                if (StatusCode.IsBad(valDv.StatusCode) && valDv.StatusCode == StatusCodes.BadNodeIdUnknown)
                {
                    error = "NodeId not found on server: " + nodeIdText;
                    return false;
                }

                BuiltInType builtInType = BuiltInType.Null;
                if (valDv.WrappedValue.TypeInfo != null)
                {
                    builtInType = valDv.WrappedValue.TypeInfo.BuiltInType;
                }

                if (builtInType == BuiltInType.Null && results.Count > 1 && results[1].Value is NodeId dtNodeId)
                {
                    builtInType = MapDataTypeNodeIdToBuiltInType(dtNodeId);
                }

                item = new OpcUaClientItem();
                item.NodeIdString = nodeId.ToString();
                item.ValueType = builtInType;
                item.DataTypeName = FormatBuiltInTypeName(builtInType);
                item.LastValue = valDv.Value;
                item.LastStatus = valDv.StatusCode;
                item.LastTimestamp = valDv.SourceTimestamp != DateTime.MinValue
                    ? valDv.SourceTimestamp.ToLocalTime()
                    : DateTime.Now;

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public bool ReadItems(IList<OpcUaClientItem> items, out string error)
        {
            error = string.Empty;
            if (items == null || items.Count == 0)
            {
                return true;
            }

            ISession session;
            lock (_syncLock)
            {
                session = _session;
            }

            if (session == null || !session.Connected)
            {
                error = "Not connected to OPC UA server.";
                return false;
            }

            try
            {
                ReadValueIdCollection nodesToRead = new ReadValueIdCollection(items.Count);
                for (int i = 0; i < items.Count; i++)
                {
                    nodesToRead.Add(new ReadValueId
                    {
                        NodeId = NodeId.Parse(items[i].NodeIdString),
                        AttributeId = Attributes.Value
                    });
                }

                DataValueCollection results;
                DiagnosticInfoCollection diagInfos;
                session.Read(null, 0, TimestampsToReturn.Both, nodesToRead, out results, out diagInfos);

                for (int i = 0; i < items.Count && i < results.Count; i++)
                {
                    DataValue dv = results[i];
                    items[i].LastValue = dv.Value;
                    items[i].LastStatus = dv.StatusCode;
                    if (dv.SourceTimestamp != DateTime.MinValue)
                    {
                        items[i].LastTimestamp = dv.SourceTimestamp.ToLocalTime();
                    }
                    else
                    {
                        items[i].LastTimestamp = DateTime.Now;
                    }

                    if (items[i].ValueType == BuiltInType.Null && dv.WrappedValue.TypeInfo != null)
                    {
                        items[i].ValueType = dv.WrappedValue.TypeInfo.BuiltInType;
                        items[i].DataTypeName = FormatBuiltInTypeName(items[i].ValueType);
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public bool WriteItem(OpcUaClientItem item, string rawValueText, out string error)
        {
            error = string.Empty;
            if (item == null)
            {
                error = "Item is null.";
                return false;
            }

            ISession session;
            lock (_syncLock)
            {
                session = _session;
            }

            if (session == null || !session.Connected)
            {
                error = "Not connected to OPC UA server.";
                return false;
            }

            object typedValue;
            if (!TryConvertWriteValue(item.ValueType, rawValueText, out typedValue, out error))
            {
                return false;
            }

            try
            {
                WriteValueCollection nodesToWrite = new WriteValueCollection();
                WriteValue wv = new WriteValue();
                wv.NodeId = NodeId.Parse(item.NodeIdString);
                wv.AttributeId = Attributes.Value;
                wv.Value = new DataValue(new Variant(typedValue));
                nodesToWrite.Add(wv);

                StatusCodeCollection results;
                DiagnosticInfoCollection diagInfos;
                session.Write(null, nodesToWrite, out results, out diagInfos);

                if (results == null || results.Count == 0)
                {
                    error = "No write status returned from server.";
                    return false;
                }

                if (StatusCode.IsBad(results[0]))
                {
                    error = "Server rejected write: " + results[0].ToString();
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static bool TryConvertWriteValue(BuiltInType targetType, string rawText, out object typedValue, out string error)
        {
            typedValue = null;
            error = string.Empty;
            string text = (rawText ?? string.Empty).Trim();

            try
            {
                if (targetType == BuiltInType.Boolean)
                {
                    if (string.Equals(text, "1", StringComparison.Ordinal) ||
                        string.Equals(text, "true", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(text, "on", StringComparison.OrdinalIgnoreCase))
                    {
                        typedValue = true;
                        return true;
                    }
                    if (string.Equals(text, "0", StringComparison.Ordinal) ||
                        string.Equals(text, "false", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(text, "off", StringComparison.OrdinalIgnoreCase))
                    {
                        typedValue = false;
                        return true;
                    }
                    error = "Invalid Boolean value. Use ON/OFF, True/False, or 1/0.";
                    return false;
                }

                if (targetType == BuiltInType.SByte)
                {
                    typedValue = sbyte.Parse(text, CultureInfo.InvariantCulture);
                    return true;
                }
                if (targetType == BuiltInType.Byte)
                {
                    typedValue = byte.Parse(text, CultureInfo.InvariantCulture);
                    return true;
                }
                if (targetType == BuiltInType.Int16)
                {
                    typedValue = short.Parse(text, CultureInfo.InvariantCulture);
                    return true;
                }
                if (targetType == BuiltInType.UInt16)
                {
                    typedValue = ushort.Parse(text, CultureInfo.InvariantCulture);
                    return true;
                }
                if (targetType == BuiltInType.Int32)
                {
                    typedValue = int.Parse(text, CultureInfo.InvariantCulture);
                    return true;
                }
                if (targetType == BuiltInType.UInt32)
                {
                    typedValue = uint.Parse(text, CultureInfo.InvariantCulture);
                    return true;
                }
                if (targetType == BuiltInType.Int64)
                {
                    typedValue = long.Parse(text, CultureInfo.InvariantCulture);
                    return true;
                }
                if (targetType == BuiltInType.UInt64)
                {
                    typedValue = ulong.Parse(text, CultureInfo.InvariantCulture);
                    return true;
                }
                if (targetType == BuiltInType.Float)
                {
                    typedValue = float.Parse(text, CultureInfo.InvariantCulture);
                    return true;
                }
                if (targetType == BuiltInType.Double)
                {
                    typedValue = double.Parse(text, CultureInfo.InvariantCulture);
                    return true;
                }

                typedValue = rawText ?? string.Empty;
                return true;
            }
            catch (Exception ex)
            {
                error = "Invalid value for " + FormatBuiltInTypeName(targetType) + ": " + ex.Message;
                return false;
            }
        }

        private static BuiltInType MapDataTypeNodeIdToBuiltInType(NodeId dtNodeId)
        {
            if (dtNodeId == DataTypeIds.Boolean) return BuiltInType.Boolean;
            if (dtNodeId == DataTypeIds.SByte) return BuiltInType.SByte;
            if (dtNodeId == DataTypeIds.Byte) return BuiltInType.Byte;
            if (dtNodeId == DataTypeIds.Int16) return BuiltInType.Int16;
            if (dtNodeId == DataTypeIds.UInt16) return BuiltInType.UInt16;
            if (dtNodeId == DataTypeIds.Int32) return BuiltInType.Int32;
            if (dtNodeId == DataTypeIds.UInt32) return BuiltInType.UInt32;
            if (dtNodeId == DataTypeIds.Int64) return BuiltInType.Int64;
            if (dtNodeId == DataTypeIds.UInt64) return BuiltInType.UInt64;
            if (dtNodeId == DataTypeIds.Float) return BuiltInType.Float;
            if (dtNodeId == DataTypeIds.Double) return BuiltInType.Double;
            if (dtNodeId == DataTypeIds.String) return BuiltInType.String;
            return BuiltInType.Null;
        }

        public static string FormatBuiltInTypeName(BuiltInType type)
        {
            if (type == BuiltInType.Boolean) return "Bool";
            if (type == BuiltInType.Null) return "Variant";
            return type.ToString();
        }

        public static string FormatStatusText(StatusCode code)
        {
            if (StatusCode.IsGood(code)) return "Good";
            if (StatusCode.IsUncertain(code)) return "Uncertain";
            return "Bad";
        }

        public void Dispose()
        {
            Disconnect();
        }
    }
}

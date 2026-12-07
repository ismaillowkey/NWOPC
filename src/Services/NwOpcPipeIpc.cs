using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NWOPC.Data;
using NWOPC.Models;
using NWOPC.OpcDa;
using NWOPC.OpcUa;

namespace NWOPC.Services
{
    public static class NwOpcIpcConstants
    {
        public const string PipeName = "NWOPC_Service_Pipe_7E9C4B12";
        public const string WindowsServiceName = "NWOPCService";
        public const string WindowsServiceDisplayName = "NWOPC OPC Server Service";
    }

    [DataContract]
    public sealed class PlcLiveStateDto
    {
        [DataMember] public int PlcId { get; set; }
        [DataMember] public bool IsConnected { get; set; }
        [DataMember] public bool IsRunning { get; set; }
        [DataMember] public string LastError { get; set; }
    }

    [DataContract]
    public sealed class TagLiveStateDto
    {
        [DataMember] public int TagId { get; set; }
        [DataMember] public string ValueText { get; set; }
        [DataMember] public string Quality { get; set; }
        [DataMember] public short QualityCode { get; set; }
        [DataMember] public string TimestampText { get; set; }
    }

    [DataContract]
    public sealed class ServiceRuntimeSnapshot
    {
        [DataMember] public bool IsRuntimeRunning { get; set; }
        [DataMember] public bool OpcDaIsRunning { get; set; }
        [DataMember] public int OpcDaClientCount { get; set; }
        [DataMember] public bool OpcUaIsRunning { get; set; }
        [DataMember] public int OpcUaClientCount { get; set; }
        [DataMember] public int OpcUaActivePort { get; set; }
        [DataMember] public string OpcUaActiveEndpoint { get; set; }
        [DataMember] public string OpcUaNetworkEndpoint { get; set; }
        [DataMember] public string OpcUaPortCollisionNotice { get; set; }
        [DataMember] public List<PlcLiveStateDto> PlcStates { get; set; } = new List<PlcLiveStateDto>();
        [DataMember] public List<TagLiveStateDto> TagStates { get; set; } = new List<TagLiveStateDto>();
        [DataMember] public long LatestLogSeq { get; set; }
        [DataMember] public List<string> NewLogs { get; set; } = new List<string>();
    }

    [DataContract]
    public sealed class PipeRequest
    {
        [DataMember] public string Command { get; set; }
        [DataMember] public int IntArg { get; set; }
        [DataMember] public long LongArg { get; set; }
    }

    [DataContract]
    public sealed class PipeResponse
    {
        [DataMember] public bool Success { get; set; }
        [DataMember] public string Error { get; set; }
        [DataMember] public string StringResult { get; set; }
        [DataMember] public ServiceRuntimeSnapshot Snapshot { get; set; }
    }

    internal static class PipeJsonHelper
    {
        public static string Serialize<T>(T obj)
        {
            DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(T));
            using (MemoryStream ms = new MemoryStream())
            {
                ser.WriteObject(ms, obj);
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        public static T Deserialize<T>(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return default(T);
            }

            DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(T));
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            using (MemoryStream ms = new MemoryStream(bytes))
            {
                return (T)ser.ReadObject(ms);
            }
        }
    }

    public sealed class NwOpcPipeServer : IDisposable
    {
        private readonly SqliteRepository _repository;
        private readonly PlcRuntimeManager _runtimeManager;
        private readonly OpcDaServerEngine _opcDaEngine;
        private readonly OpcUaServerEngine _opcUaEngine;

        private readonly object _logLock = new object();
        private readonly List<KeyValuePair<long, string>> _logBuffer = new List<KeyValuePair<long, string>>();
        private long _nextLogSeq = 1;

        private CancellationTokenSource _cts;
        private Task _listenTask;

        public NwOpcPipeServer(
            SqliteRepository repository,
            PlcRuntimeManager runtimeManager,
            OpcDaServerEngine opcDaEngine,
            OpcUaServerEngine opcUaEngine)
        {
            _repository = repository;
            _runtimeManager = runtimeManager;
            _opcDaEngine = opcDaEngine;
            _opcUaEngine = opcUaEngine;

            _runtimeManager.OnLog += AppendLog;
            _opcDaEngine.OnLog += AppendLog;
            _opcUaEngine.OnLog += AppendLog;
        }

        private void AppendLog(string line)
        {
            if (string.IsNullOrEmpty(line))
            {
                return;
            }

            lock (_logLock)
            {
                _logBuffer.Add(new KeyValuePair<long, string>(_nextLogSeq++, line));
                if (_logBuffer.Count > 500)
                {
                    _logBuffer.RemoveAt(0);
                }
            }
        }

        public void Start()
        {
            if (_cts != null)
            {
                return;
            }

            _cts = new CancellationTokenSource();
            _listenTask = Task.Run(() => ListenLoopAsync(_cts.Token));
        }

        private async Task ListenLoopAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                NamedPipeServerStream server = null;
                try
                {
                    PipeSecurity security = new PipeSecurity();
                    SecurityIdentifier usersSid = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
                    SecurityIdentifier systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
                    security.AddAccessRule(new PipeAccessRule(usersSid, PipeAccessRights.ReadWrite, AccessControlType.Allow));
                    security.AddAccessRule(new PipeAccessRule(systemSid, PipeAccessRights.FullControl, AccessControlType.Allow));

                    server = new NamedPipeServerStream(
                        NwOpcIpcConstants.PipeName,
                        PipeDirection.InOut,
                        NamedPipeServerStream.MaxAllowedServerInstances,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous,
                        4096,
                        4096,
                        security);

                    await Task.Factory.FromAsync(server.BeginWaitForConnection, server.EndWaitForConnection, null).ConfigureAwait(false);
                    if (token.IsCancellationRequested)
                    {
                        server.Dispose();
                        break;
                    }

                    NamedPipeServerStream clientPipe = server;
                    server = null;
                    _ = Task.Run(() => HandleClientPipe(clientPipe));
                }
                catch
                {
                    if (server != null)
                    {
                        try { server.Dispose(); } catch { }
                    }
                    await Task.Delay(250, token).ConfigureAwait(false);
                }
            }
        }

        private void HandleClientPipe(NamedPipeServerStream pipe)
        {
            using (pipe)
            {
                try
                {
                    using (StreamReader reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, true))
                    using (StreamWriter writer = new StreamWriter(pipe, Encoding.UTF8, 4096, true))
                    {
                        string reqLine = reader.ReadLine();
                        PipeRequest req = PipeJsonHelper.Deserialize<PipeRequest>(reqLine);
                        PipeResponse resp = ExecuteRequest(req);
                        string respLine = PipeJsonHelper.Serialize(resp);
                        writer.WriteLine(respLine);
                        writer.Flush();
                    }
                }
                catch
                {
                    // Ignore client disconnect
                }
            }
        }

        private PipeResponse ExecuteRequest(PipeRequest req)
        {
            PipeResponse resp = new PipeResponse();
            if (req == null || string.IsNullOrWhiteSpace(req.Command))
            {
                resp.Success = false;
                resp.Error = "Empty command.";
                return resp;
            }

            try
            {
                string cmd = req.Command;
                if (string.Equals(cmd, "Ping", StringComparison.OrdinalIgnoreCase))
                {
                    resp.Success = true;
                }
                else if (string.Equals(cmd, "GetSnapshot", StringComparison.OrdinalIgnoreCase))
                {
                    resp.Success = true;
                    resp.Snapshot = BuildSnapshot(req.LongArg);
                }
                else if (string.Equals(cmd, "StartRuntime", StringComparison.OrdinalIgnoreCase))
                {
                    _runtimeManager.StartRuntime();
                    resp.Success = true;
                }
                else if (string.Equals(cmd, "StopRuntime", StringComparison.OrdinalIgnoreCase))
                {
                    _runtimeManager.StopRuntime();
                    resp.Success = true;
                }
                else if (string.Equals(cmd, "StartPlc", StringComparison.OrdinalIgnoreCase))
                {
                    _runtimeManager.StartPlc(req.IntArg);
                    resp.Success = true;
                }
                else if (string.Equals(cmd, "StopPlc", StringComparison.OrdinalIgnoreCase))
                {
                    _runtimeManager.StopPlc(req.IntArg);
                    resp.Success = true;
                }
                else if (string.Equals(cmd, "ReloadFromDatabase", StringComparison.OrdinalIgnoreCase))
                {
                    _runtimeManager.ReloadFromDatabase();
                    resp.Success = true;
                }
                else if (string.Equals(cmd, "StartOpcUa", StringComparison.OrdinalIgnoreCase))
                {
                    OpcUaSettings ua = _repository.GetOpcUaSettings();
                    bool ok = _opcUaEngine.StartServerAsync(ua).GetAwaiter().GetResult();
                    resp.Success = ok;
                }
                else if (string.Equals(cmd, "StopOpcUa", StringComparison.OrdinalIgnoreCase))
                {
                    _opcUaEngine.StopServer();
                    resp.Success = true;
                }
                else if (string.Equals(cmd, "RestartOpcUa", StringComparison.OrdinalIgnoreCase))
                {
                    OpcUaSettings ua = _repository.GetOpcUaSettings();
                    if (ua.Enabled)
                    {
                        bool ok = _opcUaEngine.RestartServerAsync(ua).GetAwaiter().GetResult();
                        resp.Success = ok;
                    }
                    else
                    {
                        _opcUaEngine.StopServer();
                        resp.Success = true;
                    }
                }
                else if (string.Equals(cmd, "GetTagNodeIdString", StringComparison.OrdinalIgnoreCase))
                {
                    resp.Success = true;
                    resp.StringResult = _opcUaEngine.GetTagNodeIdString(req.IntArg);
                }
                else
                {
                    resp.Success = false;
                    resp.Error = "Unknown command: " + cmd;
                }
            }
            catch (Exception ex)
            {
                resp.Success = false;
                resp.Error = ex.Message;
            }

            return resp;
        }

        private ServiceRuntimeSnapshot BuildSnapshot(long sinceLogSeq)
        {
            ServiceRuntimeSnapshot snap = new ServiceRuntimeSnapshot();
            snap.IsRuntimeRunning = _runtimeManager.IsRuntimeRunning;
            snap.OpcDaIsRunning = _opcDaEngine.IsRunning;
            snap.OpcDaClientCount = _opcDaEngine.ClientCount;
            snap.OpcUaIsRunning = _opcUaEngine.IsRunning;
            snap.OpcUaClientCount = _opcUaEngine.ClientCount;
            snap.OpcUaActivePort = _opcUaEngine.ActivePort;
            snap.OpcUaActiveEndpoint = _opcUaEngine.ActiveEndpoint;
            snap.OpcUaNetworkEndpoint = _opcUaEngine.NetworkEndpoint;
            snap.OpcUaPortCollisionNotice = _opcUaEngine.PortCollisionNotice;

            List<PlcDeviceConfig> plcs = _runtimeManager.GetPlcsSnapshot();
            for (int i = 0; i < plcs.Count; i++)
            {
                PlcDeviceConfig p = plcs[i];
                PlcLiveStateDto dto = new PlcLiveStateDto();
                dto.PlcId = p.Id;
                dto.IsConnected = p.IsConnected;
                dto.IsRunning = _runtimeManager.IsPlcRunning(p.Id);
                dto.LastError = p.LastError ?? string.Empty;
                snap.PlcStates.Add(dto);
            }

            List<OpcTagItem> tags = _runtimeManager.GetAllTagsSnapshot();
            for (int i = 0; i < tags.Count; i++)
            {
                OpcTagItem t = tags[i];
                TagLiveStateDto tdto = new TagLiveStateDto();
                tdto.TagId = t.Id;
                tdto.ValueText = FormatTagValue(t);
                tdto.Quality = t.Quality ?? "Offline";
                tdto.QualityCode = t.QualityCode;
                tdto.TimestampText = t.Timestamp != DateTime.MinValue ? t.Timestamp.ToString("HH:mm:ss.fff") : "-";
                snap.TagStates.Add(tdto);
            }

            lock (_logLock)
            {
                snap.LatestLogSeq = _nextLogSeq - 1;
                for (int i = 0; i < _logBuffer.Count; i++)
                {
                    if (_logBuffer[i].Key > sinceLogSeq)
                    {
                        snap.NewLogs.Add(_logBuffer[i].Value);
                    }
                }
            }

            return snap;
        }

        private static string FormatTagValue(OpcTagItem tag)
        {
            if (tag.Value == null)
            {
                return "---";
            }
            if (tag.QualityCode == 0x00)
            {
                return "---";
            }
            return Convert.ToString(tag.Value);
        }

        public void Dispose()
        {
            if (_cts != null)
            {
                try { _cts.Cancel(); } catch { }
                _cts.Dispose();
                _cts = null;
            }
        }
    }

    public sealed class NwOpcPipeClient
    {
        public PipeResponse Send(string command, int intArg = 0, long longArg = 0, int timeoutMs = 4000)
        {
            try
            {
                using (NamedPipeClientStream pipe = new NamedPipeClientStream(".", NwOpcIpcConstants.PipeName, PipeDirection.InOut))
                {
                    pipe.Connect(timeoutMs);

                    PipeRequest req = new PipeRequest();
                    req.Command = command;
                    req.IntArg = intArg;
                    req.LongArg = longArg;

                    using (StreamWriter writer = new StreamWriter(pipe, Encoding.UTF8, 4096, true))
                    using (StreamReader reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, true))
                    {
                        writer.WriteLine(PipeJsonHelper.Serialize(req));
                        writer.Flush();
                        string respLine = reader.ReadLine();
                        PipeResponse resp = PipeJsonHelper.Deserialize<PipeResponse>(respLine);
                        if (resp != null)
                        {
                            return resp;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                return new PipeResponse { Success = false, Error = ex.Message };
            }

            return new PipeResponse { Success = false, Error = "Empty response from service." };
        }

        public bool Ping()
        {
            PipeResponse resp = Send("Ping", 0, 0, 800);
            return resp != null && resp.Success;
        }
    }
}

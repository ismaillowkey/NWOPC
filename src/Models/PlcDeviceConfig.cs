using System;
using NWPLC.PlcLib.Omron;

namespace NWOPC.Models
{
    /// <summary>
    /// Konfigurasi satu perangkat PLC Omron.
    /// </summary>
    public class PlcDeviceConfig
    {
        public int Id { get; set; }
        public int GroupId { get; set; }
        public string GroupName { get; set; } = "Main Group";
        public string Name { get; set; } = string.Empty;
        public PlcConnectionType ConnectionType { get; set; } = PlcConnectionType.OmronFinsTcp;

        // Parameter jaringan FINS TCP / FINS UDP
        public string IpAddress { get; set; } = "192.168.250.1";
        public int Port { get; set; } = 9600;
        public byte DestinationNode { get; set; } = 0;
        public byte SourceNode { get; set; } = 1;
        public OmronPlcModel PlcModel { get; set; } = OmronPlcModel.CPSeries;

        // Parameter USB Direct
        public string UsbDevicePath { get; set; } = @"\\.\OmronUsb0";

        // Parameter Modbus TCP
        public byte DefaultSlaveId { get; set; } = 1;
        public bool ZeroBasedAddressing { get; set; } = false;

        // Parameter timeout, retry, dan polling
        public int ConnectTimeoutMs { get; set; } = 3000;
        public int ReceiveTimeoutMs { get; set; } = 3000;
        public int RetryCount { get; set; } = 3;
        public bool AutoReconnect { get; set; } = true;
        public int PollingIntervalMs { get; set; } = 200;

        // Status aktif konfigurasi
        public bool IsActive { get; set; } = true;

        // Status runtime (tidak disimpan ke database)
        public bool IsRunning { get; set; }
        public bool IsConnected { get; set; }
        public string LastError { get; set; } = string.Empty;

        public PlcDeviceConfig Clone()
        {
            PlcDeviceConfig copy = new PlcDeviceConfig();
            copy.Id = this.Id;
            copy.GroupId = this.GroupId;
            copy.GroupName = this.GroupName;
            copy.Name = this.Name;
            copy.ConnectionType = this.ConnectionType;
            copy.IpAddress = this.IpAddress;
            copy.Port = this.Port;
            copy.DestinationNode = this.DestinationNode;
            copy.SourceNode = this.SourceNode;
            copy.PlcModel = this.PlcModel;
            copy.UsbDevicePath = this.UsbDevicePath;
            copy.DefaultSlaveId = this.DefaultSlaveId;
            copy.ZeroBasedAddressing = this.ZeroBasedAddressing;
            copy.ConnectTimeoutMs = this.ConnectTimeoutMs;
            copy.ReceiveTimeoutMs = this.ReceiveTimeoutMs;
            copy.RetryCount = this.RetryCount;
            copy.AutoReconnect = this.AutoReconnect;
            copy.PollingIntervalMs = this.PollingIntervalMs;
            copy.IsActive = this.IsActive;
            copy.IsRunning = this.IsRunning;
            copy.IsConnected = this.IsConnected;
            copy.LastError = this.LastError;
            return copy;
        }
    }
}

using System;
using NWPLC;

namespace NWOPC.Models
{
    public enum OpcDataType
    {
        Bool,
        Int16,
        UInt16,
        Int32,
        UInt32,
        Float,
        Double,
        String
    }

    public class TagGroupConfig
    {
        public int Id { get; set; }
        public int PlcId { get; set; }
        public string Name { get; set; } = "Main Group";
    }

    public class OpcTagItem
    {
        public int Id { get; set; }
        public int PlcId { get; set; }
        public string PlcName { get; set; } = string.Empty;
        public int TagGroupId { get; set; }
        public string TagGroupName { get; set; } = "Main Group";
        public string TagName { get; set; } = "Tag1";
        public string Address { get; set; } = "0.00";
        public byte SlaveId { get; set; } = 1;
        public OpcDataType DataType { get; set; } = OpcDataType.Bool;
        public EndianFormat ByteOrder { get; set; } = EndianFormat.ABCD;
        public StringDataFormat StringFormat { get; set; } = StringDataFormat.OneRegisterIs2CharacterNonSwap;
        public ushort StringLength { get; set; } = 16;
        public int PollingMs { get; set; } = 100;
        public string Description { get; set; } = string.Empty;
        public bool IsActive { get; set; } = true;
        public bool AllowWrite { get; set; } = true;

        // Properti runtime untuk nilai live dan OPC
        public int ServerHandle { get; set; }
        public int ClientHandle { get; set; }
        public object Value { get; set; } = "---";
        public string Quality { get; set; } = "Offline";
        public short QualityCode { get; set; } = 0x00; // 0xC0 = Good, 0x00 = Bad/Offline
        public DateTime Timestamp { get; set; } = DateTime.Now;
        public DateTime LastPollUtc { get; set; } = DateTime.MinValue;

        /// <summary>
        /// Item ID penuh untuk OPC DA dan OPC UA dengan format PlcName.TagName.
        /// </summary>
        public string FullItemId
        {
            get
            {
                if (string.IsNullOrWhiteSpace(PlcName))
                {
                    return TagName;
                }
                return PlcName + "." + TagName;
            }
        }

        public OpcTagItem Clone()
        {
            OpcTagItem copy = new OpcTagItem();
            copy.Id = this.Id;
            copy.PlcId = this.PlcId;
            copy.PlcName = this.PlcName;
            copy.TagGroupId = this.TagGroupId;
            copy.TagGroupName = this.TagGroupName;
            copy.TagName = this.TagName;
            copy.Address = this.Address;
            copy.SlaveId = this.SlaveId;
            copy.DataType = this.DataType;
            copy.ByteOrder = this.ByteOrder;
            copy.StringFormat = this.StringFormat;
            copy.StringLength = this.StringLength;
            copy.PollingMs = this.PollingMs;
            copy.Description = this.Description;
            copy.IsActive = this.IsActive;
            copy.AllowWrite = this.AllowWrite;
            copy.ServerHandle = this.ServerHandle;
            copy.ClientHandle = this.ClientHandle;
            copy.Value = this.Value;
            copy.Quality = this.Quality;
            copy.QualityCode = this.QualityCode;
            copy.Timestamp = this.Timestamp;
            return copy;
        }
    }

    public class OpcUaSettings
    {
        public bool Enabled { get; set; } = true;
        public bool AutoStart { get; set; } = true;
        public int Port { get; set; } = 48400;
        public string EndpointPath { get; set; } = "nwopc";

        // Authentication & Security
        public bool AllowAnonymous { get; set; } = true;
        public bool AllowUserName { get; set; } = false;
        public string AuthUsername { get; set; } = "admin";
        public string AuthPassword { get; set; } = string.Empty;
        public bool AllowSecurityNone { get; set; } = true;
        public bool AllowSecuritySignAndEncrypt { get; set; } = true;
        public bool AutoAcceptUntrustedCerts { get; set; } = true;
    }
}

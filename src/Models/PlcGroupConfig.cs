using System;

namespace NWOPC.Models
{
    /// <summary>
    /// Konfigurasi group/folder pengelompokan PLC.
    /// </summary>
    public class PlcGroupConfig
    {
        public int Id { get; set; }
        public string Name { get; set; } = "Main Group";
    }
}

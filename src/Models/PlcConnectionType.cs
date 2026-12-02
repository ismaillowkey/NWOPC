using System;

namespace NWOPC.Models
{
    /// <summary>
    /// Tipe koneksi PLC yang didukung melalui library NWPLC.
    /// </summary>
    public enum PlcConnectionType
    {
        OmronFinsTcp = 0,
        OmronFinsUdp = 1,
        OmronUsb = 2,
        OmronCxSimulator = 3,
        ModbusTcp = 4
    }

    public static class PlcConnectionTypeHelper
    {
        public static bool IsModbus(PlcConnectionType type)
        {
            return type == PlcConnectionType.ModbusTcp;
        }

        public static string GetBrandName(PlcConnectionType type)
        {
            if (type == PlcConnectionType.ModbusTcp)
            {
                return "Modbus";
            }
            return "Omron";
        }

        public static string ToDisplayName(PlcConnectionType type)
        {
            if (type == PlcConnectionType.OmronFinsTcp)
            {
                return "Omron FINS TCP";
            }
            else if (type == PlcConnectionType.OmronFinsUdp)
            {
                return "Omron FINS UDP";
            }
            else if (type == PlcConnectionType.OmronUsb)
            {
                return "Omron USB";
            }
            else if (type == PlcConnectionType.OmronCxSimulator)
            {
                return "Omron CX Simulator";
            }
            else if (type == PlcConnectionType.ModbusTcp)
            {
                return "Modbus TCP";
            }

            return "Omron FINS TCP";
        }

        public static PlcConnectionType FromDisplayName(string displayName)
        {
            if (string.Equals(displayName, "Omron FINS TCP", StringComparison.OrdinalIgnoreCase))
            {
                return PlcConnectionType.OmronFinsTcp;
            }
            else if (string.Equals(displayName, "Omron FINS UDP", StringComparison.OrdinalIgnoreCase))
            {
                return PlcConnectionType.OmronFinsUdp;
            }
            else if (string.Equals(displayName, "Omron USB", StringComparison.OrdinalIgnoreCase))
            {
                return PlcConnectionType.OmronUsb;
            }
            else if (string.Equals(displayName, "Omron CX Simulator", StringComparison.OrdinalIgnoreCase))
            {
                return PlcConnectionType.OmronCxSimulator;
            }
            else if (string.Equals(displayName, "Modbus TCP", StringComparison.OrdinalIgnoreCase))
            {
                return PlcConnectionType.ModbusTcp;
            }

            return PlcConnectionType.OmronFinsTcp;
        }
    }
}

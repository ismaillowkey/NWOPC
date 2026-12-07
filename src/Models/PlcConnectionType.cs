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
        ModbusTcp = 4,
        HaiwellTcp = 5,
        MitsubishiFx5u = 6,
        MitsubishiFx3u = 7,
        MitsubishiMelsecQTcp = 8,
        MitsubishiMelsecQUdp = 9,
        MitsubishiGxSimulator2 = 10,
        MitsubishiGxSimulator3 = 11,
        IdecFc6aTcp = 12,
        IdecMicroSmartTcp = 13,
        IdecMicroTcp = 14,
        KeyenceTcp = 15,
        KeyenceUdp = 16
    }

    public static class PlcConnectionTypeHelper
    {
        public static bool IsModbus(PlcConnectionType type)
        {
            return type == PlcConnectionType.ModbusTcp;
        }

        public static bool IsHaiwell(PlcConnectionType type)
        {
            return type == PlcConnectionType.HaiwellTcp;
        }

        public static bool IsMitsubishiEthernet(PlcConnectionType type)
        {
            if (type == PlcConnectionType.MitsubishiFx5u ||
                type == PlcConnectionType.MitsubishiFx3u ||
                type == PlcConnectionType.MitsubishiMelsecQTcp ||
                type == PlcConnectionType.MitsubishiMelsecQUdp)
            {
                return true;
            }

            return false;
        }

        public static bool IsMitsubishiSimulator(PlcConnectionType type)
        {
            if (type == PlcConnectionType.MitsubishiGxSimulator2 ||
                type == PlcConnectionType.MitsubishiGxSimulator3)
            {
                return true;
            }

            return false;
        }

        public static bool IsMitsubishi(PlcConnectionType type)
        {
            return IsMitsubishiEthernet(type) || IsMitsubishiSimulator(type);
        }

        public static bool IsIdec(PlcConnectionType type)
        {
            if (type == PlcConnectionType.IdecFc6aTcp ||
                type == PlcConnectionType.IdecMicroSmartTcp ||
                type == PlcConnectionType.IdecMicroTcp)
            {
                return true;
            }

            return false;
        }

        public static bool IsKeyence(PlcConnectionType type)
        {
            if (type == PlcConnectionType.KeyenceTcp ||
                type == PlcConnectionType.KeyenceUdp)
            {
                return true;
            }

            return false;
        }

        public static string GetBrandName(PlcConnectionType type)
        {
            if (IsModbus(type))
            {
                return "Modbus";
            }
            else if (IsHaiwell(type))
            {
                return "Haiwell";
            }
            else if (IsMitsubishi(type))
            {
                return "Mitsubishi";
            }
            else if (IsIdec(type))
            {
                return "IDEC";
            }
            else if (IsKeyence(type))
            {
                return "Keyence";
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
            else if (type == PlcConnectionType.HaiwellTcp)
            {
                return "Haiwell TCP";
            }
            else if (type == PlcConnectionType.MitsubishiFx5u)
            {
                return "Mitsubishi FX5U (MC 3E TCP)";
            }
            else if (type == PlcConnectionType.MitsubishiFx3u)
            {
                return "Mitsubishi FX3U (MC 1E TCP)";
            }
            else if (type == PlcConnectionType.MitsubishiMelsecQTcp)
            {
                return "Mitsubishi MELSEC-Q (QJ71E71 TCP)";
            }
            else if (type == PlcConnectionType.MitsubishiMelsecQUdp)
            {
                return "Mitsubishi MELSEC-Q (QJ71E71 UDP)";
            }
            else if (type == PlcConnectionType.MitsubishiGxSimulator2)
            {
                return "Mitsubishi GX Simulator2";
            }
            else if (type == PlcConnectionType.MitsubishiGxSimulator3)
            {
                return "Mitsubishi GX Simulator3";
            }
            else if (type == PlcConnectionType.IdecFc6aTcp)
            {
                return "IDEC MicroSmart FC6A TCP";
            }
            else if (type == PlcConnectionType.IdecMicroSmartTcp)
            {
                return "IDEC MicroSmart 5A TCP";
            }
            else if (type == PlcConnectionType.IdecMicroTcp)
            {
                return "IDEC Micro3 TCP";
            }
            else if (type == PlcConnectionType.KeyenceTcp)
            {
                return "Keyence KV Upper Link TCP";
            }
            else if (type == PlcConnectionType.KeyenceUdp)
            {
                return "Keyence KV Upper Link UDP";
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
            else if (string.Equals(displayName, "Haiwell TCP", StringComparison.OrdinalIgnoreCase))
            {
                return PlcConnectionType.HaiwellTcp;
            }
            else if (string.Equals(displayName, "Mitsubishi FX5U (MC 3E TCP)", StringComparison.OrdinalIgnoreCase))
            {
                return PlcConnectionType.MitsubishiFx5u;
            }
            else if (string.Equals(displayName, "Mitsubishi FX3U (MC 1E TCP)", StringComparison.OrdinalIgnoreCase))
            {
                return PlcConnectionType.MitsubishiFx3u;
            }
            else if (string.Equals(displayName, "Mitsubishi MELSEC-Q (QJ71E71 TCP)", StringComparison.OrdinalIgnoreCase))
            {
                return PlcConnectionType.MitsubishiMelsecQTcp;
            }
            else if (string.Equals(displayName, "Mitsubishi MELSEC-Q (QJ71E71 UDP)", StringComparison.OrdinalIgnoreCase))
            {
                return PlcConnectionType.MitsubishiMelsecQUdp;
            }
            else if (string.Equals(displayName, "Mitsubishi GX Simulator2", StringComparison.OrdinalIgnoreCase))
            {
                return PlcConnectionType.MitsubishiGxSimulator2;
            }
            else if (string.Equals(displayName, "Mitsubishi GX Simulator3", StringComparison.OrdinalIgnoreCase))
            {
                return PlcConnectionType.MitsubishiGxSimulator3;
            }
            else if (string.Equals(displayName, "IDEC MicroSmart FC6A TCP", StringComparison.OrdinalIgnoreCase))
            {
                return PlcConnectionType.IdecFc6aTcp;
            }
            else if (string.Equals(displayName, "IDEC MicroSmart 5A TCP", StringComparison.OrdinalIgnoreCase))
            {
                return PlcConnectionType.IdecMicroSmartTcp;
            }
            else if (string.Equals(displayName, "IDEC Micro3 TCP", StringComparison.OrdinalIgnoreCase))
            {
                return PlcConnectionType.IdecMicroTcp;
            }
            else if (string.Equals(displayName, "Keyence KV Upper Link TCP", StringComparison.OrdinalIgnoreCase))
            {
                return PlcConnectionType.KeyenceTcp;
            }
            else if (string.Equals(displayName, "Keyence KV Upper Link UDP", StringComparison.OrdinalIgnoreCase))
            {
                return PlcConnectionType.KeyenceUdp;
            }

            return PlcConnectionType.OmronFinsTcp;
        }
    }
}

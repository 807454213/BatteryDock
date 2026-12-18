using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace BatteryDock
{
    public sealed class BatteryReading
    {
        public string DeviceKey;
        public string DeviceName;
        public int? Level;
        public bool? Connected;
        public DateTime ObservedAt;
        public string Message;
        public string Source;
    }

    public static class BatteryReader
    {
        private const int DigcfPresent = 2;
        private const int DigcfAllClasses = 4;
        private const uint SpdrpDeviceDesc = 0;
        private const uint SpdrpFriendlyName = 12;
        private const uint DevpropTypeByte = 3;
        private static readonly IntPtr InvalidHandle = new IntPtr(-1);
        private static readonly Devpropkey BatteryKey = new Devpropkey
        {
            Fmtid = new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"),
            Pid = 2
        };
        private static readonly Devpropkey DeviceFlagsKey = new Devpropkey
        {
            Fmtid = new Guid("2BD67D8B-8BEB-48D5-87E0-6CDA3428040A"),
            Pid = 3
        };

        public static BatteryReading[] ReadAll()
        {
            return Scan().Selected(WidgetSettings.Load().Devices);
        }

        internal static Snapshot Scan()
        {
            try
            {
                List<PnpBattery> nodes = ReadPnpCandidates();
                List<KnownDevice> known = null;
                try { known = ReadKnownDevices(); }
                catch (DllNotFoundException) { }
                catch (EntryPointNotFoundException) { }
                return Collect(nodes, known);
            }
            catch (InvalidOperationException) { return new Snapshot { Failed = true }; }
        }

        private static string KeyFor(PnpBattery node)
        {
            if (node.Name.IndexOf("W820NB", StringComparison.OrdinalIgnoreCase) >= 0) return "W820NB";
            if (node.Name.IndexOf("GK300", StringComparison.OrdinalIgnoreCase) >= 0) return "GK300";
            // A stable local key distinguishes identically named devices without storing a MAC address.
            string identity = node.Address.HasValue ? node.Address.Value.ToString("X12") : node.InstanceId;
            using (SHA256 hash = SHA256.Create())
                return "BT-" + BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(identity.ToUpperInvariant())), 0, 12).Replace("-", "");
        }

        internal static Snapshot Collect(List<PnpBattery> nodes, List<KnownDevice> known)
        {
            Snapshot snapshot = new Snapshot();
            Dictionary<string, int> ranks = new Dictionary<string, int>();
            Dictionary<string, BatteryReading> best = new Dictionary<string, BatteryReading>();
            foreach (PnpBattery node in nodes)
            {
                string key = KeyFor(node);
                bool? connected = FindConnection(node, known);
                int rank = (connected == true ? 100 : connected == false ? 50 : 0)
                    + (node.Level.HasValue ? 10 : 0)
                    + (node.Name.IndexOf("Hands-Free", StringComparison.OrdinalIgnoreCase) >= 0 ? 1 : 0);
                if (best.ContainsKey(key) && ranks[key] >= rank) continue;
                ranks[key] = rank;
                best[key] = new BatteryReading {
                    DeviceKey = key, DeviceName = CleanName(node.Name), Connected = connected,
                    Level = connected == false ? null : node.Level, ObservedAt = snapshot.Time,
                    Source = "Windows 蓝牙电量记录",
                    Message = connected == false ? "设备未连接" : connected == null ?
                        "无法确认连接状态，电量可能为旧记录" : node.Level.HasValue ?
                        "已连接，电量由设备上报" : "已连接，等待设备上报电量"
                };
            }
            foreach (DeviceChoice preset in MonitorState.Defaults())
            {
                if (best.ContainsKey(preset.Key)) continue;
                KnownDevice match = known == null ? null : known.Find(device =>
                    device.Name.IndexOf(preset.Key, StringComparison.OrdinalIgnoreCase) >= 0 && device.Connected);
                if (match == null && known != null) match = known.Find(device =>
                    device.Name.IndexOf(preset.Key, StringComparison.OrdinalIgnoreCase) >= 0);
                best[preset.Key] = new BatteryReading {
                    DeviceKey = preset.Key, DeviceName = match == null ? preset.Name : match.Name,
                    Connected = match == null ? (bool?)null : match.Connected, ObservedAt = snapshot.Time,
                    Message = match == null ? "未找到设备，请检查蓝牙连接" :
                        match.Connected ? "已连接，等待设备上报电量" : "设备未连接"
                };
            }
            snapshot.Available.AddRange(best.Values);
            return snapshot;
        }

        private static string CleanName(string name)
        {
            int suffix = name.IndexOf(" Hands-Free", StringComparison.OrdinalIgnoreCase);
            return suffix >= 0 ? name.Substring(0, suffix) : name;
        }

        private static List<PnpBattery> ReadPnpCandidates()
        {
            List<PnpBattery> result = new List<PnpBattery>();
            IntPtr devices = SetupDiGetClassDevsW(IntPtr.Zero, null, IntPtr.Zero, DigcfPresent | DigcfAllClasses);
            if (devices == IntPtr.Zero || devices == InvalidHandle)
                throw new InvalidOperationException("Device enumeration unavailable.");
            try
            {
                uint index = 0;
                while (true)
                {
                    SpDevinfoData data = new SpDevinfoData();
                    data.CbSize = (uint)Marshal.SizeOf(typeof(SpDevinfoData));
                    if (!SetupDiEnumDeviceInfo(devices, index++, ref data))
                    {
                        if (Marshal.GetLastWin32Error() != 259)
                            throw new InvalidOperationException("Device enumeration unavailable.");
                        break;
                    }
                    StringBuilder instanceId = new StringBuilder(2048);
                    uint required;
                    if (!SetupDiGetDeviceInstanceIdW(devices, ref data, instanceId, (uint)instanceId.Capacity, out required))
                        continue;
                    string iid = instanceId.ToString();
                    bool isBle = iid.StartsWith("BTHLE\\", StringComparison.OrdinalIgnoreCase);
                    if (!iid.StartsWith("BTHENUM\\", StringComparison.OrdinalIgnoreCase) && !isBle)
                        continue;
                    string name = ReadDeviceString(devices, ref data, SpdrpFriendlyName);
                    if (String.IsNullOrEmpty(name))
                        name = ReadDeviceString(devices, ref data, SpdrpDeviceDesc);
                    if (String.IsNullOrWhiteSpace(name)) continue;
                    name = name.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Trim();
                    byte[] bytes = new byte[16];
                    uint propertyType;
                    Devpropkey key = BatteryKey;
                    int? level = null;
                    if (SetupDiGetDevicePropertyW(devices, ref data, ref key, out propertyType, bytes,
                        (uint)bytes.Length, out required, 0) && propertyType == DevpropTypeByte
                        && required == 1 && bytes[0] <= 100)
                        level = bytes[0];
                    if (!level.HasValue && name.IndexOf("W820NB", StringComparison.OrdinalIgnoreCase) < 0 &&
                        name.IndexOf("GK300", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    Match addressMatch = Regex.Match(iid, @"(?:DEV_|&|BLUETOOTHDEVICE_)([0-9A-F]{12})(?:_|\\|$)", RegexOptions.IgnoreCase);
                    ulong address = 0;
                    bool hasAddress = addressMatch.Success && UInt64.TryParse(addressMatch.Groups[1].Value,
                        NumberStyles.HexNumber, CultureInfo.InvariantCulture, out address);
                    bool? bleConnected = null;
                    if (isBle)
                    {
                        Devpropkey flagsKey = DeviceFlagsKey;
                        if (SetupDiGetDevicePropertyW(devices, ref data, ref flagsKey, out propertyType, bytes,
                            (uint)bytes.Length, out required, 0) && propertyType == 7 && required == 4)
                        {
                            // BDIF_LE_CONNECTED in the Windows SDK bthdef.h.
                            bleConnected = (BitConverter.ToUInt32(bytes, 0) & 0x01000000) != 0;
                        }
                    }
                    result.Add(new PnpBattery { InstanceId = iid, Name = name, Level = level, Address = hasAddress ? (ulong?)address : null, BleConnected = bleConnected });
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(devices);
            }
            return result;
        }

        private static string ReadDeviceString(IntPtr devices, ref SpDevinfoData data, uint property)
        {
            byte[] bytes = new byte[4096];
            uint propertyType;
            uint required;
            if (!SetupDiGetDeviceRegistryPropertyW(devices, ref data, property, out propertyType, bytes, (uint)bytes.Length, out required))
                return String.Empty;
            return Encoding.Unicode.GetString(bytes, 0, (int)Math.Min(required, (uint)bytes.Length)).TrimEnd('\0');
        }

        private static List<KnownDevice> ReadKnownDevices()
        {
            BluetoothSearchParams search = new BluetoothSearchParams();
            search.Size = (uint)Marshal.SizeOf(typeof(BluetoothSearchParams));
            search.ReturnAuthenticated = true;
            search.ReturnRemembered = true;
            search.ReturnConnected = true;
            search.IssueInquiry = false;
            BluetoothDeviceInfo info = new BluetoothDeviceInfo();
            info.Size = (uint)Marshal.SizeOf(typeof(BluetoothDeviceInfo));
            IntPtr find = BluetoothFindFirstDevice(ref search, ref info);
            if (find == IntPtr.Zero)
                return Marshal.GetLastWin32Error() == 259 ? new List<KnownDevice>() : null;
            List<KnownDevice> result = new List<KnownDevice>();
            try
            {
                do
                {
                    result.Add(new KnownDevice { Name = info.Name ?? String.Empty, Address = info.Address, Connected = info.Connected });
                    info.Size = (uint)Marshal.SizeOf(typeof(BluetoothDeviceInfo));
                }
                while (BluetoothFindNextDevice(find, ref info));
                if (Marshal.GetLastWin32Error() != 259)
                    return null;
            }
            finally
            {
                BluetoothFindDeviceClose(find);
            }
            return result;
        }

        private static bool? FindConnection(PnpBattery candidate, List<KnownDevice> known)
        {
            if (candidate.BleConnected.HasValue) return candidate.BleConnected;
            if (known == null)
                return null;
            if (candidate.Address.HasValue)
            {
                foreach (KnownDevice device in known)
                    if (device.Address == candidate.Address.Value)
                        return device.Connected;
                return null;
            }
            KnownDevice match = null;
            string clean = CleanName(candidate.Name);
            foreach (KnownDevice device in known)
            {
                if (!String.Equals(device.Name, clean, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (match != null)
                    return null;
                match = device;
            }
            return match == null ? (bool?)null : match.Connected;
        }

        internal sealed class PnpBattery { internal string InstanceId; internal string Name; internal int? Level; internal ulong? Address; internal bool? BleConnected; }
        internal sealed class KnownDevice { internal string Name; internal ulong Address; internal bool Connected; }

        [StructLayout(LayoutKind.Sequential)]
        private struct Devpropkey { internal Guid Fmtid; internal uint Pid; }

        [StructLayout(LayoutKind.Sequential)]
        private struct SpDevinfoData
        {
            internal uint CbSize;
            internal Guid ClassGuid;
            internal uint DevInst;
            internal UIntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SystemTime
        {
            internal ushort Year, Month, DayOfWeek, Day, Hour, Minute, Second, Milliseconds;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct BluetoothDeviceInfo
        {
            internal uint Size;
            internal ulong Address;
            internal uint ClassOfDevice;
            [MarshalAs(UnmanagedType.Bool)] internal bool Connected;
            [MarshalAs(UnmanagedType.Bool)] internal bool Remembered;
            [MarshalAs(UnmanagedType.Bool)] internal bool Authenticated;
            internal SystemTime LastSeen;
            internal SystemTime LastUsed;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)] internal string Name;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BluetoothSearchParams
        {
            internal uint Size;
            [MarshalAs(UnmanagedType.Bool)] internal bool ReturnAuthenticated;
            [MarshalAs(UnmanagedType.Bool)] internal bool ReturnRemembered;
            [MarshalAs(UnmanagedType.Bool)] internal bool ReturnUnknown;
            [MarshalAs(UnmanagedType.Bool)] internal bool ReturnConnected;
            [MarshalAs(UnmanagedType.Bool)] internal bool IssueInquiry;
            internal byte TimeoutMultiplier;
            internal IntPtr Radio;
        }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevsW(IntPtr classGuid, string enumerator, IntPtr parent, int flags);
        [DllImport("setupapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetupDiEnumDeviceInfo(IntPtr devices, uint index, ref SpDevinfoData data);
        [DllImport("setupapi.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr devices);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetupDiGetDeviceInstanceIdW(IntPtr devices, ref SpDevinfoData data, StringBuilder id, uint size, out uint required);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetupDiGetDeviceRegistryPropertyW(IntPtr devices, ref SpDevinfoData data, uint property, out uint propertyType, byte[] buffer, uint size, out uint required);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetupDiGetDevicePropertyW(IntPtr devices, ref SpDevinfoData data, ref Devpropkey key, out uint propertyType, byte[] buffer, uint size, out uint required, uint flags);
        [DllImport("bthprops.cpl", SetLastError = true)]
        private static extern IntPtr BluetoothFindFirstDevice(ref BluetoothSearchParams search, ref BluetoothDeviceInfo info);
        [DllImport("bthprops.cpl", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BluetoothFindNextDevice(IntPtr find, ref BluetoothDeviceInfo info);
        [DllImport("bthprops.cpl", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BluetoothFindDeviceClose(IntPtr find);
    }
}

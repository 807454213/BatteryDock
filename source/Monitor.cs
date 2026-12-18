using System;
using System.Collections.Generic;
using System.Linq;

namespace BatteryDock
{
    public sealed class DeviceChoice
    {
        public string Key;
        public string Name;
    }

    // Keep choices separate from readings so an offline device stays selectable.
    internal sealed class Snapshot
    {
        internal readonly List<BatteryReading> Available = new List<BatteryReading>();
        internal readonly DateTime Time = DateTime.Now;
        internal bool Failed;

        internal BatteryReading[] Selected(DeviceChoice[] choices)
        {
            return choices.Select(choice => Available.FirstOrDefault(item => item.DeviceKey == choice.Key)
                ?? new BatteryReading {
                    DeviceKey = choice.Key, DeviceName = choice.Name, ObservedAt = Time,
                    Message = Failed ? "暂时无法读取设备" : "未找到设备，请检查蓝牙连接"
                }).ToArray();
        }
    }

    internal sealed class MonitorState
    {
        internal const int MaxDevices = 6;
        internal static readonly int[] Intervals = { 30, 60, 300 };
        internal static readonly int[] Thresholds = { 0, 10, 20, 30, 40 };
        private readonly Dictionary<string, DateTime> warnings = new Dictionary<string, DateTime>();

        internal static DeviceChoice[] Defaults()
        {
            return new DeviceChoice[] {
                new DeviceChoice { Key = "W820NB", Name = "W820NB" },
                new DeviceChoice { Key = "GK300", Name = "GK300/93" }
            };
        }

        internal static string Label(BatteryReading reading)
        {
            if (reading.DeviceKey == "W820NB") return "W820NB";
            if (reading.DeviceKey == "GK300") return "GK300/93";
            return reading.DeviceName;
        }

        internal static bool IsLow(int level, int warningPercent)
        {
            // Disabling pop-ups keeps the standard low-battery color.
            return level <= (warningPercent == 0 ? 20 : warningPercent);
        }

        internal static string Status(BatteryReading item)
        {
            if (item.Connected == false) return "未连接";
            if (item.Connected == null) return item.Level.HasValue ? "上次记录" : "状态未知";
            return item.Level.HasValue ? item.Level.Value + "%" : "暂无电量";
        }

        internal static int? Lowest(BatteryReading[] items)
        {
            return items.Where(item => item.Connected == true).Min(item => item.Level);
        }

        internal static string TrayText(BatteryReading[] items)
        {
            string summary = "电量坞";
            for (int i = 0; i < items.Length; i++)
            {
                string name = Label(items[i]);
                if (name.Length > 14) name = name.Substring(0, Char.IsHighSurrogate(name[11]) ? 11 : 12) + "…";
                string part = " · " + name + " " + Status(items[i]);
                if (summary.Length + part.Length > (i == items.Length - 1 ? 63 : 55))
                    return summary + " 另" + (items.Length - i) + "台";
                summary += part;
            }
            return summary;
        }

        internal string[] Warnings(BatteryReading[] items, int threshold, DateTime nowUtc)
        {
            List<string> result = new List<string>();
            if (threshold == 0) return result.ToArray();
            foreach (BatteryReading item in items)
            {
                if (item.Connected != true || !item.Level.HasValue) continue;
                if (item.Level.Value > threshold) { warnings.Remove(item.DeviceKey); continue; }
                DateTime last;
                if (warnings.TryGetValue(item.DeviceKey, out last) && nowUtc >= last &&
                    nowUtc - last < TimeSpan.FromMinutes(30)) continue;
                result.Add(Label(item) + " " + item.Level.Value + "%");
                warnings[item.DeviceKey] = nowUtc;
            }
            return result.ToArray();
        }
    }
}

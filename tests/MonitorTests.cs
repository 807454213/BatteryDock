using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using BatteryDock;

internal class MonitorTests
{
    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine("PASS " + name);
    }

    private static void TestSettings(string path)
    {
        File.WriteAllText(path, "{\"NightMode\":true,\"Visible\":false,\"X\":42}");
        WidgetSettings s = WidgetSettings.Load(path);
        Check(s.CheckUpdates && s.NightMode && !s.Visible && s.X == 42 && s.Devices.Length == 2 &&
            s.IntervalSeconds == 60 && s.WarningPercent == 20, "v0.6 migration");
        s.CheckUpdates = false;
        s.IntervalSeconds = 300;
        s.WarningPercent = 0;
        s.Devices = new[] { new DeviceChoice { Key = "extra", Name = "Office" } };
        Check(s.Save(path), "atomic replacement");
        WidgetSettings saved = WidgetSettings.Load(path);
        Check(!saved.CheckUpdates && saved.IntervalSeconds == 300 && saved.WarningPercent == 0 && saved.Devices.Single().Key == "extra",
            "save and reload settings");
        File.WriteAllText(path, "{\"Devices\":[null,{}],\"WarningPercent\":-1,\"IntervalSeconds\":0}");
        saved = WidgetSettings.Load(path);
        Check(saved.Devices.Length == 2 && saved.IntervalSeconds == 60 && saved.WarningPercent == 20, "invalid values");
        File.WriteAllText(path, "{broken");
        Check(WidgetSettings.Load(path).Devices.Length == 2, "corrupt preferences");
    }

    private static void Main()
    {
        UpdateTests.Run();
        string temp = Path.GetTempFileName();
        try { TestSettings(temp); }
        finally { File.Delete(temp); }

        var nodes = new List<BatteryReader.PnpBattery> {
            new BatteryReader.PnpBattery { Name = "W820NB", Address = 1 },
            new BatteryReader.PnpBattery { Name = "W820NB Hands-Free AG", Address = 1, Level = 5 },
            new BatteryReader.PnpBattery { Name = "GK300-BT1", Address = 2, Level = 80, BleConnected = true },
            new BatteryReader.PnpBattery { Name = "Mouse", Address = 3, Level = 0, BleConnected = true },
            new BatteryReader.PnpBattery { Name = "Mouse", Address = 4, Level = 100, BleConnected = false },
            new BatteryReader.PnpBattery { Name = "Suspended", Address = 5, Level = 3 }
        };
        var known = new List<BatteryReader.KnownDevice> {
            new BatteryReader.KnownDevice { Address = 1, Connected = false },
            new BatteryReader.KnownDevice { Address = 2, Connected = false }
        };
        Snapshot scan = BatteryReader.Collect(nodes, known);
        var defaults = scan.Selected(MonitorState.Defaults());
        Check(defaults[0].Connected == false && !defaults[0].Level.HasValue, "hide stale level when disconnected");
        Check(defaults[1].Connected == true && defaults[1].Level == 80, "BLE flags take priority");
        Check(MonitorState.Lowest(defaults) == 80, "tray minimum ignores offline devices");
        Check(scan.Available.Count == 5 && scan.Available.Select(r => r.DeviceKey).Distinct().Count() == 5,
            "merge profiles and distinguish duplicate names");
        var all = scan.Available.ToArray();
        Check(MonitorState.Lowest(all) == 0, "zero is a valid reading");
        Check(MonitorState.Lowest(new BatteryReading[0]) == null, "no devices online");
        known[0].Connected = true;
        Check(BatteryReader.Collect(nodes, known).Selected(MonitorState.Defaults())[0].Level == 5,
            "reconnect chooses the battery profile");
        var device = scan.Available.First(r => r.DeviceName == "Mouse" && r.Connected == true);
        var missing = new Snapshot().Selected(new[] { new DeviceChoice { Key = device.DeviceKey, Name = "Mouse" } });
        Check(missing[0].Level == null && missing[0].Connected == null, "absent selected device retains slot only");
        Check(MonitorState.IsLow(30, 30) && !MonitorState.IsLow(31, 30) &&
            MonitorState.IsLow(20, 0), "warning color tracks threshold and remains when muted");
        nodes.Add(new BatteryReader.PnpBattery { Name = "Mouse LE", BleConnected = false, Level = 70, Address = 3 });
        var dual = BatteryReader.Collect(nodes, known).Available.Where(r => r.DeviceName.StartsWith("Mouse")).ToArray();
        Check(dual.Length == 2 && dual.Single(r => r.Connected == true).Level == 0, "prefer active profile of dual-mode device");
        var state = new MonitorState();
        var now = DateTime.UtcNow;
        Check(state.Warnings(all, 0, now).Length == 0, "notifications disabled");
        Check(state.Warnings(all, 20, now).Length == 1, "ignore unknown connections and offline readings");
        Check(state.Warnings(all, 20, now.AddMinutes(29)).Length == 0, "suppress repeat");
        Check(state.Warnings(all, 20, now.AddMinutes(30)).Length == 1, "cooldown expires");
        device.Level = 55;
        state.Warnings(all, 30, now.AddMinutes(31));
        device.Level = 30;
        Check(state.Warnings(all, 30, now.AddMinutes(32)).Length == 1, "recharge resets warning and threshold inclusive");
        foreach (var item in all) item.DeviceName = new string('A', 300);
        Check(MonitorState.TrayText(all).Length <= 63, "long tray text stays within Windows limit");
    }
}

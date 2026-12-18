using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace BatteryDock
{
    public sealed class WidgetSettings
    {
        public bool Visible = true;
        public bool TopMost;
        public bool NightMode;
        public bool CheckUpdates = true;
        public int? X;
        public int? Y;
        public int IntervalSeconds = 60;
        public int WarningPercent = 20;
        public DeviceChoice[] Devices = MonitorState.Defaults();
        internal void Normalize()
        {
            if (!MonitorState.Intervals.Contains(IntervalSeconds)) IntervalSeconds = 60;
            if (!MonitorState.Thresholds.Contains(WarningPercent)) WarningPercent = 20;
            if (Devices != null)
                Devices = Devices.Where(d => d != null && !String.IsNullOrWhiteSpace(d.Key) &&
                    !String.IsNullOrWhiteSpace(d.Name)).GroupBy(d => d.Key).Select(group => group.First())
                    .Take(MonitorState.MaxDevices).ToArray();
            if (Devices == null || Devices.Length == 0) Devices = MonitorState.Defaults();
        }
        private static string FilePath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BatteryDock", "widget.json"); }
        }
        public static WidgetSettings Load()
        {
            return Load(FilePath);
        }
        internal static WidgetSettings Load(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    WidgetSettings saved = new JavaScriptSerializer().Deserialize<WidgetSettings>(File.ReadAllText(path)) ?? new WidgetSettings();
                    saved.Normalize();
                    return saved;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            catch (FormatException) { }
            catch (OverflowException) { }
            catch (InvalidOperationException) { }
            return new WidgetSettings();
        }
        internal bool Save()
        {
            return Save(FilePath);
        }
        internal bool Save(string path)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(temp, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}

using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace BatteryDock
{
    public sealed class WidgetSettings
    {
        public bool Visible = true;
        public bool TopMost;
        public bool NightMode;
        public int? X;
        public int? Y;
        private static string FilePath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BatteryDock", "widget.json"); }
        }
        public static WidgetSettings Load()
        {
            try
            {
                if (File.Exists(FilePath)) return new JavaScriptSerializer().Deserialize<WidgetSettings>(File.ReadAllText(FilePath)) ?? new WidgetSettings();
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            return new WidgetSettings();
        }
        internal void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}

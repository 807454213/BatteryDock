using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace BatteryDock
{
    public static class StartupManager
    {
        private const string ShortcutName = "电量坞.lnk";
        private const string ApprovalKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";
        public static string ShortcutPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), ShortcutName); }
        }
        private static string ExecutablePath
        {
            get { return typeof(StartupManager).Assembly.Location; }
        }

        public static bool IsEnabled()
        {
            return File.Exists(ShortcutPath) && !IsDisabledByWindows() && MatchesShortcut(false);
        }

        private static bool MatchesShortcut(bool allowMoved)
        {
            object shell = null, shortcut = null;
            try
            {
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
                shortcut = ((dynamic)shell).CreateShortcut(ShortcutPath);
                string target = ((dynamic)shortcut).TargetPath;
                string arguments = ((dynamic)shortcut).Arguments;
                if (String.IsNullOrEmpty(target) || !String.Equals(arguments.Trim(), "--background", StringComparison.OrdinalIgnoreCase))
                    return false;
                if (String.Equals(Path.GetFullPath(target), Path.GetFullPath(ExecutablePath), StringComparison.OrdinalIgnoreCase))
                    return true;
                return allowMoved && String.Equals(Path.GetFileName(target), "电量坞.exe", StringComparison.OrdinalIgnoreCase)
                    && ((dynamic)shortcut).Description == "电量坞 · 无线设备电量监测";
            }
            finally
            {
                Release(shortcut);
                Release(shell);
            }
        }

        public static bool IsDisabledByWindows()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(ApprovalKey))
            {
                byte[] state = key == null ? null : key.GetValue(ShortcutName) as byte[];
                return state != null && state.Length > 0 && (state[0] == 3 || state[0] == 7);
            }
        }

        public static void SetEnabled(bool enabled)
        {
            if (File.Exists(ShortcutPath) && !MatchesShortcut(enabled))
                throw new InvalidOperationException("启动文件夹中已有其他同名快捷方式，已保留原文件。");
            if (!enabled)
            {
                if (File.Exists(ShortcutPath)) File.Delete(ShortcutPath);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(ShortcutPath));
            object shell = null, shortcut = null;
            try
            {
                shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
                shortcut = ((dynamic)shell).CreateShortcut(ShortcutPath);
                ((dynamic)shortcut).TargetPath = ExecutablePath;
                ((dynamic)shortcut).Arguments = "--background";
                ((dynamic)shortcut).WorkingDirectory = Path.GetDirectoryName(ExecutablePath);
                ((dynamic)shortcut).Description = "电量坞 · 无线设备电量监测";
                ((dynamic)shortcut).IconLocation = ExecutablePath + ",0";
                ((dynamic)shortcut).Save();
            }
            finally
            {
                Release(shortcut);
                Release(shell);
            }
            // Only an explicit user action may override Windows' disabled state.
            if (IsDisabledByWindows())
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(ApprovalKey, true))
                    if (key != null) key.DeleteValue(ShortcutName, false);
            }
        }

        private static void Release(object value)
        {
            if (value != null && Marshal.IsComObject(value)) Marshal.FinalReleaseComObject(value);
        }
    }
}

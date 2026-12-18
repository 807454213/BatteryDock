using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;

namespace BatteryDock
{
    internal static class UpdateInstaller
    {
        private static string Executable { get { return Assembly.GetExecutingAssembly().Location; } }
        private static string EventName(string id) { return @"Local\BatteryDock.Ready." + id; }
        private static string Backup(string id) { return Executable + "." + id + ".bak"; }

        internal static void Install(byte[] program, Version version, bool background)
        {
            string id = Guid.NewGuid().ToString("N");
            string temp = Executable + "." + id + ".tmp";
            string backup = Backup(id);
            using (var ready = new EventWaitHandle(false, EventResetMode.ManualReset, EventName(id)))
            {
                try
                {
                    using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        file.Write(program, 0, program.Length);
                    Version actual = AssemblyName.GetAssemblyName(temp).Version;
                    if (version <= GitHubUpdates.Current || actual.ToString(3) != version.ToString(3) ||
                        FileVersionInfo.GetVersionInfo(temp).ProductName != "电量坞")
                        throw new InvalidDataException("程序名称或版本与发布信息不一致。");
                    string previousHash;
                    using (var file = File.OpenRead(Executable)) previousHash = GitHubUpdates.Sha256(file);
                    File.Replace(temp, Executable, backup);
                    try
                    {
                        string args = "--updated " + id + " " + Process.GetCurrentProcess().Id + " " + previousHash;
                        if (background) args += " --background";
                        var start = new ProcessStartInfo(Executable, args) {
                            UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(Executable)
                        };
                        using (Process child = Process.Start(start))
                        {
                            for (int i = 0; i < 150 && !child.HasExited; i++)
                                if (ready.WaitOne(100) && !child.HasExited) return;
                            if (!child.HasExited) { child.Kill(); child.WaitForExit(3000); }
                            throw new IOException("新版未能正常启动。");
                        }
                    }
                    catch
                    {
                        // The running image is still mapped at the backup path. Windows
                        // allows renaming it, but not using it as a ReplaceFile source.
                        File.Move(Executable, temp);
                        try { File.Move(backup, Executable); }
                        catch
                        {
                            File.Move(temp, Executable);
                            throw new IOException("无法恢复原版本，备份保留在 " + backup);
                        }
                        throw new IOException("新版启动失败，已恢复原版本。");
                    }
                }
                finally
                {
                    try { if (File.Exists(temp)) File.Delete(temp); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        // Keep the old process and its single-instance handle alive until the new
        // window has entered its message loop. Only clean up our own verified backup.
        internal static Action GetHandoff(string[] args)
        {
            Guid guid;
            int pid;
            if (args.Length < 4 || args[0] != "--updated" || !Guid.TryParseExact(args[1], "N", out guid) ||
                !Int32.TryParse(args[2], out pid) || pid <= 0 || pid == Process.GetCurrentProcess().Id) return null;
            try
            {
                string id = guid.ToString("N");
                string backup = Backup(id);
                if (!File.Exists(backup)) return null;
                using (var file = File.OpenRead(backup))
                    if (GitHubUpdates.Sha256(file) != args[3]) return null;
                var parent = Process.GetProcessById(pid);
                var ready = EventWaitHandle.OpenExisting(EventName(id));
                return delegate
                {
                    using (ready) ready.Set();
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        using (parent)
                        {
                            try
                            {
                                if (!parent.WaitForExit(30000)) return;
                                using (var file = File.OpenRead(backup))
                                    if (GitHubUpdates.Sha256(file) != args[3]) return;
                                File.Delete(backup);
                            }
                            catch (IOException) { }
                            catch (UnauthorizedAccessException) { }
                            catch (InvalidOperationException) { }
                        }
                    });
                };
            }
            catch (Exception) { return null; }
        }
    }
}

using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using BatteryDock;

internal static class UpdateTests
{
    private const string Digest = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private static string Release(string version)
    {
        return "{\"tag_name\":\"v" + version + "\",\"draft\":false,\"prerelease\":false,\"assets\":[{" +
            "\"name\":\"BatteryDock-v" + version + "-win.zip\",\"size\":1234,\"digest\":\"sha256:" + Digest + "\"}]}";
    }

    private static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        Console.WriteLine("PASS " + label);
    }

    private static void Reject(Action operation, string label)
    {
        try { operation(); }
        catch (InvalidDataException) { Check(true, label); return; }
        throw new Exception(label);
    }

    internal static void Run()
    {
        var current = new Version(0, 9, 0);
        var newer = Release("0.10.0");
        var release = GitHubUpdates.Parse(newer, current);
        Check(release.Version == new Version(0, 10, 0) &&
            release.ZipUrl == GitHubUpdates.Releases + "/download/v0.10.0/BatteryDock-v0.10.0-win.zip",
            "numeric version comparison and repository-bound URL");
        Check(GitHubUpdates.Parse(Release("0.9.0"), current) == null &&
            GitHubUpdates.Parse(Release("0.8.9"), current) == null, "never offer same version or downgrade");
        Check(GitHubUpdates.Parse(newer.Replace("false", "true"), current) == null, "ignore draft releases");
        Check(GitHubUpdates.Parse(newer.Replace("prerelease\":false", "prerelease\":true"), current) == null,
            "ignore preview releases");
        Reject(() => GitHubUpdates.Parse(Release("0.10.0/other"), current), "reject invalid release tag");
        Reject(() => GitHubUpdates.Parse(newer.Replace("-win.zip", "-src.zip"), current), "reject unrelated assets");
        Reject(() => GitHubUpdates.Parse(newer.Replace(Digest, ""), current), "require SHA-256");
        Reject(() => GitHubUpdates.Parse(newer.Replace("1234", "67108864"), current), "bound package size");
        Check(GitHubUpdates.Trusted(new Uri("https://release-assets.githubusercontent.com/path")) &&
            !GitHubUpdates.Trusted(new Uri("http://github.com/")) &&
            !GitHubUpdates.Trusted(new Uri("https://github.com.example.com/")) &&
            !GitHubUpdates.Trusted(new Uri("https://github.com:8000/")), "validate redirect scheme, host and port");
        using (var data = new MemoryStream())
        {
            using (var archive = new ZipArchive(data, ZipArchiveMode.Create, true))
            {
                archive.CreateEntry("../unrelated");
                using (var entry = archive.CreateEntry("电量坞.exe").Open()) entry.WriteByte(42);
            }
            data.Position = 0;
            release.Size = (int)data.Length;
            release.Hash = GitHubUpdates.Sha256(data);
            byte[] bytes = data.ToArray();
            Check(GitHubUpdates.Unpack(release, bytes)[0] == 42, "only read exact program entry");
            bytes[10] ^= 1;
            Reject(() => GitHubUpdates.Unpack(release, bytes), "reject tampered download before unpacking");
        }
    }
}

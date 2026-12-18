using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace BatteryDock
{
    internal sealed class ReleaseInfo
    {
        internal Version Version;
        internal string Notes, ZipUrl, Hash;
        internal int Size;
    }

    internal static class GitHubUpdates
    {
        internal const string Releases = "https://github.com/807454213/BatteryDock/releases";
        private const string LatestApi = "https://api.github.com/repos/807454213/BatteryDock/releases/latest";
        private const int MaxBytes = 32 * 1024 * 1024;
        internal static readonly Version Current = new Version(Assembly.GetExecutingAssembly().GetName().Version.ToString(3));

        private sealed class ReleaseJson
        {
            public string tag_name { get; set; }
            public string body { get; set; }
            public bool draft { get; set; }
            public bool prerelease { get; set; }
            public AssetJson[] assets { get; set; }
        }

        private sealed class AssetJson
        {
            public string name { get; set; }
            public string digest { get; set; }
            public int size { get; set; }
        }

        internal static ReleaseInfo Parse(string json, Version current)
        {
            var release = new JavaScriptSerializer().Deserialize<ReleaseJson>(json);
            Version version;
            if (release == null || String.IsNullOrEmpty(release.tag_name) ||
                !Regex.IsMatch(release.tag_name, @"\Av[0-9]+\.[0-9]+\.[0-9]+\z") ||
                !Version.TryParse(release.tag_name.Substring(1), out version))
                throw new InvalidDataException("无法识别发布版本。");
            if (release.draft || release.prerelease || version <= current) return null;
            string name = "BatteryDock-" + release.tag_name + "-win.zip";
            var asset = release.assets == null ? null : release.assets.SingleOrDefault(a => a != null && a.name == name);
            if (asset == null || asset.size < 1 || asset.size > MaxBytes ||
                !Regex.IsMatch(asset.digest ?? "", @"\Asha256:[0-9a-fA-F]{64}\z"))
                throw new InvalidDataException("新版安装包或校验信息尚未就绪，请稍后重试。");
            return new ReleaseInfo {
                Version = version, Notes = (release.body ?? "").Replace("**", "").Trim(),
                ZipUrl = Releases + "/download/" + release.tag_name + "/" + name,
                Hash = asset.digest.Substring(7), Size = asset.size
            };
        }

        internal static ReleaseInfo Check()
        {
            byte[] data = Fetch(LatestApi, 1024 * 1024, CancellationToken.None, null);
            return Parse(Encoding.UTF8.GetString(data), Current);
        }

        internal static bool Trusted(Uri uri)
        {
            return uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
                (uri.Host == "api.github.com" || uri.Host == "github.com" ||
                 uri.Host == "release-assets.githubusercontent.com" || uri.Host == "objects.githubusercontent.com");
        }

        private static byte[] Fetch(string url, int limit, CancellationToken token, IProgress<int> progress)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            Uri uri = new Uri(url);
            for (int hop = 0; hop < 5 && Trusted(uri); hop++)
            {
                token.ThrowIfCancellationRequested();
                var request = (HttpWebRequest)WebRequest.Create(uri);
                request.UserAgent = "BatteryDock/" + Current;
                request.Accept = progress == null ? "application/vnd.github+json" : "application/octet-stream";
                request.Timeout = request.ReadWriteTimeout = 15000;
                request.AllowAutoRedirect = false;
                request.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
                using (token.Register(request.Abort))
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    if ((int)response.StatusCode >= 300 && (int)response.StatusCode < 400)
                    {
                        uri = new Uri(uri, response.Headers["Location"]);
                        continue;
                    }
                    if (response.StatusCode != HttpStatusCode.OK || response.ContentLength > limit)
                        throw new InvalidDataException("GitHub 返回的数据不符合预期。");
                    using (Stream input = response.GetResponseStream())
                    using (var output = new MemoryStream())
                    {
                        CopyLimited(input, output, limit, token, progress);
                        return output.ToArray();
                    }
                }
            }
            throw new InvalidDataException("下载地址验证失败。");
        }

        private static void CopyLimited(Stream input, Stream output, long limit, CancellationToken token, IProgress<int> progress)
        {
            byte[] buffer = new byte[32768];
            int count;
            while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                token.ThrowIfCancellationRequested();
                if (output.Position + count > limit) throw new InvalidDataException("安装包超过预期大小。");
                output.Write(buffer, 0, count);
                if (progress != null) progress.Report((int)(output.Position * 100 / limit));
            }
        }

        internal static string Sha256(Stream input)
        {
            using (SHA256 hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(input)).Replace("-", "");
        }

        internal static byte[] Download(ReleaseInfo release, CancellationToken token, IProgress<int> progress)
        {
            byte[] zip = Fetch(release.ZipUrl, release.Size, token, progress);
            token.ThrowIfCancellationRequested();
            return Unpack(release, zip);
        }

        internal static byte[] Unpack(ReleaseInfo release, byte[] zip)
        {
            if (zip.Length != release.Size || !String.Equals(Sha256(new MemoryStream(zip)), release.Hash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("安装包 SHA-256 校验失败，已停止更新。");
            using (var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read))
            {
                // Never extract archive paths or replace adjacent user files.
                var entry = archive.Entries.SingleOrDefault(item => item.FullName == "电量坞.exe");
                if (entry == null || entry.Length < 1 || entry.Length > MaxBytes)
                    throw new InvalidDataException("安装包缺少有效的电量坞程序。");
                using (Stream input = entry.Open())
                using (var output = new MemoryStream())
                {
                    CopyLimited(input, output, entry.Length, CancellationToken.None, null);
                    if (output.Length != entry.Length) throw new InvalidDataException("安装包不完整。");
                    return output.ToArray();
                }
            }
        }
    }
}

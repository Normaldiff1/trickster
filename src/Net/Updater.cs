using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Trickster
{

    // ---------------------------------------------------------------- сеть

    internal static class Updater
    {
        public const string VersionUrl =
            "https://raw.githubusercontent.com/Flowseal/zapret-discord-youtube/main/.service/version.txt";
        public const string ApiLatest =
            "https://api.github.com/repos/Flowseal/zapret-discord-youtube/releases/latest";
        public const string DownloadTemplate =
            "https://github.com/Flowseal/zapret-discord-youtube/releases/download/{0}/zapret-discord-youtube-{0}.zip";
        public const string ReleasePage =
            "https://github.com/Flowseal/zapret-discord-youtube/releases/tag/{0}";

        public static string HttpGet(string url, int timeoutMs)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.UserAgent = "Trickster/" + Program.AppVersion;
            req.Accept = url.IndexOf("api.github.com", StringComparison.OrdinalIgnoreCase) >= 0
                ? "application/vnd.github+json"
                : "*/*";
            try
            {
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    return sr.ReadToEnd();
                }
            }
            catch (WebException ex)
            {
                // статус важнее текста: 403 (лимит API) и 404 не должны выглядеть одинаково
                throw new WebException(Describe(ex), ex, ex.Status, ex.Response);
            }
        }

        /// <summary>Человеческая причина сетевой ошибки: код ответа и подсказка.</summary>
        private static string Describe(WebException ex)
        {
            HttpWebResponse resp = ex.Response as HttpWebResponse;
            if (resp == null) return ex.Message;
            int code = (int)resp.StatusCode;
            string hint = code == 403 ? " (возможно, исчерпан лимит GitHub API — 60 запросов в час)"
                : code == 404 ? " (не найдено: файла или релиза нет)"
                : code == 0 ? "" : "";
            return "HTTP " + code + " " + resp.StatusDescription + hint;
        }

        /// <summary>Текст последней версии из репозитория (лёгкий endpoint, как в самом пакете).</summary>
        public static string LatestVersion()
        {
            string raw = HttpGet(VersionUrl, 8000).Trim();
            Match m = Regex.Match(raw, @"\d+(\.\d+)+");
            if (!m.Success) throw new InvalidOperationException("не удалось разобрать версию: " + raw);
            return m.Value;
        }

        public const string AppApi = "https://api.github.com/repos/Normaldiff1/trickster/releases/latest";
        public const string AppReleasesPage = "https://github.com/Normaldiff1/trickster/releases";

        public class AppRelease
        {
            public string Version;
            public string AssetName;
            public string AssetUrl;
            /// <summary>SHA-256 из поля digest выбранного asset (GitHub отдаёт «sha256:…»).</summary>
            public string DigestSha;
            /// <summary>Тело релиза: там исторически лежит блок «## SHA256».</summary>
            public string Body;
        }

        /// <summary>
        /// Последний релиз самой программы. Разбор структурный (JavaScriptSerializer), а не regex:
        /// digest должен относиться именно к выбранному exe, а не к первому попавшемуся asset.
        /// </summary>
        public static AppRelease GetAppRelease()
        {
            AppRelease r = new AppRelease();
            string raw = HttpGet(AppApi, 10000);

            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = 8 * 1024 * 1024;
            Dictionary<string, object> root = js.Deserialize<Dictionary<string, object>>(raw);
            if (root == null) throw new InvalidOperationException("GitHub вернул пустой ответ");

            object tagObj;
            if (root.TryGetValue("tag_name", out tagObj) && tagObj != null)
                r.Version = tagObj.ToString().TrimStart('v', 'V');

            object bodyObj;
            if (root.TryGetValue("body", out bodyObj) && bodyObj != null)
                r.Body = bodyObj.ToString();

            object assetsObj;
            if (root.TryGetValue("assets", out assetsObj) && assetsObj is object[])
            {
                foreach (object a in (object[])assetsObj)
                {
                    Dictionary<string, object> asset = a as Dictionary<string, object>;
                    if (asset == null) continue;
                    object nameObj;
                    if (!asset.TryGetValue("name", out nameObj) || nameObj == null) continue;
                    string name = nameObj.ToString();
                    // только сам файл программы: установщик или вспомогательный exe в assets
                    // не должны подменить Trickster.exe (у него совпадающий SHA тоже окажется «валидным»)
                    if (!string.Equals(name, "Trickster.exe", StringComparison.OrdinalIgnoreCase)) continue;

                    r.AssetName = name;
                    object urlObj;
                    if (asset.TryGetValue("browser_download_url", out urlObj) && urlObj != null)
                        r.AssetUrl = urlObj.ToString();
                    object digestObj;
                    if (asset.TryGetValue("digest", out digestObj) && digestObj != null)
                    {
                        string d = digestObj.ToString();
                        int colon = d.IndexOf(':');
                        if (colon > 0) d = d.Substring(colon + 1);
                        if (IsSha256Hex(d)) r.DigestSha = d.ToUpperInvariant();
                    }
                    break;   // первый exe — тот самый asset
                }
            }
            return r;
        }

        /// <summary>Ровно 64 шестнадцатеричных символа.</summary>
        public static bool IsSha256Hex(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length != 64) return false;
            foreach (char c in s) if (!Uri.IsHexDigit(c)) return false;
            return true;
        }

        public class ReleaseInfo
        {
            public string Version;
            public string Changelog;
            public string AssetUrl;
            public string AssetName;
        }

        /// <summary>Полная информация о релизе через GitHub API (может не сработать — тогда fallback).</summary>
        public static ReleaseInfo GetRelease(string version)
        {
            ReleaseInfo info = new ReleaseInfo();
            info.Version = version;

            try
            {
                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = 4 * 1024 * 1024;
                Dictionary<string, object> root =
                    js.Deserialize<Dictionary<string, object>>(HttpGet(ApiLatest, 10000));

                object tagObj;
                if (root.TryGetValue("tag_name", out tagObj) && tagObj != null)
                {
                    string tag = tagObj.ToString().TrimStart('v', 'V');
                    if (tag.Length > 0) info.Version = tag;
                }
                object bodyObj;
                if (root.TryGetValue("body", out bodyObj) && bodyObj != null) info.Changelog = bodyObj.ToString();

                object assetsObj;
                if (root.TryGetValue("assets", out assetsObj) && assetsObj is object[])
                {
                    foreach (object a in (object[])assetsObj)
                    {
                        Dictionary<string, object> asset = a as Dictionary<string, object>;
                        if (asset == null) continue;
                        object nameObj, urlObj;
                        if (!asset.TryGetValue("name", out nameObj) || nameObj == null) continue;
                        string name = nameObj.ToString();
                        if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
                        info.AssetName = name;
                        if (asset.TryGetValue("browser_download_url", out urlObj) && urlObj != null)
                            info.AssetUrl = urlObj.ToString();
                        break;
                    }
                }
            }
            catch (Exception)
            {
                info.Changelog = null;
                info.AssetUrl = null;
            }

            if (string.IsNullOrEmpty(info.AssetUrl))
            {
                info.AssetName = "zapret-discord-youtube-" + info.Version + ".zip";
                info.AssetUrl = string.Format(DownloadTemplate, info.Version);
            }
            return info;
        }

        /// <summary>-1 / 0 / 1</summary>
        public static int Compare(string a, string b)
        {
            int[] pa = Split(a), pb = Split(b);
            int n = Math.Max(pa.Length, pb.Length);
            for (int i = 0; i < n; i++)
            {
                int x = i < pa.Length ? pa[i] : 0;
                int y = i < pb.Length ? pb[i] : 0;
                if (x != y) return x < y ? -1 : 1;
            }
            return 0;
        }

        private static int[] Split(string v)
        {
            List<int> parts = new List<int>();
            foreach (string p in Regex.Split(v.Trim().TrimStart('v', 'V'), @"[^\d]+"))
            {
                int n;
                if (int.TryParse(p, out n)) parts.Add(n);
            }
            return parts.ToArray();
        }

        public static void DownloadTo(string url, string path, Action<long, long> progress)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Timeout = 30000;
            req.ReadWriteTimeout = 30000;
            req.UserAgent = "Trickster/2.1";
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream s = resp.GetResponseStream())
            using (FileStream fs = File.Create(path))
            {
                long total = resp.ContentLength;
                byte[] buf = new byte[81920];
                long done = 0;
                int read;
                while ((read = s.Read(buf, 0, buf.Length)) > 0)
                {
                    fs.Write(buf, 0, read);
                    done += read;
                    if (progress != null) progress(done, total);
                }
                if (total > 0 && done != total) throw new IOException("файл скачан не полностью");
            }
        }
    }
}


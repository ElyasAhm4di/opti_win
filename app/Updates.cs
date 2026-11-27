using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading.Tasks;
using OptiWin.Core;

namespace OptiWin
{
    internal sealed class Release
    {
        public string Version;
        public string Url;
    }

    /// <summary>
    /// Asks GitHub, once per start, for the number of the latest version. Nothing about the PC is
    /// sent; when the answer does not come within a few seconds, nothing is said.
    /// </summary>
    internal static class Updates
    {
        private const string Latest = "https://api.github.com/repos/ElyasAhm4di/opti_win/releases/latest";

        public static async Task<Release> NewerAsync()
        {
            try
            {
                Task<string> fetch = Task.Run(() => Fetch());
                if (await Task.WhenAny(fetch, Task.Delay(8000)) != fetch) return null;
                return Newer(fetch.Result, Assembly.GetExecutingAssembly().GetName().Version);
            }
            catch (Exception) { return null; }
        }

        /// <summary>The release described by GitHub's answer, when it is newer than this copy.</summary>
        public static Release Newer(string answer, Version mine)
        {
            var release = Json.ParseObject(answer);
            string tag = Json.Str(release, "tag_name") ?? "";
            Version latest;
            if (!System.Version.TryParse(tag.TrimStart('v', 'V'), out latest)) return null;
            if (Three(latest) <= Three(mine)) return null;
            return new Release { Version = Three(latest).ToString(), Url = Json.Str(release, "html_url") ?? "https://github.com/ElyasAhm4di/opti_win/releases/latest" };
        }

        private static Version Three(Version v) { return new Version(v.Major, v.Minor, Math.Max(0, v.Build)); }

        private static string Fetch()
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(Latest);
            request.UserAgent = "OptiWin";
            request.Accept = "application/vnd.github+json";
            request.Timeout = 8000;
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var reader = new StreamReader(response.GetResponseStream()))
                return reader.ReadToEnd();
        }
    }
}

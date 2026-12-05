using System;
using System.Collections;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;

namespace GTerminal
{
    /// <summary>
    /// 自动更新检查：查 GitHub Releases API 里最新 tag，和当前版本比。
    /// 只在窗口第一次打开时查一次，失败静默（不打扰玩家）。
    /// </summary>
    internal static class UpdateCheck
    {
        internal static bool Checked;
        internal static bool NewerAvailable;
        internal static string LatestTag;
        internal static string LatestUrl;
        internal static string Error;

        private static readonly Regex TagRx = new Regex("\"tag_name\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);
        private static readonly Regex UrlRx = new Regex("\"html_url\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.Compiled);

        /// <summary>内置默认仓库；配置留空就用它，填 none 可关闭检查。</summary>
        internal const string BuiltinRepo = "Bdminton/GTerminal";

        internal static void EnsureStarted(MonoBehaviour host)
        {
            if (Checked || host == null) return;

            string repo = null;
            try { repo = GTerminalPlugin.UpdateRepo.Value; } catch { }
            repo = (repo ?? string.Empty).Trim();

            if (repo.Equals("none", StringComparison.OrdinalIgnoreCase) || repo == "-")
            {
                Checked = true;
                GTerminalPlugin.Log.LogInfo("更新检查已按配置关闭。");
                return;
            }
            if (repo.Length == 0) repo = BuiltinRepo;   // 配置留空 → 用内置仓库

            Checked = true;
            try
            {
                host.StartCoroutine(Run(repo));
            }
            catch (Exception e)
            {
                GTerminalPlugin.Log.LogWarning("启动更新检查失败: " + e.Message);
            }
        }

        private static IEnumerator Run(string repo)
        {
            string url = "https://api.github.com/repos/" + repo + "/releases/latest";
            using (var req = UnityWebRequest.Get(url))
            {
                req.SetRequestHeader("User-Agent", "GTerminal");
                req.timeout = 15;
                yield return req.SendWebRequest();

                if (req.result != UnityWebRequest.Result.Success)
                {
                    Error = req.error;
                    GTerminalPlugin.Log.LogInfo("更新检查失败（不影响使用）: " + req.error);
                    yield break;
                }

                string body = req.downloadHandler != null ? req.downloadHandler.text : string.Empty;
                var tagMatch = TagRx.Match(body ?? string.Empty);
                if (!tagMatch.Success)
                {
                    GTerminalPlugin.Log.LogInfo("更新检查: 返回里没有 tag_name，已跳过。");
                    yield break;
                }

                LatestTag = tagMatch.Groups[1].Value.Trim();
                var urlMatch = UrlRx.Match(body);
                LatestUrl = urlMatch.Success ? urlMatch.Groups[1].Value : string.Empty;

                NewerAvailable = IsNewer(LatestTag, GTerminalPlugin.Version);
                GTerminalPlugin.Log.LogInfo("更新检查: 最新=" + LatestTag + "，当前=" + GTerminalPlugin.Version
                    + (NewerAvailable ? " → 有新版本" : " → 已是最新"));
            }
        }

        internal static bool IsNewer(string remote, string local)
        {
            int[] a = Parse(remote);
            int[] b = Parse(local);
            for (int i = 0; i < 3; i++)
            {
                int x = i < a.Length ? a[i] : 0;
                int y = i < b.Length ? b[i] : 0;
                if (x != y) return x > y;
            }
            return false;
        }

        private static int[] Parse(string v)
        {
            if (string.IsNullOrEmpty(v)) return new int[0];
            v = v.Trim().TrimStart('v', 'V');
            // 只取前面的数字段，允许 1.2.3-beta 这种
            int cut = v.Length;
            for (int i = 0; i < v.Length; i++)
            {
                char c = v[i];
                if (c != '.' && (c < '0' || c > '9')) { cut = i; break; }
            }
            string[] parts = v.Substring(0, cut).Split('.');
            var r = new int[parts.Length];
            for (int i = 0; i < parts.Length; i++) int.TryParse(parts[i], out r[i]);
            return r;
        }
    }
}

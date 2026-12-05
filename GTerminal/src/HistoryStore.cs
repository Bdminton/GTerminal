using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;

namespace GTerminal
{
    /// <summary>历史记录与收藏，存到 BepInEx\config\gterminal_data.txt。</summary>
    internal static class HistoryStore
    {
        private const int MaxHistory = 120;

        internal static readonly List<string> History = new List<string>();
        internal static readonly List<string> Favorites = new List<string>();

        private static string FilePath
        {
            get { return Path.Combine(Paths.ConfigPath, "gterminal_data.txt"); }
        }

        internal static void Load()
        {
            History.Clear();
            Favorites.Clear();
            try
            {
                if (!File.Exists(FilePath)) return;
                foreach (var raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    if (string.IsNullOrEmpty(raw) || raw.Length < 2) continue;
                    string body = raw.Substring(2);
                    if (raw[0] == 'H') { if (!History.Contains(body)) History.Add(body); }
                    else if (raw[0] == 'F') { if (!Favorites.Contains(body)) Favorites.Add(body); }
                }
            }
            catch (Exception e)
            {
                GTerminalPlugin.Log.LogWarning("读取历史/收藏失败: " + e.Message);
            }
        }

        internal static void Save()
        {
            try
            {
                var sb = new StringBuilder();
                foreach (var h in History) sb.AppendLine("H\t" + h);
                foreach (var f in Favorites) sb.AppendLine("F\t" + f);
                File.WriteAllText(FilePath, sb.ToString(), Encoding.UTF8);
            }
            catch (Exception e)
            {
                GTerminalPlugin.Log.LogWarning("保存历史/收藏失败: " + e.Message);
            }
        }

        internal static void AddHistory(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            History.Remove(line);
            History.Insert(0, line);
            while (History.Count > MaxHistory) History.RemoveAt(History.Count - 1);
            Save();
        }

        internal static bool IsFavorite(string line)
        {
            return Favorites.Contains(line);
        }

        internal static void ToggleFavorite(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            if (Favorites.Contains(line)) Favorites.Remove(line);
            else Favorites.Insert(0, line);
            Save();
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace GTerminal
{
    /// <summary>
    /// 命令表自检：把命令名快照存到 BepInEx\config\gterminal_commands.txt，
    /// 下次启动对比，游戏或 mod 更新导致命令增减时给出提示，避免"命令没了却不知道原因"。
    /// </summary>
    internal static class CommandAudit
    {
        internal static string Message;

        private static string SnapshotPath
        {
            get { return Path.Combine(BepInEx.Paths.ConfigPath, "gterminal_commands.txt"); }
        }

        internal static void Check(List<Command> commands)
        {
            if (commands == null || commands.Count == 0) return;

            try
            {
                var names = new List<string>();
                for (int i = 0; i < commands.Count; i++)
                {
                    var c = commands[i];
                    if (c != null && !string.IsNullOrEmpty(c.name)) names.Add(c.name);
                }
                if (names.Count == 0) return;
                names.Sort(StringComparer.Ordinal);

                var previous = File.Exists(SnapshotPath)
                    ? File.ReadAllLines(SnapshotPath, Encoding.UTF8)
                    : new string[0];

                var prevSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var n in previous) if (!string.IsNullOrWhiteSpace(n)) prevSet.Add(n.Trim());

                var curSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var n in names) curSet.Add(n);

                if (prevSet.Count == 0)
                {
                    Save(names);
                    GTerminalPlugin.Log.LogInfo("命令表快照已建立: " + names.Count + " 条");
                    return;
                }

                var added = new List<string>();
                var removed = new List<string>();
                foreach (var n in names) if (!prevSet.Contains(n)) added.Add(n);
                foreach (var n in prevSet) if (!curSet.Contains(n)) removed.Add(n);

                if (added.Count == 0 && removed.Count == 0)
                {
                    Save(names);
                    return;
                }

                string summary = "命令表变化: +" + added.Count + " / -" + removed.Count;
                Message = summary;
                GTerminalPlugin.Log.LogWarning(summary + "（游戏或 mod 可能更新了）");
                LogList("新增", added);
                LogList("移除", removed);

                Save(names);
            }
            catch (Exception e)
            {
                GTerminalPlugin.Log.LogWarning("命令表自检失败: " + e.Message);
            }
        }

        private static void LogList(string title, List<string> items)
        {
            if (items.Count == 0) return;
            int cap = Math.Min(items.Count, 20);
            var sb = new StringBuilder();
            for (int i = 0; i < cap; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(items[i]);
            }
            if (items.Count > cap) sb.Append(" …");
            GTerminalPlugin.Log.LogWarning(title + "(" + items.Count + "): " + sb);
        }

        private static void Save(List<string> names)
        {
            File.WriteAllLines(SnapshotPath, names, Encoding.UTF8);
        }
    }
}

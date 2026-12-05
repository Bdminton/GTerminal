using System;
using BepInEx.Bootstrap;

namespace GTerminal
{
    /// <summary>
    /// 检测已安装的 mod。我们的插件从不注册/注入命令——命令表是运行时从
    /// ConsoleScript.Commands 读的，没装的 mod 的命令根本不会出现在里面。
    /// 这里做两件事：
    ///   1) 记录哪些 mod 在场，日志里能看清命令来源；
    ///   2) 如果某条命令被判定属于某个"不在场"的 mod（理论上不该发生），直接不显示，
    ///      避免拿着不存在的命令去执行。
    /// </summary>
    internal static class ModSupport
    {
        internal const string GuidMp = "CasualtiesMP";
        internal const string GuidCoreLib = "net.cucorelib";
        internal const string GuidItemSpawner = "codex.casualtiesunknown.itemspawnercn";

        internal static bool HasMp;
        internal static bool HasCoreLib;
        internal static bool HasItemSpawner;

        /// <summary>
        /// 检测已安装的 mod。注意：BepInEx 是按顺序加载插件的，我们自己的 Awake 里
        /// 排在后面的插件（比如 CUCoreLib）还没进 Chainloader.PluginInfos，所以这个方法
        /// 必须在打开窗口时再调一次，否则会把后加载的 mod 误判成"没装"。
        /// </summary>
        internal static void Detect()
        {
            bool mp = false, core = false, item = false;

            try
            {
                foreach (var kv in Chainloader.PluginInfos)
                {
                    string guid = kv.Key ?? string.Empty;
                    if (string.Equals(guid, GuidMp, StringComparison.OrdinalIgnoreCase)) mp = true;
                    else if (string.Equals(guid, GuidCoreLib, StringComparison.OrdinalIgnoreCase)) core = true;
                    else if (string.Equals(guid, GuidItemSpawner, StringComparison.OrdinalIgnoreCase)) item = true;
                }
            }
            catch (Exception e)
            {
                GTerminalPlugin.Log.LogWarning("检测已安装 mod 失败（不影响使用）: " + e.Message);
            }

            if (mp != HasMp || core != HasCoreLib || item != HasItemSpawner)
            {
                HasMp = mp;
                HasCoreLib = core;
                HasItemSpawner = item;
                GTerminalPlugin.Log.LogInfo("已安装 mod 检测: 联机(CasualtiesMP)=" + mp
                    + "，CUCoreLib=" + core + "，刷物品菜单=" + item);
            }
        }

        /// <summary>这条命令所属的来源当前是否可用。</summary>
        internal static bool IsAvailable(string source)
        {
            if (source == CommandSources.Mp) return HasMp;
            if (source == CommandSources.CoreLib) return HasCoreLib;
            return true;
        }
    }
}

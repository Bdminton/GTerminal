using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace GTerminal
{
    /// <summary>
    /// 图形终端（GTerminal）：把游戏本体的开发者控制台 ConsoleScript 做成一个图形窗口。
    /// v0.1 功能：命令列表 + 搜索 + 说明 + 最小执行/回显。
    /// </summary>
    [BepInPlugin(Guid, Name, Version)]
    public class GTerminalPlugin : BaseUnityPlugin
    {
        public const string Guid = "casualtiesunknown.gterminal";
        public const string Name = "图形终端 GTerminal";
        public const string Version = "0.4.1";

        internal static GTerminalPlugin Instance;
        internal static TerminalWindow Window;
        internal static ManualLogSource Log;

        internal const string DefaultRect = "160,70,800,515";

        internal static ConfigEntry<KeyboardShortcut> ToggleKey;
        internal static ConfigEntry<KeyboardShortcut> FallbackKey;
        internal static ConfigEntry<string> FontName;
        internal static ConfigEntry<int> FontSize;
        internal static ConfigEntry<string> WindowRectCfg;
        internal static ConfigEntry<bool> ShowVanillaButton;
        internal static ConfigEntry<float> ListWidthCfg;
        internal static ConfigEntry<float> LogHeightCfg;
        internal static ConfigEntry<string> Language;
        internal static ConfigEntry<string> UpdateRepo;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            ToggleKey = Config.Bind("General", "ToggleKey", new KeyboardShortcut(KeyCode.BackQuote),
                "打开/关闭图形终端的按键。默认 ` (反引号)，和游戏原版控制台同一个键。");
            FallbackKey = Config.Bind("General", "FallbackKey", new KeyboardShortcut(KeyCode.F8),
                "备用开关按键，不受原版控制台接管状态影响。默认 F8。");
            FontName = Config.Bind("General", "FontName", "Microsoft YaHei",
                "界面字体名（需要系统里有，Windows 一般用 Microsoft YaHei / SimHei）。");
            FontSize = Config.Bind("General", "FontSize", 14,
                new ConfigDescription("界面字号基准值（按 1080p 屏幕算，实际会按分辨率自动放大，例如 1600p 会乘 1.48）。", new AcceptableValueRange<int>(8, 30)));
            WindowRectCfg = Config.Bind("General", "WindowRect", DefaultRect,
                "窗口位置和大小（x,y,w,h，按 1080p 虚拟坐标算，实际显示会按分辨率缩放），关窗口时会自动保存。");
            ListWidthCfg = Config.Bind("Layout", "ListWidth", 0f,
                "左侧命令列表宽度（1080p 虚拟像素，0 = 自动按字号计算）。拖动分隔条会自动写入。");
            LogHeightCfg = Config.Bind("Layout", "LogHeight", 0f,
                "底部输出区高度（1080p 虚拟像素，0 = 自动）。拖动分隔条会自动写入。");
            UpdateRepo = Config.Bind("General", "UpdateRepo", UpdateCheck.BuiltinRepo,
                "自动更新检查用的 GitHub 仓库（形如 用户名/仓库名）。留空=用内置默认仓库；填 none 可关闭检查。");
            Language = Config.Bind("General", "Language", "auto",
                "界面语言：auto（跟随游戏）/ zh（中文）/ en（English）。");
            ShowVanillaButton = Config.Bind("General", "ShowVanillaButton", true,
                "是否在窗口里显示“原版控制台”按钮。");

            // 旧配置迁移：v0.1 默认字号 15 / 窗口 940x620 在新布局下太小
            var layoutVer = Config.Bind("General", "LayoutVersion", 1,
                "内部布局版本，用于把旧配置自动升级到新的默认字号和窗口尺寸。");
            if (layoutVer.Value < 3)
            {
                FontSize.Value = 14;
                WindowRectCfg.Value = DefaultRect;
                layoutVer.Value = 3;
                Config.Save();
                Log.LogInfo("布局配置已升级到 v3（分辨率自适应）：字号基准=" + FontSize.Value + "，窗口=" + WindowRectCfg.Value);
            }

            L.ApplyFromConfig();
            ModSupport.Detect();

            Window = new TerminalWindow();
            Window.Init();
            Log.LogInfo("窗口控制器已创建（挂在插件组件上，随 BepInEx 常驻）。");

            try
            {
                var harmony = new Harmony(Guid);
                harmony.PatchAll(typeof(GTerminalPlugin).Assembly);
                Log.LogInfo("Harmony 补丁已应用（接管 ~ 键）。");
            }
            catch (Exception e)
            {
                TerminalWindow.PatchFailed = true;
                Log.LogWarning("Harmony 补丁失败，退化为独立热键模式（原版控制台不接管）：" + e);
            }

            Log.LogInfo($"{Name} v{Version} 已加载。按 {ToggleKey.Value} 打开。");
        }

        // Update / OnGUI 挂在 BepInEx 的插件组件上——这个 GameObject 由链式加载器创建并
        // DontDestroyOnLoad，一定能活到游戏结束（同目录能正常工作的刷物品菜单也是这么做的）。
        private void Update()
        {
            var w = Window;
            if (w == null) return;
            try
            {
                w.Tick();
            }
            catch (Exception e)
            {
                Log.LogError("Tick 异常: " + e);
            }
        }

        private void OnGUI()
        {
            var w = Window;
            if (w == null) return;
            try
            {
                w.Draw();
            }
            catch (Exception e)
            {
                Log.LogError("OnGUI 异常: " + e);
            }
        }

        internal void SaveConfig()
        {
            try { Config.Save(); }
            catch (Exception e) { Log.LogWarning("保存配置失败: " + e.Message); }
        }

        internal void SaveWindowRect(Rect r)
        {
            try
            {
                WindowRectCfg.Value = $"{Mathf.RoundToInt(r.x)},{Mathf.RoundToInt(r.y)},{Mathf.RoundToInt(r.width)},{Mathf.RoundToInt(r.height)}";
                Config.Save();
            }
            catch (Exception e)
            {
                Log.LogWarning("保存窗口位置失败: " + e.Message);
            }
        }

        internal void ToggleVanillaConsole()
        {
            var cs = ConsoleScript.instance;
            if (cs == null) return;

            var win = GTerminalPlugin.Window;
            if (win != null)
            {
                win.SuppressAutoOpen(2f);
                win.Close();
            }
            cs.active = false;
            cs.ToggleActiveState();
        }
    }

    [HarmonyPatch(typeof(ConsoleScript), "HandleConsoleActiveState")]
    internal static class ConsoleTogglePatch
    {
        private static bool _loggedTakeover;
        private static bool _loggedFirstCall;

        [HarmonyPrefix]
        internal static bool Prefix(ConsoleScript __instance)
        {
            if (!_loggedFirstCall)
            {
                _loggedFirstCall = true;
                GTerminalPlugin.Log.LogInfo("Harmony Prefix 已运行（HandleConsoleActiveState 被调用）。");
            }

            var win = GTerminalPlugin.Window;
            if (win == null) return true;

            if (GTerminalPlugin.ToggleKey.Value.IsDown())
            {
                if (!_loggedTakeover)
                {
                    _loggedTakeover = true;
                    GTerminalPlugin.Log.LogInfo("Harmony 补丁已接管 " + GTerminalPlugin.ToggleKey.Value + " 键。");
                }
                if (win.IsOpen) win.Close();
                else win.Open();
                return false;
            }

            if (win.IsOpen)
            {
                // 窗口开着的时候：原版控制台保持隐藏，并且借用它的 active 标志挡住玩家输入。
                if (__instance.consoleCanvas != null && __instance.consoleCanvas.activeSelf)
                    __instance.consoleCanvas.SetActive(false);
                if (!__instance.active) __instance.active = true;
                return false;
            }

            return true;
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace GTerminal
{
    /// <summary>
    /// 界面语言。中文文案是代码里的原文，英文按同一份表查。
    /// 命令说明走 Tr（中文翻译）/ 原文（英文），见 D()。
    /// </summary>
    internal static class L
    {
        internal static bool En;

        /// <summary>按配置决定用哪种语言。Language = auto 时跟随游戏。</summary>
        internal static void ApplyFromConfig()
        {
            string mode = null;
            try { mode = GTerminalPlugin.Language.Value; } catch { }

            mode = (mode ?? "auto").Trim().ToLowerInvariant();
            if (mode == "en") { En = true; return; }
            if (mode == "zh" || mode == "zh-cn" || mode == "zh_cn") { En = false; return; }

            // auto：跟随游戏语言（游戏把语言存在 PlayerPrefs 的 "locale"）
            En = true;
            try
            {
                string locale = PlayerPrefs.GetString("locale", string.Empty);
                if (!string.IsNullOrEmpty(locale))
                {
                    if (locale.StartsWith("zh", StringComparison.OrdinalIgnoreCase)) En = false;
                }
                else
                {
                    var sys = Application.systemLanguage;
                    if (sys == SystemLanguage.Chinese || sys == SystemLanguage.ChineseSimplified
                        || sys == SystemLanguage.ChineseTraditional) En = false;
                }
            }
            catch
            {
                // 取不到系统语言就默认英文
            }
        }

        /// <summary>界面文案：中文原样，英文查表。</summary>
        internal static string T(string zh)
        {
            if (!En || string.IsNullOrEmpty(zh)) return zh;
            string en;
            return Map.TryGetValue(zh, out en) ? en : zh;
        }

        /// <summary>命令/参数说明：中文走翻译表，英文用游戏原文。</summary>
        internal static string D(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return raw;
            return En ? raw : Tr.Get(raw);
        }

        private static readonly Dictionary<string, string> Map = new Dictionary<string, string>
        {
            // 顶部 / 窗口
            { " 图形终端 GTerminal v0.4.2", " GTerminal v0.4.2" },
            { "执行", "Run" },
            { "原版", "Vanilla" },
            { "设置", "Settings" },

            // 左栏
            { "命令", "Commands" },
            { "历史", "History" },
            { "收藏", "Favorites" },
            { "历史 ", "History " },
            { "收藏 ", "Favorites " },
            { " 条", " entries" },
            { "清空", "Clear" },
            { "全部", "All" },
            { "本体", "Base" },
            { "联机", "MP" },
            { "隐藏开发", "Hide dev" },
            { "还没有历史记录。执行过的命令会出现在这里。", "No history yet. Executed commands show up here." },
            { "还没有收藏。点输入行右边的 ☆ 把当前命令收藏起来。", "No favorites yet. Click ☆ next to the input box to add one." },
            { "命令表还空着（进一次游戏场景会注册）。", "Command list is empty (it fills in after a scene loads)." },
            { "没有匹配的命令。", "No matching commands." },

            // 详情
            { "在左边的列表里选一个命令。", "Pick a command from the list." },
            { "来源：", "Source: " },
            { "（mod 注册）", " (from mod)" },
            { "用法：", "Usage: " },
            { "参数", "Arguments" },
            { "说明", "Description" },
            { "（没有说明）", "(no description)" },
            { "原文：", "Original: " },
            { "这个命令不需要参数。", "This command takes no arguments." },
            { "这个命令不需要参数，直接点「执行」。", "No arguments needed - just click Run." },

            // 参数控件
            { "点击打开列表(", "Open list (" },
            { " · 参数 ", " · arg " },
            { "鼠标", "Cursor" },
            { "玩家", "Player" },
            { "随机", "Random" },

            // 弹窗
            { "返回上一级 (Esc)", "Back (Esc)" },
            { "匹配 ", "Matched " },
            { " 项", " items" },
            { "（只画前 400 项，输入关键字缩小范围）", " (first 400 only - type to narrow)" },
            { " · 滚轮或拖右侧滚动条翻页", " · wheel or drag the scrollbar" },

            // 输出区
            { "输出", "Output" },
            { "错误", "Errors" },
            { "复制", "Copy" },
            { "导出", "Export" },
            { "↓最新", "↓Latest" },
            { "输出已复制到剪贴板", "Output copied to clipboard" },
            { "输出已清空", "Output cleared" },
            { "（已过滤，显示 ", "(filtered, showing " },
            { " 行）", " lines)" },
            { "已导出: ", "Exported: " },
            { "导出失败: ", "Export failed: " },

            // 设置面板
            { "字号（1080p 基准，实际按屏幕高度放大）", "Font size (1080p base, scaled by screen height)" },
            { "当前实际字号: ", "Actual size: " },
            { "字号基准 = ", "Font size base = " },
            { "字体名（改完点应用；需要系统里装了该字体）", "Font name (click Apply; must be installed)" },
            { "应用", "Apply" },
            { "字体 = ", "Font = " },
            { "界面", "Interface" },
            { "显示「原版」按钮", "Show Vanilla button" },
            { "恢复默认窗口大小 (", "Reset window size (" },
            { "窗口已恢复默认大小", "Window size reset" },
            { "配置文件: ", "Config: " },
            { "语言", "Language" },
            { "自动", "Auto" },

            // 状态栏
            { "选中: ", "Selected: " },
            { "（回车执行）", " (Enter to run)" },
            { "先输入命令", "Type a command first" },
            { "没有匹配的命令: ", "No matching command: " },
            { "游戏控制台还没实例化", "Game console is not ready yet" },
            { "先输入或选一个命令", "Type or pick a command" },
            { "已执行: ", "Executed: " },

            // 版本 / 更新检查
            { "版本", "Version" },
            { "当前 ", "Current " },
            { " · 尚未检查更新", " · not checked yet" },
            { " · 已是最新（远端 ", " · up to date (remote " },
            { " · 检查失败（", " · check failed (" },
            { " · 有新版本 ", " · update available " },
            { "（点击打开）", " (click to open)" },
            { "）", ")" },

            // 导出文件头
            { "# GTerminal 输出导出 ", "# GTerminal output export " },
            { "# 界面过滤: ", "# filter: " },
            { "仅错误", "errors only" },
            { " / 关键词: ", " / keyword: " },
        };
    }
}

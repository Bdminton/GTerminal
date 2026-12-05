using System;
using System.Collections.Generic;
using UnityEngine;

namespace GTerminal
{
    /// <summary>
    /// 参数表单 + 自动补全下拉 + 取值弹窗。
    /// 表单的每一次改动都会立刻重建底部输入行，所以“输入行”始终是唯一执行源。
    /// </summary>
    internal partial class TerminalWindow
    {
        private readonly List<string> _argVals = new List<string>();
        private string _formCmdName;
        private Vector2 _formScroll;

        private bool _popupOpen;
        private int _popupArg = -1;
        private string _popupTitle = "";
        private int _focusPopupFrames;
        private bool _settingsOpen;
        private string _fontDraft;
        private string _popupFilter = "";
        private Vector2 _popupScroll;

        private readonly List<string> _popupValues = new List<string>();
        private readonly List<string> _popupLabels = new List<string>();
        private static readonly Dictionary<string, string> _displayCache = new Dictionary<string, string>();


        // ── 左侧列表（命令 / 历史 / 收藏）────────────────────

        private void DrawModeButton(string label, ListMode mode)
        {
            var prev = GUI.backgroundColor;
            if (_listMode == mode) GUI.backgroundColor = new Color(0.24f, 0.55f, 0.44f, 1f);
            if (GUILayout.Button(label, _smallButton, GUILayout.Height(_fs + 6f)))
            {
                _listMode = mode;
                _listScroll = Vector2.zero;
            }
            GUI.backgroundColor = prev;
        }

        private void DrawSourceFilterBar()
        {
            GUILayout.BeginHorizontal(GUILayout.Height(_fs + 6f));
            SourceChip(L.T("全部"), "all");
            SourceChip(L.T("本体"), CommandSources.Game);
            if (ModSupport.HasMp) SourceChip(L.T("联机"), CommandSources.Mp);
            if (ModSupport.HasCoreLib) SourceChip("CL", CommandSources.CoreLib);

            GUILayout.Space(_fs * 0.6f);
            GUILayout.Label("|", _dimLabel, GUILayout.Width(_fs * 0.6f));

            string devLabel = (_hideDev ? "[Y] " : "[N] ") + L.T("隐藏开发");
            if (GUILayout.Button(devLabel, _hideDev ? _devOn : _devOff, GUILayout.Width(_fs * 6.6f)))
            {
                _hideDev = !_hideDev;
                RefreshCommands(true);
                _listScroll = Vector2.zero;
            }
            GUILayout.EndHorizontal();
        }

        private void SourceChip(string label, string key)
        {
            bool on = _sourceFilter == key;
            if (GUILayout.Button(label, on ? _boolOn : _boolOff, GUILayout.Width(_fs * 2.9f)))
            {
                _sourceFilter = key;
                RefreshCommands(true);
                _listScroll = Vector2.zero;
            }
        }

        private void DrawCommandList()
        {
            if (_filtered.Count == 0)
            {
                GUILayout.Label(TotalCommands() == 0 ? L.T("命令表还空着（进一次游戏场景会注册）。") : L.T("没有匹配的命令。"), _dimLabel);
                return;
            }
            for (int i = 0; i < _filtered.Count; i++)
            {
                var cmd = _filtered[i];
                bool sel = cmd == _selected;
                if (GUILayout.Button(BuildCaption(cmd), sel ? _rowSelected : _listStyle, GUILayout.Height(_fs + 9f)))
                    SelectCommand(cmd);
            }
        }

        private void DrawLineList(List<string> lines, string emptyHint)
        {
            if (lines.Count == 0)
            {
                GUILayout.Label(emptyHint, _dimLabel);
                return;
            }
            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i];
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(line, _listStyle, GUILayout.Height(_fs + 9f)))
                {
                    _input = line;
                    SyncFormFromInput();
                    _focusInputFrames = 2;
                }
                if (GUILayout.Button(HistoryStore.IsFavorite(line) ? "★" : "☆", _smallButton, GUILayout.Width(_fs * 2f), GUILayout.Height(_fs + 9f)))
                    HistoryStore.ToggleFavorite(line);
                GUILayout.EndHorizontal();
            }
        }

        // ── 表单 ──────────────────────────────────────────────

        private static bool IsBoolArg(string shortDesc)
        {
            return shortDesc != null && shortDesc.StartsWith("bool", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsPositionArg(string shortDesc)
        {
            return shortDesc != null && shortDesc.StartsWith("position", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsNumberArg(string shortDesc)
        {
            if (shortDesc == null) return false;
            string t = shortDesc.Split(' ')[0].ToLowerInvariant();
            return t == "int" || t == "float" || t == "byte" || t == "range" || t == "long" || t == "double";
        }

        private void ResetForm(Command cmd)
        {
            _argVals.Clear();
            _formCmdName = cmd != null ? cmd.name : null;
            _formScroll = Vector2.zero;
            if (cmd == null || cmd.argDescription == null) return;

            for (int i = 0; i < cmd.argDescription.Length; i++)
            {
                string shortDesc = cmd.argDescription[i].Item1;
                string v = "";
                if (IsBoolArg(shortDesc)) v = "true";
                _argVals.Add(v);
            }
        }

        /// <summary>把表单内容拼成一行命令写回输入行。</summary>
        private void RebuildInputFromForm()
        {
            if (_selected == null) return;

            var parts = new List<string>();
            parts.Add(_selected.name);
            for (int i = 0; i < _argVals.Count; i++)
            {
                string v = (_argVals[i] ?? string.Empty).Trim();
                if (v.Length == 0) break;          // 中途为空就截断，保证参数顺序不乱
                parts.Add(v);
            }
            _input = string.Join(" ", parts.ToArray());
        }

        /// <summary>从输入行反推表单内容（历史记录点回来后用）。</summary>
        private void SyncFormFromInput()
        {
            string line = _input ?? string.Empty;
            var tokens = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0) return;

            var cmd = ConsoleScript.SearchExact(tokens[0]);
            if (cmd == null) return;

            _selected = cmd;
            ResetForm(cmd);
            for (int i = 0; i < _argVals.Count && i + 1 < tokens.Length; i++)
                _argVals[i] = tokens[i + 1].Replace('_', ' ');
        }

        private void DrawArgForm(Command cmd)
        {
            var args = cmd.argDescription;
            if (args == null || args.Length == 0)
            {
                GUILayout.Label(L.T("这个命令不需要参数，直接点「执行」。"), _dimLabel);
                return;
            }

            if (_formCmdName != cmd.name || _argVals.Count != args.Length) ResetForm(cmd);

            GUILayout.Label(L.T("参数"), _sectionLabel);


            for (int i = 0; i < args.Length; i++)
            {
                string shortDesc = args[i].Item1;
                string longDesc = L.D(args[i].Item2);
                if (!string.IsNullOrEmpty(longDesc))
                    GUILayout.Label(shortDesc + "  —  " + longDesc, _dimLabel);

                bool changed = false;

                // 取值候选：值少的直接摆成格子（和布尔同一种“语言”），值多的才用 ▾ 弹窗
                List<string> fill;
                bool hasFill = TryGetAutofill(cmd, i, out fill) && fill.Count > 0;

                if (IsPositionArg(shortDesc))
                {
                    // 游戏只自动补了 cursor/player，这里补上 random，坐标手填仍走输入框
                    var list = hasFill ? new List<string>(fill) : new List<string>();
                    if (!list.Contains("cursor")) list.Add("cursor");
                    if (!list.Contains("player")) list.Add("player");
                    if (!list.Contains("random")) list.Add("random");
                    fill = list;
                    hasFill = true;
                }

                bool enumCells = hasFill && fill.Count <= 6;
                bool isPos = IsPositionArg(shortDesc);
                string typeLabel = shortDesc.Split(' ')[0];

                // 纯枚举（值 <= 6）：只画格子，不再留输入框
                bool cellsOnly = enumCells && !isPos;

                GUILayout.BeginHorizontal();

                if (IsBoolArg(shortDesc))
                {
                    // 两个格子并排，当前值高亮：比一个“点一下翻转”的按钮直观
                    bool cur = string.Equals(_argVals[i], "true", StringComparison.OrdinalIgnoreCase);
                    bool has = cur || string.Equals(_argVals[i], "false", StringComparison.OrdinalIgnoreCase);

                    if (GUILayout.Button("true", cur ? _boolOn : _boolOff, GUILayout.Width(_fs * 4f)))
                    {
                        _argVals[i] = "true";
                        changed = true;
                    }
                    if (GUILayout.Button("false", (has && !cur) ? _boolOn : _boolOff, GUILayout.Width(_fs * 4f)))
                    {
                        _argVals[i] = "false";
                        changed = true;
                    }
                }
                else
                {
                    GUILayout.Label(typeLabel, _dimLabel, GUILayout.Width(_fs * 5f));

                    if (cellsOnly)
                    {
                        if (DrawValueCells(fill, i)) changed = true;
                    }
                    else
                    {
                        string nv = GUILayout.TextField(_argVals[i] ?? string.Empty, _inputStyle, GUILayout.Height(_rowH - 4f));
                        if (nv != _argVals[i]) { _argVals[i] = nv; changed = true; }

                        if (hasFill && !enumCells)
                        {
                            if (GUILayout.Button(L.T("点击打开列表(") + fill.Count + ")", _smallButton, GUILayout.Width(_fs * 9.5f)))
                                OpenPopup(cmd.name + L.T(" · 参数 ") + (i + 1) + " · " + shortDesc, fill, i);
                        }
                    }
                }

                GUILayout.EndHorizontal();

                // position 保留输入框（可以填 x,y），快捷值放第二行
                if (isPos && enumCells)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Space(_fs * 5f);
                    if (DrawValueCells(fill, i)) changed = true;
                    GUILayout.EndHorizontal();
                }

                if (changed) RebuildInputFromForm();
            }
        }

        /// <summary>画一排取值格子，当前值高亮。返回是否被点了。</summary>
        private bool DrawValueCells(List<string> values, int argIndex)
        {
            bool changed = false;
            for (int k = 0; k < values.Count; k++)
            {
                string v = values[k];
                string label = ValueLabel(v);
                bool on = string.Equals(_argVals[argIndex], v, StringComparison.OrdinalIgnoreCase);
                float w = Mathf.Clamp(_fs * (label.Length * 0.62f + 1.6f), _fs * 3.2f, _fs * 9f);
                if (GUILayout.Button(label, on ? _boolOn : _boolOff, GUILayout.Width(w)))
                {
                    _argVals[argIndex] = v;
                    changed = true;
                }
            }
            return changed;
        }

        private static string ValueLabel(string v)
        {
            if (v == "cursor") return L.T("鼠标");
            if (v == "player") return L.T("玩家");
            if (v == "random") return L.T("随机");
            return v;
        }

        private static bool TryGetAutofill(Command cmd, int index, out List<string> list)
        {
            list = null;
            if (cmd.argAutofill == null) return false;
            return cmd.argAutofill.TryGetValue(index, out list) && list != null && list.Count > 0;
        }


        // ── 取值弹窗 ──────────────────────────────────────────

        private void OpenPopup(string title, List<string> values, int argIndex)
        {
            _popupOpen = true;
            _popupTitle = title;
            _popupArg = argIndex;
            _popupFilter = "";
            _popupScroll = Vector2.zero;
            _popupValues.Clear();
            _popupValues.AddRange(values);
            _popupLabels.Clear();
            _displayCache.Clear();   // 每次打开重新查，语言中途切换/首次未加载都能跟上
            for (int i = 0; i < values.Count; i++) _popupLabels.Add(DisplayText(values[i]));
            _focusPopupFrames = 3;
        }

        /// <summary>把实体 id 换成 "id — 游戏里的中文名"。查不到就只显示 id。</summary>
        private static string DisplayText(string id)
        {
            if (string.IsNullOrEmpty(id)) return id;
            string hit;
            if (_displayCache.TryGetValue(id, out hit)) return hit;

            string label = id;
            try
            {
                string n = Locale.GetItem(id);
                if (string.IsNullOrEmpty(n) || n == id)
                {
                    n = Locale.GetBuilding(id);
                    if (string.IsNullOrEmpty(n) || n == id) n = Locale.GetOther(id);
                }
                if (!string.IsNullOrEmpty(n) && n != id) label = id + "    —    " + n;
            }
            catch
            {
                // 本地化没准备好就退回纯 id，不影响选择
            }

            _displayCache[id] = label;
            return label;
        }

        // ── 设置面板 ─────────────────────────────────────────

        internal void OpenSettings()
        {
            _settingsOpen = true;
            _fontDraft = GTerminalPlugin.FontName.Value;
        }

        private void CloseSettings()
        {
            _settingsOpen = false;
        }

        private void SetLanguage(string v)
        {
            GTerminalPlugin.Language.Value = v;
            GTerminalPlugin.Instance.SaveConfig();
            L.ApplyFromConfig();
            _displayCache.Clear();
            RefreshCommands(true);
        }

        private void LanguageChip(string value, string label)
        {
            bool on = string.Equals(GTerminalPlugin.Language.Value, value, StringComparison.OrdinalIgnoreCase);
            if (GUILayout.Button(label, on ? _boolOn : _boolOff, GUILayout.Width(_fs * 4.2f))) SetLanguage(value);
        }

        private void ApplyFontSize(int delta)
        {
            int v = Mathf.Clamp(GTerminalPlugin.FontSize.Value + delta, 8, 30);
            if (v == GTerminalPlugin.FontSize.Value) return;
            GTerminalPlugin.FontSize.Value = v;
            GTerminalPlugin.Instance.SaveConfig();
            _stylesReady = false;
            _skin = null;      // 下一帧按新字号重建皮肤
            SetStatus(L.T("字号基准 = ") + v);
        }

        private void DrawSettingsPanel(float pad)
        {
            if (Event.current != null && Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Escape || Event.current.character == '\x1b'))
            {
                CloseSettings();
                Event.current.Use();
                return;
            }

            float w = _rect.width - pad * 2f;
            float h = _rect.height - _titleH - pad;
            GUILayout.BeginArea(new Rect(pad, _titleH, w, h));

            GUILayout.BeginHorizontal();
            GUILayout.Label(L.T("设置"), _titleLabel);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(L.T("返回上一级 (Esc)"), _smallButton, GUILayout.Width(_fs * 9f))) CloseSettings();
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);

            GUILayout.Label(L.T("字号（1080p 基准，实际按屏幕高度放大）"), _sectionLabel);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("-", _skin.button, GUILayout.Width(_fs * 2.4f))) ApplyFontSize(-1);
            GUILayout.Label(GTerminalPlugin.FontSize.Value.ToString(), _usageLabel, GUILayout.Width(_fs * 3f));
            if (GUILayout.Button("+", _skin.button, GUILayout.Width(_fs * 2.4f))) ApplyFontSize(1);
            GUILayout.Label(L.T("当前实际字号: ") + _fs + " px", _dimLabel);
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            GUILayout.Label(L.T("字体名（改完点应用；需要系统里装了该字体）"), _sectionLabel);
            GUILayout.BeginHorizontal();
            _fontDraft = GUILayout.TextField(_fontDraft ?? string.Empty, _inputStyle, GUILayout.Height(_rowH - 4f));
            if (GUILayout.Button(L.T("应用"), _skin.button, GUILayout.Width(_fs * 3.6f)))
            {
                GTerminalPlugin.FontName.Value = (_fontDraft ?? "").Trim();
                GTerminalPlugin.Instance.SaveConfig();
                _stylesReady = false;
                _skin = null;
                SetStatus(L.T("字体 = ") + GTerminalPlugin.FontName.Value);
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            GUILayout.Label(L.T("界面"), _sectionLabel);
            GUILayout.BeginHorizontal();
            GUILayout.Label(L.T("语言"), _sectionLabel);
            GUILayout.BeginHorizontal();
            LanguageChip("auto", L.T("自动"));
            LanguageChip("zh", "中文");
            LanguageChip("en", "English");
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.Label(L.T("显示「原版」按钮"), _dimLabel);
            bool show = GTerminalPlugin.ShowVanillaButton.Value;
            if (GUILayout.Button("Y", show ? _boolOn : _boolOff, GUILayout.Width(_fs * 3f)))
            {
                GTerminalPlugin.ShowVanillaButton.Value = true;
                GTerminalPlugin.Instance.SaveConfig();
            }
            if (GUILayout.Button("N", show ? _boolOff : _boolOn, GUILayout.Width(_fs * 3f)))
            {
                GTerminalPlugin.ShowVanillaButton.Value = false;
                GTerminalPlugin.Instance.SaveConfig();
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            if (GUILayout.Button(L.T("恢复默认窗口大小 (") + GTerminalPlugin.DefaultRect + ")", _skin.button))
            {
                _scale = 1f;
                RefreshScale();
                _rect = new Rect(160f, 70f, 800f, 515f);
                ApplyScaleToRect();
                SetStatus(L.T("窗口已恢复默认大小"));
            }

            GUILayout.Space(6f);
            GUILayout.Label(L.T("版本"), _sectionLabel);
            if (!UpdateCheck.Checked)
            {
                GUILayout.Label(L.T("当前 ") + GTerminalPlugin.Version + L.T(" · 尚未检查更新"), _dimLabel);
            }
            else if (UpdateCheck.NewerAvailable)
            {
                if (GUILayout.Button(L.T("当前 ") + GTerminalPlugin.Version + L.T(" · 有新版本 ")
                    + UpdateCheck.LatestTag + L.T("（点击打开）"), _devOn))
                {
                    try { Application.OpenURL(UpdateCheck.LatestUrl); }
                    catch (Exception e) { GTerminalPlugin.Log.LogWarning("打开链接失败: " + e.Message); }
                }
            }
            else if (!string.IsNullOrEmpty(UpdateCheck.Error))
            {
                GUILayout.Label(L.T("当前 ") + GTerminalPlugin.Version + L.T(" · 检查失败（") + UpdateCheck.Error + L.T("）"), _dimLabel);
            }
            else
            {
                GUILayout.Label(L.T("当前 ") + GTerminalPlugin.Version + L.T(" · 已是最新（远端 ")
                    + (UpdateCheck.LatestTag ?? "-") + L.T("）"), _dimLabel);
            }

            GUILayout.Space(10f);
            GUILayout.Label(L.T("配置文件: ") + System.IO.Path.Combine(BepInEx.Paths.ConfigPath, "casualtiesunknown.gterminal.cfg"), _dimLabel);

            GUILayout.EndArea();
        }

        private void ClosePopup()
        {
            _popupOpen = false;
            GUI.FocusControl(null);
        }

        private void ApplyPopupValue(string v)
        {
            if (_popupArg >= 0 && _popupArg < _argVals.Count)
            {
                _argVals[_popupArg] = v;
                RebuildInputFromForm();
            }
            else
            {
                _input = v;
            }
            _popupOpen = false;
            GUI.FocusControl(null);
        }

        /// <summary>
        /// 取值弹窗：打开时独占整个窗口绘制。
        /// 原因：如果把弹窗叠在列表/日志之上，下面那些滚动区会先一步吃掉滚轮和滚动条拖拽事件
        /// （而且它们的滚动条位置和弹窗的重合），表现就是"滚轮没反应、滚动条拖不动"。
        /// </summary>
        private void DrawPopupExclusive(float pad)
        {
            if (Event.current != null && Event.current.type == EventType.KeyDown
                && (Event.current.keyCode == KeyCode.Escape || Event.current.character == '\x1b'))
            {
                ClosePopup();
                Event.current.Use();
                return;
            }

            float w = _rect.width - pad * 2f;
            float h = _rect.height - _titleH - pad;
            GUILayout.BeginArea(new Rect(pad, _titleH, w, h));

            GUILayout.BeginHorizontal();
            GUILayout.Label(_popupTitle, _titleLabel);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(L.T("返回上一级 (Esc)"), _smallButton, GUILayout.Width(_fs * 9f))) ClosePopup();
            GUILayout.EndHorizontal();

            GUI.SetNextControlName("gt_popup_search");
            string nf = GUILayout.TextField(_popupFilter ?? string.Empty, _searchStyle, GUILayout.Height(_rowH - 2f));
            if (nf != _popupFilter)
            {
                _popupFilter = nf;
                _popupScroll = Vector2.zero;
            }

            // 显式处理滚轮：不依赖 IMGUI 的自动滚轮判定
            if (Event.current != null && Event.current.type == EventType.ScrollWheel)
            {
                _popupScroll.y += Event.current.delta.y * (_fs + 8f) * 3f;
                Event.current.Use();
            }

            GUILayout.Space(4f);

            string q = (_popupFilter ?? string.Empty).Trim();
            string picked = null;
            int matched = 0;
            int rendered = 0;

            _popupScroll = GUILayout.BeginScrollView(_popupScroll, false, true);
            for (int i = 0; i < _popupValues.Count; i++)
            {
                string v = _popupValues[i];
                string label = i < _popupLabels.Count ? _popupLabels[i] : v;
                if (q.Length > 0 && label.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                matched++;
                if (rendered >= 400) continue;
                rendered++;
                if (GUILayout.Button(label, _listStyle, GUILayout.Height(_fs + 8f)))
                {
                    picked = v;
                    break;
                }
            }
            GUILayout.EndScrollView();

            GUILayout.Label(L.T("匹配 ") + matched + " / " + _popupValues.Count + L.T(" 项")
                + (matched > 400 ? L.T("（只画前 400 项，输入关键字缩小范围）") : L.T(" · 滚轮或拖右侧滚动条翻页")), _dimLabel);

            GUILayout.EndArea();

            if (picked != null) ApplyPopupValue(picked);
        }
    }
}

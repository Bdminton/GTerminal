using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace GTerminal
{
    /// <summary>
    /// 图形终端窗口本体。不是 MonoBehaviour：由 GTerminalPlugin（BepInEx 插件组件，
    /// 游戏里一定常驻）每帧调用 Tick()/Draw()。不要自己 new GameObject，那条路在
    /// Application::.cctor 阶段创建的对象会被首个场景加载吞掉。
    /// </summary>
    internal partial class TerminalWindow
    {
        internal static bool PatchFailed;

        internal bool IsOpen { get; private set; }

        private const int WindowId = 0x47540001;
        private float _listWidth = 340f;
        private float _logHeight = 150f;
        private float _rowH = 26f;
        private float _titleH = 24f;
        private int _fs = 15;
        private float _scale = 1f;
        private int _lastScreenHeight;

        private enum ListMode { Commands, History, Favorites }

        private ListMode _listMode = ListMode.Commands;
        private string _sourceFilter = "all";
        private bool _hideDev;
        private string _lastSourceFilter;
        private bool _lastHideDev;
        private bool _logErrorsOnly;
        private string _logQuery = "";
        private string _lastLogKey;
        private bool _userPickedSelection;
        private bool _resizing;
        private int _escLogBudget = 10;
        private int _enterLogBudget = 20;

        private Rect _rect = new Rect(260f, 110f, 940f, 620f);
        private GUISkin _skin;
        private Font _font;
        private bool _stylesReady;
        private bool _uiFailed;


        private string _input = string.Empty;
        private Command _selected;

        private Vector2 _listScroll;
        private Vector2 _logScroll;
        private bool _logFollow = true;
        private int _logVersion;
        private int _logScrolledVersion = -1;

        private readonly List<Command> _filtered = new List<Command>();
        private string _lastSearch;
        private int _lastCmdCount = -1;

        private int _lastLogCount = -1;
        private string _logText = string.Empty;
        private readonly List<string> _ownLog = new List<string>();

        private string _status = string.Empty;
        private float _statusUntil;

        private int _focusInputFrames;
        private bool _clearFocus;
        private Rect _lastSavedRect;
        private bool _prevActive;
        private float _suppressVanillaUntil;
        private bool _loggedBind;
        private int _focusLogFrames;
        private bool _loggedFirstTick;

        private GUIStyle _titleLabel;
        private GUIStyle _sectionLabel;
        private GUIStyle _dimLabel;
        private GUIStyle _wrapLabel;
        private GUIStyle _logLabel;
        private GUIStyle _listStyle;
        private GUIStyle _usageLabel;
        private GUIStyle _devOn;
        private GUIStyle _devOff;
        private GUIStyle _rowSelected;
        private GUIStyle _splitter;
        private GUIStyle _bare;      // 不可见按钮
        private Texture2D _gripTex;
        private int _splitDrag;      // 0 无, 1 列表/详情, 2 中部/日志
        private GUIStyle _boolOn;
        private GUIStyle _boolOff;
        private Vector2 _detailScroll;
        private static readonly Color AccentColor = new Color(0.24f, 0.55f, 0.44f, 1f);
        private GUIStyle _searchStyle;
        private GUIStyle _inputStyle;
        private GUIStyle _smallButton;

        internal void Init()
        {
            HistoryStore.Load();
            RefreshScale();
            ParseRect(GTerminalPlugin.WindowRectCfg.Value);
            _lastSavedRect = _rect;
        }

        /// <summary>以 1080p 为基准算缩放：1600p 屏幕自动放大 1.48 倍。</summary>
        private void RefreshScale()
        {
            _scale = Mathf.Clamp(Screen.height / 1080f, 0.75f, 2.5f);
        }

        /// <summary>配置里存的是 1080p 虚拟坐标，用的时候乘缩放系数。</summary>
        private void ApplyScaleToRect()
        {
            _rect = new Rect(_rect.x * _scale, _rect.y * _scale, _rect.width * _scale, _rect.height * _scale);
            // 别让窗口跑到屏幕外
            _rect.x = Mathf.Clamp(_rect.x, -_rect.width * 0.5f, Screen.width - _rect.width * 0.5f);
            _rect.y = Mathf.Clamp(_rect.y, 0f, Screen.height - _rect.height * 0.5f);
        }

        private void ParseRect(string s)
        {
            try
            {
                var parts = s.Split(',');
                if (parts.Length != 4) return;
                var v = new float[4];
                for (int i = 0; i < 4; i++)
                    v[i] = float.Parse(parts[i], System.Globalization.CultureInfo.InvariantCulture);
                _rect = new Rect(v[0], v[1], Mathf.Max(600f, v[2]), Mathf.Max(380f, v[3]));
                ApplyScaleToRect();
            }
            catch
            {
                // 配置坏了就用默认窗口（1080p 虚拟坐标）
                _rect = new Rect(160f, 70f, 800f, 515f);
                ApplyScaleToRect();
            }
        }

        internal void Tick()
        {
            if (!_loggedFirstTick)
            {
                _loggedFirstTick = true;
                GTerminalPlugin.Log.LogInfo("GTerminal Update 已运行（插件组件收到帧回调）。");
            }

            var cs = SafeConsole();

            if (!_loggedBind)
            {
                _loggedBind = true;
                try
                {
                    GTerminalPlugin.Log.LogInfo("诊断: 游戏 console 绑定=" + KeyBinds.GetBind("console")
                        + "，GTerminal 主键=" + GTerminalPlugin.ToggleKey.Value
                        + "，备用键=" + GTerminalPlugin.FallbackKey.Value
                        + "，ConsoleScript 实例=" + (cs != null));
                }
                catch (Exception e)
                {
                    GTerminalPlugin.Log.LogWarning("诊断日志失败: " + e.Message);
                }
            }

            if (cs != null)
            {
                if (IsOpen)
                {
                    // 窗口开着的时候：压住原版控制台，并借用 active 挡住玩家输入。
                    if (!cs.active) cs.active = true;
                    if (cs.consoleCanvas != null && cs.consoleCanvas.activeSelf) cs.consoleCanvas.SetActive(false);
                    if (cs.consoleRect != null) cs.consoleRect.anchoredPosition = new Vector2(0f, 200f);
                }
                else
                {
                    bool active = cs.active;
                    if (active && !_prevActive && Time.realtimeSinceStartup >= _suppressVanillaUntil)
                    {
                        // 游戏自己把控制台打开了（~ 键，或者世界里的 Terminal 建筑 OnUse）
                        // —— 一律换成我们的图形窗口。
                        GTerminalPlugin.Log.LogInfo("检测到游戏控制台被打开，切换为图形终端。");
                        Open();
                        _prevActive = true;
                        return;
                    }
                    _prevActive = active;
                }
            }

            if (GTerminalPlugin.FallbackKey.Value.IsDown())
            {
                Toggle();
                return;
            }

            if (!GTerminalPlugin.ToggleKey.Value.IsDown()) return;

            // 正常情况下由 Harmony 补丁接管 ~ 键；只有补丁失败、或者游戏里还没有
            // ConsoleScript 实例（主菜单早期）时才在这里兜底。
            if (PatchFailed || cs == null) Toggle();
        }

        private static ConsoleScript SafeConsole()
        {
            try
            {
                return ConsoleScript.instance;
            }
            catch
            {
                return null;
            }
        }

        private void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        internal void Open()
        {
            IsOpen = true;
            // 默认失焦：必须点一下输入框才能输入
            _clearFocus = true;       // 清掉上一次残留的焦点
            _focusLogFrames = 2;
            _status = string.Empty;

            var cs = ConsoleScript.instance;
            if (cs != null)
            {
                cs.active = true;
                if (cs.consoleCanvas != null) cs.consoleCanvas.SetActive(false);
                if (cs.consoleRect != null)
                    cs.consoleRect.anchoredPosition = new Vector2(cs.consoleRect.anchoredPosition.x, 200f);
            }

            // 清掉游戏 UI 的选中对象：原版控制台的 TMP 输入框如果还处于“选中”状态，
            // 它会在后台继续吃键盘事件（哪怕画布被我们隐藏了）。
            try
            {
                var es = UnityEngine.EventSystems.EventSystem.current;
                if (es != null && es.currentSelectedGameObject != null)
                {
                    es.SetSelectedGameObject(null);
                    GTerminalPlugin.Log.LogInfo("已清除游戏 UI 的选中对象（防止隐藏输入框吃按键）。");
                }
            }
            catch (Exception e)
            {
                GTerminalPlugin.Log.LogWarning("清除 UI 选中失败: " + e.Message);
            }

            ModSupport.Detect();     // 此时所有插件都已加载完，重新判定一次
            L.ApplyFromConfig();     // 游戏语言可能被切换过

            // 命令表自检 + 更新检查（都是静默的，失败不影响使用）
            try
            {
                CommandAudit.Check(ConsoleScript.Commands);
                if (!string.IsNullOrEmpty(CommandAudit.Message)) SetStatus(CommandAudit.Message);
            }
            catch (Exception e)
            {
                GTerminalPlugin.Log.LogWarning("命令表自检异常: " + e.Message);
            }
            UpdateCheck.EnsureStarted(GTerminalPlugin.Instance);
            RefreshCommands(true);
            RebuildLog(true);

            GTerminalPlugin.Log.LogInfo("打开图形终端: 命令数=" + _filtered.Count + "/" + TotalCommands()
                + " 屏幕=" + Screen.width + "x" + Screen.height + " 窗口=" + _rect
                + " 联机mod=" + ModSupport.HasMp + " CUCoreLib=" + ModSupport.HasCoreLib);
        }

        internal void Close()
        {
            IsOpen = false;
            _clearFocus = true;
            _prevActive = false;

            var cs = ConsoleScript.instance;
            if (cs != null)
            {
                cs.active = false;
                if (cs.consoleRect != null)
                    cs.consoleRect.anchoredPosition = new Vector2(cs.consoleRect.anchoredPosition.x, 200f);
            }

            if (_rect != _lastSavedRect)
            {
                _lastSavedRect = _rect;
                GTerminalPlugin.Instance.SaveWindowRect(new Rect(
                    _rect.x / _scale, _rect.y / _scale, _rect.width / _scale, _rect.height / _scale));
            }
        }

        internal void Draw()
        {
            if (Screen.height != _lastScreenHeight)
            {
                float old = _scale;
                _lastScreenHeight = Screen.height;
                RefreshScale();
                if (Mathf.Abs(_scale - old) > 0.001f)
                {
                    _rect = new Rect(_rect.x / old * _scale, _rect.y / old * _scale,
                        _rect.width / old * _scale, _rect.height / old * _scale);
                    _stylesReady = false;
                    _skin = null;
                    GTerminalPlugin.Log.LogInfo("检测到分辨率变化，界面按 " + _scale.ToString("0.00") + " 倍重新缩放。");
                }
            }

            if (_clearFocus)
            {
                _clearFocus = false;
                GUI.FocusControl(null);
            }

            if (!IsOpen || _uiFailed) return;

            // 开关窗口的那个键（默认 ~）不要被输入框吃进去：打开的一瞬间焦点在搜索框上，
            // 不拦的话每次开窗都会多打一个 ~。
            if (Event.current != null && Event.current.type == EventType.KeyDown)
            {
                var k = Event.current.keyCode;
                bool isToggle = k == GTerminalPlugin.ToggleKey.Value.MainKey
                                || k == GTerminalPlugin.FallbackKey.Value.MainKey;

                // 兜底：某些键盘布局下键码不一致，但输入字符还是 ` / ~，也一并吃掉
                if (!isToggle && GTerminalPlugin.ToggleKey.Value.MainKey == KeyCode.BackQuote)
                {
                    char ch = Event.current.character;
                    if (ch == '`' || ch == '~') isToggle = true;
                }

                if (isToggle) Event.current.Use();
            }

            if (Event.current != null && Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Escape || Event.current.character == '\x1b'))
            {
                if (_settingsOpen || _popupOpen)
                {
                    // 面板（设置/取值列表）自己处理 Esc，这里只记一笔，方便排查
                    if (_escLogBudget > 0)
                    {
                        _escLogBudget--;
                        GTerminalPlugin.Log.LogInfo("ESC 按下（面板层）: settings=" + _settingsOpen + " popup=" + _popupOpen);
                    }
                }
                else
                {
                    Close();
                    Event.current.Use();
                    return;
                }
            }

            try
            {
                EnsureStyles();


                if (_focusInputFrames > 0)
                {
                    _focusInputFrames--;
                    GUI.FocusControl("gterm_cmd");
                }
                if (_focusPopupFrames > 0)
                {
                    _focusPopupFrames--;
                    GUI.FocusControl("gt_popup_search");
                }
                if (_focusLogFrames > 0)
                {
                    _focusLogFrames--;
                    string f = GUI.GetNameOfFocusedControl();
                    GTerminalPlugin.Log.LogInfo("打开窗口时 IMGUI 焦点=[" + (f ?? "") + "]（空表示没有控件获得焦点）");
                }

                HandleKeys();
                RefreshCommands(false);
                RebuildLog(false);

                var oldRect = _rect;
                _rect = GUI.Window(WindowId, _rect, DrawContents, L.T(" 图形终端 GTerminal v0.4.2"), _skin.window);
                if (_rect != oldRect)
                {
                    _rect.width = Mathf.Max(640f, _rect.width);
                    _rect.height = Mathf.Max(400f, _rect.height);
                }

                // 拖拽状态统一管理：
                //   IMGUI 的 MouseUp 会被 RepeatButton 吃掉，所以用 Input.GetMouseButton 判断松手，
                //   否则上一次的拖拽模式会一直"沿用"下去（拖完分隔条再拖三角，还在调分隔条）。
                bool holding = Input.GetMouseButton(0);
                if ((_resizing || _splitDrag != 0) && !holding)
                {
                    if (_resizing || _splitDrag != 0) SavePaneSizes();
                    _resizing = false;
                    _splitDrag = 0;
                }
                else if (holding && Event.current.type == EventType.MouseDrag)
                {
                    if (_resizing)
                    {
                        float oldW = Mathf.Max(1f, _rect.width);
                        float oldH = Mathf.Max(1f, _rect.height);

                        _rect.width = Mathf.Clamp(_rect.width + Event.current.delta.x, 640f, Screen.width);
                        _rect.height = Mathf.Clamp(_rect.height + Event.current.delta.y, 400f, Screen.height);

                        // 窗口整体缩放时，三块面板按同比例一起变，而不是只有详情区变宽
                        if (_rect.width != oldW)
                            _listWidth = Mathf.Clamp(_listWidth * (_rect.width / oldW), _fs * 12f, _rect.width - _fs * 16f);
                        if (_rect.height != oldH)
                            _logHeight = Mathf.Clamp(_logHeight * (_rect.height / oldH), _fs * 4f, _rect.height - _fs * 14f);
                    }
                    else if (_splitDrag == 1)
                    {
                        _listWidth = Mathf.Clamp(_listWidth + Event.current.delta.x, _fs * 12f, _rect.width - _fs * 16f);
                    }
                    else if (_splitDrag == 2)
                    {
                        _logHeight = Mathf.Clamp(_logHeight - Event.current.delta.y, _fs * 4f, _rect.height - _fs * 14f);
                    }
                }


            }
            catch (Exception e)
            {
                _uiFailed = true;
                GTerminalPlugin.Log.LogError("图形终端界面异常，已关闭窗口: " + e);
                IsOpen = false;
            }
        }

        private void HandleKeys()
        {
            var e = Event.current;
            if (e == null || e.type != EventType.KeyDown) return;

            if (e.keyCode == KeyCode.Tab)
            {
                CycleSelection(e.shift ? -1 : 1);
                e.Use();
                return;
            }

            if (e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter) return;

            // 回车不再依赖“焦点必须是命令框”：IMGUI 里焦点名在某些情况下取不到，
            // 会导致回车完全失效。这里只排除日志过滤框，其余一律按提交处理。
            string focus = GUI.GetNameOfFocusedControl();
            if (focus == "gterm_logfilter") return;
            if (_popupOpen) return;

            // 空框按回车不做任何事：避免"手滑按一下就把上次选中的命令又跑一遍"
            if (string.IsNullOrEmpty((_input ?? string.Empty).Trim())) return;

            if (_enterLogBudget > 0)
            {
                _enterLogBudget--;
                GTerminalPlugin.Log.LogInfo("回车提交: focus=[" + (focus ?? "") + "] 输入=[" + (_input ?? "") + "]");
            }
            SmartSubmit();
            e.Use();
        }

        private void DrawContents(int id)
        {
            const float pad = 8f;

            if (_settingsOpen)
            {
                DrawSettingsPanel(pad);
                GUI.DragWindow(new Rect(0f, 0f, _rect.width, _titleH));
                return;
            }

            // 弹窗打开时独占绘制：不画下面的列表/日志，避免它们的滚动区抢走滚轮和滚动条拖拽事件
            if (_popupOpen)
            {
                DrawPopupExclusive(pad);
                GUI.DragWindow(new Rect(0f, 0f, _rect.width, _titleH));
                return;
            }
            float w = _rect.width - pad * 2f;
            float h = _rect.height - _titleH - pad;

            GUILayout.BeginArea(new Rect(pad, _titleH, w, h));

            // 一行搞定：搜索 + 执行 二合一
            GUILayout.BeginHorizontal(GUILayout.Height(_rowH));
            GUILayout.Label(_filtered.Count + "/" + TotalCommands(), _dimLabel, GUILayout.Width(_fs * 4.6f));
            GUI.SetNextControlName("gterm_cmd");
            string nv = GUILayout.TextField(_input ?? string.Empty, _inputStyle, GUILayout.Height(_rowH - 2f));
            if (nv != _input)
            {
                _input = nv;
                _userPickedSelection = false;
                RefreshCommands(true);
                _listScroll = Vector2.zero;
            }

            if (GUILayout.Button(HistoryStore.IsFavorite(_input) ? "★" : "☆", _skin.button, GUILayout.Width(_rowH)))
                HistoryStore.ToggleFavorite(_input);
            if (GUILayout.Button(L.T("执行"), _skin.button, GUILayout.Width(_fs * 4f)))
                ExecuteInput();
            if (GTerminalPlugin.ShowVanillaButton.Value && GUILayout.Button(L.T("原版"), _skin.button, GUILayout.Width(_fs * 3.4f)))
                GTerminalPlugin.Instance.ToggleVanillaConsole();
            if (GUILayout.Button("×", _skin.button, GUILayout.Width(_rowH)))
                Close();
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);

            // 中间：命令列表 + 详情
            float midH = h - _rowH - _logHeight - 12f;
            if (midH < 120f) midH = 120f;

            GUILayout.BeginHorizontal(GUILayout.Height(midH));

            GUILayout.BeginVertical(_skin.box, GUILayout.Width(_listWidth), GUILayout.Height(midH));
            GUILayout.BeginHorizontal(GUILayout.Height(_fs + 8f));
            DrawModeButton(L.T("命令"), ListMode.Commands);
            DrawModeButton(L.T("历史"), ListMode.History);
            DrawModeButton(L.T("收藏"), ListMode.Favorites);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(L.T("设置"), _smallButton, GUILayout.Width(_fs * 3.4f))) OpenSettings();
            GUILayout.EndHorizontal();
            if (_listMode == ListMode.Commands) DrawSourceFilterBar();
            else
            {
                GUILayout.BeginHorizontal(GUILayout.Height(_fs + 4f));
                GUILayout.Label(_listMode == ListMode.History
                    ? (L.T("历史 ") + HistoryStore.History.Count + L.T(" 条"))
                    : (L.T("收藏 ") + HistoryStore.Favorites.Count + L.T(" 条")), _dimLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(L.T("清空"), _smallButton, GUILayout.Width(_fs * 3.2f)))
                {
                    if (_listMode == ListMode.History) HistoryStore.History.Clear();
                    else HistoryStore.Favorites.Clear();
                    HistoryStore.Save();
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.Space(2f);
            _listScroll = GUILayout.BeginScrollView(_listScroll, false, true);
            if (_listMode == ListMode.Commands) DrawCommandList();
            else if (_listMode == ListMode.History) DrawLineList(HistoryStore.History, L.T("还没有历史记录。执行过的命令会出现在这里。"));
            else DrawLineList(HistoryStore.Favorites, L.T("还没有收藏。点输入行右边的 ☆ 把当前命令收藏起来。"));
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            var vsplit = GUILayoutUtility.GetRect(6f, midH);
            if (GUI.RepeatButton(vsplit, GUIContent.none, _splitter)) { _splitDrag = 1; _resizing = false; }

            GUILayout.BeginVertical(_skin.box, GUILayout.ExpandWidth(true), GUILayout.Height(midH));
            _detailScroll = GUILayout.BeginScrollView(_detailScroll, false, true);
            if (_selected == null)
            {
                GUILayout.Label(L.T("在左边的列表里选一个命令。"), _dimLabel);
            }
            else
            {
                GUILayout.Label(_selected.name, _titleLabel);
                GUILayout.Label(L.T("来源：") + SourceDisplay(CommandSources.Of(_selected.name))
                    + (_selected.custom ? L.T("（mod 注册）") : string.Empty), _dimLabel);
                GUILayout.Label(L.T("用法：") + _selected.GetShortDescription(false), _usageLabel);
                GUILayout.Space(4f);
                DrawArgForm(_selected);
                GUILayout.Space(4f);
                GUILayout.Label(L.T("说明"), _sectionLabel);
                string rawDesc = StripTags(_selected.description);
                string zhDesc = L.D(rawDesc);
                GUILayout.Label(string.IsNullOrEmpty(rawDesc) ? L.T("（没有说明）") : zhDesc, _wrapLabel);
                if (!L.En && !string.IsNullOrEmpty(rawDesc) && zhDesc != rawDesc)
                    GUILayout.Label(L.T("原文：") + rawDesc, _dimLabel);
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();

            var hsplit = GUILayoutUtility.GetRect(0f, 6f, GUILayout.ExpandWidth(true));
            if (GUI.RepeatButton(hsplit, GUIContent.none, _splitter)) { _splitDrag = 2; _resizing = false; }

            // 日志
            GUILayout.BeginVertical(_skin.box, GUILayout.Height(_logHeight));
            GUILayout.BeginHorizontal(GUILayout.Height(_fs + 6f));
            GUILayout.Label(L.T("输出"), _sectionLabel, GUILayout.Width(_fs * 2.2f));
            if (GUILayout.Button(L.T("全部"), _logErrorsOnly ? _boolOff : _boolOn, GUILayout.Width(_fs * 2.8f)))
            {
                _logErrorsOnly = false;
                RebuildLog(true);
            }
            if (GUILayout.Button(L.T("错误"), _logErrorsOnly ? _boolOn : _boolOff, GUILayout.Width(_fs * 2.8f)))
            {
                _logErrorsOnly = true;
                RebuildLog(true);
            }
            GUI.SetNextControlName("gterm_logfilter");
            string lq = GUILayout.TextField(_logQuery ?? string.Empty, _searchStyle, GUILayout.Height(_fs + 4f), GUILayout.Width(_fs * 9f));
            if (lq != _logQuery)
            {
                _logQuery = lq;
                RebuildLog(true);
                _logFollow = true;
            }
            if (GUILayout.Button(L.T("复制"), _smallButton, GUILayout.Width(_fs * 3.2f)))
            {
                GUIUtility.systemCopyBuffer = _logText ?? string.Empty;
                SetStatus(L.T("输出已复制到剪贴板"));
            }
            if (GUILayout.Button(L.T("清空"), _smallButton, GUILayout.Width(_fs * 3.2f))) ClearLog();
            if (GUILayout.Button(L.T("导出"), _smallButton, GUILayout.Width(_fs * 3.2f))) ExportLog();
            if (GUILayout.Button(L.T("↓最新"), _smallButton, GUILayout.Width(_fs * 4f)))
            {
                _logFollow = true;
                _logScrolledVersion = -1;   // 下一帧强制跟到底
            }
            GUILayout.FlexibleSpace();
            if (!string.IsNullOrEmpty(_status) && Time.realtimeSinceStartup < _statusUntil)
                GUILayout.Label(_status, _dimLabel);
            GUILayout.EndHorizontal();
            // 只在“有新内容”时自动滚到底：以前每帧强制到底，滚轮一动就被拉回去，看起来像滚轮失效
            if (_logFollow && _logVersion != _logScrolledVersion)
            {
                _logScroll.y = float.MaxValue;
                _logScrolledVersion = _logVersion;
            }
            if (_logFollow && Input.mouseScrollDelta.y > 0.01f) _logFollow = false;   // 往上滚 → 停止跟随
            _logScroll = GUILayout.BeginScrollView(_logScroll, false, true);
            GUILayout.Label(_logText, _logLabel);
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            GUILayout.EndArea();


            // 右下角拖拽改大小
            var grip = new Rect(_rect.width - 20f, _rect.height - 20f, 18f, 18f);
            GUI.DrawTexture(grip, _gripTex);
            if (GUI.RepeatButton(grip, GUIContent.none, _bare)) { _resizing = true; _splitDrag = 0; }

            GUI.DragWindow(new Rect(0f, 0f, _rect.width, _titleH));
        }

        private void DrawArgumentList(Command cmd)
        {
            var args = cmd.argDescription;
            if (args == null || args.Length == 0)
            {
                GUILayout.Label(L.T("这个命令不需要参数。"), _dimLabel);
                return;
            }

            GUILayout.Label(L.T("参数"), _sectionLabel);
            for (int i = 0; i < args.Length; i++)
            {
                string argName = args[i].Item1;
                string desc = Tr.Get(args[i].Item2);
                string line = string.IsNullOrEmpty(desc) ? argName : argName + "  —  " + desc;
                GUILayout.Label(StripTags(line), _wrapLabel);
            }
        }

        private static string SourceDisplay(string key)
        {
            if (key == CommandSources.Mp) return L.T("联机");
            if (key == CommandSources.CoreLib) return "CUCoreLib";
            return L.T("本体");
        }

        private string BuildCaption(Command cmd)
        {
            string q = QueryToken(_input);
            var sb = new StringBuilder();
            sb.Append(Highlight(cmd.name, q));
            var args = cmd.argDescription;
            if (args != null)
                for (int i = 0; i < args.Length; i++)
                    sb.Append(" [").Append(Highlight(args[i].Item1, q)).Append(']');

            string extra = L.D(StripTags(cmd.description));
            if (!string.IsNullOrEmpty(extra))
            {
                // 不用外层灰色包住高亮，避免 IMGUI 富文本嵌套 color 标签表现异常
                sb.Append(" <color=#7d8b8b>·</color> ");
                sb.Append(Highlight(extra.Length > 42 ? extra.Substring(0, 42) + "…" : extra, q));
            }
            return sb.ToString();
        }

        /// <summary>把搜索词包成高亮色（IMGUI 富文本）。</summary>
        /// <summary>搜索高亮：只给命中的字符上色，不扩词。</summary>
        private static string Highlight(string s, string q)
        {
            if (string.IsNullOrEmpty(s) || string.IsNullOrEmpty(q)) return s;
            var sb = new StringBuilder();
            int i = 0;
            while (true)
            {
                int jj = s.IndexOf(q, i, StringComparison.OrdinalIgnoreCase);
                if (jj < 0)
                {
                    sb.Append(s.Substring(i));
                    break;
                }
                sb.Append(s.Substring(i, jj - i));
                sb.Append("<color=#ffd479>").Append(s.Substring(jj, q.Length)).Append("</color>");
                i = jj + q.Length;
            }
            return sb.ToString();
        }

        /// <summary>点列表：把命令名填进框里并同步表单。</summary>
        private void SelectCommand(Command cmd)
        {
            _selected = cmd;
            ResetForm(cmd);
            RebuildInputFromForm();
            RefreshCommands(true);   // 框里的字变成了命令名，列表跟着重新筛
            // 不自动聚焦输入框：焦点一进来 IMGUI 就会按上次的选区画高亮，
            // 看起来像“只选中了命令名的一部分”。需要编辑时点一下输入框即可。
        }

        /// <summary>Tab 切换选中：只改右侧显示的命令，不动框里的搜索文字。</summary>
        private void SelectSilent(Command cmd)
        {
            _selected = cmd;
            ResetForm(cmd);
        }

        /// <summary>Tab / Shift+Tab 在筛选结果里移动选中项。</summary>
        private void CycleSelection(int dir)
        {
            if (_filtered.Count == 0) return;
            int idx = _selected != null ? _filtered.IndexOf(_selected) : -1;
            if (idx < 0) idx = dir > 0 ? 0 : _filtered.Count - 1;
            else idx = (idx + dir + _filtered.Count) % _filtered.Count;

            SelectSilent(_filtered[idx]);
            _userPickedSelection = true;
            SetStatus(L.T("选中: ") + _filtered[idx].name + L.T("（回车执行）"));

            // 粗略把选中项滚进视野
            float rowH = _fs + 11f;
            float target = idx * rowH;
            if (target < _listScroll.y) _listScroll.y = target;
            else if (target + rowH > _listScroll.y + 260f * _scale) _listScroll.y = target - 200f * _scale;
        }

        private static string QueryToken(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            text = text.Trim();
            int sp = text.IndexOf(' ');
            return sp < 0 ? text : text.Substring(0, sp);
        }

        /// <summary>
        /// 回车 / 点执行：
        ///   框里的首词是完整命令名 → 执行整行；
        ///   否则执行当前选中的命令（用表单里的参数）；
        ///   都没选中就提示。
        /// </summary>
        private void SmartSubmit()
        {
            string line = (_input ?? string.Empty).Trim();

            if (line.Length > 0)
            {
                string tok = QueryToken(line);
                Command exact = null;
                try
                {
                    exact = ConsoleScript.SearchExact(tok);
                }
                catch
                {
                    // 命令表还没就绪
                }

                if (exact != null)
                {
                    ExecuteLine(line);
                    return;
                }
            }

            if (_selected != null && _userPickedSelection)
            {
                ExecuteLine(BuildCommandLine());
                _userPickedSelection = false;   // 执行一次就清掉，连按并不会重跑
                return;
            }

            SetStatus(line.Length == 0 ? L.T("先输入命令") : L.T("没有匹配的命令: ") + QueryToken(line));
        }

        /// <summary>按表单内容拼出命令行，但不写回输入框。</summary>
        private string BuildCommandLine()
        {
            if (_selected == null) return string.Empty;
            var parts = new List<string>();
            parts.Add(_selected.name);
            for (int i = 0; i < _argVals.Count; i++)
            {
                string v = (_argVals[i] ?? string.Empty).Trim();
                if (v.Length == 0) break;
                parts.Add(v);
            }
            return string.Join(" ", parts.ToArray());
        }

        private void ExecuteInput()
        {
            SmartSubmit();
        }

        private void ExecuteLine(string line)
        {
            line = (line ?? string.Empty).Trim();

            var cs = ConsoleScript.instance;
            if (cs == null)
            {
                SetStatus(L.T("游戏控制台还没实例化"));
                return;
            }
            if (line.Length == 0)
            {
                SetStatus(L.T("先输入或选一个命令"));
                return;
            }

            try
            {
                cs.active = true;
                cs.ExecuteCommand(line);
                HistoryStore.AddHistory(line);
                SetStatus(L.T("已执行: ") + line);
                _focusInputFrames = 2;
                RebuildLog(true);
            }
            catch (Exception e)
            {
                _ownLog.Add("<color=#ff6b6b>执行异常: " + e.Message + "</color>");
                if (_ownLog.Count > 20) _ownLog.RemoveAt(0);
                RebuildLog(true);
                GTerminalPlugin.Log.LogError("执行命令失败: " + line + " -> " + e);
            }
        }

        internal void SuppressAutoOpen(float seconds)
        {
            _suppressVanillaUntil = Time.realtimeSinceStartup + seconds;
        }

        private void SetStatus(string s)
        {
            _status = s;
            _statusUntil = Time.realtimeSinceStartup + 3f;
        }

        private static int TotalCommands()
        {
            try
            {
                return ConsoleScript.Commands != null ? ConsoleScript.Commands.Count : 0;
            }
            catch
            {
                return 0;
            }
        }

        private void RefreshCommands(bool force)
        {
            List<Command> all;
            try
            {
                all = ConsoleScript.Commands;
            }
            catch
            {
                return;
            }

            int count = all != null ? all.Count : 0;
            if (!force && count == _lastCmdCount && QueryToken(_input) == _lastSearch
                && _sourceFilter == _lastSourceFilter && _hideDev == _lastHideDev) return;

            _lastCmdCount = count;
            _lastSearch = QueryToken(_input);
            _lastSourceFilter = _sourceFilter;
            _lastHideDev = _hideDev;
            _filtered.Clear();
            if (all == null) return;

            string q = QueryToken(_input);
            for (int i = 0; i < all.Count; i++)
            {
                var cmd = all[i];
                if (cmd == null) continue;
                string src = CommandSources.Of(cmd.name);
                // 防御：属于"没装的 mod"的命令不显示（正常情况它压根不会注册进来）
                if (!ModSupport.IsAvailable(src)) continue;
                if (_sourceFilter != "all" && src != _sourceFilter) continue;
                if (_hideDev && IsDevCommand(cmd)) continue;
                if (q.Length == 0 || Matches(cmd, q)) _filtered.Add(cmd);
            }
            // 排序：命令名命中的优先，其次才是只有说明/参数命中的
            _filtered.Sort((a, b) =>
            {
                int ra = Rank(a, q);
                int rb = Rank(b, q);
                if (ra != rb) return ra - rb;
                return string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase);
            });

            // 默认选中第一条，右侧直接展示它的说明和参数
            if (_selected == null || !_filtered.Contains(_selected))
            {
                _selected = _filtered.Count > 0 ? _filtered[0] : null;
                _userPickedSelection = false;
                if (_selected != null) ResetForm(_selected);
            }
        }

        private static int Rank(Command c, string q)
        {
            if (string.IsNullOrEmpty(q)) return 0;
            if (c.name.StartsWith(q, StringComparison.OrdinalIgnoreCase)) return 0;
            if (c.name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return 1;
            return 2;
        }

        private static bool Matches(Command cmd, string q)
        {
            if (!string.IsNullOrEmpty(cmd.name) && cmd.name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (!string.IsNullOrEmpty(cmd.description) && cmd.description.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            string zh = Tr.Get(cmd.description);
            if (zh != null && zh.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            var args = cmd.argDescription;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (!string.IsNullOrEmpty(args[i].Item1) && args[i].Item1.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
                }
            }
            return false;
        }

        private static bool IsDevCommand(Command cmd)
        {
            if (!string.IsNullOrEmpty(cmd.description)
                && cmd.description.StartsWith("MP dev", StringComparison.OrdinalIgnoreCase)) return true;
            string zh = Tr.Get(cmd.description);
            return zh != null && zh.IndexOf("开发用", StringComparison.Ordinal) >= 0;
        }

        private static bool IsErrorLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            if (s.IndexOf("<color=red>", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (s.IndexOf("<color=orange>", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            string l = s.ToLowerInvariant();
            return l.IndexOf("exception", StringComparison.Ordinal) >= 0
                || l.IndexOf("failed", StringComparison.Ordinal) >= 0
                || l.IndexOf("invalid command", StringComparison.Ordinal) >= 0;
        }

        private void ExportLog()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine(L.T("# GTerminal 输出导出 ") + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                sb.AppendLine(L.T("# 界面过滤: ") + (_logErrorsOnly ? L.T("仅错误") : L.T("全部")) + L.T(" / 关键词: ") + (_logQuery ?? ""));
                sb.AppendLine();
                for (int i = 0; i < _ownLog.Count; i++) sb.AppendLine(_ownLog[i]);
                var cs = ConsoleScript.instance;
                if (cs != null && cs.logs != null)
                    for (int i = 0; i < cs.logs.Count; i++) sb.AppendLine(StripTags(cs.logs[i]));

                string name = "gterminal_log_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt";
                string path = System.IO.Path.Combine(BepInEx.Paths.ConfigPath, name);
                System.IO.File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
                SetStatus(L.T("已导出: ") + name);
            }
            catch (Exception e)
            {
                SetStatus(L.T("导出失败: ") + e.Message);
            }
        }

        private void ClearLog()
        {
            _ownLog.Clear();
            try
            {
                var cs = ConsoleScript.instance;
                if (cs != null && cs.logs != null) cs.logs.Clear();
            }
            catch (Exception e)
            {
                GTerminalPlugin.Log.LogWarning("清空日志失败: " + e.Message);
            }
            RebuildLog(true);
            SetStatus(L.T("输出已清空"));
        }

        private void RebuildLog(bool force)
        {
            var cs = ConsoleScript.instance;
            var logs = cs != null ? cs.logs : null;
            int count = logs != null ? logs.Count : 0;
            string key = (_logErrorsOnly ? "E" : "A") + "|" + (_logQuery ?? string.Empty);
            if (!force && count == _lastLogCount && key == _lastLogKey) return;

            _lastLogCount = count;
            _lastLogKey = key;

            string q = (_logQuery ?? string.Empty).Trim();
            var sb = new StringBuilder();
            int shown = 0;

            for (int i = 0; i < _ownLog.Count; i++)
            {
                string line = _ownLog[i];
                if (!PassLogFilter(line, q)) continue;
                sb.AppendLine(line);
                shown++;
            }
            if (logs != null)
            {
                int start = Mathf.Max(0, logs.Count - 200);
                for (int i = start; i < logs.Count; i++)
                {
                    string line = StripTags(logs[i]);
                    if (!PassLogFilter(line, q)) continue;
                    sb.AppendLine(line);
                    shown++;
                }
            }
            _logText = sb.ToString();
            _logVersion++;

            if (!string.IsNullOrEmpty(q) || _logErrorsOnly)
                _logText += Environment.NewLine + L.T("（已过滤，显示 ") + shown + L.T(" 行）");
        }

        private bool PassLogFilter(string line, string q)
        {
            if (_logErrorsOnly && !IsErrorLine(line)) return false;
            if (q.Length > 0 && line.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) return false;
            return true;
        }

        private static readonly Regex AlphaTag = new Regex(@"<alpha=#[0-9A-Fa-f]{2}>", RegexOptions.Compiled);

        private static string StripTags(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return AlphaTag.Replace(s, string.Empty);
        }

        private static float ListWidthCfg_
        {
            get { try { return GTerminalPlugin.ListWidthCfg.Value; } catch { return 0f; } }
        }

        private static float LogHeightCfg_
        {
            get { try { return GTerminalPlugin.LogHeightCfg.Value; } catch { return 0f; } }
        }

        private void SavePaneSizes()
        {
            try
            {
                GTerminalPlugin.ListWidthCfg.Value = _listWidth / _scale;
                GTerminalPlugin.LogHeightCfg.Value = _logHeight / _scale;
                GTerminalPlugin.Instance.SaveConfig();
            }
            catch (Exception e)
            {
                GTerminalPlugin.Log.LogWarning("保存面板尺寸失败: " + e.Message);
            }
        }

        private void EnsureStyles()
        {
            if (_stylesReady && _skin != null) return;

            string[] names = { GTerminalPlugin.FontName.Value, "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Arial Unicode MS", "Arial" };
            try
            {
                _font = Font.CreateDynamicFontFromOSFont(names, GTerminalPlugin.FontSize.Value);
            }
            catch (Exception e)
            {
                GTerminalPlugin.Log.LogWarning("创建中文字体失败，回退默认字体: " + e.Message);
            }

            _skin = UnityEngine.Object.Instantiate(GUI.skin);
            if (_font != null) _skin.font = _font;

            // IMGUI 的文本选区颜色来自皮肤；游戏皮肤是偏红的，换成我们的绿色系
            if (_skin.settings != null)
            {
                _skin.settings.selectionColor = new Color(0.26f, 0.62f, 0.50f, 0.55f);
                _skin.settings.cursorColor = new Color(0.85f, 1f, 0.92f);
            }

            int fs = Mathf.Clamp(Mathf.RoundToInt(GTerminalPlugin.FontSize.Value * _scale), 10, 48);

            // 字号决定其它尺寸，保证放大字号后不会互相压住
            _fs = fs;
            _rowH = Mathf.Max(26f, fs + 12f);
            _titleH = Mathf.Max(24f, fs + 10f);
            _listWidth = ListWidthCfg_ > 0f ? ListWidthCfg_ * _scale : Mathf.Clamp(fs * 20f, 340f, 560f);
            _logHeight = LogHeightCfg_ > 0f ? LogHeightCfg_ * _scale : Mathf.Max(150f, fs * 9f);

            _skin.window.normal.background = MakeTex(new Color(0.055f, 0.075f, 0.08f, 0.96f));
            _skin.window.border = new RectOffset(6, 6, 6, 6);
            _skin.window.padding = new RectOffset(8, 8, 24, 8);
            _skin.window.fontSize = fs + 1;
            _skin.window.fontStyle = FontStyle.Bold;
            _skin.window.normal.textColor = new Color(0.72f, 0.92f, 0.86f);

            _skin.box.normal.background = MakeTex(new Color(0.09f, 0.12f, 0.13f, 0.98f));
            _skin.box.border = new RectOffset(4, 4, 4, 4);
            _skin.box.padding = new RectOffset(6, 6, 6, 6);

            _skin.button.normal.background = MakeTex(new Color(0.16f, 0.22f, 0.22f, 1f));
            _skin.button.hover.background = MakeTex(new Color(0.24f, 0.34f, 0.32f, 1f));
            _skin.button.active.background = MakeTex(new Color(0.30f, 0.46f, 0.40f, 1f));
            _skin.button.normal.textColor = new Color(0.82f, 0.92f, 0.90f);
            _skin.button.fontSize = fs;

            _skin.textField.normal.background = MakeTex(new Color(0.03f, 0.05f, 0.05f, 1f));
            _skin.textField.focused.background = MakeTex(new Color(0.05f, 0.08f, 0.08f, 1f));
            _skin.textField.normal.textColor = new Color(0.86f, 0.97f, 0.93f);
            _skin.textField.fontSize = fs;

            _skin.label.fontSize = fs;
            _skin.label.richText = true;

            _titleLabel = new GUIStyle(_skin.label);
            _titleLabel.fontSize = fs + 5;
            _titleLabel.fontStyle = FontStyle.Bold;
            _titleLabel.richText = true;
            _titleLabel.normal.textColor = new Color(0.70f, 0.95f, 0.85f);

            _sectionLabel = new GUIStyle(_skin.label);
            _sectionLabel.fontSize = fs;
            _sectionLabel.fontStyle = FontStyle.Bold;
            _sectionLabel.normal.textColor = new Color(0.56f, 0.78f, 0.72f);

            _dimLabel = new GUIStyle(_skin.label);
            _dimLabel.fontSize = Mathf.Max(10, fs - 2);
            _dimLabel.normal.textColor = new Color(0.55f, 0.62f, 0.62f);

            _wrapLabel = new GUIStyle(_skin.label);
            _wrapLabel.wordWrap = true;
            _wrapLabel.richText = true;
            _wrapLabel.fontSize = fs;
            _wrapLabel.normal.textColor = new Color(0.85f, 0.92f, 0.90f);

            _logLabel = new GUIStyle(_skin.label);
            _logLabel.fontSize = Mathf.Max(10, fs - 1);
            _logLabel.richText = true;
            _logLabel.wordWrap = true;
            _logLabel.normal.textColor = new Color(0.72f, 0.85f, 0.80f);

            _listStyle = new GUIStyle(_skin.button);
            _listStyle.alignment = TextAnchor.MiddleLeft;
            _listStyle.richText = true;
            _listStyle.wordWrap = false;
            _listStyle.clipping = TextClipping.Clip;
            _listStyle.fontSize = Mathf.Max(10, fs - 1);
            _listStyle.padding = new RectOffset(6, 6, 2, 2);

            _usageLabel = new GUIStyle(_skin.label);
            _usageLabel.wordWrap = true;
            _usageLabel.richText = true;
            _usageLabel.fontSize = fs;
            _usageLabel.fontStyle = FontStyle.Bold;
            _usageLabel.normal.textColor = new Color(0.72f, 0.95f, 0.86f);

            _searchStyle = new GUIStyle(_skin.textField);
            _searchStyle.fontSize = fs;

            _inputStyle = new GUIStyle(_skin.textField);
            _inputStyle.fontSize = fs;

            _smallButton = new GUIStyle(_skin.button);
            _smallButton.fontSize = Mathf.Max(9, fs - 3);

            // 布尔参数的两个格子：选中态用明显更亮的底色，一眼能看出当前值
            _boolOn = new GUIStyle(_skin.button);
            _boolOn.normal.background = MakeTex(new Color(0.20f, 0.52f, 0.42f, 1f));
            _boolOn.hover.background = MakeTex(new Color(0.26f, 0.62f, 0.50f, 1f));
            _boolOn.active.background = MakeTex(new Color(0.30f, 0.70f, 0.56f, 1f));
            _boolOn.normal.textColor = new Color(0.20f, 0.14f, 0.10f);
            _boolOn.fontStyle = FontStyle.Bold;
            _boolOff = new GUIStyle(_skin.button);

            _splitter = new GUIStyle();
            _splitter.normal.background = MakeTex(new Color(0.13f, 0.17f, 0.17f, 1f));
            _splitter.hover.background = MakeTex(new Color(0.26f, 0.42f, 0.38f, 1f));
            _splitter.active.background = MakeTex(new Color(0.32f, 0.52f, 0.46f, 1f));

            _bare = new GUIStyle();
            _bare.normal.background = null;
            _bare.hover.background = null;
            _bare.active.background = null;

            _gripTex = MakeTriangleTex(18, new Color(0.95f, 0.78f, 0.35f, 1f));

            _rowSelected = new GUIStyle(_listStyle);
            _rowSelected.normal.background = MakeTex(new Color(0.16f, 0.42f, 0.34f, 1f));
            _rowSelected.hover.background = MakeTex(new Color(0.20f, 0.50f, 0.40f, 1f));
            _rowSelected.normal.textColor = new Color(0.92f, 1f, 0.96f);

            // “隐藏开发”是开关不是筛选项：单独一套琥珀色，和绿色的来源筛选区分开
            _devOff = new GUIStyle(_skin.button);
            _devOff.normal.background = MakeTex(new Color(0.22f, 0.17f, 0.09f, 1f));
            _devOff.hover.background = MakeTex(new Color(0.34f, 0.26f, 0.13f, 1f));
            _devOff.active.background = MakeTex(new Color(0.42f, 0.32f, 0.16f, 1f));
            _devOff.normal.textColor = new Color(0.95f, 0.80f, 0.45f);
            _devOff.fontSize = Mathf.Max(9, fs - 2);

            _devOn = new GUIStyle(_devOff);
            _devOn.normal.background = MakeTex(new Color(0.62f, 0.45f, 0.16f, 1f));
            _devOn.hover.background = MakeTex(new Color(0.72f, 0.55f, 0.22f, 1f));
            _devOn.active.background = MakeTex(new Color(0.80f, 0.62f, 0.26f, 1f));
            _devOn.normal.textColor = new Color(0.10f, 0.07f, 0.04f);

            _stylesReady = true;

            GTerminalPlugin.Log.LogInfo("界面样式初始化完成: 字体=" + (_font != null ? _font.name : "默认")
                + " 字号=" + fs + " 屏幕=" + Screen.width + "x" + Screen.height);
        }

        /// <summary>右下角那种“斜三角”拖拽柄贴图。</summary>
        private static Texture2D MakeTriangleTex(int size, Color c)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // 屏幕坐标 y 向下：右下三角 = x + (size-1-y) >= size
                    bool inside = (x + (size - 1 - y)) >= size;
                    t.SetPixel(x, y, inside ? c : new Color(0, 0, 0, 0));
                }
            }
            t.Apply();
            t.hideFlags = HideFlags.HideAndDontSave;
            return t;
        }

        private static Texture2D MakeTex(Color c)
        {
            // 16x16 保证 9 宫格（border）有效，避免 1x1 纹理配 border 产生渲染错误。
            const int size = 16;
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            for (int i = 0; i < px.Length; i++) px[i] = c;
            t.SetPixels(px);
            t.Apply();
            t.hideFlags = HideFlags.HideAndDontSave;
            return t;
        }
    }
}

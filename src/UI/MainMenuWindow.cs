using System;
using System.Collections.Generic;
using Config;
using Sdk;
using StudentAgeDebugMod.Core;
using TheEntity;
using UnityEngine;

namespace StudentAgeDebugMod.UI
{
    /// <summary>
    /// 主窗口（方案三 · 三栏主从工作台 Master-Detail 骨架）：
    /// - 左侧精简导航栏（132px，无滚动条、零黑条）；
    /// - 右侧 816px 工作区由各业务页签划分为「中栏紧凑索引/列表 + 右栏固定详情与操作工作台」，彻底消灭展开跳动与右边缘裁切。
    /// </summary>
    public sealed class MainMenuWindow
    {
        private enum WindowResizeMode
        {
            None,
            Right,
            Bottom,
            Corner
        }

        private const int WindowId = 20261213;
        private const float LeftSidebarWidth = 132f;
        private const float ResizeEdgeThickness = 8f;
        private const float ResizeCornerSize = 16f;

        private WindowResizeMode _resizeMode = WindowResizeMode.None;
        private Vector2 _resizeStartMouse;
        private float _resizeStartW;
        private float _resizeStartH;
        private bool _hoverRightEdge;
        private bool _hoverBottomEdge;
        private bool _hoverCorner;

        public bool IsResizingOrDraggingSplitter => _resizeMode != WindowResizeMode.None || UiTheme.IsDraggingSplitter;

        public Rect GetEffectiveBlockerRect()
        {
            if (IsResizingOrDraggingSplitter)
            {
                // 边缘或分栏拖拽过程中轻微外扩拦截区域，防止快速拖动越界误点背后游戏界面
                return new Rect(
                    Mathf.Max(0f, WindowRect.x - 16f),
                    Mathf.Max(0f, WindowRect.y - 16f),
                    WindowRect.width + 32f,
                    WindowRect.height + 32f);
            }
            return WindowRect;
        }

        public void ResetWindowLayout()
        {
            ModState.ResetWindowLayoutToDefault();
            _resizeMode = WindowResizeMode.None;
            UiTheme.ResetSplitterDrag();
            ModState.SetStatus(
                $"已恢复默认窗口尺寸 ({ModState.DefaultWindowWidth:F0}×{ModState.DefaultWindowHeight:F0}) 与默认分栏比例",
                source: "UI");
        }

        private static readonly string[] TabNames =
        {
            "1. 常用总控",
            "2. 剧情事件",
            "3. 属性Buff",
            "4. 学业结局",
            "5. 伙伴雷达",
            "6. 物品书库",
            "7. 实验诊断"
        };

        private int _activeTab;
        public Rect WindowRect = new Rect(60f, 36f, 1040f, 720f);

        // 顶部沙盒二次确认 & 快照抽屉
        private bool _confirmDisableSandbox;
        private bool _showSnapshotDropdown;
        private string _snapshotNoteInput = "";

        // Tab 1（常用总控：中栏开关 + 右栏调控）
        private string _simWeekInput = "3";
        private Vector2 _tab1MidScroll;
        private Vector2 _tab1DetailScroll;

        // Tab 2（剧情事件：中栏紧凑列表 + 右栏详情与触发台）
        private SearchCatalogType _storyCatalog = SearchCatalogType.Event;
        private string _storySearchInput = "";
        private string _appliedStoryQuery = "";
        private SearchCatalogType _appliedStoryCatalog = SearchCatalogType.Event;
        private int _appliedStoryCacheVersion = -1;
        private float _storyDebounceUntil;
        private bool _storyFilterDirty = true;
        private readonly List<SearchEntry> _storyMatchedCache = new List<SearchEntry>(256);
        private int _storyPage;
        private const int StoryPageSize = 40;
        private int _storySelectedIndex = 0;
        private Vector2 _storyMasterScroll;
        private Vector2 _storyDetailScroll;

        // Tab 3（属性 / Buff / 乘区：中栏列表 + 右栏固定操作台）
        private int _tab3SubMode; // 0=属性 1=状态Buff 2=乘区透视
        private int _attrFilterCategory;
        private string _attrSearchQuery = "";
        private string _appliedAttrQuery = "";
        private float _attrDebounceUntil;
        private string _attrCustomValue = "100";
        private int _selectedAttrId = 1;
        private Vector2 _attrMasterScroll;

        private string _stateSearchQuery = "";
        private string _appliedStateQuery = "";
        private float _stateDebounceUntil;
        private string _stateDurationInput = "0";
        private bool _onlyActiveState;
        private int _lastActiveStateCount = -1;
        private int _statePage;
        private const int StatePageSize = 35;
        private readonly List<PersonStateCfg> _stateFiltered = new List<PersonStateCfg>(128);
        private bool _stateListDirty = true;
        private int _selectedStateId = -1;
        private Vector2 _stateMasterScroll;

        private int _incSelectedAttrId = 1;
        private string _incCustomAttrInput = "1";
        private string _incCustomTypeInput = "";
        private string _incSearchQuery = "";
        private List<IncreaserEntryInfo> _incCachedList = new List<IncreaserEntryInfo>();
        private bool _incNeedsRefresh = true;
        private ulong _selectedIncUid;
        private Vector2 _incMasterScroll;
        private Vector2 _tab3DetailScroll;

        // 业务页签视图（全部采用三栏主从工作台布局）
        private readonly Tab4StudyView _tab4 = new Tab4StudyView();
        private readonly Tab5RelationView _tab5 = new Tab5RelationView();
        private readonly Tab6BagBookView _tab6 = new Tab6BagBookView();
        private readonly Tab7LabConsoleView _tab7 = new Tab7LabConsoleView();

        public void Draw(float uiScale)
        {
            float virtW = Screen.width / uiScale;
            float virtH = Screen.height / uiScale;
            float maxW = Mathf.Max(ModState.MinWindowWidth, virtW - 12f);
            float maxH = Mathf.Max(ModState.MinWindowHeight, virtH - 12f);

            // 若未在拖拽中，同步用户持久化尺寸并钳制到当前屏幕可视范围内
            if (_resizeMode == WindowResizeMode.None)
            {
                WindowRect.width = Mathf.Clamp(ModState.CustomWindowWidth, Mathf.Min(ModState.MinWindowWidth, maxW), maxW);
                WindowRect.height = Mathf.Clamp(ModState.CustomWindowHeight, Mathf.Min(ModState.MinWindowHeight, maxH), maxH);
            }

            WindowRect.x = Mathf.Clamp(WindowRect.x, 4f, Mathf.Max(4f, virtW - WindowRect.width - 4f));
            WindowRect.y = Mathf.Clamp(WindowRect.y, 4f, Mathf.Max(4f, virtH - WindowRect.height - 4f));

            // 先处理窗口右边缘/下边缘/右下角拖拽热区（位于虚拟屏幕坐标空间，避免被 GUI.Window 吞事件或拖出边缘卡顿）
            HandleWindowResizeInput(maxW, maxH);

            string title = $"学生时代可视化调试控制台（菜单:{ModState.MenuHotkey.Value} / 浮窗:{ModState.HudHotkey.Value}）";
            WindowRect = GUI.Window(WindowId, WindowRect, DrawWindowContents, title, UiTheme.WindowStyle);

            WindowRect.x = Mathf.Clamp(WindowRect.x, 4f, Mathf.Max(4f, virtW - WindowRect.width - 4f));
            WindowRect.y = Mathf.Clamp(WindowRect.y, 4f, Mathf.Max(4f, virtH - WindowRect.height - 4f));

            // 在窗口最上层绘制边缘高亮与右下角暖色手账斜纹拖拽角标
            UiTheme.DrawWindowResizeOverlay(
                WindowRect,
                _hoverRightEdge,
                _hoverBottomEdge,
                _hoverCorner,
                _resizeMode == WindowResizeMode.Right,
                _resizeMode == WindowResizeMode.Bottom,
                _resizeMode == WindowResizeMode.Corner);
        }

        private void HandleWindowResizeInput(float maxW, float maxH)
        {
            Event e = Event.current;
            if (e == null) return;

            Vector2 mouse = e.mousePosition;
            Rect cornerRect = new Rect(WindowRect.xMax - ResizeCornerSize, WindowRect.yMax - ResizeCornerSize, ResizeCornerSize + 4f, ResizeCornerSize + 4f);
            Rect rightRect = new Rect(WindowRect.xMax - ResizeEdgeThickness, WindowRect.y + 30f, ResizeEdgeThickness + 4f, Mathf.Max(0f, WindowRect.height - 30f - ResizeCornerSize));
            Rect bottomRect = new Rect(WindowRect.x + 6f, WindowRect.yMax - ResizeEdgeThickness, Mathf.Max(0f, WindowRect.width - 6f - ResizeCornerSize), ResizeEdgeThickness + 4f);

            _hoverCorner = cornerRect.Contains(mouse);
            _hoverRightEdge = !_hoverCorner && rightRect.Contains(mouse);
            _hoverBottomEdge = !_hoverCorner && bottomRect.Contains(mouse);

            if (e.type == EventType.MouseDown && e.button == 0)
            {
                if (_hoverCorner)
                {
                    if (e.clickCount >= 2)
                    {
                        ResetWindowLayout();
                        e.Use();
                        return;
                    }
                    BeginResize(WindowResizeMode.Corner, mouse);
                    e.Use();
                }
                else if (_hoverRightEdge)
                {
                    BeginResize(WindowResizeMode.Right, mouse);
                    e.Use();
                }
                else if (_hoverBottomEdge)
                {
                    BeginResize(WindowResizeMode.Bottom, mouse);
                    e.Use();
                }
            }
            else if (_resizeMode != WindowResizeMode.None && e.type == EventType.MouseDrag)
            {
                float minW = Mathf.Min(ModState.MinWindowWidth, maxW);
                float minH = Mathf.Min(ModState.MinWindowHeight, maxH);
                float dx = mouse.x - _resizeStartMouse.x;
                float dy = mouse.y - _resizeStartMouse.y;

                if (_resizeMode == WindowResizeMode.Right || _resizeMode == WindowResizeMode.Corner)
                {
                    float nextW = Mathf.Clamp(_resizeStartW + dx, minW, maxW);
                    WindowRect.width = nextW;
                    ModState.CustomWindowWidth = nextW;
                }
                if (_resizeMode == WindowResizeMode.Bottom || _resizeMode == WindowResizeMode.Corner)
                {
                    float nextH = Mathf.Clamp(_resizeStartH + dy, minH, maxH);
                    WindowRect.height = nextH;
                    ModState.CustomWindowHeight = nextH;
                }
                e.Use();
            }
            else if (_resizeMode != WindowResizeMode.None && (e.type == EventType.MouseUp || e.rawType == EventType.MouseUp))
            {
                _resizeMode = WindowResizeMode.None;
                ModState.CommitLayoutConfig();
                if (e.type == EventType.MouseUp) e.Use();
            }
        }

        private void BeginResize(WindowResizeMode mode, Vector2 mouse)
        {
            _resizeMode = mode;
            _resizeStartMouse = mouse;
            _resizeStartW = WindowRect.width;
            _resizeStartH = WindowRect.height;
            GUIUtility.keyboardControl = 0;
            GUI.FocusControl(null);
        }

        private void DrawWindowContents(int id)
        {
            ModSelfCheck.SafeGuiCall("主菜单:顶部工具栏", DrawTopStatusBar);

            if (_confirmDisableSandbox)
            {
                ModSelfCheck.SafeGuiCall("主菜单:沙盒确认条", DrawSandboxConfirmBanner);
            }

            if (_showSnapshotDropdown)
            {
                ModSelfCheck.SafeGuiCall("主菜单:回档栈抽屉", DrawSnapshotHistoryDrawer);
            }

            GUILayout.BeginHorizontal(GUILayout.ExpandHeight(true));
            ModSelfCheck.SafeGuiCall("主菜单:左侧页签", DrawLeftTabs);

            // 右侧主工作区总宽（含中栏 + 右栏），严格钳制杜绝任何越界裁切
            float workAreaWidth = Mathf.Max(520f, WindowRect.width - 24f - LeftSidebarWidth - 8f);
            GUILayout.BeginVertical(GUILayout.Width(workAreaWidth), GUILayout.ExpandHeight(true));
            string tabLabel = (_activeTab >= 0 && _activeTab < TabNames.Length) ? TabNames[_activeTab] : $"Tab#{_activeTab}";
            ModSelfCheck.SafeGuiCall($"按钮回调:{tabLabel}", () =>
            {
                switch (_activeTab)
                {
                    case 0: DrawTab1QuickPlay(workAreaWidth); break;
                    case 1: DrawTab2StoryEvents(workAreaWidth); break;
                    case 2: DrawTab3AttrsAndMonitor(workAreaWidth); break;
                    case 3: _tab4.Draw(workAreaWidth); break;
                    case 4: _tab5.Draw(workAreaWidth); break;
                    case 5: _tab6.Draw(workAreaWidth); break;
                    case 6: _tab7.Draw(workAreaWidth); break;
                }
            });
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();

            ModSelfCheck.SafeGuiCall("主菜单:底部状态条", DrawBottomStatusBar);
            if (!IsResizingOrDraggingSplitter)
            {
                GUI.DragWindow(new Rect(0, 0, WindowRect.width, 30f));
            }
        }

        private void DrawTopStatusBar()
        {
            GUILayout.BeginHorizontal();

            if (ModState.SandboxEnabled)
            {
                if (GUILayout.Button(" [沙盒保护中] ", UiTheme.SandboxOnButtonStyle, GUILayout.ExpandWidth(false), GUILayout.Height(28f)))
                {
                    _confirmDisableSandbox = true;
                }
            }
            else
            {
                if (GUILayout.Button(" [允许写全局!] ", UiTheme.SandboxOffButtonStyle, GUILayout.ExpandWidth(false), GUILayout.Height(28f)))
                {
                    ModState.SandboxEnabled = true;
                    _confirmDisableSandbox = false;
                    ModState.SetStatus("已重新开启全局防污染沙盒保护", source: "沙盒");
                }
            }

            GUILayout.Space(6f);
            if (GUILayout.Button(" 一键快照 ", UiTheme.ButtonStyle, GUILayout.ExpandWidth(false), GUILayout.Height(28f)))
            {
                SnapshotManager.SaveManualSnapshot();
            }

            GUILayout.Space(4f);
            var slots = SnapshotManager.GetSlots();
            string historyBtn = _showSnapshotDropdown ? $" 回档栈({slots.Count}) ▲ " : $" 回档栈({slots.Count}) ▼ ";
            if (GUILayout.Button(historyBtn, _showSnapshotDropdown ? UiTheme.CompactActiveTabStyle : UiTheme.ButtonStyle, GUILayout.ExpandWidth(false), GUILayout.Height(28f)))
            {
                _showSnapshotDropdown = !_showSnapshotDropdown;
                if (_showSnapshotDropdown) SnapshotManager.RescanDisk();
            }

            GUILayout.Space(6f);
            if (GUILayout.Button(" 清理卡死弹窗 ", UiTheme.DangerButtonStyle, GUILayout.ExpandWidth(false), GUILayout.Height(28f)))
            {
                GameActions.EmergencyCloseStuckPopups();
            }

            GUILayout.FlexibleSpace();

            string interceptTip = $"拦截: 正式档 {ModState.BlockedOfficialSaves} | 全局档 {ModState.BlockedGlobalSaves} | Steam {ModState.BlockedSteamCalls}";
            GUILayout.Label($"<color=#6E6054>{interceptTip}</color>", UiTheme.SmallLabelStyle, GUILayout.ExpandWidth(false), GUILayout.Height(26f));

            GUILayout.Space(6f);
            if (GUILayout.Button("×", UiTheme.ButtonStyle, GUILayout.Width(32f), GUILayout.Height(28f)))
            {
                ModState.ShowMainMenu = false;
                DebugModRunner.NotifyManualMenuOverride();
                DebugModRunner.SyncInputBlockerImmediate();
            }

            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();

            string hudText = ModState.ShowMonitorHud ? " 实时监控浮窗: 开 " : " 实时监控浮窗: 关 ";
            if (GUILayout.Button(hudText, ModState.ShowMonitorHud ? UiTheme.SandboxOnButtonStyle : UiTheme.ButtonStyle, GUILayout.ExpandWidth(false), GUILayout.Height(26f)))
            {
                ModState.ShowMonitorHud = !ModState.ShowMonitorHud;
            }

            GUILayout.Space(10f);
            GUILayout.Label("界面缩放:", UiTheme.SmallLabelStyle, GUILayout.ExpandWidth(false), GUILayout.Height(24f));
            GUILayout.Space(4f);
            DrawScaleButton(1.0f, " 1.0x ");
            GUILayout.Space(4f);
            DrawScaleButton(1.15f, " 1.15x ");
            GUILayout.Space(4f);
            DrawScaleButton(1.3f, " 1.3x ");
            GUILayout.Space(6f);
            if (GUILayout.Button(" 默认尺寸 ", UiTheme.CompactButtonStyle, GUILayout.ExpandWidth(false), GUILayout.Height(26f)))
            {
                ResetWindowLayout();
            }

            GUILayout.FlexibleSpace();
            GUILayout.Label("<color=#6E6054>提示：可拖边缘/右下角改尺寸，开菜单按 Esc 清理卡死弹窗</color>", UiTheme.SmallLabelStyle, GUILayout.ExpandWidth(false), GUILayout.Height(24f));

            GUILayout.EndHorizontal();
            GUILayout.Space(4f);
        }

        private void DrawScaleButton(float targetScale, string label)
        {
            bool active = Mathf.Abs(ModState.UiScale - targetScale) < 0.02f;
            if (GUILayout.Button(label, active ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle, GUILayout.MinWidth(68f), GUILayout.ExpandWidth(false), GUILayout.Height(26f)))
            {
                ModState.UiScale = targetScale;
                ModState.SetStatus($"界面缩放已切换为 {label.Trim()}", source: "UI");
            }
        }

        private void DrawSandboxConfirmBanner()
        {
            GUILayout.BeginHorizontal(UiTheme.DangerBoxStyle);
            GUILayout.Label("<color=#B33A33>二次确认：关闭沙盒后将允许覆写正式存档槽、写入 _global 全局档并触发 Steam 成就！确定关闭？</color>", UiTheme.SmallLabelStyle);
            if (GUILayout.Button("确认关闭", UiTheme.DangerButtonStyle, GUILayout.Width(88f), GUILayout.Height(26f)))
            {
                ModState.SandboxEnabled = false;
                _confirmDisableSandbox = false;
                ModState.SetStatus("警告：已关闭沙盒保护，当前允许写入正式档、全局档与 Steam 成就", isError: true, source: "沙盒");
            }
            if (GUILayout.Button("取消", UiTheme.ButtonStyle, GUILayout.Width(60f), GUILayout.Height(26f)))
            {
                _confirmDisableSandbox = false;
            }
            GUILayout.EndHorizontal();
        }

        private void DrawSnapshotHistoryDrawer()
        {
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.BeginHorizontal();
            GUILayout.Label("带备注新建手动快照（保留最新 5 条，独立于高危保护槽）：", UiTheme.SmallLabelStyle);
            GUI.SetNextControlName("Input_SnapNote");
            _snapshotNoteInput = GUILayout.TextField(_snapshotNoteInput, UiTheme.TextFieldStyle, GUILayout.Width(170f));
            if (GUILayout.Button("保存快照", UiTheme.SandboxOnButtonStyle, GUILayout.Width(86f), GUILayout.Height(26f)))
            {
                if (SnapshotManager.SaveManualSnapshot(_snapshotNoteInput))
                    _snapshotNoteInput = "";
            }
            if (GUILayout.Button("刷新", UiTheme.ButtonStyle, GUILayout.Width(54f), GUILayout.Height(26f)))
                SnapshotManager.RescanDisk();
            GUILayout.EndHorizontal();

            var slots = SnapshotManager.GetSlots();
            if (slots.Count == 0)
            {
                GUILayout.Label("<color=#6E6054>暂无快照记录，点击【一键快照】即可保存当前进度。</color>", UiTheme.SmallLabelStyle);
            }
            else
            {
                int showCnt = Mathf.Min(slots.Count, 10);
                for (int i = 0; i < showCnt; i++)
                {
                    SnapshotSlotInfo s = slots[i];
                    string color = s.IsAutoProtect ? "#B85D0E" : "#217A4B";
                    GUILayout.BeginHorizontal();
                    GUILayout.Label($"<color={color}>{s.DisplayLabel}</color>", UiTheme.SmallLabelStyle);
                    if (GUILayout.Button("回档", UiTheme.CompactButtonStyle, GUILayout.Width(58f), GUILayout.Height(24f)))
                    {
                        _showSnapshotDropdown = false;
                        SnapshotManager.LoadSnapshot(s.FileName, s.DisplayLabel);
                    }
                    if (GUILayout.Button("删", UiTheme.CompactDangerButtonStyle, GUILayout.Width(34f), GUILayout.Height(24f)))
                    {
                        SnapshotManager.DeleteSlot(s.FileName);
                        break;
                    }
                    GUILayout.EndHorizontal();
                }
            }
            GUILayout.EndVertical();
        }

        private void DrawLeftTabs()
        {
            GUILayout.BeginVertical(GUILayout.Width(LeftSidebarWidth), GUILayout.ExpandHeight(true));
            for (int i = 0; i < TabNames.Length; i++)
            {
                GUIStyle style = (_activeTab == i) ? UiTheme.ActiveTabStyle : UiTheme.InactiveTabStyle;
                if (GUILayout.Button(TabNames[i], style, GUILayout.Width(LeftSidebarWidth - 2f), GUILayout.Height(34f)))
                {
                    if (_activeTab != i)
                    {
                        GUIUtility.keyboardControl = 0;
                        GUI.FocusControl(null);
                        UiTheme.ClearPendingConfirm();
                        _activeTab = i;
                    }
                }
                GUILayout.Space(3f);
            }

            GUILayout.FlexibleSpace();
            GUILayout.BeginVertical(UiTheme.BoxStyle, GUILayout.Width(LeftSidebarWidth - 2f));
            string dlcText = GameActions.IsDlcChuyangLoaded() ? "<color=#1F7A48>初阳DLC: 正常</color>" : "<color=#6E6054>初阳DLC: 未检</color>";
            GUILayout.Label(dlcText, UiTheme.SmallLabelStyle);
            GUILayout.Label($"<color=#6E6054>快照: {SnapshotManager.GetSlots().Count} 槽</color>", UiTheme.SmallLabelStyle);
            GUILayout.EndVertical();
            GUILayout.EndVertical();
        }

        // =====================================================================
        // Tab 1: 常用总控（中栏：全局开关与资源锁 | 右栏：高频资源与工具调控台）
        // =====================================================================

        private void DrawTab1QuickPlay(float totalW)
        {
            UiTheme.ComputeSplitWidths(totalW, 250f, 340f, out float midW, out float rightW);

            GUILayout.BeginHorizontal(GUILayout.Width(totalW), GUILayout.ExpandHeight(true));

            // 中栏：全部常驻开关与锁定
            GUILayout.BeginVertical(UiTheme.BoxStyle, GUILayout.Width(midW), GUILayout.ExpandHeight(true));
            GUILayout.Label("全局状态开关", UiTheme.HeaderLabelStyle);
            _tab1MidScroll = GUILayout.BeginScrollView(_tab1MidScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));

            bool officialOn = DebugMgr.Ins != null && DebugMgr.Ins.enableDebug;
            bool nextOfficial = UiTheme.DrawToggle(officialOn, "官方 Debug 模式", GUILayout.Height(28f));
            if (nextOfficial != officialOn) GameActions.ToggleOfficialDebug();
            GUILayout.Space(4f);

            GUILayout.Label("<color=#6E6054>资源锁定</color>", UiTheme.SmallLabelStyle);
            ModState.LockFullEnergy = UiTheme.DrawToggle(ModState.LockFullEnergy, "锁满精力(恢复上限)", GUILayout.Height(28f));
            GUILayout.Space(3f);
            ModState.LockZeroPressure = UiTheme.DrawToggle(ModState.LockZeroPressure, "锁定 0 学习压力", GUILayout.Height(28f));
            GUILayout.Space(3f);
            ModState.LockHighMood = UiTheme.DrawToggle(ModState.LockHighMood, "锁定高心情", GUILayout.Height(28f));

            GUILayout.Space(8f);
            GUILayout.Label("<color=#6E6054>玩法辅助与零污染透视</color>", UiTheme.SmallLabelStyle);
            bool nextSkip = UiTheme.DrawToggle(ModState.UnlockAllMinigameSkip, "小游戏全跳过(34处)", GUILayout.Height(28f));
            if (nextSkip != ModState.UnlockAllMinigameSkip)
            {
                ModState.UnlockAllMinigameSkip = nextSkip;
                ModState.SetStatus($"全小游戏原生跳过按钮已{(nextSkip ? "解锁开启" : "关闭")}", source: "小游戏");
            }
            GUILayout.Space(3f);

            bool nextXRay = UiTheme.DrawToggle(ModState.ExamBoardXRay, "考场棋盘透视 X-Ray", GUILayout.Height(28f));
            if (nextXRay != ModState.ExamBoardXRay)
            {
                ModState.ExamBoardXRay = nextXRay;
                Phase3Actions.TickExamXRay(forceRepaint: true);
                ModState.SetStatus($"考场棋盘透视 X-Ray 已{(nextXRay ? "开启" : "关闭")}", source: "考场");
            }
            GUILayout.Space(3f);

            bool nextInfStep = UiTheme.DrawToggle(ModState.InfiniteExamSteps, "考试步数无限(99步)", GUILayout.Height(28f));
            if (nextInfStep != ModState.InfiniteExamSteps)
            {
                ModState.InfiniteExamSteps = nextInfStep;
                if (nextInfStep) Phase3Actions.SyncInfiniteExamStepsNow(silent: false);
                else ModState.SetStatus("考试步数无限已关闭（恢复正常步数扣减）", source: "考场");
            }
            GUILayout.Space(3f);

            bool nextSim = UiTheme.DrawToggle(ModState.SimMultiWeekAndHonor, "模拟多周目与全荣誉", GUILayout.Height(28f));
            if (nextSim != ModState.SimMultiWeekAndHonor)
            {
                ModState.SimMultiWeekAndHonor = nextSim;
                ModState.SetStatus($"多周目(≥{ModState.SimTargetWeek}周目)与全荣誉模拟已{(nextSim ? "开启" : "关闭")}", source: "模拟");
            }
            GUILayout.Space(3f);

            bool newPreview = UiTheme.DrawToggle(ModState.PreviewAllCGs, "全 CG 图鉴透视预览", GUILayout.Height(28f));
            if (newPreview != ModState.PreviewAllCGs)
            {
                ModState.PreviewAllCGs = newPreview;
                ModState.SetStatus($"全 CG 透视预览已{(newPreview ? "开启" : "关闭")}", source: "CG");
            }
            GUILayout.Space(3f);

            bool nextAutoHideTab1 = UiTheme.DrawToggle(ModState.AutoHideMenuDuringStory, "剧情时隐藏控制台(结束自动恢复)", GUILayout.Height(28f));
            if (nextAutoHideTab1 != ModState.AutoHideMenuDuringStory)
            {
                ModState.AutoHideMenuDuringStory = nextAutoHideTab1;
                ModState.SetStatus($"剧情时隐藏控制台(结束自动恢复) 已{(nextAutoHideTab1 ? "开启" : "关闭")}（已保存配置）", source: "UI");
            }

            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            UiTheme.DrawVerticalSplitter("split_tab1", totalW, 250f, 340f, midW);

            // 右栏：高频资源即时调控与快捷工作台
            GUILayout.BeginVertical(UiTheme.BoxStyle, GUILayout.Width(rightW), GUILayout.ExpandHeight(true));
            _tab1DetailScroll = GUILayout.BeginScrollView(_tab1DetailScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));

            GUILayout.Label("高频资源即时调控", UiTheme.HeaderLabelStyle);
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            Role role = GameActions.GetMainRole();
            if (role != null)
            {
                GUILayout.Label($"精力: <color=#236B9E>{role.GetAttr(7):F1}</color> / 上限 <color=#217A4B>{GameActions.GetEnergyRealCap(role):F1}</color> (自然回 {role.GetAttr(8):F1})", UiTheme.SmallLabelStyle);
                GUILayout.Label($"压力: <color=#B33A33>{role.GetAttr(300):F1}</color>  |  心情: <color=#217A4B>{role.GetAttr(0):F1}</color>  |  动力: {role.GetAttr(301):F1}  |  零花钱: <color=#B85D0E>{role.GetAttr(30):F1}</color>", UiTheme.SmallLabelStyle);
            }
            else
            {
                GUILayout.Label("<color=#B5580A>尚未进入游戏对局，进入存档后即可一键调控资源。</color>", UiTheme.SmallLabelStyle);
            }

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("满精力(至上限)", UiTheme.CompactGreenButtonStyle, GUILayout.Height(28f))) GameActions.FillEnergy();
            if (GUILayout.Button("清学习压力", UiTheme.CompactButtonStyle, GUILayout.Height(28f))) GameActions.ClearPressure();
            if (GUILayout.Button("心情 +50", UiTheme.CompactButtonStyle, GUILayout.Height(28f))) GameActions.AddMood(50f);
            if (GUILayout.Button("动力 +50", UiTheme.CompactButtonStyle, GUILayout.Height(28f))) GameActions.AddMotivation(50f);
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("零花钱 +1000", UiTheme.CompactButtonStyle, GUILayout.Height(28f))) GameActions.AddMoney(1000f);
            if (GUILayout.Button("零花钱 +10000", UiTheme.CompactGreenButtonStyle, GUILayout.Height(28f))) GameActions.AddMoney(10000f);
            if (GUILayout.Button("强制重随商店货架", UiTheme.CompactButtonStyle, GUILayout.Height(28f))) GameActions.RefreshShop();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            if (Phase3Actions.TryGetActiveExamState(out bool isExam2, out int examSteps, out float examScore))
            {
                GUILayout.Space(6f);
                GUILayout.Label($"当前考场实时微调（{(isExam2 ? "二代考场" : "一代考场")}激活中）", UiTheme.HeaderLabelStyle);
                GUILayout.BeginVertical(UiTheme.BoxStyle);
                GUILayout.Label($"当前步数: <color=#236B9E>{examSteps}</color>  |  当前考场分: <color=#B85D0E>{examScore:F0}</color>", UiTheme.SmallLabelStyle);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("步数 +5", UiTheme.CompactButtonStyle, GUILayout.Height(28f))) Phase3Actions.ModifyActiveExamSteps(5);
                if (GUILayout.Button("步数 +20", UiTheme.CompactButtonStyle, GUILayout.Height(28f))) Phase3Actions.ModifyActiveExamSteps(20);
                if (GUILayout.Button("分数 +10", UiTheme.CompactButtonStyle, GUILayout.Height(28f))) Phase3Actions.ModifyActiveExamScore(10f);
                if (GUILayout.Button("分数 +50", UiTheme.CompactGreenButtonStyle, GUILayout.Height(28f))) Phase3Actions.ModifyActiveExamScore(50f);
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
            }

            GUILayout.Space(6f);
            GUILayout.Label("当前恋人 & 快捷辅助", UiTheme.HeaderLabelStyle);
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            LoveData love = GameActions.IsInGame() ? Singleton<RoleMgr>.Ins.GetLoveData() : null;
            bool hasLover = love != null && love.loverId > 0;
            float intimacyVal = role != null ? role.GetAttr(520) : 0f;
            string loverSummary = hasLover
                ? $"当前恋人: <color=#B83B6E>[{love.loverId}] {GameActions.GetNpcName(love.loverId)}</color> | 亲密度: <color=#B85D0E>{intimacyVal:F1}</color>"
                : $"<color=#6E6054>当前无恋人</color> | 亲密度: <color=#B85D0E>{intimacyVal:F1}</color>";

            GUILayout.BeginHorizontal();
            GUILayout.Label(loverSummary, UiTheme.SmallLabelStyle);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("+50", UiTheme.CompactButtonStyle, GUILayout.Width(58f), GUILayout.Height(26f)))
                Phase2Actions.ModifyLoveIntimacy(50f, false);
            if (GUILayout.Button("满520", UiTheme.CompactGreenButtonStyle, GUILayout.Width(68f), GUILayout.Height(26f)))
                Phase2Actions.ModifyLoveIntimacy(520f, true);
            GUI.enabled = hasLover;
            if (UiTheme.DrawConfirmDangerButton("tab1_clear_lover", "清空恋人", 86f, compact: true, height: 26f, protectActionTag: "清空恋人"))
                Phase2Actions.ClearCurrentLover();
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("一键静默完成进行中心愿并领奖", UiTheme.CompactGreenButtonStyle, GUILayout.Height(28f)))
                Phase2Actions.CompleteActiveWishesSilently();
            if (GUILayout.Button("补全手机热线联系人", UiTheme.CompactButtonStyle, GUILayout.Height(28f)))
                Phase3Actions.UnlockAllPhoneContacts();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            GUILayout.Space(6f);
            GUILayout.Label("多周目模拟 & 快捷原生入口", UiTheme.HeaderLabelStyle);
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"模拟目标周目 (当前第 {ModState.SimTargetWeek} 周目):", UiTheme.SmallLabelStyle, GUILayout.ExpandWidth(false));
            GUI.SetNextControlName("Input_SimWeek");
            _simWeekInput = GUILayout.TextField(_simWeekInput, UiTheme.TextFieldStyle, GUILayout.Width(56f));
            if (GUILayout.Button("应用周目", UiTheme.CompactButtonStyle, GUILayout.Width(84f), GUILayout.Height(26f)))
            {
                if (int.TryParse(_simWeekInput, out int wk) && wk >= 1)
                {
                    ModState.SimTargetWeek = Mathf.Clamp(wk, 1, 99);
                    ModState.SetStatus($"模拟目标周目数已设为第 {ModState.SimTargetWeek} 周目", source: "模拟");
                }
                else ModState.SetStatus("请输入有效周目整数(≥1)", isError: true, source: "模拟");
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("打开官方属性收支表", UiTheme.CompactButtonStyle, GUILayout.Height(28f)))
                GameActions.OpenOfficialDebugRecordView();
            if (GUILayout.Button("打开 CG 图鉴界面", UiTheme.CompactButtonStyle, GUILayout.Height(28f)))
                GameActions.OpenCgLibrary();
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);
            GUILayout.Label("<color=#6E6054>官方 Debug 热键：` 开原生控制台 | F1/F2 小游戏直接胜/败 | Alt 跳对话 | F4 跳阶段/结局（ach -c 已永久屏蔽）。</color>", UiTheme.SmallLabelStyle);
            GUILayout.EndVertical();

            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        // =====================================================================
        // Tab 2: 剧情事件（中栏：分类+搜索+单行列表 | 右栏：详情与触发工作台）
        // =====================================================================

        private void DrawTab2StoryEvents(float totalW)
        {
            UiTheme.ComputeSplitWidths(totalW, 240f, 320f, out float masterW, out float detailW);

            List<SearchEntry> all = GameActions.GetCatalog(_storyCatalog);
            if (all != null)
            {
                bool needFilterNow = _appliedStoryCatalog != _storyCatalog
                                  || _appliedStoryCacheVersion != GameActions.SearchCacheVersion
                                  || (_storyFilterDirty && Time.unscaledTime >= _storyDebounceUntil);
                if (needFilterNow)
                    RebuildStoryFilteredList(all);
            }

            GUILayout.BeginHorizontal(GUILayout.Width(totalW), GUILayout.ExpandHeight(true));

            // 中栏：分类切换 + 防抖搜索 + 紧凑单行条目列表
            GUILayout.BeginVertical(UiTheme.BoxStyle, GUILayout.Width(masterW), GUILayout.ExpandHeight(true));
            GUILayout.BeginHorizontal();
            DrawCatalogButton(SearchCatalogType.Event, "事件");
            DrawCatalogButton(SearchCatalogType.Talk, "对话");
            DrawCatalogButton(SearchCatalogType.CG, "CG");
            DrawCatalogButton(SearchCatalogType.PhoneMsg, "短信");
            GUILayout.EndHorizontal();

            GUILayout.Space(3f);
            GUILayout.BeginHorizontal();
            GUI.SetNextControlName("Input_StorySearch");
            string newQuery = GUILayout.TextField(_storySearchInput, UiTheme.TextFieldStyle, GUILayout.ExpandWidth(true));
            if (newQuery != _storySearchInput)
            {
                _storySearchInput = newQuery;
                _storyDebounceUntil = Time.unscaledTime + 0.25f;
                _storyFilterDirty = true;
                _storyPage = 0;
                _storySelectedIndex = 0;
            }
            if (GUILayout.Button("清空", UiTheme.CompactButtonStyle, GUILayout.Width(54f), GUILayout.Height(26f)))
            {
                _storySearchInput = "";
                _storyDebounceUntil = 0f;
                _storyFilterDirty = true;
                _storyPage = 0;
                _storySelectedIndex = 0;
            }
            GUILayout.EndHorizontal();

            if (all == null)
            {
                GUILayout.Label("<color=#B5580A>配置表加载中，请稍候...</color>", UiTheme.SmallLabelStyle);
                GUILayout.EndVertical();
                GUILayout.BeginVertical(UiTheme.BoxStyle, GUILayout.Width(detailW), GUILayout.ExpandHeight(true));
                GUILayout.Label("<color=#B5580A>等待配置表加载完成后查看详情。</color>", UiTheme.LabelStyle);
                GUILayout.EndVertical();
                GUILayout.EndHorizontal();
                return;
            }

            int totalPages = Mathf.Max(1, (_storyMatchedCache.Count + StoryPageSize - 1) / StoryPageSize);
            _storyPage = Mathf.Clamp(_storyPage, 0, totalPages - 1);

            GUILayout.BeginHorizontal();
            GUILayout.Label($"<color=#6E6054>命中 {_storyMatchedCache.Count} 条 ({_storyPage + 1}/{totalPages})</color>", UiTheme.SmallLabelStyle);
            GUILayout.FlexibleSpace();
            GUI.enabled = _storyPage > 0;
            if (GUILayout.Button("◀", UiTheme.CompactButtonStyle, GUILayout.Width(32f), GUILayout.Height(22f))) { _storyPage--; _storySelectedIndex = _storyPage * StoryPageSize; }
            GUI.enabled = _storyPage < totalPages - 1;
            if (GUILayout.Button("▶", UiTheme.CompactButtonStyle, GUILayout.Width(32f), GUILayout.Height(22f))) { _storyPage++; _storySelectedIndex = _storyPage * StoryPageSize; }
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            _storyMasterScroll = GUILayout.BeginScrollView(_storyMasterScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));
            int start = _storyPage * StoryPageSize;
            int end = Mathf.Min(_storyMatchedCache.Count, start + StoryPageSize);
            float storyItemMaxTextW = Mathf.Max(80f, masterW - 44f);
            for (int i = start; i < end; i++)
            {
                SearchEntry item = _storyMatchedCache[i];
                bool sel = (_storySelectedIndex == i);
                GUIStyle btnStyle = sel ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle;
                string fullLabel = $"[{item.Id}] {GameActions.StripRichText(item.Title)}";
                string fitted = UiTheme.TruncateToWidth(fullLabel, btnStyle, storyItemMaxTextW);
                if (GUILayout.Button(fitted, btnStyle, GUILayout.Height(28f)))
                {
                    _storySelectedIndex = i;
                }
                GUILayout.Space(2f);
            }
            if (_storyMatchedCache.Count == 0)
                GUILayout.Label("<color=#6E6054>无匹配条目</color>", UiTheme.SmallLabelStyle);
            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            UiTheme.DrawVerticalSplitter("split_tab2", totalW, 240f, 320f, masterW);

            // 右栏：安全闸门 + 强开选项 + 当前选中剧情详情与触发台
            GUILayout.BeginVertical(UiTheme.BoxStyle, GUILayout.Width(detailW), GUILayout.ExpandHeight(true));
            _storyDetailScroll = GUILayout.BeginScrollView(_storyDetailScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));

            bool safe = GameActions.IsSafeToTriggerStory(out string safeReason);
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            string light = safe
                ? "<color=#1F7A48>● 安全就绪：</color>" + safeReason
                : "<color=#B8322B>● 安全闸门拦截：</color>" + safeReason;
            GUILayout.Label(light, UiTheme.SmallLabelStyle);
            GUILayout.Space(3f);
            GUILayout.BeginHorizontal();
            bool newForceOpt = UiTheme.DrawToggle(ModState.ForceUnlockOptions, "选项强开([强开])", GUILayout.Height(26f));
            if (newForceOpt != ModState.ForceUnlockOptions)
            {
                ModState.ForceUnlockOptions = newForceOpt;
                ModState.SetStatus($"对话/事件选项强开已{(newForceOpt ? "开启" : "关闭")}", source: "剧情");
            }
            ModState.ForceBypassEventSafety = UiTheme.DrawToggle(ModState.ForceBypassEventSafety, "无视界面强行触发", GUILayout.Height(26f));
            GUILayout.EndHorizontal();
            GUILayout.Space(3f);
            bool nextAutoHideTab2 = UiTheme.DrawToggle(ModState.AutoHideMenuDuringStory, "剧情时隐藏控制台(结束自动恢复)", GUILayout.Height(26f));
            if (nextAutoHideTab2 != ModState.AutoHideMenuDuringStory)
            {
                ModState.AutoHideMenuDuringStory = nextAutoHideTab2;
                ModState.SetStatus($"剧情时隐藏控制台(结束自动恢复) 已{(nextAutoHideTab2 ? "开启" : "关闭")}（已保存配置）", source: "剧情");
            }
            GUILayout.Space(3f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("重建搜索索引(含DLC)", UiTheme.CompactButtonStyle, GUILayout.Height(24f)))
            {
                GameActions.GetCatalog(_storyCatalog, forceRebuild: true);
                _storyFilterDirty = true;
                ModState.SetStatus("已重新构建剧情搜索索引（含 DLC 与 Talk→Evt 关联）", source: "剧情");
            }
            if (_storyCatalog == SearchCatalogType.CG)
            {
                if (GUILayout.Button("打开 CG 图鉴", UiTheme.CompactGreenButtonStyle, GUILayout.Width(110f), GUILayout.Height(24f)))
                    GameActions.OpenCgLibrary();
            }
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            GUILayout.Space(6f);
            if (_storyMatchedCache.Count > 0)
            {
                _storySelectedIndex = Mathf.Clamp(_storySelectedIndex, 0, _storyMatchedCache.Count - 1);
                SearchEntry cur = _storyMatchedCache[_storySelectedIndex];

                GUILayout.Label($"<color=#236B9E>[{cur.Id}]</color> {cur.Title}", UiTheme.HeaderLabelStyle);
                GUILayout.BeginVertical(UiTheme.BoxStyle);
                if (!string.IsNullOrEmpty(cur.Subtitle))
                    GUILayout.Label(cur.Subtitle, UiTheme.LabelStyle);
                else
                    GUILayout.Label("<color=#6E6054>该条目无额外附加描述。</color>", UiTheme.SmallLabelStyle);

                if (_storyCatalog == SearchCatalogType.Talk && cur.ParentEvtId > 0)
                    GUILayout.Label($"<color=#1F7A48>已关联所属完整事件：Evt #{cur.ParentEvtId}</color>", UiTheme.SmallLabelStyle);
                GUILayout.EndVertical();

                GUILayout.Space(6f);
                GUILayout.Label("执行触发操作", UiTheme.HeaderLabelStyle);
                GUILayout.BeginHorizontal();
                if (_storyCatalog == SearchCatalogType.Talk && cur.ParentEvtId > 0)
                {
                    if (GUILayout.Button("走完整事件", UiTheme.CompactGreenButtonStyle, GUILayout.Height(30f)))
                        GameActions.TriggerSearchEntry(SearchCatalogType.Talk, cur, preferParentEvent: true);
                    if (GUILayout.Button("仅播该对话", UiTheme.CompactButtonStyle, GUILayout.Height(30f)))
                        GameActions.TriggerSearchEntry(SearchCatalogType.Talk, cur, preferParentEvent: false);
                }
                else if (_storyCatalog == SearchCatalogType.CG)
                {
                    if (cur.ExtraInt > 0 && GUILayout.Button("播放 CG 剧情", UiTheme.CompactGreenButtonStyle, GUILayout.Height(30f)))
                        GameActions.TriggerSearchEntry(SearchCatalogType.CG, cur);
                    if (GUILayout.Button("纯图干净预览", UiTheme.CompactButtonStyle, GUILayout.Height(30f)))
                        GameActions.OpenCgDirectCleanPreview(cur.Id, cur.Title);
                }
                else
                {
                    if (GUILayout.Button("立即触发该条目", UiTheme.CompactGreenButtonStyle, GUILayout.Height(30f)))
                        GameActions.TriggerSearchEntry(_storyCatalog, cur);
                }
                GUILayout.EndHorizontal();

                if (_storyCatalog == SearchCatalogType.CG)
                {
                    GUILayout.Space(6f);
                    bool nextPrev = UiTheme.DrawToggle(ModState.PreviewAllCGs, "图鉴全 CG 透视预览（零污染）", GUILayout.Height(26f));
                    if (nextPrev != ModState.PreviewAllCGs)
                    {
                        ModState.PreviewAllCGs = nextPrev;
                        ModState.SetStatus($"全 CG 透视预览已{(nextPrev ? "开启" : "关闭")}", source: "CG");
                    }
                }
            }
            else
            {
                GUILayout.Label("<color=#6E6054>请在左侧列表搜索并点选任意剧情、对话、CG 或短信条目。</color>", UiTheme.SmallLabelStyle);
            }

            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        private void RebuildStoryFilteredList(List<SearchEntry> all)
        {
            _appliedStoryCatalog = _storyCatalog;
            _appliedStoryQuery = _storySearchInput;
            _appliedStoryCacheVersion = GameActions.SearchCacheVersion;
            _storyFilterDirty = false;
            _storyMatchedCache.Clear();

            if (string.IsNullOrWhiteSpace(_appliedStoryQuery))
            {
                _storyMatchedCache.AddRange(all);
                return;
            }

            for (int i = 0; i < all.Count; i++)
            {
                if (GameActions.MatchesMultiKeyword(all[i].SearchBlob, _appliedStoryQuery))
                    _storyMatchedCache.Add(all[i]);
            }
        }

        private void DrawCatalogButton(SearchCatalogType type, string label)
        {
            GUIStyle st = (_storyCatalog == type) ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle;
            if (GUILayout.Button(label, st, GUILayout.Height(26f)))
            {
                if (_storyCatalog != type)
                {
                    GUIUtility.keyboardControl = 0;
                    GUI.FocusControl(null);
                    _storyCatalog = type;
                    _storyPage = 0;
                    _storySelectedIndex = 0;
                    _storyFilterDirty = true;
                }
            }
        }

        // =====================================================================
        // Tab 3: 属性Buff（中栏：属性/状态/乘区单行列表 | 右栏：固定修改台 + HUD 配置）
        // =====================================================================

        private void DrawTab3AttrsAndMonitor(float totalW)
        {
            if (!GameActions.IsInGame())
            {
                GUILayout.BeginVertical(UiTheme.BoxStyle, GUILayout.Width(totalW), GUILayout.ExpandHeight(true));
                GUILayout.Label("<color=#B5580A>请先进入游戏对局后再查看和修改角色属性、状态与乘区。</color>", UiTheme.LabelStyle);
                GUILayout.EndVertical();
                return;
            }

            UiTheme.ComputeSplitWidths(totalW, 240f, 320f, out float masterW, out float detailW);

            GUILayout.BeginHorizontal(GUILayout.Width(totalW), GUILayout.ExpandHeight(true));

            // 中栏：3 模式切换 + 搜索 + 紧凑列表
            GUILayout.BeginVertical(UiTheme.BoxStyle, GUILayout.Width(masterW), GUILayout.ExpandHeight(true));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("属性66项", _tab3SubMode == 0 ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle, GUILayout.Height(26f))) SwitchTab3SubMode(0);
            if (GUILayout.Button("状态Buff", _tab3SubMode == 1 ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle, GUILayout.Height(26f))) SwitchTab3SubMode(1);
            if (GUILayout.Button("乘区透视", _tab3SubMode == 2 ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle, GUILayout.Height(26f))) SwitchTab3SubMode(2);
            GUILayout.EndHorizontal();

            GUILayout.Space(3f);
            if (_tab3SubMode == 0) DrawTab3AttrMasterList(masterW);
            else if (_tab3SubMode == 1) DrawTab3StateMasterList(masterW);
            else DrawTab3IncMasterList(masterW);
            GUILayout.EndVertical();

            UiTheme.DrawVerticalSplitter("split_tab3", totalW, 240f, 320f, masterW);

            // 右栏：固定详情调控工作台 + HUD 5 项显示配置
            GUILayout.BeginVertical(UiTheme.BoxStyle, GUILayout.Width(detailW), GUILayout.ExpandHeight(true));
            _tab3DetailScroll = GUILayout.BeginScrollView(_tab3DetailScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));

            if (_tab3SubMode == 0) DrawTab3AttrDetailWorkbench();
            else if (_tab3SubMode == 1) DrawTab3StateDetailWorkbench();
            else DrawTab3IncDetailWorkbench();

            // 右栏底部固定卡片：HUD 实时监控浮窗 5 项精细勾选
            GUILayout.Space(8f);
            GUILayout.Label("实时监控浮窗 (F10) 显示项配置", UiTheme.HeaderLabelStyle);
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.BeginHorizontal();
            ModState.HudShowThreeAttrs = UiTheme.DrawToggle(ModState.HudShowThreeAttrs, "三维/获取率", GUILayout.Height(26f));
            ModState.HudShowSpecialtyLock = UiTheme.DrawToggle(ModState.HudShowSpecialtyLock, "专精反锁", GUILayout.Height(26f));
            ModState.HudShowStudyCounts = UiTheme.DrawToggle(ModState.HudShowStudyCounts, "效率/连学", GUILayout.Height(26f));
            GUILayout.EndHorizontal();
            GUILayout.Space(3f);
            GUILayout.BeginHorizontal();
            ModState.HudShowStudyEfficiency = UiTheme.DrawToggle(ModState.HudShowStudyEfficiency, "各科进度", GUILayout.Height(26f));
            ModState.HudShowHiddenAttrs = UiTheme.DrawToggle(ModState.HudShowHiddenAttrs, "隐藏属性", GUILayout.Height(26f));
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        private void SwitchTab3SubMode(int target)
        {
            if (_tab3SubMode == target) return;
            GUIUtility.keyboardControl = 0;
            GUI.FocusControl(null);
            UiTheme.ClearPendingConfirm();
            _tab3SubMode = target;
            if (target == 2) _incNeedsRefresh = true;
            if (target == 1) _stateListDirty = true;
        }

        private void DrawTab3AttrMasterList(float masterW)
        {
            Role role = GameActions.GetMainRole();
            if (role == null || Cfg.PersonAttrCfgMap == null) return;

            string[] cats = { "全", "三维", "资源", "性格", "道德", "隐藏" };
            GUILayout.BeginHorizontal();
            for (int i = 0; i < cats.Length; i++)
            {
                if (GUILayout.Button(cats[i], _attrFilterCategory == i ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle, GUILayout.Height(24f)))
                    _attrFilterCategory = i;
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUI.SetNextControlName("Input_AttrSearch");
            string nextQ = GUILayout.TextField(_attrSearchQuery, UiTheme.TextFieldStyle, GUILayout.ExpandWidth(true));
            if (nextQ != _attrSearchQuery)
            {
                _attrSearchQuery = nextQ;
                _attrDebounceUntil = Time.unscaledTime + 0.25f;
            }
            if (_attrSearchQuery != _appliedAttrQuery && Time.unscaledTime >= _attrDebounceUntil)
                _appliedAttrQuery = _attrSearchQuery;
            if (GUILayout.Button("清空", UiTheme.CompactButtonStyle, GUILayout.Width(54f), GUILayout.Height(26f)))
                _attrSearchQuery = _appliedAttrQuery = "";
            GUILayout.EndHorizontal();

            List<int> ids = new List<int>(Cfg.PersonAttrCfgMap.Keys);
            ids.Sort();
            List<int> matchedIds = new List<int>(ids.Count);
            for (int i = 0; i < ids.Count; i++)
            {
                int aid = ids[i];
                if (!MatchesAttrCategory(aid, _attrFilterCategory)) continue;
                string name = GameActions.GetAttrName(aid);
                if (!string.IsNullOrWhiteSpace(_appliedAttrQuery))
                {
                    if (!GameActions.MatchesMultiKeyword($"{aid} {name}".ToLowerInvariant(), _appliedAttrQuery))
                        continue;
                }
                matchedIds.Add(aid);
            }

            GUILayout.Label($"<color=#6E6054>共匹配 {matchedIds.Count} 项属性</color>", UiTheme.SmallLabelStyle);

            _attrMasterScroll = GUILayout.BeginScrollView(_attrMasterScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));
            float attrMaxW = Mathf.Max(80f, masterW - 44f);
            for (int i = 0; i < matchedIds.Count; i++)
            {
                int aid = matchedIds[i];
                string name = GameActions.GetAttrName(aid);
                bool sel = (_selectedAttrId == aid);
                float cur = role.GetAttr(aid);
                GUIStyle btnStyle = sel ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle;
                string fitted = UiTheme.TruncateToWidth($"[{aid}] {name}   ({cur:F1})", btnStyle, attrMaxW);
                if (GUILayout.Button(fitted, btnStyle, GUILayout.Height(26f)))
                {
                    _selectedAttrId = aid;
                }
                GUILayout.Space(2f);
            }
            if (matchedIds.Count == 0)
                GUILayout.Label("<color=#6E6054>无匹配属性</color>", UiTheme.SmallLabelStyle);
            GUILayout.EndScrollView();
        }

        private void DrawTab3AttrDetailWorkbench()
        {
            Role role = GameActions.GetMainRole();
            if (role == null || Cfg.PersonAttrCfgMap == null) return;
            if (!Cfg.PersonAttrCfgMap.ContainsKey(_selectedAttrId)) _selectedAttrId = 1;

            int aid = _selectedAttrId;
            string name = GameActions.GetAttrName(aid);
            float cur = role.GetAttr(aid);
            float baseVal = role.GetAttr(aid, isBase: true);
            float maxVal = role.GetAttrMax(aid);
            string maxStr = maxVal < 1e8f ? $"{maxVal:F1}" : "无上限";

            GUILayout.Label($"<color=#236B9E>[{aid}]</color> {name}", UiTheme.HeaderLabelStyle);
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.Label($"实时值: <color=#1F7A48>{cur:F1}</color>  |  基础值: <color=#B85D0E>{baseVal:F1}</color>  |  上限: {maxStr}", UiTheme.LabelStyle);
            GUILayout.Space(6f);

            GUILayout.Label("快捷增减数值", UiTheme.SmallLabelStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("-100", UiTheme.CompactDangerButtonStyle, GUILayout.Height(28f))) ApplyAttrDelta(role, aid, name, -100f);
            if (GUILayout.Button("-10", UiTheme.CompactDangerButtonStyle, GUILayout.Height(28f))) ApplyAttrDelta(role, aid, name, -10f);
            if (GUILayout.Button("+10", UiTheme.CompactButtonStyle, GUILayout.Height(28f))) ApplyAttrDelta(role, aid, name, 10f);
            if (GUILayout.Button("+100", UiTheme.CompactButtonStyle, GUILayout.Height(28f))) ApplyAttrDelta(role, aid, name, 100f);
            if (GUILayout.Button("+1000", UiTheme.CompactGreenButtonStyle, GUILayout.Height(28f))) ApplyAttrDelta(role, aid, name, 1000f);
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            GUILayout.Label("自定义基础值:", UiTheme.SmallLabelStyle, GUILayout.ExpandWidth(false));
            GUI.SetNextControlName("Input_AttrCustomVal");
            _attrCustomValue = GUILayout.TextField(_attrCustomValue, UiTheme.TextFieldStyle, GUILayout.Width(96f));
            if (GUILayout.Button("设为该值", UiTheme.CompactGreenButtonStyle, GUILayout.Width(88f), GUILayout.Height(26f)))
            {
                if (float.TryParse(_attrCustomValue, out float v))
                {
                    role.SetAttr(aid, v);
                    ModState.SetStatus($"已将 [{aid}] {name} 基础值设为 {v:F1}（实时值 {role.GetAttr(aid):F1}）", source: "属性");
                }
                else ModState.SetStatus("请输入合法数值", isError: true, source: "属性");
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
        }

        private void DrawTab3StateMasterList(float masterW)
        {
            Role role = GameActions.GetMainRole();
            if (role == null || Cfg.PersonStateCfgMap == null) return;

            int activeCnt = role.States != null ? role.States.Count : 0;
            if (_onlyActiveState && activeCnt != _lastActiveStateCount)
            {
                _lastActiveStateCount = activeCnt;
                _stateListDirty = true;
            }

            // Tier 2: 搜索 + 清空(54px)
            GUILayout.BeginHorizontal();
            GUI.SetNextControlName("Input_StateSearch");
            string nextQ = GUILayout.TextField(_stateSearchQuery, UiTheme.TextFieldStyle, GUILayout.ExpandWidth(true));
            if (nextQ != _stateSearchQuery)
            {
                _stateSearchQuery = nextQ;
                _stateDebounceUntil = Time.unscaledTime + 0.25f;
                _statePage = 0;
            }
            if (_stateSearchQuery != _appliedStateQuery && Time.unscaledTime >= _stateDebounceUntil)
            {
                _appliedStateQuery = _stateSearchQuery;
                _stateListDirty = true;
            }
            if (GUILayout.Button("清空", UiTheme.CompactButtonStyle, GUILayout.Width(54f), GUILayout.Height(26f)))
            {
                _stateSearchQuery = _appliedStateQuery = "";
                _statePage = 0;
                _stateListDirty = true;
            }
            GUILayout.EndHorizontal();

            if (_stateListDirty) RebuildStateFilteredList(role);

            int totalPages = Mathf.Max(1, (_stateFiltered.Count + StatePageSize - 1) / StatePageSize);
            _statePage = Mathf.Clamp(_statePage, 0, totalPages - 1);

            // Tier 3: 仅已生效过滤 + 翻页
            GUILayout.BeginHorizontal();
            bool nextOnlyActive = UiTheme.DrawToggle(_onlyActiveState, "仅已生效", GUILayout.Width(120f), GUILayout.Height(22f));
            if (nextOnlyActive != _onlyActiveState)
            {
                _onlyActiveState = nextOnlyActive;
                _lastActiveStateCount = activeCnt;
                _statePage = 0;
                _stateListDirty = true;
            }
            GUILayout.FlexibleSpace();
            GUILayout.Label($"<color=#6E6054>{_statePage + 1}/{totalPages}</color>", UiTheme.SmallLabelStyle, GUILayout.ExpandWidth(false));
            GUI.enabled = _statePage > 0;
            if (GUILayout.Button("◀", UiTheme.CompactButtonStyle, GUILayout.Width(28f), GUILayout.Height(22f))) _statePage--;
            GUI.enabled = _statePage < totalPages - 1;
            if (GUILayout.Button("▶", UiTheme.CompactButtonStyle, GUILayout.Width(28f), GUILayout.Height(22f))) _statePage++;
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            // Tier 4: 列表本体
            _stateMasterScroll = GUILayout.BeginScrollView(_stateMasterScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));
            float stateMaxW = Mathf.Max(80f, masterW - 44f);

            GUILayout.Label($"<color=#1F7A48>■ 当前已生效 ({activeCnt})</color>", UiTheme.SmallLabelStyle);
            if (activeCnt > 0)
            {
                List<StateData> snap = new List<StateData>(role.States);
                for (int i = 0; i < snap.Count; i++)
                {
                    StateData sd = snap[i];
                    if (sd == null) continue;
                    string sname = (Cfg.PersonStateCfgMap.TryGetValue(sd.id, out PersonStateCfg sc)) ? sc.name : $"#{sd.id}";
                    if (!string.IsNullOrWhiteSpace(_appliedStateQuery))
                    {
                        string blob = $"{sd.id} {sname}".ToLowerInvariant();
                        if (!GameActions.MatchesMultiKeyword(blob, _appliedStateQuery)) continue;
                    }
                    string rStr = sd.restRound < 0 ? "永久" : $"{sd.restRound}回";
                    bool sel = (_selectedStateId == sd.id);
                    GUIStyle btnStyle = sel ? UiTheme.CompactActiveTabStyle : UiTheme.CompactGreenButtonStyle;
                    string fitted = UiTheme.TruncateToWidth($"★ [{sd.id}] {sname} ({rStr})", btnStyle, stateMaxW);
                    if (GUILayout.Button(fitted, btnStyle, GUILayout.Height(26f)))
                        _selectedStateId = sd.id;
                    GUILayout.Space(2f);
                }
            }
            else
            {
                GUILayout.Label("<color=#6E6054>  当前无生效状态</color>", UiTheme.SmallLabelStyle);
            }

            if (!_onlyActiveState)
            {
                GUILayout.Space(4f);
                GUILayout.Label($"<color=#236B9E>■ 配置库 (共 {_stateFiltered.Count} 项)</color>", UiTheme.SmallLabelStyle);
                int start = _statePage * StatePageSize;
                int end = Mathf.Min(_stateFiltered.Count, start + StatePageSize);
                for (int i = start; i < end; i++)
                {
                    PersonStateCfg sc = _stateFiltered[i];
                    bool isActive = role.HasState(sc.id);
                    bool sel = (_selectedStateId == sc.id);
                    string tag = isActive ? " ✓" : "";
                    GUIStyle btnStyle = sel ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle;
                    string fitted = UiTheme.TruncateToWidth($"[{sc.id}] {sc.name}{tag}", btnStyle, stateMaxW);
                    if (GUILayout.Button(fitted, btnStyle, GUILayout.Height(26f)))
                        _selectedStateId = sc.id;
                    GUILayout.Space(2f);
                }
            }
            GUILayout.EndScrollView();
        }

        private void DrawTab3StateDetailWorkbench()
        {
            Role role = GameActions.GetMainRole();
            if (role == null || Cfg.PersonStateCfgMap == null) return;

            int activeCnt = role.States != null ? role.States.Count : 0;
            GUILayout.BeginHorizontal();
            GUILayout.Label($"状态 / Buff 操作台（已生效 {activeCnt} 项）", UiTheme.HeaderLabelStyle);
            GUILayout.FlexibleSpace();
            GUI.enabled = activeCnt > 0;
            if (UiTheme.DrawConfirmDangerButton("tab3_clear_all_states", "一键清空状态", 116f, compact: true, height: 26f, protectActionTag: "清空全部状态"))
                Phase3Actions.ClearAllRoleStates();
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            if (_selectedStateId <= 0 || !Cfg.PersonStateCfgMap.ContainsKey(_selectedStateId))
            {
                if (activeCnt > 0 && role.States[0] != null) _selectedStateId = role.States[0].id;
                else if (_stateFiltered.Count > 0) _selectedStateId = _stateFiltered[0].id;
            }

            if (_selectedStateId > 0 && Cfg.PersonStateCfgMap.TryGetValue(_selectedStateId, out PersonStateCfg sc))
            {
                StateData activeSd = role.States?.Find(s => s != null && s.id == sc.id);
                bool isActive = activeSd != null;
                string statusBadge = isActive
                    ? (activeSd.restRound < 0 ? "<color=#1F7A48>[已生效 · 永久]</color>" : $"<color=#B85D0E>[已生效 · 剩余 {activeSd.restRound} 回合]</color>")
                    : "<color=#6E6054>[未生效]</color>";

                GUILayout.BeginVertical(UiTheme.BoxStyle);
                GUILayout.Label($"<color=#236B9E>[{sc.id}]</color> {sc.name}  {statusBadge}", UiTheme.LabelStyle);
                GUILayout.Label(!string.IsNullOrEmpty(sc.desc) ? GameActions.StripRichText(sc.desc) : "<color=#6E6054>无描述信息</color>", UiTheme.SmallLabelStyle);

                GUILayout.Space(6f);
                GUILayout.BeginHorizontal();
                GUILayout.Label("持续回合(0默认):", UiTheme.SmallLabelStyle, GUILayout.ExpandWidth(false));
                GUI.SetNextControlName("Input_StateDuration");
                _stateDurationInput = GUILayout.TextField(_stateDurationInput, UiTheme.TextFieldStyle, GUILayout.Width(54f));
                int durInput = int.TryParse(_stateDurationInput, out int parsedDur) ? parsedDur : 0;

                if (isActive)
                {
                    if (GUILayout.Button("刷新回合", UiTheme.CompactGreenButtonStyle, GUILayout.Width(88f), GUILayout.Height(26f)))
                        Phase3Actions.RefreshRoleStateDuration(sc.id, durInput);
                }
                else
                {
                    if (GUILayout.Button("添加状态", UiTheme.CompactGreenButtonStyle, GUILayout.Width(88f), GUILayout.Height(26f)))
                    {
                        role.AddState(sc.id, durInput);
                        ModState.SetStatus($"已给主角添加状态 [{sc.id}] {sc.name} (回合={durInput})", source: "状态");
                    }
                }

                GUI.enabled = isActive;
                if (GUILayout.Button("移除此状态", UiTheme.CompactDangerButtonStyle, GUILayout.Width(96f), GUILayout.Height(26f)))
                {
                    role.DelState(sc.id);
                    ModState.SetStatus($"已移除主角状态 [{sc.id}] {sc.name}", source: "状态");
                }
                GUI.enabled = true;
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
            }
            else
            {
                GUILayout.Label("<color=#6E6054>请在左侧点选任意状态条目查看详情与增删。</color>", UiTheme.SmallLabelStyle);
            }
        }

        private void DrawTab3IncMasterList(float masterW)
        {
            (int id, string name)[] quickAttrs = { (-1, "全"), (1, "智"), (2, "情"), (4, "体"), (30, "钱"), (300, "压"), (302, "效") };
            GUILayout.BeginHorizontal();
            for (int i = 0; i < quickAttrs.Length; i++)
            {
                var q = quickAttrs[i];
                if (GUILayout.Button(q.name, _incSelectedAttrId == q.id ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle, GUILayout.Height(24f)))
                {
                    _incSelectedAttrId = q.id;
                    _incCustomAttrInput = q.id >= 0 ? q.id.ToString() : "";
                    _incNeedsRefresh = true;
                }
            }
            GUILayout.EndHorizontal();

            // Tier 2: 搜索 + 清空(54px)
            GUILayout.BeginHorizontal();
            GUI.SetNextControlName("Input_IncSearch");
            _incSearchQuery = GUILayout.TextField(_incSearchQuery, UiTheme.TextFieldStyle, GUILayout.ExpandWidth(true));
            if (GUILayout.Button("清空", UiTheme.CompactButtonStyle, GUILayout.Width(54f), GUILayout.Height(26f)))
                _incSearchQuery = "";
            GUILayout.EndHorizontal();

            if (_incNeedsRefresh)
            {
                int typeFilter = int.TryParse(_incCustomTypeInput.Trim(), out int ti) ? ti : -1;
                _incCachedList = Phase3Actions.QueryRoleIncreasers(_incSelectedAttrId, typeFilter);
                _incNeedsRefresh = false;
            }

            // Tier 3: 统计 + 刷新
            GUILayout.BeginHorizontal();
            GUILayout.Label($"<color=#6E6054>共 {_incCachedList.Count} 条乘区</color>", UiTheme.SmallLabelStyle);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("刷新", UiTheme.CompactGreenButtonStyle, GUILayout.Width(54f), GUILayout.Height(22f)))
            {
                _incSelectedAttrId = int.TryParse(_incCustomAttrInput.Trim(), out int aid) ? aid : -1;
                _incNeedsRefresh = true;
            }
            GUILayout.EndHorizontal();

            // Tier 4: 列表本体
            _incMasterScroll = GUILayout.BeginScrollView(_incMasterScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));
            float incMaxW = Mathf.Max(80f, masterW - 44f);
            int shown = 0;
            for (int i = 0; i < _incCachedList.Count; i++)
            {
                IncreaserEntryInfo info = _incCachedList[i];
                if (!string.IsNullOrWhiteSpace(_incSearchQuery))
                {
                    string blob = $"{info.IncType} {info.TargetId} {info.Tag} {info.DisplayText} {info.Uid}".ToLowerInvariant();
                    if (!GameActions.MatchesMultiKeyword(blob, _incSearchQuery)) continue;
                }
                if (++shown > 120) break;
                bool sel = (_selectedIncUid == info.Uid);
                GUIStyle btnStyle = sel ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle;
                string fullTag = $"[{info.TargetId}] {GameActions.StripRichText(info.Tag)} ({info.SelfValue:0.##})";
                string fitted = UiTheme.TruncateToWidth(fullTag, btnStyle, incMaxW);
                if (GUILayout.Button(fitted, btnStyle, GUILayout.Height(26f)))
                    _selectedIncUid = info.Uid;
                GUILayout.Space(2f);
            }
            if (shown == 0)
                GUILayout.Label("<color=#6E6054>无生效乘区条目</color>", UiTheme.SmallLabelStyle);
            GUILayout.EndScrollView();
        }

        private void DrawTab3IncDetailWorkbench()
        {
            GUILayout.Label($"乘区 & 每回合加成详情（共 {_incCachedList.Count} 条）", UiTheme.HeaderLabelStyle);
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.BeginHorizontal();
            GUILayout.Label("属性ID(空=全):", UiTheme.SmallLabelStyle, GUILayout.ExpandWidth(false));
            GUI.SetNextControlName("Input_IncAttrId");
            _incCustomAttrInput = GUILayout.TextField(_incCustomAttrInput, UiTheme.TextFieldStyle, GUILayout.Width(54f));
            GUILayout.Label("IncType:", UiTheme.SmallLabelStyle, GUILayout.ExpandWidth(false));
            GUI.SetNextControlName("Input_IncTypeId");
            _incCustomTypeInput = GUILayout.TextField(_incCustomTypeInput, UiTheme.TextFieldStyle, GUILayout.Width(48f));
            if (GUILayout.Button("按条件查询", UiTheme.CompactGreenButtonStyle, GUILayout.Width(94f), GUILayout.Height(26f)))
            {
                _incSelectedAttrId = int.TryParse(_incCustomAttrInput.Trim(), out int aid) ? aid : -1;
                _incNeedsRefresh = true;
            }
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            IncreaserEntryInfo cur = _incCachedList.Find(x => x.Uid == _selectedIncUid);
            if (cur == null && _incCachedList.Count > 0)
            {
                cur = _incCachedList[0];
                _selectedIncUid = cur.Uid;
            }

            GUILayout.Space(6f);
            if (cur != null)
            {
                GUILayout.BeginVertical(UiTheme.BoxStyle);
                GUILayout.Label($"<color=#236B9E>[{cur.IncType}({(int)cur.IncType}) | 目标ID:{cur.TargetId}]</color>", UiTheme.LabelStyle);
                GUILayout.Label($"描述：{cur.DisplayText}", UiTheme.LabelStyle);
                GUILayout.Label($"<color=#6E6054>来源 Tag: {cur.Tag} | 数值: {cur.SelfValue:0.###} | 类型: {cur.TypeName} | uid={cur.Uid}</color>", UiTheme.SmallLabelStyle);
                GUILayout.Space(6f);
                if (GUILayout.Button("卸载该增长器 / 乘区", UiTheme.CompactDangerButtonStyle, GUILayout.Width(160f), GUILayout.Height(28f)))
                {
                    if (Phase3Actions.RemoveIncreaserByUid(cur.Uid))
                    {
                        _selectedIncUid = 0;
                        _incNeedsRefresh = true;
                    }
                }
                GUILayout.EndVertical();
            }
            else
            {
                GUILayout.Label("<color=#6E6054>当前筛选条件下未找到生效中的加算/乘区条目。</color>", UiTheme.SmallLabelStyle);
            }
        }

        private static bool MatchesAttrCategory(int id, int cat)
        {
            switch (cat)
            {
                case 1: return id == 1 || id == 2 || id == 4;
                case 2: return id == 0 || id == 7 || id == 8 || id == 9 || id == 10 || id == 11 || id == 20 || id == 30 || id == 300 || id == 301 || id == 302 || id == 303 || id == 1000;
                case 3: return id >= 101 && id <= 110;
                case 4: return id >= 501 && id <= 510;
                case 5: return id >= 9000 || (id >= 321 && id <= 421) || (id >= 601 && id <= 603);
                default: return true;
            }
        }

        private static void ApplyAttrDelta(Role role, int aid, string name, float delta)
        {
            role.UpdateAttr(aid, delta);
            ModState.SetStatus($"[{aid}] {name} {(delta >= 0 ? "+" : "")}{delta:F1} → 当前 {role.GetAttr(aid):F1}", source: "属性");
        }

        private void RebuildStateFilteredList(Role role)
        {
            _stateListDirty = false;
            _stateFiltered.Clear();
            if (Cfg.PersonStateCfgMap == null) return;
            foreach (var kv in Cfg.PersonStateCfgMap)
            {
                PersonStateCfg sc = kv.Value;
                if (sc == null) continue;
                if (_onlyActiveState && (role == null || !role.HasState(sc.id))) continue;
                string blob = $"{sc.id} {sc.name} {sc.desc}".ToLowerInvariant();
                if (GameActions.MatchesMultiKeyword(blob, _appliedStateQuery))
                    _stateFiltered.Add(sc);
            }
            _stateFiltered.Sort((a, b) => a.id.CompareTo(b.id));
        }

        private void DrawBottomStatusBar()
        {
            GUILayout.Space(4f);
            string color = ModState.LastStatusIsError ? "#B8322B" : "#236B9E";
            GUILayout.Label($"<color=#6E6054>[{ModState.LastStatusTime}]</color> <color={color}>{ModState.LastStatusMessage}</color>", UiTheme.StatusBarStyle, GUILayout.Height(28f));
        }
    }
}

using System;
using BepInEx;
using Sdk;
using StudentAgeDebugMod.Core;
using StudentAgeDebugMod.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using View.Evt;

namespace StudentAgeDebugMod
{
    [BepInPlugin(ModState.PluginGuid, ModState.PluginName, ModState.PluginVersion)]
    public sealed class Plugin : BaseUnityPlugin
    {
        private void Awake()
        {
            ModState.Log = Logger;

            ModState.MenuHotkey = Config.Bind(
                "Hotkeys",
                "MenuToggleKey",
                KeyCode.F9,
                "主悬浮控制台菜单呼出/隐藏热键（避开 F1/F2/F4/F5/F8 与 `）");

            ModState.HudHotkey = Config.Bind(
                "Hotkeys",
                "MonitorHudToggleKey",
                KeyCode.F10,
                "独立实时监控小浮窗呼出/隐藏热键");

            ModState.DefaultSandboxOnStart = Config.Bind(
                "Safety",
                "DefaultSandboxEnabled",
                true,
                "启动游戏时是否默认开启全局防污染沙盒模式（允许读原档，拦截正式档覆盖、_global 落盘与 Steam 成就写入）");

            ModState.ShowHudOnStart = Config.Bind(
                "UI",
                "ShowMonitorHudOnStart",
                false,
                "启动游戏时是否默认显示角落监控小浮窗");

            ModState.UiScaleConfig = Config.Bind(
                "UI",
                "UiScale",
                1.0f,
                "界面缩放倍率（支持 1.0 / 1.15 / 1.3）");

            ModState.AutoHideMenuDuringStoryConfig = Config.Bind(
                "UI",
                "AutoHideMenuDuringStory",
                true,
                "对话/剧情/CG/热线进行时是否自动隐藏主控制台，并在彻底结束后自动恢复弹出（默认开启）");

            ModState.CustomWindowWidthConfig = Config.Bind(
                "UI",
                "CustomWindowWidth",
                ModState.DefaultWindowWidth,
                "主控制台自定义基准宽度（逻辑像素，默认 1040）");

            ModState.CustomWindowHeightConfig = Config.Bind(
                "UI",
                "CustomWindowHeight",
                ModState.DefaultWindowHeight,
                "主控制台自定义基准高度（逻辑像素，默认 720）");

            ModState.MiddlePaneRatioConfig = Config.Bind(
                "UI",
                "MiddlePaneRatio",
                ModState.DefaultMiddlePaneRatio,
                "中栏与右栏宽度分配比例（0.20 ~ 0.72，默认 0.36）");

            ModState.LoadLayoutFromConfig();
            ModState.SandboxEnabled = ModState.DefaultSandboxOnStart.Value;
            ModState.ShowMonitorHud = ModState.ShowHudOnStart.Value;
            ModState.ShowMainMenu = false;
            ModState.WasMenuOpenBeforeStory = false;
            ModState.StoryEndIdleTimer = 0f;

            ModPatchCoordinator.InstallBootstrapPatch();
            DebugModRunner.EnsureAlive();
            SceneManager.sceneLoaded += OnSceneLoaded;

            Logger.LogInfo($"{ModState.PluginName} v{ModState.PluginVersion} 已初始化 | 沙盒={(ModState.SandboxEnabled ? "开启" : "关闭")} | 缩放={ModState.UiScale:F2}x | 热键={ModState.MenuHotkey.Value}/{ModState.HudHotkey.Value}");
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            DebugModRunner.EnsureAlive();
        }
    }

    public sealed class DebugModRunner : MonoBehaviour
    {
        private static DebugModRunner _instance;

        private InputBlocker _inputBlocker;
        private MainMenuWindow _mainMenu;
        private MonitorHudWindow _monitorHud;
        private float _nextLockTick;
        private bool _loggedAlive;
        private int _lastMenuToggleFrame = -1;
        private int _lastHudToggleFrame = -1;
        private bool _wasInStoryLastFrame;
        private bool _manualOverrideDuringStory;

        public static void EnsureAlive()
        {
            if (_instance != null)
                return;

            GameObject go = new GameObject("StudentAgeDebugMod_Runner");
            go.hideFlags = HideFlags.HideAndDontSave;
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<DebugModRunner>();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            gameObject.hideFlags = HideFlags.HideAndDontSave;
            DontDestroyOnLoad(gameObject);

            _inputBlocker = new InputBlocker();
            _mainMenu = new MainMenuWindow();
            _monitorHud = new MonitorHudWindow();
        }

        private void Update()
        {
            if (!_loggedAlive)
            {
                _loggedAlive = true;
                ModState.Log?.LogInfo($"[Runner] 主循环已存活运行（场景={SceneManager.GetActiveScene().name}），按 {ModState.MenuHotkey.Value} 呼出主菜单 / {ModState.HudHotkey.Value} 呼出监控浮窗");
            }

            ModSelfCheck.SafeRun("热键:主菜单", () =>
            {
                if (WasHotkeyPressedThisFrame(ModState.MenuHotkey.Value) && _lastMenuToggleFrame != Time.frameCount)
                {
                    _lastMenuToggleFrame = Time.frameCount;
                    ToggleMainMenu();
                }
            });

            ModSelfCheck.SafeRun("热键:监控浮窗", () =>
            {
                if (WasHotkeyPressedThisFrame(ModState.HudHotkey.Value) && _lastHudToggleFrame != Time.frameCount)
                {
                    _lastHudToggleFrame = Time.frameCount;
                    ModState.ShowMonitorHud = !ModState.ShowMonitorHud;
                    ModState.Log?.LogInfo($"[热键] 监控浮窗 -> {(ModState.ShowMonitorHud ? "显示" : "隐藏")}");
                }
            });

            // 剧情/对话自动隐藏 + 结束 0.3s 稳态回弹状态机
            ModSelfCheck.SafeRun("状态机:剧情显隐", TickStoryMenuAutoHide);

            // CG 预览激活态：左键/右键点击屏幕或按 Esc 直接安全关闭 CGView
            ModSelfCheck.SafeRun("热键:CG预览关闭", HandleActiveCgPreviewClose);

            // 主菜单展开状态下按 Esc 快捷触发【清理卡死弹窗】（避免干扰正常对局内暂停菜单）
            ModSelfCheck.SafeRun("热键:Esc清理弹窗", () =>
            {
                if (ModState.ShowMainMenu && !ModState.IsCustomCgPreviewActive && WasHotkeyPressedThisFrame(KeyCode.Escape))
                {
                    string focused = GUI.GetNameOfFocusedControl();
                    bool typing = !string.IsNullOrEmpty(focused) && focused.StartsWith("Input_", StringComparison.Ordinal);
                    if (!typing)
                    {
                        GameActions.EmergencyCloseStuckPopups();
                    }
                }
            });

            if (Time.unscaledTime >= _nextLockTick)
            {
                _nextLockTick = Time.unscaledTime + 0.35f;
                ModSelfCheck.SafeRun("定时:资源锁定", GameActions.TickResourceLocks);
                ModSelfCheck.SafeRun("定时:考场透视", () => Phase3Actions.TickExamXRay());
            }
        }

        private void HandleActiveCgPreviewClose()
        {
            if (!ModState.IsCustomCgPreviewActive)
                return;

            // 若 CGView 已关闭则复位标记
            if (!UIMgr.IsViewOpened<CGView>())
            {
                ModState.IsCustomCgPreviewActive = false;
                return;
            }

            // 跳过打开当帧与下一帧，防止触发按钮点击本身瞬间把刚打开的 CG 关掉
            if (Time.frameCount - ModState.CustomCgPreviewOpenedFrame <= 2)
                return;

            bool escPressed = WasHotkeyPressedThisFrame(KeyCode.Escape);
            bool mouseClicked = WasMouseLeftOrRightPressedThisFrame();

            if (mouseClicked && IsPointerOverModUi())
                mouseClicked = false;

            if (escPressed || mouseClicked)
            {
                ModState.IsCustomCgPreviewActive = false;
                try
                {
                    UIMgr.CloseView<CGView>();
                    ModState.SetStatus("已关闭 CG 预览", source: "CG");
                }
                catch { }
            }
        }

        private bool IsPointerOverModUi()
        {
            Vector2 pos = Vector2.zero;
            try
            {
                if (Mouse.current != null)
                    pos = Mouse.current.position.ReadValue();
                else
                    pos = Input.mousePosition;
            }
            catch { }

            // 转为 IMGUI 顶部原点坐标
            Vector2 guiPos = new Vector2(pos.x, Screen.height - pos.y) / ModState.UiScale;
            if (ModState.ShowMainMenu && _mainMenu != null && _mainMenu.WindowRect.Contains(guiPos))
                return true;
            if (ModState.ShowMonitorHud && _monitorHud != null && _monitorHud.WindowRect.Contains(guiPos))
                return true;
            return false;
        }

        private static bool WasMouseLeftOrRightPressedThisFrame()
        {
            try
            {
                Mouse m = Mouse.current;
                if (m != null && (m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame))
                    return true;
            }
            catch { }

            try
            {
                if (Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1))
                    return true;
            }
            catch { }

            return false;
        }

        public static void ForceReleaseInputBlocker()
        {
            try
            {
                _instance?._inputBlocker?.ForceReset();
            }
            catch { }
        }

        public static void SyncInputBlockerImmediate()
        {
            try
            {
                if (_instance == null || _instance._inputBlocker == null || _instance._mainMenu == null || _instance._monitorHud == null)
                    return;
                _instance._inputBlocker.SyncBlockers(
                    ModState.ShowMainMenu,
                    _instance._mainMenu.GetEffectiveBlockerRect(),
                    ModState.ShowMonitorHud,
                    _instance._monitorHud.WindowRect,
                    ModState.UiScale);
                if (!ModState.ShowMainMenu)
                    _instance._inputBlocker.ReleaseKeyboardLock();
            }
            catch { }
        }

        /// <summary>
        /// 触发或进入剧情/对话/CG/热线时调用：开启「剧情时隐藏控制台」且当前控制台处于打开态时，
        /// 记录 WasMenuOpenBeforeStory = true 并立即隐藏主控制台、释放 InputBlocker，确保不挡对话点击。
        /// </summary>
        public static void NotifyStoryAutoHideIfNeeded()
        {
            try
            {
                if (!ModState.AutoHideMenuDuringStory) return;
                ModState.StoryEndIdleTimer = 0f;
                if (_instance != null) _instance._manualOverrideDuringStory = false;

                if (ModState.ShowMainMenu)
                {
                    ModState.WasMenuOpenBeforeStory = true;
                    ModState.ShowMainMenu = false;
                    SyncInputBlockerImmediate();
                }
            }
            catch { }
        }

        /// <summary>
        /// 玩家主动手动切换主控制台显隐（按 F9 或点窗口 ×）时调用：
        /// 立即清零 WasMenuOpenBeforeStory，若正在剧情中则标记手动覆盖，防止状态机干预玩家操作。
        /// </summary>
        public static void NotifyManualMenuOverride()
        {
            ModState.WasMenuOpenBeforeStory = false;
            ModState.StoryEndIdleTimer = 0f;
            if (_instance != null && GameActions.IsStoryOrModalActive())
            {
                _instance._manualOverrideDuringStory = true;
            }
        }

        private void TickStoryMenuAutoHide()
        {
            if (!GameActions.IsInGame())
            {
                ModState.WasMenuOpenBeforeStory = false;
                ModState.StoryEndIdleTimer = 0f;
                _wasInStoryLastFrame = false;
                _manualOverrideDuringStory = false;
                return;
            }

            if (!ModState.AutoHideMenuDuringStory)
            {
                ModState.WasMenuOpenBeforeStory = false;
                ModState.StoryEndIdleTimer = 0f;
                _wasInStoryLastFrame = GameActions.IsStoryOrModalActive();
                _manualOverrideDuringStory = false;
                return;
            }

            bool inStory = GameActions.IsStoryOrModalActive();

            if (inStory)
            {
                ModState.StoryEndIdleTimer = 0f;
                // 刚进入新剧情/对话段时解除上一轮手动覆盖并自动隐藏已打开的控制台
                if (!_wasInStoryLastFrame)
                {
                    _manualOverrideDuringStory = false;
                    if (ModState.ShowMainMenu)
                    {
                        ModState.WasMenuOpenBeforeStory = true;
                        ModState.ShowMainMenu = false;
                        SyncInputBlockerImmediate();
                    }
                }
                else if (!_manualOverrideDuringStory && ModState.ShowMainMenu)
                {
                    // 非玩家手动覆盖且处于剧情中，同步隐藏
                    ModState.WasMenuOpenBeforeStory = true;
                    ModState.ShowMainMenu = false;
                    SyncInputBlockerImmediate();
                }
            }
            else
            {
                _manualOverrideDuringStory = false;
                if (ModState.WasMenuOpenBeforeStory)
                {
                    // 彻底退出对话/演出并回到自由态后累计 0.3s 防抖（防多段连续事件切换闪烁）
                    ModState.StoryEndIdleTimer += Time.unscaledDeltaTime;
                    if (ModState.StoryEndIdleTimer >= 0.3f)
                    {
                        ModState.WasMenuOpenBeforeStory = false;
                        ModState.StoryEndIdleTimer = 0f;
                        ModState.ShowMainMenu = true;
                        SyncInputBlockerImmediate();
                    }
                }
                else
                {
                    ModState.StoryEndIdleTimer = 0f;
                }
            }

            _wasInStoryLastFrame = inStory;
        }

        private void LateUpdate()
        {
            ModSelfCheck.SafeRun("LateUpdate:同步防穿透层", () =>
            {
                if (_inputBlocker != null && _mainMenu != null && _monitorHud != null)
                {
                    _inputBlocker.SyncBlockers(
                        ModState.ShowMainMenu,
                        _mainMenu.GetEffectiveBlockerRect(),
                        ModState.ShowMonitorHud,
                        _monitorHud.WindowRect,
                        ModState.UiScale);
                }
            });
        }

        private void OnGUI()
        {
            ModSelfCheck.SafeGuiCall("OnGUI:热键检测", () =>
            {
                Event e = Event.current;
                if (e != null && e.type == EventType.KeyDown)
                {
                    if (e.keyCode == ModState.MenuHotkey.Value && _lastMenuToggleFrame != Time.frameCount)
                    {
                        _lastMenuToggleFrame = Time.frameCount;
                        ToggleMainMenu();
                        e.Use();
                    }
                    else if (e.keyCode == ModState.HudHotkey.Value && _lastHudToggleFrame != Time.frameCount)
                    {
                        _lastHudToggleFrame = Time.frameCount;
                        ModState.ShowMonitorHud = !ModState.ShowMonitorHud;
                        e.Use();
                    }
                }
            });

            if (!ModState.ShowMainMenu && !ModState.ShowMonitorHud)
            {
                _inputBlocker?.SyncKeyboardFocus(false);
                return;
            }

            UiTheme.EnsureInitialized();

            float scale = ModState.UiScale;
            Matrix4x4 prevMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));

            try
            {
                if (ModState.ShowMonitorHud)
                {
                    ModSelfCheck.SafeGuiCall("OnGUI:监控浮窗", () => _monitorHud.Draw(scale));
                }

                if (ModState.ShowMainMenu)
                {
                    ModSelfCheck.SafeGuiCall("OnGUI:主菜单窗口", () => _mainMenu.Draw(scale));
                }
            }
            finally
            {
                GUI.matrix = prevMatrix;
            }

            // 若拖拽窗口边缘或分栏线改变了窗口尺寸，即时同步防穿透层，避免 1 帧滞后穿透
            if (ModState.ShowMainMenu && _inputBlocker != null && _mainMenu != null && _monitorHud != null)
            {
                _inputBlocker.SyncBlockers(
                    ModState.ShowMainMenu,
                    _mainMenu.GetEffectiveBlockerRect(),
                    ModState.ShowMonitorHud,
                    _monitorHud.WindowRect,
                    scale);
            }

            string focused = GUI.GetNameOfFocusedControl();
            bool textInputFocused = ModState.ShowMainMenu && !string.IsNullOrEmpty(focused) && focused.StartsWith("Input_", StringComparison.Ordinal);
            _inputBlocker?.SyncKeyboardFocus(textInputFocused);
        }

        private void ToggleMainMenu()
        {
            ModState.ShowMainMenu = !ModState.ShowMainMenu;
            NotifyManualMenuOverride();
            if (!ModState.ShowMainMenu)
            {
                _inputBlocker?.ReleaseKeyboardLock();
            }
            SyncInputBlockerImmediate();
            ModState.Log?.LogInfo($"[热键] 主菜单 -> {(ModState.ShowMainMenu ? "显示" : "隐藏")}");
        }

        private static bool WasHotkeyPressedThisFrame(KeyCode keyCode)
        {
            try
            {
                Keyboard kb = Keyboard.current;
                if (kb != null && TryConvertKeyCode(keyCode, out Key newKey))
                {
                    var ctrl = kb[newKey];
                    if (ctrl != null && ctrl.wasPressedThisFrame)
                        return true;
                }
            }
            catch { }

            try
            {
                if (Input.GetKeyDown(keyCode))
                    return true;
            }
            catch { }

            return false;
        }

        private static bool TryConvertKeyCode(KeyCode kc, out Key key)
        {
            switch (kc)
            {
                case KeyCode.F1: key = Key.F1; return true;
                case KeyCode.F2: key = Key.F2; return true;
                case KeyCode.F3: key = Key.F3; return true;
                case KeyCode.F4: key = Key.F4; return true;
                case KeyCode.F5: key = Key.F5; return true;
                case KeyCode.F6: key = Key.F6; return true;
                case KeyCode.F7: key = Key.F7; return true;
                case KeyCode.F8: key = Key.F8; return true;
                case KeyCode.F9: key = Key.F9; return true;
                case KeyCode.F10: key = Key.F10; return true;
                case KeyCode.F11: key = Key.F11; return true;
                case KeyCode.F12: key = Key.F12; return true;
                case KeyCode.Insert: key = Key.Insert; return true;
                case KeyCode.Home: key = Key.Home; return true;
                case KeyCode.End: key = Key.End; return true;
                case KeyCode.PageUp: key = Key.PageUp; return true;
                case KeyCode.PageDown: key = Key.PageDown; return true;
                case KeyCode.BackQuote: key = Key.Backquote; return true;
                case KeyCode.Tab: key = Key.Tab; return true;
                case KeyCode.Escape: key = Key.Escape; return true;
                default:
                    if (kc >= KeyCode.A && kc <= KeyCode.Z)
                    {
                        key = Key.A + (kc - KeyCode.A);
                        return true;
                    }
                    if (kc >= KeyCode.Alpha0 && kc <= KeyCode.Alpha9)
                    {
                        key = Key.Digit0 + (kc - KeyCode.Alpha0);
                        return true;
                    }
                    key = Key.None;
                    return false;
            }
        }

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;
            _inputBlocker?.Dispose();
        }
    }
}

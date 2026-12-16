using Sdk;
using StudentAgeDebugMod.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StudentAgeDebugMod.UI
{
    /// <summary>
    /// 吞噬点击与鼠标滚轮事件，防止在 F9 主菜单或 F10 监控浮窗滚动/点击时穿透到底层游戏 UI。
    /// </summary>
    public sealed class PointerAndScrollSwallower : MonoBehaviour, IPointerDownHandler, IPointerClickHandler, IScrollHandler
    {
        public void OnPointerDown(PointerEventData eventData) { eventData?.Use(); }
        public void OnPointerClick(PointerEventData eventData) { eventData?.Use(); }
        public void OnScroll(PointerEventData eventData) { eventData?.Use(); }
    }

    /// <summary>
    /// 顶层透明 UGUI Raycast 拦截器（支持 UI 缩放比例精确映射与滚轮吞噬） + 键盘输入框焦点隔离。
    /// </summary>
    public sealed class InputBlocker
    {
        private GameObject _canvasGo;
        private RectTransform _mainBlockerRect;
        private RectTransform _hudBlockerRect;
        private bool _actionMapDisabledByUs;

        public void EnsureCreated()
        {
            if (_canvasGo != null)
                return;

            _canvasGo = new GameObject("StudentAgeDebugMod_InputBlockerCanvas");
            UnityEngine.Object.DontDestroyOnLoad(_canvasGo);
            int uiLayer = LayerMask.NameToLayer("UI");
            if (uiLayer >= 0)
                _canvasGo.layer = uiLayer;

            Canvas canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            _canvasGo.AddComponent<GraphicRaycaster>();

            _mainBlockerRect = CreateBlockerPanel("MainMenuBlocker");
            _hudBlockerRect = CreateBlockerPanel("MonitorHudBlocker");
        }

        private RectTransform CreateBlockerPanel(string name)
        {
            GameObject panelGo = new GameObject(name);
            panelGo.transform.SetParent(_canvasGo.transform, false);
            Image img = panelGo.AddComponent<Image>();
            img.color = new Color(0f, 0f, 0f, 0f);
            img.raycastTarget = true;
            panelGo.AddComponent<PointerAndScrollSwallower>();

            RectTransform rt = img.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.zero;
            rt.pivot = Vector2.zero;
            panelGo.SetActive(false);
            return rt;
        }

        public void SyncBlockers(bool showMain, Rect mainRect, bool showHud, Rect hudRect, float uiScale)
        {
            try
            {
                if (!showMain && !showHud)
                {
                    DisableAllPanels();
                    return;
                }
                EnsureCreated();
                SyncOne(_mainBlockerRect, showMain, mainRect, uiScale);
                SyncOne(_hudBlockerRect, showHud, hudRect, uiScale);
            }
            catch
            {
                DisableAllPanels();
            }
        }

        public void DisableAllPanels()
        {
            try
            {
                if (_mainBlockerRect != null && _mainBlockerRect.gameObject.activeSelf)
                    _mainBlockerRect.gameObject.SetActive(false);
                if (_hudBlockerRect != null && _hudBlockerRect.gameObject.activeSelf)
                    _hudBlockerRect.gameObject.SetActive(false);
            }
            catch { }
        }

        public void ForceReset()
        {
            ReleaseKeyboardLock();
            if (!ModState.ShowMainMenu && !ModState.ShowMonitorHud)
                DisableAllPanels();
        }

        private static void SyncOne(RectTransform rt, bool active, Rect logicalRect, float uiScale)
        {
            if (rt == null) return;
            if (rt.gameObject.activeSelf != active)
                rt.gameObject.SetActive(active);

            if (!active) return;

            float sx = logicalRect.x * uiScale;
            float syTop = logicalRect.y * uiScale;
            float sw = logicalRect.width * uiScale;
            float sh = logicalRect.height * uiScale;

            float yBottom = Screen.height - (syTop + sh);
            rt.anchoredPosition = new Vector2(sx, yBottom);
            rt.sizeDelta = new Vector2(sw, sh);
        }

        public void SyncKeyboardFocus(bool hasTextInputFocused)
        {
            bool officialConsoleShowing = false;
            try { officialConsoleShowing = DebugMgr.Ins != null && DebugMgr.IsShowing(); } catch { }
            if (officialConsoleShowing) return;

            if (hasTextInputFocused && !_actionMapDisabledByUs)
            {
                try
                {
                    Control.ToggleActionMap(false);
                    _actionMapDisabledByUs = true;
                }
                catch { }
            }
            else if (!hasTextInputFocused && _actionMapDisabledByUs)
            {
                try
                {
                    Control.ToggleActionMap(true);
                    _actionMapDisabledByUs = false;
                }
                catch { }
            }
        }

        public void ReleaseKeyboardLock()
        {
            if (_actionMapDisabledByUs)
            {
                try { Control.ToggleActionMap(true); } catch { }
                _actionMapDisabledByUs = false;
            }
        }

        public void Dispose()
        {
            ReleaseKeyboardLock();
            if (_canvasGo != null)
            {
                UnityEngine.Object.Destroy(_canvasGo);
                _canvasGo = null;
            }
        }
    }
}

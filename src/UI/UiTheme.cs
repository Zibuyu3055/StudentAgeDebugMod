using System;
using Sdk;
using UnityEngine;
using UnityEngine.UI;

namespace StudentAgeDebugMod.UI
{
    /// <summary>
    /// 校园手账暖调皮肤（方案 D + C 混搭：暖亚麻护眼抗泛光底色 + 淡杏左竖条页签 + 柔和浅色描边按钮）：
    /// - 全套样式采用程序化 9-Slice 抗锯齿圆角 Texture2D（6px 微圆角 + 1px 细描边），任意缩放倍率均锐利不失真；
    /// - 主窗/浮窗采用低泛光暖亚麻 (#EFE8DB) 配奶茶木顶栏 (#E4D7C3)，卡片采用柔和象牙 (#FAF6EE)，有效抵抗游戏相机 Bloom 过曝；
    /// - 选中页签采用淡杏底 (#F9E3C8) + 4px 落日橙左装饰竖条 (#DE7022)，语义按钮采用轻盈浅色描边块，久看零眼疲劳；
    /// - DrawToggle 统一保持高对比度开关规范（开启为松叶深绿底 + 奶白字，关闭为暖燕麦底 + 可可灰字）。
    /// </summary>
    public static class UiTheme
    {
        private static bool _initialized;
        private static Font _chineseFont;
        private static float _nextFontRetryTime;

        // 暖纸深焙字体色板（WCAG AA+ 对比度，零刺眼纯黑/纯白）
        public static readonly Color TextPrimary = HexColor(0x2F241D, 1f);    // 深焙咖啡棕
        public static readonly Color TextSecondary = HexColor(0x6B5B4E, 1f);  // 暖可可灰褐
        public static readonly Color TextHeader = HexColor(0xA65214, 1f);     // 焦糖琥珀标题
        public static readonly Color TextActiveTab = HexColor(0x8C390C, 1f);  // 深焦糖选中态
        public static readonly Color TextGreen = HexColor(0x1C633D, 1f);      // 深松叶绿
        public static readonly Color TextDanger = HexColor(0xA82E28, 1f);     // 深砖红
        public static readonly Color TextOnDark = HexColor(0xFFFDF8, 1f);     // 奶白（用于深绿开关底）

        public static GUIStyle WindowStyle { get; private set; }
        public static GUIStyle HudWindowStyle { get; private set; }
        public static GUIStyle BoxStyle { get; private set; }
        public static GUIStyle DangerBoxStyle { get; private set; }
        public static GUIStyle LabelStyle { get; private set; }
        public static GUIStyle SmallLabelStyle { get; private set; }
        public static GUIStyle HeaderLabelStyle { get; private set; }
        public static GUIStyle ButtonStyle { get; private set; }
        public static GUIStyle ActiveTabStyle { get; private set; }
        public static GUIStyle InactiveTabStyle { get; private set; }
        public static GUIStyle SandboxOnButtonStyle { get; private set; }
        public static GUIStyle SandboxOffButtonStyle { get; private set; }
        public static GUIStyle DangerButtonStyle { get; private set; }
        public static GUIStyle CompactButtonStyle { get; private set; }
        public static GUIStyle CompactActiveTabStyle { get; private set; }
        public static GUIStyle CompactGreenButtonStyle { get; private set; }
        public static GUIStyle CompactDangerButtonStyle { get; private set; }
        public static GUIStyle CompactTightButtonStyle { get; private set; }
        public static GUIStyle CompactTightGreenButtonStyle { get; private set; }
        public static GUIStyle ToggleOnStyle { get; private set; }
        public static GUIStyle ToggleOffStyle { get; private set; }
        public static GUIStyle TextFieldStyle { get; private set; }
        public static GUIStyle StatusBarStyle { get; private set; }

        private static Texture2D _scrollTrackTex;
        private static Texture2D _scrollThumbNormal;
        private static Texture2D _scrollThumbHover;
        private static Texture2D _scrollThumbActive;
        private static Texture2D _solidWhiteTex;
        private static Texture2D _resizeGripTex;

        // 动态文本截断测量缓存（零 GC）
        private static readonly GUIContent _measureContent = new GUIContent();

        // 中栏/右栏可拖拽分隔条状态
        public const float SplitterWidth = 6f;
        private static string _activeSplitterId;
        private static float _splitterStartScreenX;
        private static float _splitterStartLeftW;

        public static bool IsDraggingSplitter => !string.IsNullOrEmpty(_activeSplitterId);

        public static void ResetSplitterDrag()
        {
            _activeSplitterId = null;
        }

        /// <summary>
        /// 按实时可用像素宽度动态截断单行文本并补省略号，杜绝固定字数硬截断。
        /// </summary>
        public static string TruncateToWidth(string text, GUIStyle style, float maxPixelWidth)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            string clean = text.Replace("\r", " ").Replace("\n", " ");
            if (style == null || maxPixelWidth <= 24f) return clean;

            _measureContent.text = clean;
            if (style.CalcSize(_measureContent).x <= maxPixelWidth)
                return clean;

            const string ellipsis = "…";
            _measureContent.text = ellipsis;
            float ellW = style.CalcSize(_measureContent).x;
            float targetW = Mathf.Max(8f, maxPixelWidth - ellW);

            int lo = 1;
            int hi = clean.Length - 1;
            int best = 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                _measureContent.text = clean.Substring(0, mid);
                float w = style.CalcSize(_measureContent).x;
                if (w <= targetW)
                {
                    best = mid;
                    lo = mid + 1;
                }
                else
                {
                    hi = mid - 1;
                }
            }
            return clean.Substring(0, best) + ellipsis;
        }

        /// <summary>
        /// 按 ModState.MiddlePaneRatio 计算中栏与右栏宽度，窗口拉宽时两栏按比例自然延展。
        /// </summary>
        public static void ComputeSplitWidths(
            float totalW,
            float minLeft,
            float minRight,
            out float leftW,
            out float rightW,
            float maxLeft = 0f)
        {
            float avail = Mathf.Max(minLeft + minRight, totalW - SplitterWidth);
            float upper = Mathf.Max(minLeft, avail - minRight);
            if (maxLeft > minLeft) upper = Mathf.Min(upper, maxLeft);

            float desired = avail * StudentAgeDebugMod.Core.ModState.MiddlePaneRatio;
            leftW = Mathf.Clamp(desired, minLeft, upper);
            rightW = Mathf.Max(minRight, avail - leftW);
        }

        /// <summary>
        /// 在中栏与右栏之间绘制 6px 可拖拽垂直分隔条（悬停与拖拽呈暖橙高亮，松手持久化保存比例）。
        /// </summary>
        public static void DrawVerticalSplitter(
            string splitterId,
            float totalW,
            float minLeft,
            float minRight,
            float currentLeftW,
            float maxLeft = 0f)
        {
            EnsureUtilityTextures();
            Rect rect = GUILayoutUtility.GetRect(SplitterWidth, 16f, GUILayout.Width(SplitterWidth), GUILayout.ExpandHeight(true));
            Event e = Event.current;
            if (e == null) return;

            bool isDraggingThis = string.Equals(_activeSplitterId, splitterId, StringComparison.Ordinal);
            bool hover = rect.Contains(e.mousePosition);

            if (e.type == EventType.MouseDown && e.button == 0 && hover)
            {
                _activeSplitterId = splitterId;
                _splitterStartScreenX = GUIUtility.GUIToScreenPoint(e.mousePosition).x;
                _splitterStartLeftW = currentLeftW;
                GUIUtility.keyboardControl = 0;
                GUI.FocusControl(null);
                e.Use();
                isDraggingThis = true;
            }
            else if (isDraggingThis && e.type == EventType.MouseDrag)
            {
                float curScreenX = GUIUtility.GUIToScreenPoint(e.mousePosition).x;
                float scale = Mathf.Max(0.5f, StudentAgeDebugMod.Core.ModState.UiScale);
                float deltaX = (curScreenX - _splitterStartScreenX) / scale;

                float avail = Mathf.Max(minLeft + minRight, totalW - SplitterWidth);
                float upper = Mathf.Max(minLeft, avail - minRight);
                if (maxLeft > minLeft) upper = Mathf.Min(upper, maxLeft);

                float nextLeft = Mathf.Clamp(_splitterStartLeftW + deltaX, minLeft, upper);
                StudentAgeDebugMod.Core.ModState.MiddlePaneRatio = nextLeft / avail;
                e.Use();
            }
            else if (isDraggingThis && (e.type == EventType.MouseUp || e.rawType == EventType.MouseUp))
            {
                _activeSplitterId = null;
                StudentAgeDebugMod.Core.ModState.CommitLayoutConfig();
                if (e.type == EventType.MouseUp) e.Use();
                isDraggingThis = false;
            }

            if (e.type == EventType.Repaint && _solidWhiteTex != null)
            {
                Color prev = GUI.color;
                if (isDraggingThis || hover)
                {
                    GUI.color = HexColor(0xDE7022, isDraggingThis ? 0.92f : 0.65f);
                    GUI.DrawTexture(new Rect(rect.x + 1.5f, rect.y + 4f, 3f, Mathf.Max(8f, rect.height - 8f)), _solidWhiteTex);
                }
                else
                {
                    GUI.color = HexColor(0xCDBDA6, 0.78f);
                    GUI.DrawTexture(new Rect(rect.x + 2.5f, rect.y + 8f, 1f, Mathf.Max(8f, rect.height - 16f)), _solidWhiteTex);
                }

                // 中央 3 点暖手账抓手提示
                float cy = rect.y + rect.height * 0.5f;
                GUI.color = (isDraggingThis || hover) ? HexColor(0xFFF8EE, 0.95f) : HexColor(0x9E8B75, 0.85f);
                for (int d = -1; d <= 1; d++)
                {
                    GUI.DrawTexture(new Rect(rect.x + 2f, cy + d * 6f - 1f, 2f, 2f), _solidWhiteTex);
                }
                GUI.color = prev;
            }
        }

        /// <summary>
        /// 绘制主窗口右边缘/下边缘高亮条及右下角 14×14 暖色手账风斜纹拖拽角标。
        /// </summary>
        public static void DrawWindowResizeOverlay(
            Rect winRect,
            bool hoverRight,
            bool hoverBottom,
            bool hoverCorner,
            bool activeRight,
            bool activeBottom,
            bool activeCorner)
        {
            if (Event.current == null || Event.current.type != EventType.Repaint) return;
            EnsureUtilityTextures();
            if (_solidWhiteTex == null || _resizeGripTex == null) return;

            Color prev = GUI.color;

            // 右边缘高亮提示线
            if (hoverRight || activeRight || activeCorner)
            {
                GUI.color = HexColor(0xDE7022, (activeRight || activeCorner) ? 0.90f : 0.58f);
                GUI.DrawTexture(new Rect(winRect.xMax - 3f, winRect.y + 30f, 3f, Mathf.Max(12f, winRect.height - 34f)), _solidWhiteTex);
            }

            // 下边缘高亮提示线
            if (hoverBottom || activeBottom || activeCorner)
            {
                GUI.color = HexColor(0xDE7022, (activeBottom || activeCorner) ? 0.90f : 0.58f);
                GUI.DrawTexture(new Rect(winRect.x + 6f, winRect.yMax - 3f, Mathf.Max(12f, winRect.width - 12f), 3f), _solidWhiteTex);
            }

            // 右下角 14×14 暖手账斜纹拖拽角标
            Rect gripRect = new Rect(winRect.xMax - 16f, winRect.yMax - 16f, 14f, 14f);
            GUI.color = (hoverCorner || activeCorner) ? HexColor(0xDE7022, 0.98f) : HexColor(0x9C8A76, 0.72f);
            GUI.DrawTexture(gripRect, _resizeGripTex);

            GUI.color = prev;
        }

        private static void EnsureUtilityTextures()
        {
            if (_solidWhiteTex == null)
            {
                _solidWhiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _solidWhiteTex.hideFlags = HideFlags.HideAndDontSave;
                _solidWhiteTex.SetPixel(0, 0, Color.white);
                _solidWhiteTex.Apply();
            }

            if (_resizeGripTex == null)
            {
                const int sz = 16;
                Texture2D tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;

                Color[] px = new Color[sz * sz];
                // 绘制三条抗锯齿 45° 右下斜纹（y=0 在底部，x+y == const 为右上→左下斜线）
                int[] diags = { 4, 9, 14 };
                for (int y = 0; y < sz; y++)
                {
                    for (int x = 0; x < sz; x++)
                    {
                        float alpha = 0f;
                        // 限制在下右三角内（靠近右下角：x 较大、y 较小）
                        int dxFromRight = (sz - 1) - x;
                        int dyFromBottom = y;
                        int sum = dxFromRight + dyFromBottom;
                        if (dxFromRight >= 1 && dyFromBottom >= 1)
                        {
                            for (int k = 0; k < diags.Length; k++)
                            {
                                float dist = Mathf.Abs(sum - diags[k]);
                                if (dist < 1.35f)
                                    alpha = Mathf.Max(alpha, Mathf.Clamp01(1.15f - dist * 0.85f));
                            }
                        }
                        px[y * sz + x] = new Color(1f, 1f, 1f, alpha);
                    }
                }
                tex.SetPixels(px);
                tex.Apply();
                _resizeGripTex = tex;
            }
        }

        // L2 原地行内二次确认全局态（同时仅允许 1 个活跃确认项，5 秒超时或切页自动复位）
        private static string _activeConfirmKey;
        private static float _activeConfirmExpireTime;

        public static void ClearPendingConfirm()
        {
            _activeConfirmKey = null;
            _activeConfirmExpireTime = 0f;
        }

        /// <summary>
        /// L2 破坏性操作统一原地二次确认按钮：
        /// - 首次点击原地变为 [确认] + [×]（不增加多余宽度、不撑破卡片），5 秒超时自动复位；
        /// - 若指定 protectActionTag，二次确认通过前自动调用 30 秒节流保护快照（拍照失败则安全中止）。
        /// </summary>
        public static bool DrawConfirmDangerButton(
            string key,
            string label,
            float width,
            bool compact = true,
            float height = 26f,
            string protectActionTag = null)
        {
            if (!string.IsNullOrEmpty(_activeConfirmKey) && Time.unscaledTime > _activeConfirmExpireTime)
            {
                ClearPendingConfirm();
            }

            GUIStyle dangerStyle = compact ? CompactDangerButtonStyle : DangerButtonStyle;
            GUIStyle cancelStyle = compact ? CompactButtonStyle : ButtonStyle;

            if (string.Equals(_activeConfirmKey, key, StringComparison.Ordinal))
            {
                float cancelW = 28f;
                float confirmW = Mathf.Max(52f, width - cancelW - 2f);
                bool confirmed = false;

                GUILayout.BeginHorizontal(GUILayout.Width(confirmW + cancelW + 2f));
                if (GUILayout.Button("确认", dangerStyle, GUILayout.Width(confirmW), GUILayout.Height(height)))
                {
                    ClearPendingConfirm();
                    if (!string.IsNullOrEmpty(protectActionTag))
                    {
                        if (!StudentAgeDebugMod.Core.SnapshotManager.SaveAutoProtectSnapshotThrottled(protectActionTag, out _))
                        {
                            StudentAgeDebugMod.Core.ModState.SetStatus($"已中止「{label}」：当前场景无法拍摄保护快照", isError: true, source: "安全");
                            confirmed = false;
                        }
                        else
                        {
                            confirmed = true;
                        }
                    }
                    else
                    {
                        confirmed = true;
                    }
                }
                if (GUILayout.Button("×", cancelStyle, GUILayout.Width(cancelW), GUILayout.Height(height)))
                {
                    ClearPendingConfirm();
                    StudentAgeDebugMod.Core.ModState.SetStatus($"已取消「{label}」", source: "确认");
                }
                GUILayout.EndHorizontal();
                return confirmed;
            }

            if (GUILayout.Button(label, dangerStyle, GUILayout.Width(width), GUILayout.Height(height)))
            {
                _activeConfirmKey = key;
                _activeConfirmExpireTime = Time.unscaledTime + 5f;
                string snapTip = string.IsNullOrEmpty(protectActionTag) ? "" : "，将自动保存保护快照";
                StudentAgeDebugMod.Core.ModState.SetStatus($"⚠ 再次点击【确认】将执行「{label}」（5秒内有效{snapTip}）", source: "确认");
            }
            return false;
        }

        /// <summary>
        /// 统一高对比度开关按钮：开启为松叶深绿底块 + [✓ 开]，关闭为暖燕麦暗底块 + [✕ 关]
        /// </summary>
        public static bool DrawToggle(bool value, string text, params GUILayoutOption[] options)
        {
            string prefix = value ? "<color=#D9F9E6>[✓ 开]</color> " : "<color=#857364>[✕ 关]</color> ";
            GUIStyle style = value ? ToggleOnStyle : ToggleOffStyle;
            if (GUILayout.Button(prefix + text, style, options))
            {
                return !value;
            }
            return value;
        }

        public static void EnsureInitialized()
        {
            if (!_initialized)
            {
                BuildStyles();
                _initialized = true;
            }

            ApplyWarmScrollbarSkin();

            if (_chineseFont == null && Time.unscaledTime >= _nextFontRetryTime)
            {
                _nextFontRetryTime = Time.unscaledTime + 1.5f;
                TryResolveChineseFont();
                if (_chineseFont != null)
                {
                    ApplyFontToAllStyles(_chineseFont);
                }
            }
        }

        private static void ApplyWarmScrollbarSkin()
        {
            if (GUI.skin == null || _scrollTrackTex == null) return;
            try
            {
                GUIStyle vBar = GUI.skin.verticalScrollbar;
                if (vBar != null && vBar.normal.background != _scrollTrackTex)
                {
                    vBar.normal.background = _scrollTrackTex;
                    vBar.fixedWidth = 12f;
                }
                GUIStyle vThumb = GUI.skin.verticalScrollbarThumb;
                if (vThumb != null && vThumb.normal.background != _scrollThumbNormal)
                {
                    vThumb.normal.background = _scrollThumbNormal;
                    vThumb.hover.background = _scrollThumbHover;
                    vThumb.active.background = _scrollThumbActive;
                    vThumb.border = new RectOffset(4, 4, 4, 4);
                    vThumb.fixedWidth = 10f;
                }
            }
            catch { }
        }

        private static void TryResolveChineseFont()
        {
            try
            {
                if (UIMgr.Canvas != null)
                {
                    Text[] texts = UIMgr.Canvas.GetComponentsInChildren<Text>(true);
                    for (int i = 0; i < texts.Length; i++)
                    {
                        if (texts[i] != null && texts[i].font != null && IsPreferredChineseFont(texts[i].font))
                        {
                            _chineseFont = texts[i].font;
                            return;
                        }
                    }
                }

                Font[] allFonts = Resources.FindObjectsOfTypeAll<Font>();
                Font fallbackFound = null;
                for (int i = 0; i < allFonts.Length; i++)
                {
                    Font f = allFonts[i];
                    if (f == null) continue;
                    if (IsPreferredChineseFont(f))
                    {
                        _chineseFont = f;
                        return;
                    }
                    if (fallbackFound == null && f.dynamic)
                        fallbackFound = f;
                }

                Font osFont = Font.CreateDynamicFontFromOSFont(
                    new[] { "Microsoft YaHei", "SimHei", "PingFang SC", "Noto Sans CJK SC", "Arial Unicode MS" },
                    15);
                _chineseFont = osFont != null ? osFont : fallbackFound;
            }
            catch { }
        }

        private static bool IsPreferredChineseFont(Font f)
        {
            if (f == null) return false;
            string n = f.name ?? string.Empty;
            if (string.Equals(n, "Arial", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(n, "LegacyRuntime", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            return f.HasCharacter('学') || f.HasCharacter('生') || f.dynamic;
        }

        private static Color HexColor(int rgb, float alpha = 1f)
        {
            float r = ((rgb >> 16) & 0xFF) / 255f;
            float g = ((rgb >> 8) & 0xFF) / 255f;
            float b = (rgb & 0xFF) / 255f;
            return new Color(r, g, b, alpha);
        }

        /// <summary>
        /// 程序化生成带 6px 抗锯齿圆角、1px 细描边及可选左侧装饰竖条 / 顶部标题色带的 9-Slice Texture2D。
        /// </summary>
        private static Texture2D MakeRoundedRectTex(
            int width,
            int height,
            float radius,
            Color fill,
            Color border,
            float borderPx = 1f,
            Color? leftAccent = null,
            int leftAccentWidth = 0,
            Color? topHeader = null,
            int topHeaderHeight = 0,
            Color? headerDivider = null)
        {
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            Color[] pixels = new Color[width * height];
            float halfW = width * 0.5f;
            float halfH = height * 0.5f;
            float innerHalfW = halfW - radius;
            float innerHalfH = halfH - radius;

            for (int y = 0; y < height; y++)
            {
                // Texture2D y=0 在底部，转为距顶部像素 distFromTop
                int distFromTop = (height - 1) - y;
                float py = y + 0.5f - halfH;

                for (int x = 0; x < width; x++)
                {
                    float px = x + 0.5f - halfW;
                    float dx = Mathf.Abs(px) - innerHalfW;
                    float dy = Mathf.Abs(py) - innerHalfH;

                    // 圆角矩形有向距离场（SDF）：<= 0 在图形内部，> 0 在外部
                    float sdf;
                    if (dx > 0f && dy > 0f)
                        sdf = Mathf.Sqrt(dx * dx + dy * dy) - radius;
                    else
                        sdf = Mathf.Max(dx, dy) - radius;

                    float outerCov = Mathf.Clamp01(0.5f - sdf);
                    if (outerCov <= 0.001f)
                    {
                        pixels[y * width + x] = Color.clear;
                        continue;
                    }

                    // 计算内部填充色（支持顶部标题色带与左侧高亮竖条）
                    Color body = fill;
                    if (topHeader.HasValue && topHeaderHeight > 0)
                    {
                        if (distFromTop < topHeaderHeight)
                            body = topHeader.Value;
                        else if (distFromTop == topHeaderHeight && headerDivider.HasValue)
                            body = headerDivider.Value;
                    }

                    if (leftAccent.HasValue && leftAccentWidth > 0 && x < leftAccentWidth + (int)borderPx)
                    {
                        body = leftAccent.Value;
                    }

                    // 1px 细描边混合
                    Color finalCol;
                    if (borderPx > 0f)
                    {
                        float innerCov = Mathf.Clamp01(0.5f - (sdf + borderPx));
                        finalCol = Color.Lerp(border, body, innerCov);
                    }
                    else
                    {
                        finalCol = body;
                    }

                    finalCol.a *= outerCov;
                    pixels[y * width + x] = finalCol;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        private static void BuildStyles()
        {
            TryResolveChineseFont();

            // 1. 主窗体与监控浮窗（方案 D 暖亚麻护眼抗泛光底 + 奶茶木顶栏）
            Texture2D bgWindow = MakeRoundedRectTex(
                48, 64, 6f,
                fill: HexColor(0xEFE8DB, 0.97f),
                border: HexColor(0xC2AE92, 0.99f),
                borderPx: 1.1f,
                topHeader: HexColor(0xE4D7C3, 0.99f),
                topHeaderHeight: 28,
                headerDivider: HexColor(0xCCBA9F, 0.98f));

            Texture2D bgHud = MakeRoundedRectTex(
                48, 64, 6f,
                fill: HexColor(0xEFE8DB, 0.94f),
                border: HexColor(0xC2AE92, 0.98f),
                borderPx: 1.1f,
                topHeader: HexColor(0xE4D7C3, 0.97f),
                topHeaderHeight: 26,
                headerDivider: HexColor(0xCCBA9F, 0.96f));

            // 2. 卡片容器（柔象牙底 + 1px 焦糖浅边，与暖亚麻底清晰分层）
            Texture2D bgBox = MakeRoundedRectTex(
                32, 32, 6f,
                fill: HexColor(0xFAF6EE, 0.98f),
                border: HexColor(0xD8C7AE, 0.98f),
                borderPx: 1f);

            Texture2D bgDangerBox = MakeRoundedRectTex(
                32, 32, 6f,
                fill: HexColor(0xFBECE9, 0.98f),
                border: HexColor(0xDF9A92, 0.98f),
                borderPx: 1f);

            // 3. 中性按钮（方案 C 柔和暖奶底 + 1px 暖驼描边）
            Texture2D bgBtn = MakeRoundedRectTex(28, 28, 5f, HexColor(0xF6F0E6, 0.99f), HexColor(0xD3C2AA, 0.99f), 1f);
            Texture2D bgBtnHover = MakeRoundedRectTex(28, 28, 5f, HexColor(0xEDE2D0, 0.99f), HexColor(0xC4AE90, 0.99f), 1f);
            Texture2D bgBtnActive = MakeRoundedRectTex(28, 28, 5f, HexColor(0xE2D3BC, 0.99f), HexColor(0xB89E7C, 0.99f), 1f);

            // 4. 左侧 7 个一级页签（方案 C 招牌：淡杏底 + 4px 落日橙左竖条）
            Texture2D bgTabActive = MakeRoundedRectTex(
                32, 32, 6f,
                fill: HexColor(0xF9E3C8, 0.99f),
                border: HexColor(0xE2AF7A, 0.99f),
                borderPx: 1f,
                leftAccent: HexColor(0xDE7022, 1f),
                leftAccentWidth: 4);

            Texture2D bgTabInactive = MakeRoundedRectTex(28, 28, 6f, HexColor(0xF4EEE3, 0.96f), HexColor(0xDDD0BC, 0.96f), 1f);
            Texture2D bgTabInactiveHover = MakeRoundedRectTex(28, 28, 6f, HexColor(0xEFE3D0, 0.98f), HexColor(0xCEBC9F, 0.98f), 1f);

            // 5. 紧凑子页签 / 胶囊选中态（淡杏琥珀底 + 暖橙边）
            Texture2D bgCompactActive = MakeRoundedRectTex(28, 28, 5f, HexColor(0xFAE1C2, 0.99f), HexColor(0xDF9C5B, 0.99f), 1f);
            Texture2D bgCompactActiveHover = MakeRoundedRectTex(28, 28, 5f, HexColor(0xF5D5AE, 0.99f), HexColor(0xD48A45, 0.99f), 1f);

            // 6. 正向 / 确认绿按钮（方案 C 柔和鼠尾草浅绿底 + 1px 绿边 + 深松叶字）
            Texture2D bgGreen = MakeRoundedRectTex(28, 28, 5f, HexColor(0xE3F3E9, 0.99f), HexColor(0x88C29E, 0.99f), 1f);
            Texture2D bgGreenHover = MakeRoundedRectTex(28, 28, 5f, HexColor(0xCEEBD8, 0.99f), HexColor(0x69B084, 0.99f), 1f);
            Texture2D bgGreenActive = MakeRoundedRectTex(28, 28, 5f, HexColor(0xB8DFC6, 0.99f), HexColor(0x559C70, 0.99f), 1f);

            // 7. 危险 / 删除红按钮（方案 C 柔和珊瑚浅红底 + 1px 红边 + 深砖红字）
            Texture2D bgRed = MakeRoundedRectTex(28, 28, 5f, HexColor(0xFCECE9, 0.99f), HexColor(0xE09A93, 0.99f), 1f);
            Texture2D bgRedHover = MakeRoundedRectTex(28, 28, 5f, HexColor(0xF8D6D1, 0.99f), HexColor(0xD17C74, 0.99f), 1f);
            Texture2D bgRedActive = MakeRoundedRectTex(28, 28, 5f, HexColor(0xF1BEB7, 0.99f), HexColor(0xC2655C, 0.99f), 1f);

            // 8. 高对比度开关按钮（开启：沉稳松叶深绿底配奶白字；关闭：暖燕麦底配可可灰字）
            Texture2D bgToggleOn = MakeRoundedRectTex(28, 28, 5f, HexColor(0x2E7E52, 0.99f), HexColor(0x21613E, 0.99f), 1f);
            Texture2D bgToggleOnHover = MakeRoundedRectTex(28, 28, 5f, HexColor(0x256B44, 0.99f), HexColor(0x1B5233, 0.99f), 1f);
            Texture2D bgToggleOff = MakeRoundedRectTex(28, 28, 5f, HexColor(0xE9E0D1, 0.98f), HexColor(0xC9B89F, 0.98f), 1f);
            Texture2D bgToggleOffHover = MakeRoundedRectTex(28, 28, 5f, HexColor(0xDFD3BF, 0.99f), HexColor(0xBAA68A, 0.99f), 1f);

            // 9. 输入框 & 底部状态栏
            Texture2D bgInput = MakeRoundedRectTex(28, 28, 5f, HexColor(0xFFFDF8, 1f), HexColor(0xC9B79D, 1f), 1f);
            Texture2D bgInputFocus = MakeRoundedRectTex(28, 28, 5f, HexColor(0xFFFFFF, 1f), HexColor(0xD97724, 1f), 1.2f);
            Texture2D bgStatus = MakeRoundedRectTex(28, 28, 5f, HexColor(0xE6DAC7, 0.98f), HexColor(0xCBB89D, 0.98f), 1f);

            // 10. 滚动条暖色皮肤
            _scrollTrackTex = MakeRoundedRectTex(12, 12, 4f, HexColor(0xE5DCCD, 0.95f), HexColor(0xD3C4AE, 0.95f), 1f);
            _scrollThumbNormal = MakeRoundedRectTex(12, 12, 4f, HexColor(0xC7B49A, 0.98f), HexColor(0xB49E81, 0.98f), 1f);
            _scrollThumbHover = MakeRoundedRectTex(12, 12, 4f, HexColor(0xB8A183, 0.99f), HexColor(0xA48C6D, 0.99f), 1f);
            _scrollThumbActive = MakeRoundedRectTex(12, 12, 4f, HexColor(0xA88E6D, 1f), HexColor(0x947958, 1f), 1f);

            RectOffset border6 = new RectOffset(8, 8, 8, 8);
            RectOffset borderTabActive = new RectOffset(10, 8, 8, 8);

            WindowStyle = new GUIStyle(GUI.skin.window)
            {
                fontSize = 16,
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.UpperLeft,
                border = new RectOffset(8, 8, 30, 8),
                padding = new RectOffset(12, 12, 32, 10),
                contentOffset = new Vector2(2f, -25f)
            };
            WindowStyle.normal.background = bgWindow;
            WindowStyle.onNormal.background = bgWindow;
            WindowStyle.normal.textColor = TextPrimary;
            WindowStyle.onNormal.textColor = TextPrimary;

            HudWindowStyle = new GUIStyle(WindowStyle)
            {
                fontSize = 15,
                fontStyle = FontStyle.Normal,
                border = new RectOffset(8, 8, 28, 8),
                padding = new RectOffset(10, 10, 30, 10),
                contentOffset = new Vector2(2f, -24f)
            };
            HudWindowStyle.normal.background = bgHud;
            HudWindowStyle.onNormal.background = bgHud;

            BoxStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 15,
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.UpperLeft,
                border = border6,
                padding = new RectOffset(10, 10, 7, 7),
                margin = new RectOffset(2, 2, 4, 4)
            };
            BoxStyle.normal.background = bgBox;
            BoxStyle.normal.textColor = TextPrimary;

            DangerBoxStyle = new GUIStyle(BoxStyle);
            DangerBoxStyle.normal.background = bgDangerBox;
            DangerBoxStyle.normal.textColor = TextDanger;

            LabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 15,
                fontStyle = FontStyle.Normal,
                richText = true,
                wordWrap = true
            };
            LabelStyle.normal.textColor = TextPrimary;

            SmallLabelStyle = new GUIStyle(LabelStyle)
            {
                fontSize = 14,
                fontStyle = FontStyle.Normal
            };
            SmallLabelStyle.normal.textColor = TextSecondary;

            HeaderLabelStyle = new GUIStyle(LabelStyle)
            {
                fontSize = 16,
                fontStyle = FontStyle.Normal
            };
            HeaderLabelStyle.normal.textColor = TextHeader;

            ButtonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 15,
                fontStyle = FontStyle.Normal,
                richText = true,
                alignment = TextAnchor.MiddleCenter,
                border = border6,
                padding = new RectOffset(10, 10, 4, 4)
            };
            ButtonStyle.normal.background = bgBtn;
            ButtonStyle.hover.background = bgBtnHover;
            ButtonStyle.active.background = bgBtnActive;
            ButtonStyle.normal.textColor = TextPrimary;
            ButtonStyle.hover.textColor = TextPrimary;
            ButtonStyle.active.textColor = TextPrimary;

            ActiveTabStyle = new GUIStyle(ButtonStyle)
            {
                fontSize = 14,
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleLeft,
                border = borderTabActive,
                padding = new RectOffset(12, 4, 7, 7)
            };
            ActiveTabStyle.normal.background = bgTabActive;
            ActiveTabStyle.hover.background = bgTabActive;
            ActiveTabStyle.active.background = bgTabActive;
            ActiveTabStyle.normal.textColor = TextActiveTab;
            ActiveTabStyle.hover.textColor = TextActiveTab;
            ActiveTabStyle.active.textColor = TextActiveTab;

            InactiveTabStyle = new GUIStyle(ActiveTabStyle)
            {
                border = border6,
                padding = new RectOffset(10, 6, 7, 7)
            };
            InactiveTabStyle.normal.background = bgTabInactive;
            InactiveTabStyle.hover.background = bgTabInactiveHover;
            InactiveTabStyle.active.background = bgBtnActive;
            InactiveTabStyle.normal.textColor = TextPrimary;
            InactiveTabStyle.hover.textColor = TextPrimary;
            InactiveTabStyle.active.textColor = TextPrimary;

            SandboxOnButtonStyle = new GUIStyle(ButtonStyle);
            SandboxOnButtonStyle.normal.background = bgGreen;
            SandboxOnButtonStyle.hover.background = bgGreenHover;
            SandboxOnButtonStyle.active.background = bgGreenActive;
            SandboxOnButtonStyle.normal.textColor = TextGreen;
            SandboxOnButtonStyle.hover.textColor = TextGreen;
            SandboxOnButtonStyle.active.textColor = TextGreen;

            SandboxOffButtonStyle = new GUIStyle(ButtonStyle);
            SandboxOffButtonStyle.normal.background = bgRed;
            SandboxOffButtonStyle.hover.background = bgRedHover;
            SandboxOffButtonStyle.active.background = bgRedActive;
            SandboxOffButtonStyle.normal.textColor = TextDanger;
            SandboxOffButtonStyle.hover.textColor = TextDanger;
            SandboxOffButtonStyle.active.textColor = TextDanger;

            DangerButtonStyle = new GUIStyle(SandboxOffButtonStyle);

            CompactButtonStyle = new GUIStyle(ButtonStyle)
            {
                fontSize = 14,
                padding = new RectOffset(8, 8, 3, 3)
            };

            CompactActiveTabStyle = new GUIStyle(CompactButtonStyle);
            CompactActiveTabStyle.normal.background = bgCompactActive;
            CompactActiveTabStyle.hover.background = bgCompactActiveHover;
            CompactActiveTabStyle.active.background = bgCompactActiveHover;
            CompactActiveTabStyle.normal.textColor = TextActiveTab;
            CompactActiveTabStyle.hover.textColor = TextActiveTab;
            CompactActiveTabStyle.active.textColor = TextActiveTab;

            CompactGreenButtonStyle = new GUIStyle(SandboxOnButtonStyle)
            {
                fontSize = 14,
                padding = new RectOffset(8, 8, 3, 3)
            };

            CompactDangerButtonStyle = new GUIStyle(DangerButtonStyle)
            {
                fontSize = 14,
                padding = new RectOffset(8, 8, 3, 3)
            };

            CompactTightButtonStyle = new GUIStyle(CompactButtonStyle)
            {
                fontSize = 14,
                padding = new RectOffset(6, 6, 3, 3)
            };

            CompactTightGreenButtonStyle = new GUIStyle(CompactGreenButtonStyle)
            {
                fontSize = 14,
                padding = new RectOffset(6, 6, 3, 3)
            };

            ToggleOnStyle = new GUIStyle(ButtonStyle)
            {
                fontSize = 14,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(10, 10, 4, 4)
            };
            ToggleOnStyle.normal.background = bgToggleOn;
            ToggleOnStyle.hover.background = bgToggleOnHover;
            ToggleOnStyle.active.background = bgToggleOnHover;
            ToggleOnStyle.normal.textColor = TextOnDark;
            ToggleOnStyle.hover.textColor = TextOnDark;
            ToggleOnStyle.active.textColor = TextOnDark;

            ToggleOffStyle = new GUIStyle(ToggleOnStyle);
            ToggleOffStyle.normal.background = bgToggleOff;
            ToggleOffStyle.hover.background = bgToggleOffHover;
            ToggleOffStyle.active.background = bgToggleOffHover;
            ToggleOffStyle.normal.textColor = TextSecondary;
            ToggleOffStyle.hover.textColor = TextPrimary;
            ToggleOffStyle.active.textColor = TextPrimary;

            TextFieldStyle = new GUIStyle(GUI.skin.textField)
            {
                fontSize = 15,
                fontStyle = FontStyle.Normal,
                border = border6,
                padding = new RectOffset(7, 7, 5, 5)
            };
            TextFieldStyle.normal.background = bgInput;
            TextFieldStyle.hover.background = bgInput;
            TextFieldStyle.focused.background = bgInputFocus;
            TextFieldStyle.normal.textColor = TextPrimary;
            TextFieldStyle.hover.textColor = TextPrimary;
            TextFieldStyle.focused.textColor = TextPrimary;

            StatusBarStyle = new GUIStyle(LabelStyle)
            {
                fontSize = 14,
                fontStyle = FontStyle.Normal,
                wordWrap = false,
                clipping = TextClipping.Clip,
                alignment = TextAnchor.MiddleLeft,
                border = border6,
                padding = new RectOffset(10, 10, 4, 4)
            };
            StatusBarStyle.normal.background = bgStatus;
            StatusBarStyle.normal.textColor = TextPrimary;

            if (_chineseFont != null)
            {
                ApplyFontToAllStyles(_chineseFont);
            }
        }

        private static void ApplyFontToAllStyles(Font font)
        {
            if (font == null) return;
            GUI.skin.font = font;
            WindowStyle.font = font;
            HudWindowStyle.font = font;
            BoxStyle.font = font;
            DangerBoxStyle.font = font;
            LabelStyle.font = font;
            SmallLabelStyle.font = font;
            HeaderLabelStyle.font = font;
            ButtonStyle.font = font;
            ActiveTabStyle.font = font;
            InactiveTabStyle.font = font;
            SandboxOnButtonStyle.font = font;
            SandboxOffButtonStyle.font = font;
            DangerButtonStyle.font = font;
            CompactButtonStyle.font = font;
            CompactActiveTabStyle.font = font;
            CompactGreenButtonStyle.font = font;
            CompactDangerButtonStyle.font = font;
            CompactTightButtonStyle.font = font;
            CompactTightGreenButtonStyle.font = font;
            ToggleOnStyle.font = font;
            ToggleOffStyle.font = font;
            TextFieldStyle.font = font;
            StatusBarStyle.font = font;
        }
    }
}

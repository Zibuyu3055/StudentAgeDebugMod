using StudentAgeDebugMod.Core;
using UnityEngine;

namespace StudentAgeDebugMod.UI
{
    /// <summary>
    /// 独立可拖拽实时监控小浮窗（热键 F10）：
    /// - 钳制在当前虚拟屏幕高度以内并内置 ScrollView 防溢出裁切；
    /// - 底部性格/隐藏属性按每行 3 项紧凑排版，1.0x 下无需滚动即可一屏完整显示。
    /// </summary>
    public sealed class MonitorHudWindow
    {
        private const int WindowId = 20261214;
        private readonly MonitorSnapshot _snap = new MonitorSnapshot();
        private float _nextSampleTime;
        private bool _collapsed;
        private Vector2 _scroll;

        public Rect WindowRect = new Rect(16f, 56f, 410f, 420f);

        public void Draw(float uiScale)
        {
            if (Time.unscaledTime >= _nextSampleTime)
            {
                _nextSampleTime = Time.unscaledTime + 0.25f;
                GameActions.SampleMonitor(_snap);
            }

            float virtW = Screen.width / uiScale;
            float virtH = Screen.height / uiScale;

            WindowRect.width = Mathf.Min(415f, virtW - 16f);
            float desiredHeight = _collapsed ? 64f : CalculateDesiredHeight();
            WindowRect.height = Mathf.Clamp(desiredHeight, 64f, Mathf.Max(120f, virtH - 24f));
            WindowRect.x = Mathf.Clamp(WindowRect.x, 4f, Mathf.Max(4f, virtW - WindowRect.width - 4f));
            WindowRect.y = Mathf.Clamp(WindowRect.y, 4f, Mathf.Max(4f, virtH - WindowRect.height - 4f));

            string title = $"实时监控 HUD ({ModState.HudHotkey.Value})";
            WindowRect = GUI.Window(WindowId, WindowRect, DrawContents, title, UiTheme.HudWindowStyle);

            WindowRect.x = Mathf.Clamp(WindowRect.x, 4f, Mathf.Max(4f, virtW - WindowRect.width - 4f));
            WindowRect.y = Mathf.Clamp(WindowRect.y, 4f, Mathf.Max(4f, virtH - WindowRect.height - 4f));
        }

        private float CalculateDesiredHeight()
        {
            if (!_snap.Valid) return 110f;
            float h = 84f;
            if (ModState.HudShowThreeAttrs) h += 98f;
            if (ModState.HudShowSpecialtyLock) h += 58f;
            if (ModState.HudShowStudyCounts) h += 60f;
            if (ModState.HudShowStudyEfficiency && _snap.CourseLines.Count > 0) h += 22f + _snap.CourseLines.Count * 22f;
            if (ModState.HudShowHiddenAttrs)
            {
                int hiddenRows = (_snap.HiddenAttrLines.Count + 2) / 3; // 每行 3 项紧凑排布
                h += 60f + hiddenRows * 22f;
            }
            return h;
        }

        private void DrawContents(int id)
        {
            ModSelfCheck.SafeGuiCall("监控浮窗:内容与按钮", () => DrawContentsInner(id));
            GUI.DragWindow(new Rect(0, 0, WindowRect.width, 28f));
        }

        private void DrawContentsInner(int id)
        {
            GUILayout.BeginHorizontal();
            if (_snap.Valid)
            {
                string sbTag = ModState.SandboxEnabled ? "<color=#1F7A48>[沙盒]</color>" : "<color=#B8322B>[写全局]</color>";
                GUILayout.Label($"R{_snap.Round} {_snap.Year}年{_snap.SeasonName} | {_snap.StageName}{_snap.Grade}年级 {sbTag}", UiTheme.SmallLabelStyle);
            }
            else
            {
                GUILayout.Label("<color=#6E6054>等待进入对局...</color>", UiTheme.SmallLabelStyle);
            }

            if (GUILayout.Button(_collapsed ? "展开" : "收起", UiTheme.ButtonStyle, GUILayout.Width(50f), GUILayout.Height(24f)))
                _collapsed = !_collapsed;

            if (GUILayout.Button("×", UiTheme.ButtonStyle, GUILayout.Width(28f), GUILayout.Height(24f)))
                ModState.ShowMonitorHud = false;
            GUILayout.EndHorizontal();

            if (_collapsed || !_snap.Valid)
            {
                return;
            }

            _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.ExpandHeight(true));

            // 1. 三维与总获取率
            if (ModState.HudShowThreeAttrs)
            {
                GUILayout.BeginVertical(UiTheme.BoxStyle);
                GUILayout.Label("<color=#236B9E>三维数值 & 总获取率</color>", UiTheme.SmallLabelStyle);
                for (int i = 0; i < 3; i++)
                {
                    string capStr = _snap.AttrMax[i] < 1e8f ? $" <color=#B8322B>(上限{_snap.AttrMax[i]:F1})</color>" : "";
                    GUILayout.Label(
                        $"{GameActions.ThreeAttrNames[i]}: {_snap.AttrVal[i]:F1} (R{_snap.AttrRank[i]})  获取率: <color=#B85D0E>{_snap.AttrTotalMul[i] * 100f:F0}%</color>{capStr}",
                        UiTheme.SmallLabelStyle);
                }
                GUILayout.EndVertical();
            }

            // 2. 专精反锁红线
            if (ModState.HudShowSpecialtyLock)
            {
                GUILayout.BeginVertical(_snap.IsSpecialtyLockActive ? UiTheme.DangerBoxStyle : UiTheme.BoxStyle);
                if (_snap.IsSpecialtyLockActive)
                {
                    string pName = GameActions.GetAttrName(_snap.PrimarySpecialtyAttrId);
                    GUILayout.Label($"<color=#B8322B>⚠ 专精反锁已触发！主专精 {pName}(R{_snap.PrimarySpecialtyRank})</color>", UiTheme.SmallLabelStyle);
                    GUILayout.Label($"<color=#B33A33>非专精两维上限锁死于 {_snap.SpecialtyLockCap:F1}</color>", UiTheme.SmallLabelStyle);
                }
                else if (_snap.ZhuanJingAttrIds.Count > 0)
                {
                    string pName = GameActions.GetAttrName(_snap.PrimarySpecialtyAttrId);
                    GUILayout.Label($"<color=#1F7A48>专精安全</color> | 主专精: {pName}(R{_snap.PrimarySpecialtyRank}/11 触发红线)", UiTheme.SmallLabelStyle);
                }
                else
                {
                    string nextStr = _snap.NextSpecialtyRate > 0f ? $" (待选专精+{_snap.NextSpecialtyRate * 100f:F0}%)" : "";
                    GUILayout.Label($"<color=#217A4B>未选专精（无反锁限制）{nextStr}</color>", UiTheme.SmallLabelStyle);
                }
                GUILayout.EndVertical();
            }

            // 3. 学习效率与连学计数
            if (ModState.HudShowStudyCounts)
            {
                GUILayout.BeginVertical(UiTheme.BoxStyle);
                GUILayout.Label(
                    $"学习效率: <color=#1E7A56>{_snap.StudyEfficiency:F1}</color> | 本回合连学: {_snap.StudyCntThisRound} 次 | 突击: {_snap.FreeStudyUsedThisRound}/{_snap.EnableFreeStudyCnt}",
                    UiTheme.SmallLabelStyle);
                GUILayout.Label(
                    $"总估分: {_snap.TotalEstimatedScore:F0} | 高考加分: <color=#B85D0E>+{_snap.GaoKaoAddScore:F1}</color> | 答错: {_snap.ClassAnswerErrorCnt}",
                    UiTheme.SmallLabelStyle);
                GUILayout.EndVertical();
            }

            // 4. 各科单次进度与优势学科
            if (ModState.HudShowStudyEfficiency && _snap.CourseLines.Count > 0)
            {
                GUILayout.BeginVertical(UiTheme.BoxStyle);
                for (int i = 0; i < _snap.CourseLines.Count; i++)
                {
                    GUILayout.Label(_snap.CourseLines[i], UiTheme.SmallLabelStyle);
                }
                GUILayout.EndVertical();
            }

            // 5. 关键资源与性格/隐藏属性（每行 3 项紧凑排布，省去多余行数）
            if (ModState.HudShowHiddenAttrs)
            {
                GUILayout.BeginVertical(UiTheme.BoxStyle);
                GUILayout.Label(
                    $"精力:{_snap.Energy:F1}/{_snap.EnergyCap:F1} (回{_snap.EnergyRestore:F1}) | 压力:<color=#B33A33>{_snap.Pressure:F1}</color>",
                    UiTheme.SmallLabelStyle);
                GUILayout.Label(
                    $"心情:{_snap.Mood:F1} | 动力:{_snap.Motivation:F1} | 策略点:{_snap.StrategyPoint:F0} | 钱:{_snap.Money:F1}",
                    UiTheme.SmallLabelStyle);

                int count = _snap.HiddenAttrLines.Count;
                for (int i = 0; i < count; i += 3)
                {
                    GUILayout.BeginHorizontal();
                    for (int j = 0; j < 3 && i + j < count; j++)
                    {
                        GUILayout.Label("<color=#6E6054>" + _snap.HiddenAttrLines[i + j] + "</color>", UiTheme.SmallLabelStyle);
                    }
                    GUILayout.EndHorizontal();
                }
                GUILayout.EndVertical();
            }

            GUILayout.EndScrollView();
        }
    }
}

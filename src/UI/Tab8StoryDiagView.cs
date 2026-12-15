using System;
using System.Collections.Generic;
using Config;
using Sdk;
using StudentAgeDebugMod.Core;
using UnityEngine;

namespace StudentAgeDebugMod.UI
{
    /// <summary>
    /// Tab 7 剧情诊断三模块视图（直接挂载于三栏工作台右栏，零冗余二级子页签栏）：
    /// - DrawModuleACondXRay: 全量条件逐条诊断器
    /// - DrawModuleBLiveTracer: 事件 / 选项 / 效果 实时流水追踪
    /// - DrawModuleCFlagsAndDelayQueue: 历史标记定向重置 + 延迟事件队列 + 隐藏 Flag
    /// </summary>
    public sealed class Tab8StoryDiagView
    {
        // 模块 A: Cond X-Ray
        private static readonly string[] CondTargetNames = { "事件(Evt)", "选项(Opt)", "职业(Job)", "结局(End)", "成就(Ach)" };
        private int _condTargetType;
        private string _condTargetIdInput = "";
        private CondDiagResult _lastDiag;
        private Vector2 _condScroll;

        // 模块 B: 实时流水追踪
        private string _traceFilter = "";
        private Vector2 _traceScroll;

        // 模块 C: Flag、历史与延迟队列
        private string _flagEvtIdInput = "";
        private string _flagPosInput = "0";
        private string _flagValInput = "1";
        private string _flagFilterQuery = "";
        private string _queryHistoryIdInput = "";
        private int _queriedHistId = -1;
        private bool _queriedEvtDone;
        private bool _queriedOptDone;
        private bool _queriedTalkDone;
        private string _queryHistoryResult = "";
        private Vector2 _flagScroll;

        public void DrawModuleACondXRay()
        {
            GUILayout.Label("条件逐条诊断 (Cond X-Ray)", UiTheme.HeaderLabelStyle);
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.BeginHorizontal();
            for (int i = 0; i < CondTargetNames.Length; i++)
            {
                if (GUILayout.Button(CondTargetNames[i], _condTargetType == i ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle, GUILayout.Height(24f)))
                    _condTargetType = i;
            }
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            GUILayout.Label("目标 ID:", UiTheme.SmallLabelStyle, GUILayout.ExpandWidth(false));
            GUI.SetNextControlName("Input_Tab8CondId");
            _condTargetIdInput = GUILayout.TextField(_condTargetIdInput, UiTheme.TextFieldStyle, GUILayout.Width(116f));
            if (GUILayout.Button("诊断条件", UiTheme.CompactGreenButtonStyle, GUILayout.Width(84f), GUILayout.Height(26f)))
            {
                if (int.TryParse(_condTargetIdInput.Trim(), out int tid))
                    _lastDiag = Phase3Actions.DiagnoseConditionTarget(_condTargetType, tid);
                else
                    ModState.SetStatus("请输入有效的数字 ID", isError: true, source: "诊断");
            }
            GUILayout.FlexibleSpace();
            GUILayout.Label("<color=#6E6054>逐条解析 condition 与当前差值</color>", UiTheme.SmallLabelStyle, GUILayout.ExpandWidth(false));
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            _condScroll = GUILayout.BeginScrollView(_condScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));
            if (_lastDiag == null)
            {
                GUILayout.Label("<color=#6E6054>选择配置表类型并输入 ID 点击【诊断条件】，即可逐条查看条件中文说明、达成状态与精确进度。</color>", UiTheme.SmallLabelStyle);
            }
            else if (!string.IsNullOrEmpty(_lastDiag.Error))
            {
                GUILayout.Label($"<color=#B8322B>{_lastDiag.Error}</color>", UiTheme.LabelStyle);
            }
            else
            {
                string overall = _lastDiag.OverallMatched ? "<color=#1F7A48>[总判定: 全部达成]</color>" : "<color=#B8322B>[总判定: 存在未达项]</color>";
                GUILayout.Label($"{_lastDiag.Header}  {overall}", UiTheme.HeaderLabelStyle);

                string prevGroup = null;
                for (int i = 0; i < _lastDiag.Items.Count; i++)
                {
                    CondDiagItem item = _lastDiag.Items[i];
                    if (item.GroupLabel != prevGroup)
                    {
                        prevGroup = item.GroupLabel;
                        GUILayout.Space(4f);
                        GUILayout.Label($"<color=#B85D0E>■ {prevGroup}</color>", UiTheme.SmallLabelStyle);
                    }

                    string badge = item.IsMatched ? "<color=#1F7A48>[√ 达成]</color>" : "<color=#B8322B>[× 未达]</color>";
                    float diff = item.Total - item.Cur;
                    string progStr = item.Total > 0f
                        ? (item.IsMatched ? $"({item.Cur:0.##} / {item.Total:0.##})" : $"({item.Cur:0.##} / {item.Total:0.##}, 差 {diff:0.##})")
                        : "";

                    GUILayout.BeginVertical(UiTheme.BoxStyle);
                    GUILayout.Label($"{badge} {item.Description}  <color=#236B9E>{progStr}</color>", UiTheme.SmallLabelStyle);
                    GUILayout.Label($"<color=#6E6054>原始条件数组: {item.RawArray}</color>", UiTheme.SmallLabelStyle);
                    GUILayout.EndVertical();
                }
            }
            GUILayout.EndScrollView();
        }

        public void DrawModuleBLiveTracer()
        {
            GUILayout.Label($"实时剧情与效果流水追踪（当前 {ModState.TraceEntries.Count} 条）", UiTheme.HeaderLabelStyle);
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.BeginHorizontal();
            bool nextTrace = UiTheme.DrawToggle(ModState.LiveTraceEnabled, "实时追踪开关", GUILayout.Height(26f));
            if (nextTrace != ModState.LiveTraceEnabled)
            {
                ModState.LiveTraceEnabled = nextTrace;
                ModState.SetStatus($"实时剧情/效果流水追踪已{(nextTrace ? "开启" : "暂停")}", source: "追踪");
            }
            ModState.TraceIncludeAttrs = UiTheme.DrawToggle(ModState.TraceIncludeAttrs, "附带记录属性变动", GUILayout.Height(26f));
            if (GUILayout.Button("清空", UiTheme.CompactButtonStyle, GUILayout.Width(58f), GUILayout.Height(26f)))
                ModState.ClearTraces();
            if (GUILayout.Button("导出.txt", UiTheme.CompactGreenButtonStyle, GUILayout.Width(80f), GUILayout.Height(26f)))
                Phase3Actions.ExportTraceLogToFile();
            GUILayout.EndHorizontal();

            GUILayout.Space(3f);
            GUILayout.BeginHorizontal();
            GUILayout.Label("关键词过滤:", UiTheme.SmallLabelStyle, GUILayout.ExpandWidth(false));
            GUI.SetNextControlName("Input_Tab8TraceFilter");
            _traceFilter = GUILayout.TextField(_traceFilter, UiTheme.TextFieldStyle);
            if (GUILayout.Button("清空", UiTheme.CompactButtonStyle, GUILayout.Width(54f), GUILayout.Height(24f)))
                _traceFilter = "";
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            List<TraceEntry> snap = new List<TraceEntry>();
            lock (ModState.TraceLock)
            {
                snap.AddRange(ModState.TraceEntries);
            }

            _traceScroll = GUILayout.BeginScrollView(_traceScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, UiTheme.BoxStyle, GUILayout.ExpandHeight(true));
            if (snap.Count == 0)
            {
                GUILayout.Label("<color=#6E6054>暂无流水记录。开启上方【实时追踪开关】后，游戏中触发的事件/对话/选项/Effect/Flag 将实时打印在此（最多 300 条）。</color>", UiTheme.SmallLabelStyle);
            }
            else
            {
                for (int i = snap.Count - 1; i >= 0; i--)
                {
                    TraceEntry t = snap[i];
                    if (!string.IsNullOrWhiteSpace(_traceFilter))
                    {
                        string blob = $"{t.Category} {t.Summary} {t.Detail}".ToLowerInvariant();
                        if (!GameActions.MatchesMultiKeyword(blob, _traceFilter)) continue;
                    }

                    string catColor = GetTraceCategoryColor(t.Category);
                    string rawPart = string.IsNullOrEmpty(t.Detail) ? "" : $"\n   <color=#6E6054>RAW: {t.Detail}</color>";
                    GUILayout.Label($"<color=#6E6054>[{t.Time}]</color><color={catColor}>[{t.Category}]</color> {t.Summary}{rawPart}", UiTheme.SmallLabelStyle);
                }
            }
            GUILayout.EndScrollView();
        }

        private static string GetTraceCategoryColor(string cat)
        {
            switch (cat)
            {
                case "Evt": return "#1F7A48";
                case "Talk": return "#236B9E";
                case "Opt": return "#B85D0E";
                case "Eff": return "#B83B6E";
                case "Flag": return "#B33A33";
                case "Attr": return "#6E45A6";
                default: return "#5E5045";
            }
        }

        public void DrawModuleCFlagsAndDelayQueue()
        {
            if (!GameActions.IsInGame())
            {
                GUILayout.Label("<color=#B5580A>请先进入游戏对局后再检视历史 Flag 与延迟队列。</color>", UiTheme.LabelStyle);
                return;
            }

            _flagScroll = GUILayout.BeginScrollView(_flagScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));

            // 1. 历史查询与定向重置卡片
            GUILayout.Label("已触发历史查询与定向重置", UiTheme.HeaderLabelStyle);
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.BeginHorizontal();
            GUILayout.Label("查询 ID:", UiTheme.SmallLabelStyle, GUILayout.Width(60f));
            GUI.SetNextControlName("Input_Tab8HistId");
            _queryHistoryIdInput = GUILayout.TextField(_queryHistoryIdInput, UiTheme.TextFieldStyle, GUILayout.Width(96f));
            if (GUILayout.Button("查询", UiTheme.CompactButtonStyle, GUILayout.Width(58f), GUILayout.Height(26f)))
                RefreshHistoryQuery();
            if (!string.IsNullOrEmpty(_queryHistoryResult))
                GUILayout.Label($"<color=#236B9E>{_queryHistoryResult}</color>", UiTheme.SmallLabelStyle);
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            bool validId = _queriedHistId > 0;
            GUI.enabled = validId && _queriedEvtDone;
            if (UiTheme.DrawConfirmDangerButton("tab8_rst_evt", "重置事件历史", 112f, compact: true, height: 26f, protectActionTag: "重置事件历史"))
            {
                Phase3Actions.ResetHistoryMark(_queriedHistId, true, false, false);
                RefreshHistoryQuery();
            }
            GUI.enabled = validId && _queriedOptDone;
            if (UiTheme.DrawConfirmDangerButton("tab8_rst_opt", "重置选项历史", 112f, compact: true, height: 26f, protectActionTag: "重置选项历史"))
            {
                Phase3Actions.ResetHistoryMark(_queriedHistId, false, true, false);
                RefreshHistoryQuery();
            }
            GUI.enabled = validId && _queriedTalkDone;
            if (UiTheme.DrawConfirmDangerButton("tab8_rst_talk", "重置对话历史", 112f, compact: true, height: 26f, protectActionTag: "重置对话历史"))
            {
                Phase3Actions.ResetHistoryMark(_queriedHistId, false, false, true);
                RefreshHistoryQuery();
            }
            GUI.enabled = validId && (_queriedEvtDone || _queriedOptDone || _queriedTalkDone);
            if (UiTheme.DrawConfirmDangerButton("tab8_rst_all", "三项全清", 84f, compact: true, height: 26f, protectActionTag: "重置三项历史"))
            {
                Phase3Actions.ResetHistoryMark(_queriedHistId, true, true, true);
                RefreshHistoryQuery();
            }
            GUI.enabled = true;
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            // 2. 延迟事件队列
            CommonEvtModel model = Phase3Actions.GetCommonEvtModel();
            List<CommonEvtDelayHappenData> delays = model != null ? model.DelayHappenedEvtDatas : null;
            int curRound = Singleton<RoundMgr>.Ins.GetRound();
            GUILayout.Space(6f);
            GUILayout.Label($"未来回合延迟事件队列（当前 R{curRound} | 排队 {(delays != null ? delays.Count : 0)} 项）", UiTheme.HeaderLabelStyle);
            if (delays == null || delays.Count == 0)
            {
                GUILayout.Label("<color=#6E6054>  当前无排队中的延迟事件。</color>", UiTheme.SmallLabelStyle);
            }
            else
            {
                for (int i = 0; i < delays.Count; i++)
                {
                    CommonEvtDelayHappenData d = delays[i];
                    string title = (Cfg.EvtCfgMap != null && Cfg.EvtCfgMap.TryGetValue(d.id, out EvtCfg ec))
                        ? (!string.IsNullOrEmpty(ec.title) ? ec.title : GameActions.Truncate(ec.desc, 20))
                        : $"Evt#{d.id}";
                    GUILayout.BeginHorizontal(UiTheme.BoxStyle);
                    GUILayout.Label($"<color=#B85D0E>[剩{d.restMonth}回]</color> <color=#236B9E>[{d.id}]</color> {title} <color=#6E6054>({d.probality:0.##}%)</color>", UiTheme.SmallLabelStyle);
                    if (GUILayout.Button("立即触发", UiTheme.CompactGreenButtonStyle, GUILayout.Width(80f), GUILayout.Height(24f)))
                    {
                        Phase3Actions.TriggerDelayEvtNow(d);
                        break;
                    }
                    if (GUILayout.Button("移除", UiTheme.CompactDangerButtonStyle, GUILayout.Width(54f), GUILayout.Height(24f)))
                    {
                        Phase3Actions.RemoveDelayEvt(d);
                        break;
                    }
                    GUILayout.EndHorizontal();
                }
            }

            // 3. 写入/筛选隐藏 Flag
            GUILayout.Space(6f);
            List<EvtFlagEntry> flags = Phase3Actions.GetAllEvtFlags();
            GUILayout.Label($"隐藏剧情 Flag（共 {flags.Count} 条）", UiTheme.HeaderLabelStyle);
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.BeginHorizontal();
            GUILayout.Label("EvtId:", UiTheme.SmallLabelStyle, GUILayout.ExpandWidth(false));
            GUI.SetNextControlName("Input_Tab8FlagEvt");
            _flagEvtIdInput = GUILayout.TextField(_flagEvtIdInput, UiTheme.TextFieldStyle, GUILayout.Width(70f));
            GUILayout.Label("Pos:", UiTheme.SmallLabelStyle, GUILayout.ExpandWidth(false));
            GUI.SetNextControlName("Input_Tab8FlagPos");
            _flagPosInput = GUILayout.TextField(_flagPosInput, UiTheme.TextFieldStyle, GUILayout.Width(40f));
            GUILayout.Label("值:", UiTheme.SmallLabelStyle, GUILayout.ExpandWidth(false));
            GUI.SetNextControlName("Input_Tab8FlagVal");
            _flagValInput = GUILayout.TextField(_flagValInput, UiTheme.TextFieldStyle, GUILayout.Width(50f));
            if (GUILayout.Button("写入/覆盖", UiTheme.CompactGreenButtonStyle, GUILayout.Width(84f), GUILayout.Height(24f)))
            {
                if (int.TryParse(_flagEvtIdInput.Trim(), out int eid) && int.TryParse(_flagPosInput.Trim(), out int pos) && float.TryParse(_flagValInput.Trim(), out float val))
                    Phase3Actions.SetEvtFlag(eid, pos, val);
                else
                    ModState.SetStatus("请输入合法的 EvtId / Pos / 值", isError: true, source: "Flag");
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();

            GUILayout.Space(3f);
            GUILayout.BeginHorizontal();
            GUILayout.Label("筛选:", UiTheme.SmallLabelStyle, GUILayout.ExpandWidth(false));
            GUI.SetNextControlName("Input_Tab8FlagFilter");
            _flagFilterQuery = GUILayout.TextField(_flagFilterQuery, UiTheme.TextFieldStyle, GUILayout.ExpandWidth(true));
            if (GUILayout.Button("清空", UiTheme.CompactButtonStyle, GUILayout.Width(54f), GUILayout.Height(24f)))
                _flagFilterQuery = "";
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            if (flags.Count == 0)
            {
                GUILayout.Label("<color=#6E6054>  当前存档尚未写入任何 saveValues 剧情 Flag。</color>", UiTheme.SmallLabelStyle);
            }
            else
            {
                int shownFlags = 0;
                for (int i = 0; i < flags.Count; i++)
                {
                    EvtFlagEntry f = flags[i];
                    if (!string.IsNullOrWhiteSpace(_flagFilterQuery))
                    {
                        string blob = $"{f.EvtId} {f.EvtTitle} {f.Pos} {f.Value}".ToLowerInvariant();
                        if (!GameActions.MatchesMultiKeyword(blob, _flagFilterQuery)) continue;
                    }
                    shownFlags++;
                    GUILayout.BeginHorizontal(UiTheme.BoxStyle);
                    GUILayout.Label($"<color=#236B9E>[Evt {f.EvtId}]</color> {f.EvtTitle} | pos=<color=#B85D0E>{f.Pos}</color> → 值=<color=#217A4B>{f.Value:0.##}</color>", UiTheme.SmallLabelStyle);
                    if (GUILayout.Button("+1", UiTheme.CompactButtonStyle, GUILayout.Width(42f), GUILayout.Height(24f)))
                        Phase3Actions.SetEvtFlag(f.EvtId, f.Pos, f.Value + 1f);
                    if (GUILayout.Button("删除", UiTheme.CompactDangerButtonStyle, GUILayout.Width(54f), GUILayout.Height(24f)))
                    {
                        Phase3Actions.DeleteEvtFlag(f.EvtId, f.Pos);
                        break;
                    }
                    GUILayout.EndHorizontal();
                }
                if (shownFlags == 0)
                    GUILayout.Label("<color=#6E6054>  没有匹配的隐藏剧情 Flag。</color>", UiTheme.SmallLabelStyle);
            }

            GUILayout.EndScrollView();
        }

        private void RefreshHistoryQuery()
        {
            if (int.TryParse(_queryHistoryIdInput.Trim(), out int qid) && qid > 0)
            {
                _queriedHistId = qid;
                _queriedEvtDone = Singleton<CommonEvtMgr>.Ins.HasEventHappended(qid);
                _queriedOptDone = Singleton<CommonEvtMgr>.Ins.HasOptionSelected(qid);
                _queriedTalkDone = Singleton<CommonEvtMgr>.Ins.HasTalkHappened(qid);
                _queryHistoryResult = $"ID={qid} → 事:{(_queriedEvtDone ? "是" : "否")} | 选:{(_queriedOptDone ? "是" : "否")} | 话:{(_queriedTalkDone ? "是" : "否")}";
            }
            else
            {
                _queriedHistId = -1;
                _queriedEvtDone = _queriedOptDone = _queriedTalkDone = false;
                _queryHistoryResult = "请输入正整数 ID";
            }
        }
    }
}

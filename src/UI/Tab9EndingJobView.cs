using System;
using System.Collections.Generic;
using Config;
using Sdk;
using StudentAgeDebugMod.Core;
using UnityEngine;

namespace StudentAgeDebugMod.UI
{
    /// <summary>
    /// Tab 4 模式 2: 大学与职业推演（三栏主从工作台 Master-Detail）
    /// - 中栏：职业搜索 + 仅看已解锁 + 紧凑单行职业列表；
    /// - 右栏：高考分/加分/录取大学选择（选中自动同步该校分数线）+ 选中职业五维评分拆解与解锁/加分操作台。
    /// </summary>
    public sealed class Tab9EndingJobView
    {
        private string _searchQuery = "";
        private bool _onlyUnlocked;
        private Vector2 _masterScroll;
        private Vector2 _detailScroll;
        private List<JobSimEntry> _cachedJobs = new List<JobSimEntry>();
        private float _nextAutoRefresh;
        private int _selectedJobId = -1;

        private string _gkScoreInput = "700";
        private string _gkAddInput = "10";
        private bool _showUniPicker;
        private string _uniSearchQuery = "";

        private void EnsureJobsFresh()
        {
            if (Time.unscaledTime >= _nextAutoRefresh || _cachedJobs.Count == 0)
                RefreshJobsNow();
        }

        public void DrawMasterList()
        {
            EnsureJobsFresh();

            // Tier 2: 搜索 + 清空(54px)
            GUILayout.BeginHorizontal();
            GUI.SetNextControlName("Input_Tab9JobSearch");
            _searchQuery = GUILayout.TextField(_searchQuery, UiTheme.TextFieldStyle, GUILayout.ExpandWidth(true));
            if (GUILayout.Button("清空", UiTheme.CompactButtonStyle, GUILayout.Width(54f), GUILayout.Height(26f)))
                _searchQuery = "";
            GUILayout.EndHorizontal();

            int unlockedCnt = 0;
            for (int i = 0; i < _cachedJobs.Count; i++)
                if (_cachedJobs[i].Unlocked) unlockedCnt++;

            // Tier 3: 统计行 + 已解锁过滤
            GUILayout.BeginHorizontal();
            GUILayout.Label($"<color=#6E6054>职业共 {_cachedJobs.Count} 项 (解{unlockedCnt})</color>", UiTheme.SmallLabelStyle, GUILayout.ExpandWidth(false));
            GUILayout.FlexibleSpace();
            _onlyUnlocked = UiTheme.DrawToggle(_onlyUnlocked, "已解锁", GUILayout.Width(112f), GUILayout.Height(22f));
            GUILayout.EndHorizontal();

            // Tier 4: 列表本体
            _masterScroll = GUILayout.BeginScrollView(_masterScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));
            int shown = 0;
            for (int i = 0; i < _cachedJobs.Count; i++)
            {
                JobSimEntry item = _cachedJobs[i];
                if (_onlyUnlocked && !item.Unlocked) continue;
                if (!string.IsNullOrWhiteSpace(_searchQuery))
                {
                    if (!GameActions.MatchesMultiKeyword($"{item.JobId} {item.JobName}".ToLowerInvariant(), _searchQuery)) continue;
                }
                shown++;
                if (_selectedJobId <= 0) _selectedJobId = item.JobId;

                bool sel = (_selectedJobId == item.JobId);
                string mark = item.Unlocked ? "✓" : "";
                if (GUILayout.Button($"{mark}[{item.JobId}] {item.JobName} · {item.TotalScore}分 ({item.Star}★)", sel ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle, GUILayout.Height(26f)))
                {
                    _selectedJobId = item.JobId;
                }
                GUILayout.Space(2f);
            }
            if (shown == 0)
                GUILayout.Label("<color=#6E6054>无匹配职业</color>", UiTheme.SmallLabelStyle);
            GUILayout.EndScrollView();
        }

        public void DrawDetailWorkbench()
        {
            EndingData ending = Singleton<ProfileMgr>.Ins?.GetEndingData();
            StudyData study = Singleton<RoleMgr>.Ins.GetStudyData();
            LoveData love = Singleton<RoleMgr>.Ins.GetLoveData();

            if (ending == null)
            {
                GUILayout.Label("<color=#B8322B>未获取到 EndingData 容器。</color>", UiTheme.LabelStyle);
                return;
            }

            EnsureJobsFresh();
            _detailScroll = GUILayout.BeginScrollView(_detailScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));

            // 1. 高考总分、加分与录取大学卡片
            float estTotal = study != null ? study.totalScore : 0f;
            float gkScore = ending.gaoKaoScore;
            float gkAdd = ending.gaoKaoAddScore;
            string uniName = (ending.univercityId > 0 && Cfg.UnivercityCfgMap != null && Cfg.UnivercityCfgMap.TryGetValue(ending.univercityId, out UnivercityCfg uc))
                ? $"[{uc.id}] {uc.name} (档位{uc.rank})"
                : PredictUniversityRank(gkScore > 0f ? gkScore : Mathf.Clamp(estTotal + gkAdd, 0f, 750f));
            string loverStr = (love != null && love.loverId > 0) ? $"{GameActions.GetNpcName(love.loverId)}({love.loverId})" : "无";

            GUILayout.Label("高考分数与大学录取（选校自动同步分数线）", UiTheme.HeaderLabelStyle);
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.Label($"当前大学: <color=#217A4B>{uniName}</color>  |  恋人: <color=#B83B6E>{loverStr}</color>", UiTheme.SmallLabelStyle);
            GUILayout.Label($"高考总分: <color=#B85D0E>{gkScore:F1}</color> (加分 +{gkAdd:F1} | 平时估分 {estTotal:F0})", UiTheme.SmallLabelStyle);

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            GUI.SetNextControlName("Input_Tab9GkScore");
            _gkScoreInput = GUILayout.TextField(_gkScoreInput, UiTheme.TextFieldStyle, GUILayout.Width(58f));
            if (GUILayout.Button("设高考分", UiTheme.CompactButtonStyle, GUILayout.Width(80f), GUILayout.Height(26f)))
            {
                if (float.TryParse(_gkScoreInput, out float v)) Phase3Actions.SetGaokaoScore(v);
                else ModState.SetStatus("请输入有效高考分 (0~750)", isError: true, source: "结局");
            }
            GUILayout.Space(6f);
            GUI.SetNextControlName("Input_Tab9GkAdd");
            _gkAddInput = GUILayout.TextField(_gkAddInput, UiTheme.TextFieldStyle, GUILayout.Width(48f));
            if (GUILayout.Button("设加分", UiTheme.CompactButtonStyle, GUILayout.Width(68f), GUILayout.Height(26f)))
            {
                if (float.TryParse(_gkAddInput, out float v))
                {
                    ending.gaoKaoAddScore = v;
                    ModState.SetStatus($"高考加分已设为 +{v:F1}", source: "结局");
                }
                else ModState.SetStatus("请输入有效高考加分", isError: true, source: "结局");
            }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(_showUniPicker ? "收起大学 ▲" : "选择大学 ▼", _showUniPicker ? UiTheme.CompactActiveTabStyle : UiTheme.CompactGreenButtonStyle, GUILayout.Width(96f), GUILayout.Height(26f)))
            {
                GUIUtility.keyboardControl = 0;
                GUI.FocusControl(null);
                _showUniPicker = !_showUniPicker;
            }
            GUILayout.EndHorizontal();

            if (_showUniPicker && Cfg.UnivercityCfgMap != null)
            {
                GUILayout.Space(4f);
                DrawUniversityPicker(ending);
            }
            GUILayout.EndVertical();

            // 2. 当前选中职业的五维评分拆解与操作卡
            GUILayout.Space(6f);
            JobSimEntry cur = _cachedJobs.Find(j => j.JobId == _selectedJobId);
            if (cur == null && _cachedJobs.Count > 0)
            {
                cur = _cachedJobs[0];
                _selectedJobId = cur.JobId;
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label("当前选中职业评分推演", UiTheme.HeaderLabelStyle);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("重测评分", UiTheme.CompactButtonStyle, GUILayout.Width(82f), GUILayout.Height(24f)))
                RefreshJobsNow();
            GUILayout.EndHorizontal();

            if (cur != null)
            {
                string unlockBadge = cur.Unlocked ? "<color=#1F7A48>[已解锁]</color>" : "<color=#6E6054>[未解锁]</color>";
                string starStr = cur.Star > 0 ? $"<color=#B85D0E>{cur.Star}★</color>" : "<color=#6E6054>0★</color>";
                string rateStr = Mathf.Abs(cur.Rate) > 0.001f ? $" ×{(1f + cur.Rate):0.##}" : "";

                GUILayout.BeginVertical(UiTheme.BoxStyle);
                GUILayout.Label($"<color=#236B9E>[{cur.JobId}]</color> {cur.JobName}  {unlockBadge}  |  总分: <color=#B85D0E>{cur.TotalScore}</color>{rateStr}  |  星级: {starStr}", UiTheme.LabelStyle);
                GUILayout.Label($"<color=#6E6054>分项拆解 → 智力:{cur.IqPart} / 情商:{cur.EqPart} / 体魄:{cur.HealthPart} / 学业:{cur.StudyPart} / 额外:{cur.ExtraPart}</color>", UiTheme.SmallLabelStyle);

                GUILayout.Space(6f);
                GUILayout.BeginHorizontal();
                if (cur.Unlocked)
                {
                    if (GUILayout.Button("取消解锁", UiTheme.CompactDangerButtonStyle, GUILayout.Height(28f)))
                    {
                        Phase3Actions.CancelUnlockJob(cur.JobId);
                        RefreshJobsNow();
                    }
                }
                else
                {
                    if (GUILayout.Button("强制解锁职业", UiTheme.CompactGreenButtonStyle, GUILayout.Height(28f)))
                    {
                        Phase3Actions.ForceUnlockJob(cur.JobId);
                        RefreshJobsNow();
                    }
                }
                if (GUILayout.Button("额外加分 +50", UiTheme.CompactButtonStyle, GUILayout.Height(28f)))
                {
                    Phase3Actions.AddJobExtraScore(cur.JobId, 50f);
                    RefreshJobsNow();
                }
                GUI.enabled = cur.ExtraPart != 0;
                if (GUILayout.Button("清零额外分", UiTheme.CompactDangerButtonStyle, GUILayout.Height(28f)))
                {
                    Phase3Actions.ClearJobExtraScore(cur.JobId);
                    RefreshJobsNow();
                }
                GUI.enabled = true;
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
            }

            GUILayout.EndScrollView();
        }

        private void DrawUniversityPicker(EndingData ending)
        {
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.BeginHorizontal();
            GUILayout.Label("筛选(名/档/分):", UiTheme.SmallLabelStyle, GUILayout.ExpandWidth(false));
            GUI.SetNextControlName("Input_Tab9UniSearch");
            _uniSearchQuery = GUILayout.TextField(_uniSearchQuery, UiTheme.TextFieldStyle, GUILayout.ExpandWidth(true));
            if (GUILayout.Button("清空", UiTheme.CompactButtonStyle, GUILayout.Width(54f), GUILayout.Height(24f)))
                _uniSearchQuery = "";
            if (GUILayout.Button("自动结算", UiTheme.CompactDangerButtonStyle, GUILayout.Width(76f), GUILayout.Height(24f)))
            {
                GUIUtility.keyboardControl = 0;
                GUI.FocusControl(null);
                Phase3Actions.SetUniversity(0, out _);
                _showUniPicker = false;
            }
            GUILayout.EndHorizontal();

            List<UnivercityCfg> unis = new List<UnivercityCfg>();
            foreach (var kv in Cfg.UnivercityCfgMap)
            {
                UnivercityCfg u = kv.Value;
                if (u == null) continue;
                if (!string.IsNullOrWhiteSpace(_uniSearchQuery))
                {
                    float rScore = Phase3Actions.GetUniversityRequiredScore(u.rank);
                    string blob = $"{u.id} 档{u.rank} 档位{u.rank} {u.rank} {rScore:F0}分 {rScore:F0} {u.name}".ToLowerInvariant();
                    if (!GameActions.MatchesMultiKeyword(blob, _uniSearchQuery)) continue;
                }
                unis.Add(u);
            }
            unis.Sort((a, b) => b.rank != a.rank ? b.rank.CompareTo(a.rank) : a.id.CompareTo(b.id));

            if (unis.Count == 0)
            {
                GUILayout.Label("<color=#6E6054>无匹配大学</color>", UiTheme.SmallLabelStyle);
            }
            else
            {
                const int cols = 2;
                for (int i = 0; i < unis.Count; i += cols)
                {
                    GUILayout.BeginHorizontal();
                    int endIdx = Mathf.Min(i + cols, unis.Count);
                    for (int j = i; j < endIdx; j++)
                    {
                        UnivercityCfg u = unis[j];
                        bool isCur = ending.univercityId == u.id;
                        float reqScore = Phase3Actions.GetUniversityRequiredScore(u.rank);
                        if (GUILayout.Button($"[档{u.rank}·{reqScore:F0}分] {u.name}", isCur ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle, GUILayout.Height(26f)))
                        {
                            GUIUtility.keyboardControl = 0;
                            GUI.FocusControl(null);
                            if (Phase3Actions.SetUniversity(u.id, out float syncedScore))
                            {
                                _gkScoreInput = syncedScore.ToString("0.#");
                                _gkAddInput = ending.gaoKaoAddScore.ToString("0.#");
                            }
                            _showUniPicker = false;
                        }
                    }
                    GUILayout.EndHorizontal();
                }
            }
            GUILayout.EndVertical();
        }

        private void RefreshJobsNow()
        {
            _cachedJobs = Phase3Actions.BuildJobSimulationTable();
            _nextAutoRefresh = Time.unscaledTime + 1.5f;
        }

        private static string PredictUniversityRank(float refScore)
        {
            if (Cfg.UnivercityRankCfgMap == null || Cfg.UnivercityRankCfgMap.Count == 0)
                return $"暂未结算（参考分 {refScore:F0}）";

            int bestRank = 0;
            foreach (var kv in Cfg.UnivercityRankCfgMap)
            {
                if (refScore < kv.Value.score) break;
                bestRank = kv.Key;
            }
            return $"推演档位 {bestRank}（参考分 {refScore:F0}）";
        }
    }
}

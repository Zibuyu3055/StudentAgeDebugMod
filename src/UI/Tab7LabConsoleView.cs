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
    /// Tab 7: 实验诊断（三栏主从工作台 Master-Detail）
    /// - 中栏：9 个清晰的模块功能目录树（彻底告别多层子页签挤压与右边缘裁切）；
    /// - 右栏：宽敞 600px 专属模块工作台，每个模块独立滚动。
    /// </summary>
    public sealed class Tab7LabConsoleView
    {
        private int _selectedModule; // 0~8
        private Vector2 _dirScroll;
        private Vector2 _detailScroll;
        private Vector2 _consoleScroll;

        // 角色专属隐藏数值输入
        private string _chunInput = "100";
        private string _junInput = "100";
        private string _chengInput = "10";

        // 推理社部门槽位
        private int _selectedClubSlot;

        // 剧情诊断委托视图
        private readonly Tab8StoryDiagView _diagView = new Tab8StoryDiagView();

        // 控制台与 L3 高危区状态
        private string _consoleInput = "kp";
        private string _rawEffectInput = "1,1,1,10";
        private string _rawEffectPreview = "";
        private bool _showDangerZone;
        private string _dangerRoundInput = "1";
        private string _dangerGradeInput = "1";
        private string _pendingDangerAction;
        private int _pendingDangerValue;

        public void Draw(float totalW)
        {
            UiTheme.ComputeSplitWidths(totalW, 176f, 360f, out float dirW, out float detailW, maxLeft: 320f);

            GUILayout.BeginHorizontal(GUILayout.Width(totalW), GUILayout.ExpandHeight(true));

            // 中栏：清晰的功能模块目录
            GUILayout.BeginVertical(UiTheme.BoxStyle, GUILayout.Width(dirW), GUILayout.ExpandHeight(true));
            _dirScroll = GUILayout.BeginScrollView(_dirScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));

            GUILayout.Label("<color=#A65214>■ 养成体系</color>", UiTheme.SmallLabelStyle);
            DrawDirItem(0, "探索与价值观");
            DrawDirItem(1, "方法论与人生观");
            DrawDirItem(2, "角色专属隐藏值");

            GUILayout.Space(6f);
            GUILayout.Label("<color=#A65214>■ 初阳推理社</color>", UiTheme.SmallLabelStyle);
            DrawDirItem(3, "社团属性与活动");
            DrawDirItem(4, "部门槽位管理");

            GUILayout.Space(6f);
            GUILayout.Label("<color=#A65214>■ 剧情诊断</color>", UiTheme.SmallLabelStyle);
            DrawDirItem(5, "条件 X-Ray 诊断");
            DrawDirItem(6, $"实时流水 ({ModState.TraceEntries.Count})");
            DrawDirItem(7, "Flag · 历史 · 队列");

            GUILayout.Space(6f);
            GUILayout.Label("<color=#A65214>■ 底层工具</color>", UiTheme.SmallLabelStyle);
            DrawDirItem(8, "控制台与 L3 高危");

            GUILayout.EndScrollView();
            GUILayout.EndVertical();

            UiTheme.DrawVerticalSplitter("split_tab7", totalW, 176f, 360f, dirW, maxLeft: 320f);

            // 右栏：当前选中模块的宽敞专属工作台
            GUILayout.BeginVertical(UiTheme.BoxStyle, GUILayout.Width(detailW), GUILayout.ExpandHeight(true));
            switch (_selectedModule)
            {
                case 0: DrawModule0ExploreAndValue(); break;
                case 1: DrawModule1MethodAndRsg(); break;
                case 2: DrawModule2NpcSpecial(); break;
                case 3: DrawModule3ClubStatsAndAct(); break;
                case 4: DrawModule4ClubDepartments(); break;
                case 5: _diagView.DrawModuleACondXRay(); break;
                case 6: _diagView.DrawModuleBLiveTracer(); break;
                case 7: _diagView.DrawModuleCFlagsAndDelayQueue(); break;
                case 8: DrawModule8ConsoleAndDanger(); break;
            }
            GUILayout.EndVertical();

            GUILayout.EndHorizontal();
        }

        private void DrawDirItem(int moduleIdx, string label)
        {
            bool active = (_selectedModule == moduleIdx);
            if (GUILayout.Button(label, active ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle, GUILayout.Height(28f)))
            {
                if (_selectedModule != moduleIdx)
                {
                    GUIUtility.keyboardControl = 0;
                    GUI.FocusControl(null);
                    UiTheme.ClearPendingConfirm();
                    _pendingDangerAction = null;
                    _selectedModule = moduleIdx;
                    _detailScroll = Vector2.zero;
                }
            }
            GUILayout.Space(2f);
        }

        private bool EnsureInGameNotice()
        {
            if (GameActions.IsInGame()) return true;
            GUILayout.Label("<color=#B5580A>请先进入游戏对局后再操作该系统模块。</color>", UiTheme.LabelStyle);
            return false;
        }

        // =====================================================================
        // 模块 0：探索与价值观
        // =====================================================================

        private void DrawModule0ExploreAndValue()
        {
            if (!EnsureInGameNotice()) return;
            _detailScroll = GUILayout.BeginScrollView(_detailScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));

            ExploreData ed = Singleton<RoleMgr>.Ins.GetExploreData();
            int unlockedTreeSlots = ed != null && ed.datas != null ? ed.datas.Count : 0;
            int unlockedTotal = Phase2Actions.CountUnlockedExploreTotal(ed);
            int totalExplore = Cfg.ExploreCfgMap != null ? Cfg.ExploreCfgMap.Count : 49;

            GUILayout.Label($"探索系统（已生效 {unlockedTotal} / {totalExplore} 项 | 4棵树槽位 {unlockedTreeSlots} / 28）", UiTheme.HeaderLabelStyle);
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("探索点 +50", UiTheme.CompactButtonStyle, GUILayout.Width(116f), GUILayout.Height(28f)))
                GameActions.AddExplorePoint(50f);
            if (GUILayout.Button("全部 49 探索节点一键点亮", UiTheme.CompactGreenButtonStyle, GUILayout.Height(28f)))
                Phase2Actions.UnlockAllExploreNodes();
            GUILayout.EndHorizontal();
            GUILayout.Space(3f);
            GUILayout.Label("<color=#6E6054>提示：探索节点包含永久属性加成，如需回退请使用顶栏【回档栈】还原快照。</color>", UiTheme.SmallLabelStyle);
            GUILayout.EndVertical();

            ValueviewData vv = Singleton<RoleMgr>.Ins.GetValueviewData();
            GUILayout.Space(8f);
            GUILayout.Label($"价值观系统（已激活 {vv.GetActiveCnt()} 项 | 剩余升级点 {vv.restUpgradeCnt}）", UiTheme.HeaderLabelStyle);
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("升级/强化/遗忘/批判点 各+10", UiTheme.CompactButtonStyle, GUILayout.Height(28f)))
                Phase2Actions.AddValueviewPoints(10);
            if (GUILayout.Button("全部价值观一键点亮", UiTheme.CompactGreenButtonStyle, GUILayout.Height(28f)))
                Phase2Actions.ActivateAllValueviews();
            if (UiTheme.DrawConfirmDangerButton("tab7_reset_vv", "全部遗忘重置", 116f, compact: true, height: 28f, protectActionTag: "重置价值观"))
                Phase2Actions.ResetAllValueviews();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            GUILayout.EndScrollView();
        }

        // =====================================================================
        // 模块 1：方法论与人生观
        // =====================================================================

        private void DrawModule1MethodAndRsg()
        {
            if (!EnsureInGameNotice()) return;
            _detailScroll = GUILayout.BeginScrollView(_detailScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));

            StudyData study = Singleton<RoleMgr>.Ins.GetStudyData();
            GUILayout.Label($"学习方法论（已解锁 {study.GetStudyMethodUnlockCnt()} 项 | 剩余升级点 {study.restUpgradeCnt}）", UiTheme.HeaderLabelStyle);
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("升级/强化/遗忘/批判点 各+10", UiTheme.CompactButtonStyle, GUILayout.Height(28f)))
                Phase2Actions.AddStudyMethodPoints(10);
            if (GUILayout.Button("全部方法论一键点亮", UiTheme.CompactGreenButtonStyle, GUILayout.Height(28f)))
                Phase2Actions.ActivateAllStudyMethods();
            if (UiTheme.DrawConfirmDangerButton("tab7_reset_sm", "全部遗忘重置", 116f, compact: true, height: 28f, protectActionTag: "重置方法论"))
                Phase2Actions.ResetAllStudyMethods();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            RenshengguanData rsg = Singleton<RoleMgr>.Ins.GetRenshengguanData();
            string[] routeNames = { "未定(0)", "进步(1)", "陪伴(2)", "责任(3)", "洒脱(4)" };
            string curRouteName = (rsg.Type >= 0 && rsg.Type < routeNames.Length) ? routeNames[rsg.Type] : $"未解锁({rsg.Type})";
            GUILayout.Space(8f);
            GUILayout.Label($"人生观与珍贵记忆（当前 {curRouteName} | Lv.{rsg.Level} | 记忆 {rsg.GetMemoryCnt()} 条）", UiTheme.HeaderLabelStyle);
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.Label($"<color=#6E6054>记忆点数：进步 {rsg.GetPoint(1)} / 陪伴 {rsg.GetPoint(2)} / 责任 {rsg.GetPoint(3)} / 洒脱 {rsg.GetPoint(4)}</color>", UiTheme.SmallLabelStyle);
            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            for (int t = 0; t < routeNames.Length; t++)
            {
                if (GUILayout.Button("切至 " + routeNames[t], rsg.Type == t ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle, GUILayout.Height(26f)))
                    Phase2Actions.SetRenshengguanRoute(t);
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("静默解锁全部珍贵记忆", UiTheme.CompactGreenButtonStyle, GUILayout.Height(28f)))
                Phase2Actions.UnlockAllMemories();
            if (GUILayout.Button("人生观升级点 +5", UiTheme.CompactButtonStyle, GUILayout.Height(28f)))
            {
                rsg.AddUpgradeCnt(5);
                ModState.SetStatus($"人生观升级点 +5（当前剩余 {rsg.RestUpgradeCnt}）", source: "人生观");
            }
            if (GUILayout.Button("打开人生观界面", UiTheme.CompactButtonStyle, GUILayout.Height(28f)))
            {
                try
                {
                    UIMgr.OpenView<View.Role.RenshengguanView>(UILayerType.None, null, Array.Empty<object>());
                    ModState.SetStatus("已打开人生观界面 (RenshengguanView)", source: "人生观");
                }
                catch (Exception ex) { ModState.SetStatus("打开人生观界面失败: " + ex.Message, isError: true, source: "人生观"); }
            }
            if (UiTheme.DrawConfirmDangerButton("tab7_reset_rsg", "重置人生观", 104f, compact: true, height: 28f, protectActionTag: "重置人生观"))
                Phase2Actions.ResetRenshengguan();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            GUILayout.EndScrollView();
        }

        // =====================================================================
        // 模块 2：主要角色专属隐藏数值（罗晓纯 / 谭梓君 / 程良）
        // =====================================================================

        private void DrawModule2NpcSpecial()
        {
            if (!EnsureInGameNotice()) return;
            _detailScroll = GUILayout.BeginScrollView(_detailScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));

            NpcSpecialData nsd = Singleton<RoleMgr>.Ins.GetNpcSpecialData();
            GUILayout.Label("主要角色专属隐藏数值（NpcSpecialData）", UiTheme.HeaderLabelStyle);
            if (nsd == null)
            {
                GUILayout.Label("<color=#6E6054>未获取到 NpcSpecialData 容器。</color>", UiTheme.SmallLabelStyle);
                GUILayout.EndScrollView();
                return;
            }

            // [101] 罗晓纯
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.Label($"<color=#236B9E>[101]</color> 罗晓纯 · 环保支持度：<color=#217A4B>{nsd.chunSupport:F1}</color> (Lv.{nsd.chunSupportLv})", UiTheme.LabelStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("+10", UiTheme.CompactButtonStyle, GUILayout.Width(64f), GUILayout.Height(26f))) Phase3Actions.SetNpcSpecialValues(0, nsd.chunSupport + 10f);
            if (GUILayout.Button("+50", UiTheme.CompactButtonStyle, GUILayout.Width(64f), GUILayout.Height(26f))) Phase3Actions.SetNpcSpecialValues(0, nsd.chunSupport + 50f);
            GUI.SetNextControlName("Input_Tab7Chun");
            _chunInput = GUILayout.TextField(_chunInput, UiTheme.TextFieldStyle, GUILayout.Width(74f));
            if (GUILayout.Button("设为该值", UiTheme.CompactGreenButtonStyle, GUILayout.Width(84f), GUILayout.Height(26f)) && float.TryParse(_chunInput, out float cv))
                Phase3Actions.SetNpcSpecialValues(0, cv);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            // [104] 谭梓君
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.Label($"<color=#236B9E>[104]</color> 谭梓君 · 躁动：<color=#B33A33>{nsd.junChaos:F1}</color> (Lv.{nsd.junChaosLv})", UiTheme.LabelStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("+10", UiTheme.CompactButtonStyle, GUILayout.Width(64f), GUILayout.Height(26f))) Phase3Actions.SetNpcSpecialValues(1, nsd.junChaos + 10f);
            if (GUILayout.Button("+50", UiTheme.CompactButtonStyle, GUILayout.Width(64f), GUILayout.Height(26f))) Phase3Actions.SetNpcSpecialValues(1, nsd.junChaos + 50f);
            GUI.SetNextControlName("Input_Tab7Jun");
            _junInput = GUILayout.TextField(_junInput, UiTheme.TextFieldStyle, GUILayout.Width(74f));
            if (GUILayout.Button("设为该值", UiTheme.CompactGreenButtonStyle, GUILayout.Width(84f), GUILayout.Height(26f)) && float.TryParse(_junInput, out float jv))
                Phase3Actions.SetNpcSpecialValues(1, jv);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            // [203] 程良
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.Label($"<color=#236B9E>[203]</color> 程良 · 课程进度：<color=#236B9E>{nsd.chengStudyProgress:F2}</color> (总分 {nsd.chengTotalScore} / 排名 {nsd.chengExamRank})", UiTheme.LabelStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("+1", UiTheme.CompactButtonStyle, GUILayout.Width(64f), GUILayout.Height(26f))) Phase3Actions.SetNpcSpecialValues(2, nsd.chengStudyProgress + 1f);
            if (GUILayout.Button("+5", UiTheme.CompactButtonStyle, GUILayout.Width(64f), GUILayout.Height(26f))) Phase3Actions.SetNpcSpecialValues(2, nsd.chengStudyProgress + 5f);
            GUI.SetNextControlName("Input_Tab7Cheng");
            _chengInput = GUILayout.TextField(_chengInput, UiTheme.TextFieldStyle, GUILayout.Width(74f));
            if (GUILayout.Button("设为该值", UiTheme.CompactGreenButtonStyle, GUILayout.Width(84f), GUILayout.Height(26f)) && float.TryParse(_chengInput, out float chv))
                Phase3Actions.SetNpcSpecialValues(2, chv);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            GUILayout.EndScrollView();
        }

        // =====================================================================
        // 模块 3：初阳推理社 · 属性与大型活动
        // =====================================================================

        private void DrawModule3ClubStatsAndAct()
        {
            if (!EnsureInGameNotice()) return;
            Role role = GameActions.GetMainRole();
            ClubData club = Singleton<RoleMgr>.Ins.GetClubData();
            bool dlcOn = GameActions.IsDlcChuyangLoaded();

            _detailScroll = GUILayout.BeginScrollView(_detailScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));

            GUILayout.BeginHorizontal(UiTheme.BoxStyle);
            GUILayout.Label(dlcOn ? "<color=#1F7A48>[初阳DLC] 已加载</color>" : "<color=#B5580A>[初阳DLC] 未检测</color>", UiTheme.SmallLabelStyle);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("打开推理社界面", UiTheme.CompactButtonStyle, GUILayout.Width(116f), GUILayout.Height(26f)))
            {
                try { UIMgr.OpenView<View.Skill.ClubView>(UILayerType.None, null, Array.Empty<object>()); ModState.SetStatus("已打开社团界面 (ClubView)", source: "推理社"); }
                catch (Exception ex) { ModState.SetStatus("打开社团界面失败: " + ex.Message, isError: true, source: "推理社"); }
            }
            if (GUILayout.Button("重置回合限制", UiTheme.CompactButtonStyle, GUILayout.Width(104f), GUILayout.Height(26f)))
                Phase3Actions.ResetClubRoundLimits();
            if (GUILayout.Button("解锁全线索传闻", UiTheme.CompactGreenButtonStyle, GUILayout.Width(118f), GUILayout.Height(26f)))
                Phase3Actions.UnlockAllClueRumors();
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            GUILayout.Label("推理社三项基础属性", UiTheme.HeaderLabelStyle);
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            DrawClubAttrRow(role, 601, "社员 (601)");
            DrawClubAttrRow(role, 602, "经费 (602)");
            DrawClubAttrRow(role, 603, "凝聚力 (603)");
            GUILayout.EndVertical();

            GUILayout.Space(6f);
            bool hasBigAct = club != null && club.curBigActivity > 0;
            string curBigName = (hasBigAct && Cfg.ClubActivityCfgMap != null && Cfg.ClubActivityCfgMap.TryGetValue(club.curBigActivity, out ClubActivityCfg cac)) ? $"[{cac.id}] {cac.name}" : "无";
            string progStr = (club != null && club.bigActivityStepProgress != null && club.bigActivityStepProgress.Length >= 3)
                ? $"{club.bigActivityStepProgress[0] * 100f:F0}% / {club.bigActivityStepProgress[1] * 100f:F0}% / {club.bigActivityStepProgress[2] * 100f:F0}% (步={club.bigActivityStepIdx})"
                : "-";
            GUILayout.Label($"推理社大型活动（当前: {curBigName} | 进度: {progStr}）", UiTheme.HeaderLabelStyle);
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("拉满三阶段进度 (100%)", UiTheme.CompactGreenButtonStyle, GUILayout.Height(26f))) Phase3Actions.MaxClubBigActivityProgress();
            if (GUILayout.Button("立即触发大型活动结算", UiTheme.CompactButtonStyle, GUILayout.Height(26f))) Phase3Actions.FinishClubBigActivityNow();
            GUI.enabled = hasBigAct;
            if (UiTheme.DrawConfirmDangerButton("tab7_cancel_bigact", "取消当前活动", 116f, compact: true, height: 26f, protectActionTag: "取消社团大型活动"))
                Phase3Actions.CancelClubBigActivity();
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            if (Cfg.ClubActivityCfgMap != null && Cfg.ClubActivityCfgMap.Count > 0)
            {
                GUILayout.Space(4f);
                GUILayout.Label("快速立项/切换大型活动（免消耗直接设为当前项目）：", UiTheme.SmallLabelStyle);
                foreach (var kv in Cfg.ClubActivityCfgMap)
                {
                    GUILayout.BeginHorizontal(UiTheme.BoxStyle);
                    GUILayout.Label($"<color=#236B9E>[{kv.Key}]</color> {kv.Value.name}", UiTheme.SmallLabelStyle);
                    if (GUILayout.Button("直接立项", UiTheme.CompactButtonStyle, GUILayout.Width(84f), GUILayout.Height(24f)))
                        Phase3Actions.StartClubBigActivity(kv.Key);
                    GUILayout.EndHorizontal();
                }
            }
            GUILayout.EndVertical();

            GUILayout.EndScrollView();
        }

        // =====================================================================
        // 模块 4：初阳推理社 · 5 部门槽位管理
        // =====================================================================

        private void DrawModule4ClubDepartments()
        {
            if (!EnsureInGameNotice()) return;
            ClubData club = Singleton<RoleMgr>.Ins.GetClubData();

            _detailScroll = GUILayout.BeginScrollView(_detailScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));

            ClubDepartmentData selectedDep = club != null ? club.GetDepartmentByIdx(_selectedClubSlot) : null;
            GUILayout.BeginHorizontal();
            GUILayout.Label("推理社部门槽位管理（共 5 槽）", UiTheme.HeaderLabelStyle);
            GUILayout.FlexibleSpace();
            GUI.enabled = selectedDep != null;
            if (UiTheme.DrawConfirmDangerButton($"tab7_clear_dept_{_selectedClubSlot}", $"清空槽{_selectedClubSlot + 1}部门", 116f, compact: true, height: 26f, protectActionTag: "清空社团部门"))
                Phase2Actions.ClearClubDepartment(_selectedClubSlot);
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            GUILayout.BeginVertical(UiTheme.BoxStyle);
            DrawClubSlotButtonRow(club, 0, 3);
            GUILayout.Space(3f);
            DrawClubSlotButtonRow(club, 3, 5);

            if (Cfg.ClubDepartmentCfgMap != null && Cfg.ClubDepartmentCfgMap.Count > 0)
            {
                GUILayout.Space(6f);
                GUILayout.Label($"点击下方部门直接设立至【槽位 {_selectedClubSlot + 1}】：", UiTheme.SmallLabelStyle);
                foreach (var kv in Cfg.ClubDepartmentCfgMap)
                {
                    GUILayout.BeginHorizontal(UiTheme.BoxStyle);
                    GUILayout.Label($"<color=#236B9E>[{kv.Key}]</color> {kv.Value.name}", UiTheme.LabelStyle);
                    if (GUILayout.Button($"设立至槽{_selectedClubSlot + 1}", UiTheme.CompactGreenButtonStyle, GUILayout.Width(96f), GUILayout.Height(26f)))
                        Phase2Actions.CreateClubDepartment(_selectedClubSlot, kv.Key);
                    GUILayout.EndHorizontal();
                }
            }
            else
            {
                GUILayout.Label("<color=#6E6054>当前内存 ClubDepartmentCfgMap 为空（需安装并加载初阳 DLC 后填入）。</color>", UiTheme.SmallLabelStyle);
            }
            GUILayout.EndVertical();

            GUILayout.EndScrollView();
        }

        private void DrawClubSlotButtonRow(ClubData club, int startSlot, int endSlotExclusive)
        {
            GUILayout.BeginHorizontal();
            for (int s = startSlot; s < endSlotExclusive; s++)
            {
                ClubDepartmentData dep = club != null ? club.GetDepartmentByIdx(s) : null;
                string depLabel = dep != null
                    ? (Cfg.ClubDepartmentCfgMap != null && Cfg.ClubDepartmentCfgMap.TryGetValue(dep.id, out ClubDepartmentCfg c) ? c.name : $"#{dep.id}")
                    : "空槽";
                if (GUILayout.Button($"槽{s + 1}: {depLabel}", _selectedClubSlot == s ? UiTheme.CompactActiveTabStyle : UiTheme.CompactButtonStyle, GUILayout.Height(26f)))
                    _selectedClubSlot = s;
            }
            GUILayout.EndHorizontal();
        }

        private static void DrawClubAttrRow(Role role, int attrId, string label)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label($"{label}: <color=#B85D0E>{role.GetAttr(attrId):F1}</color>", UiTheme.LabelStyle, GUILayout.Width(176f));
            if (GUILayout.Button("+10", UiTheme.CompactButtonStyle, GUILayout.Width(58f), GUILayout.Height(26f))) Phase2Actions.ModifyClubAttr(attrId, 10f);
            if (GUILayout.Button("+50", UiTheme.CompactButtonStyle, GUILayout.Width(58f), GUILayout.Height(26f))) Phase2Actions.ModifyClubAttr(attrId, 50f);
            if (GUILayout.Button("+500", UiTheme.CompactGreenButtonStyle, GUILayout.Width(64f), GUILayout.Height(26f))) Phase2Actions.ModifyClubAttr(attrId, 500f);
            if (GUILayout.Button("-10", UiTheme.CompactDangerButtonStyle, GUILayout.Width(58f), GUILayout.Height(26f))) Phase2Actions.ModifyClubAttr(attrId, -10f);
            GUILayout.EndHorizontal();
        }

        // =====================================================================
        // 模块 8：原生控制台、Effect 试跑、L3 高危操作与倒序日志
        // =====================================================================

        private void DrawModule8ConsoleAndDanger()
        {
            GUILayout.BeginVertical(UiTheme.BoxStyle);
            GUILayout.Label("原生控制台指令直通（支持 effect / cond / kp / map / func；ach -c 永久屏蔽）", UiTheme.SmallLabelStyle);
            GUILayout.BeginHorizontal();
            GUI.SetNextControlName("Input_Tab7Console");
            _consoleInput = GUILayout.TextField(_consoleInput, UiTheme.TextFieldStyle);
            if (GUILayout.Button("执行指令", UiTheme.CompactGreenButtonStyle, GUILayout.Width(84f), GUILayout.Height(26f)))
                Phase2Actions.ExecuteNativeConsoleCommand(_consoleInput);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("help", UiTheme.CompactButtonStyle, GUILayout.Width(56f), GUILayout.Height(24f))) Phase2Actions.ExecuteNativeConsoleCommand("help");
            if (GUILayout.Button("kp", UiTheme.CompactButtonStyle, GUILayout.Width(48f), GUILayout.Height(24f))) Phase2Actions.ExecuteNativeConsoleCommand("kp");
            if (GUILayout.Button("map -a", UiTheme.CompactButtonStyle, GUILayout.Width(68f), GUILayout.Height(24f))) Phase2Actions.ExecuteNativeConsoleCommand("map -a");
            if (GUILayout.Button("shell -a", UiTheme.CompactButtonStyle, GUILayout.Width(72f), GUILayout.Height(24f))) Phase2Actions.ExecuteNativeConsoleCommand("shell -a");
            if (GUILayout.Button("fish -a", UiTheme.CompactButtonStyle, GUILayout.Width(64f), GUILayout.Height(24f))) Phase2Actions.ExecuteNativeConsoleCommand("fish -a");
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("清空日志", UiTheme.CompactButtonStyle, GUILayout.Width(80f), GUILayout.Height(24f)))
                ModState.OperationLogs.Clear();
            GUILayout.EndHorizontal();

            GUILayout.Space(3f);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Effect 试跑:", UiTheme.SmallLabelStyle, GUILayout.Width(80f));
            GUI.SetNextControlName("Input_Tab7RawEff");
            _rawEffectInput = GUILayout.TextField(_rawEffectInput, UiTheme.TextFieldStyle, GUILayout.Width(146f));
            if (GUILayout.Button("预览译文", UiTheme.CompactButtonStyle, GUILayout.Width(80f), GUILayout.Height(24f)))
                _rawEffectPreview = Phase3Actions.PreviewRawEffect(_rawEffectInput);
            if (GUILayout.Button("立即执行", UiTheme.CompactGreenButtonStyle, GUILayout.Width(80f), GUILayout.Height(24f)))
                Phase3Actions.RunRawEffect(_rawEffectInput);
            GUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(_rawEffectPreview))
                GUILayout.Label($"<color=#217A4B>译文：{_rawEffectPreview}</color>", UiTheme.SmallLabelStyle);
            GUILayout.EndVertical();

            if (GUILayout.Button(_showDangerZone ? "▼ 收起 L3 高危操作区（改回合 / 改年级）" : "▶ 展开 L3 高危操作区（改回合 / 改年级 — 强制自动写保护槽）",
                UiTheme.DangerButtonStyle, GUILayout.Height(28f)))
            {
                _showDangerZone = !_showDangerZone;
                _pendingDangerAction = null;
            }

            if (_showDangerZone)
            {
                GUILayout.BeginVertical(UiTheme.DangerBoxStyle);
                GUILayout.Label("<color=#B33A33>警告：直接改回合或改年级不会补跑中间事件与考试节点（推荐优先用官方 Debug F4）。执行前强制写独立保护槽。</color>", UiTheme.SmallLabelStyle);
                GUILayout.BeginHorizontal();
                GUILayout.Label("回合(1~61):", UiTheme.SmallLabelStyle, GUILayout.Width(84f));
                GUI.SetNextControlName("Input_DangerRound");
                _dangerRoundInput = GUILayout.TextField(_dangerRoundInput, UiTheme.TextFieldStyle, GUILayout.Width(50f));
                if (GUILayout.Button("改回合", UiTheme.CompactDangerButtonStyle, GUILayout.Width(72f), GUILayout.Height(26f)))
                {
                    if (int.TryParse(_dangerRoundInput, out int r)) { _pendingDangerAction = "round"; _pendingDangerValue = Mathf.Clamp(r, 1, 61); }
                    else ModState.SetStatus("请输入有效的回合整数 (1~61)", isError: true);
                }
                GUILayout.Space(10f);
                GUILayout.Label("年级(1~12):", UiTheme.SmallLabelStyle, GUILayout.Width(84f));
                GUI.SetNextControlName("Input_DangerGrade");
                _dangerGradeInput = GUILayout.TextField(_dangerGradeInput, UiTheme.TextFieldStyle, GUILayout.Width(50f));
                if (GUILayout.Button("改年级", UiTheme.CompactDangerButtonStyle, GUILayout.Width(72f), GUILayout.Height(26f)))
                {
                    if (int.TryParse(_dangerGradeInput, out int g)) { _pendingDangerAction = "grade"; _pendingDangerValue = Mathf.Clamp(g, 1, 12); }
                    else ModState.SetStatus("请输入有效的年级整数 (1~12)", isError: true);
                }
                GUILayout.EndHorizontal();

                if (!string.IsNullOrEmpty(_pendingDangerAction))
                {
                    GUILayout.Space(4f);
                    GUILayout.BeginHorizontal(UiTheme.BoxStyle);
                    string desc = _pendingDangerAction == "round" ? $"强制改回合至 R{_pendingDangerValue}" : $"强制改年级至 {_pendingDangerValue} 年级";
                    GUILayout.Label($"<color=#B85D0E>L3 确认：{desc}？</color>", UiTheme.SmallLabelStyle);
                    if (GUILayout.Button("确认执行", UiTheme.CompactDangerButtonStyle, GUILayout.Width(84f), GUILayout.Height(24f)))
                    {
                        string act = _pendingDangerAction;
                        int val = _pendingDangerValue;
                        _pendingDangerAction = null;
                        if (act == "round") GameActions.DangerSetRound(val);
                        else GameActions.DangerSetGrade(val);
                    }
                    if (GUILayout.Button("取消", UiTheme.CompactButtonStyle, GUILayout.Width(54f), GUILayout.Height(24f)))
                        _pendingDangerAction = null;
                    GUILayout.EndHorizontal();
                }
                GUILayout.EndVertical();
            }

            GUILayout.Label($"底层操作与控制台回显日志（共 {ModState.OperationLogs.Count} 条，最新在上）：", UiTheme.SmallLabelStyle);
            _consoleScroll = GUILayout.BeginScrollView(_consoleScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, UiTheme.BoxStyle, GUILayout.ExpandHeight(true));
            for (int i = ModState.OperationLogs.Count - 1; i >= 0; i--)
            {
                LogLineEntry entry = ModState.OperationLogs[i];
                string color = entry.IsError ? "#B8322B" : "#2F241D";
                GUILayout.Label($"<color=#6E6054>[{entry.Time}][{entry.Source}]</color> <color={color}>{entry.Message}</color>", UiTheme.SmallLabelStyle);
            }
            GUILayout.EndScrollView();
        }
    }
}

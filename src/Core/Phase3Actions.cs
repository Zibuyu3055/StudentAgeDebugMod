using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Condition;
using Config;
using Effect;
using GenUI.MiniGame;
using HarmonyLib;
using Increase;
using MiniGame.Exam;
using Sdk;
using TheEntity;
using UnityEngine;

namespace StudentAgeDebugMod.Core
{
    public sealed class IncreaserEntryInfo
    {
        public RoleIncType IncType;
        public int TargetId;
        public ulong Uid;
        public string Tag;
        public float SelfValue;
        public string DisplayText;
        public string TypeName;
    }

    public sealed class CondDiagItem
    {
        public string GroupLabel;
        public string RawArray;
        public string Description;
        public bool IsMatched;
        public float Cur;
        public float Total;
    }

    public sealed class CondDiagResult
    {
        public string Header;
        public bool OverallMatched;
        public readonly List<CondDiagItem> Items = new List<CondDiagItem>();
        public string Error;
    }

    public sealed class EvtFlagEntry
    {
        public int EvtId;
        public string EvtTitle;
        public int Pos;
        public float Value;
    }

    public sealed class NpcRelatedEventEntry
    {
        public EvtCfg Cfg;
        public string MatchSource; // 直属 / 热线 / 条件关联 / 效果关联 / 选项关联
        public bool IsHotline;
    }

    public sealed class JobSimEntry
    {
        public int JobId;
        public string JobName;
        public bool Unlocked;
        public int TotalScore;
        public float Rate;
        public int IqPart;
        public int EqPart;
        public int HealthPart;
        public int StudyPart;
        public int ExtraPart;
        public int Star;
        public int ResultId;
    }

    /// <summary>
    /// v2.1.0 深度调试、机制诊断、DLC/玩法扩展与结局推演底层调用封装
    /// </summary>
    public static class Phase3Actions
    {
        // ExamMiniGameView & Exam2MiniGameView 反射字段
        private static readonly FieldInfo FiExam1Debug = AccessTools.Field(typeof(ExamMiniGameView), "debug");
        private static readonly FieldInfo FiExam1Step = AccessTools.Field(typeof(ExamMiniGameView), "restStepCnt");
        private static readonly FieldInfo FiExam1Score = AccessTools.Field(typeof(ExamMiniGameView), "score");
        private static readonly FieldInfo FiExam1AddScore = AccessTools.Field(typeof(ExamMiniGameView), "addScore");
        private static readonly FieldInfo FiExam1EqRank = AccessTools.Field(typeof(ExamMiniGameView), "eqRank");
        private static readonly FieldInfo FiExam1HealthRank = AccessTools.Field(typeof(ExamMiniGameView), "healthRank");
        private static readonly FieldInfo FiExam1Cells = AccessTools.Field(typeof(ExamMiniGameView), "cellDict");
        private static readonly MethodInfo MiExam1SetCellState = AccessTools.Method(typeof(ExamMiniGameView), "SetCellState");

        private static readonly FieldInfo FiExam2Debug = AccessTools.Field(typeof(Exam2MiniGameView), "debug");
        private static readonly FieldInfo FiExam2Step = AccessTools.Field(typeof(Exam2MiniGameView), "restStepCnt");
        private static readonly FieldInfo FiExam2Score = AccessTools.Field(typeof(Exam2MiniGameView), "score");
        private static readonly FieldInfo FiExam2AddScore = AccessTools.Field(typeof(Exam2MiniGameView), "addScore");
        private static readonly FieldInfo FiExam2EqRank = AccessTools.Field(typeof(Exam2MiniGameView), "eqRank");
        private static readonly FieldInfo FiExam2HealthRank = AccessTools.Field(typeof(Exam2MiniGameView), "healthRank");
        private static readonly FieldInfo FiExam2Cells = AccessTools.Field(typeof(Exam2MiniGameView), "cellDict");
        private static readonly MethodInfo MiExam2SetCellState = AccessTools.Method(typeof(Exam2MiniGameView), "SetCellState");

        private static int _lastExam1AddScore = int.MinValue;
        private static int _lastExam2AddScore = int.MinValue;

        // RoleIncreaserCtrl / BaseIncreaserModel / RoleMgr / CommonEvtMgr / ClubData 反射字段
        private static readonly FieldInfo FiIncCtrlDict = AccessTools.Field(typeof(RoleIncreaserCtrl), "dict");
        private static readonly FieldInfo FiIncModelDict = AccessTools.Field(typeof(BaseIncreaserModel), "dict");
        private static readonly FieldInfo FiRoleMgrModel = AccessTools.Field(typeof(RoleMgr), "model");
        private static readonly FieldInfo FiEvtMgrModel = AccessTools.Field(typeof(CommonEvtMgr), "model");
        private static readonly FieldInfo FiClubMoveFundThisRound = AccessTools.Field(typeof(ClubData), "moveFundThisRound");
        private static readonly FieldInfo FiAchUnlockCnt = AccessTools.Field(typeof(AchievementData), "unlockCnt");
        private static readonly FieldInfo FiEndingUnlockJobs = AccessTools.Field(typeof(EndingData), "unlockJobs");
        private static readonly FieldInfo FiEndingJobScoreAdds = AccessTools.Field(typeof(EndingData), "jobScoreAdds");

        private static readonly HashSet<int> TriggeredClueRumorIds = new HashSet<int>();

        // =====================================================================
        // 1. 考场棋盘透视 X-Ray 与步数/考场分微调 (#13)
        // =====================================================================

        public static bool TryGetActiveExamState(out bool isExam2, out int restSteps, out float score)
        {
            isExam2 = false;
            restSteps = 0;
            score = 0f;
            try
            {
                ExamMiniGameView v1 = UIMgr.GetOpeningView<ExamMiniGameView>();
                if (v1 != null && v1.gameObject != null && v1.gameObject.activeInHierarchy)
                {
                    restSteps = FiExam1Step != null ? (int)FiExam1Step.GetValue(v1) : 0;
                    score = FiExam1Score != null ? (float)FiExam1Score.GetValue(v1) : 0f;
                    return true;
                }

                Exam2MiniGameView v2 = UIMgr.GetOpeningView<Exam2MiniGameView>();
                if (v2 != null && v2.gameObject != null && v2.gameObject.activeInHierarchy)
                {
                    isExam2 = true;
                    restSteps = FiExam2Step != null ? (int)FiExam2Step.GetValue(v2) : 0;
                    score = FiExam2Score != null ? (float)FiExam2Score.GetValue(v2) : 0f;
                    return true;
                }
            }
            catch { }
            return false;
        }

        public static void TickExamXRay(bool forceRepaint = false)
        {
            if (!GameActions.IsInGame()) return;
            try
            {
                ExamMiniGameView v1 = UIMgr.GetOpeningView<ExamMiniGameView>();
                if (v1 != null && v1.gameObject != null && v1.gameObject.activeInHierarchy)
                {
                    bool cur = FiExam1Debug != null && (bool)FiExam1Debug.GetValue(v1);
                    int curAdd = FiExam1AddScore != null ? (int)FiExam1AddScore.GetValue(v1) : 0;
                    bool addChanged = ModState.ExamBoardXRay && curAdd != _lastExam1AddScore;
                    if (cur != ModState.ExamBoardXRay || forceRepaint || addChanged)
                    {
                        _lastExam1AddScore = curAdd;
                        FiExam1Debug?.SetValue(v1, ModState.ExamBoardXRay);
                        RepaintExamCells(v1, FiExam1Cells, MiExam1SetCellState, isExam2: false);
                    }
                }
                else
                {
                    _lastExam1AddScore = int.MinValue;
                }

                Exam2MiniGameView v2 = UIMgr.GetOpeningView<Exam2MiniGameView>();
                if (v2 != null && v2.gameObject != null && v2.gameObject.activeInHierarchy)
                {
                    bool cur = FiExam2Debug != null && (bool)FiExam2Debug.GetValue(v2);
                    int curAdd = FiExam2AddScore != null ? (int)FiExam2AddScore.GetValue(v2) : 0;
                    bool addChanged = ModState.ExamBoardXRay && curAdd != _lastExam2AddScore;
                    if (cur != ModState.ExamBoardXRay || forceRepaint || addChanged)
                    {
                        _lastExam2AddScore = curAdd;
                        FiExam2Debug?.SetValue(v2, ModState.ExamBoardXRay);
                        RepaintExamCells(v2, FiExam2Cells, MiExam2SetCellState, isExam2: true);
                    }
                }
                else
                {
                    _lastExam2AddScore = int.MinValue;
                }

                if (ModState.InfiniteExamSteps)
                {
                    SyncInfiniteExamStepsNow(silent: true);
                }
            }
            catch (Exception ex)
            {
                ModSelfCheck.ReportException("TickExamXRay", ex);
            }
        }

        /// <summary>
        /// 考试步数无限：确保当前激活考场（一代/二代）剩余步数维持在 99，并在从 0 步恢复时重新激活可达格子的可点击态。
        /// </summary>
        public static void SyncInfiniteExamStepsNow(bool silent = false)
        {
            if (!ModState.InfiniteExamSteps) return;
            try
            {
                ExamMiniGameView v1 = UIMgr.GetOpeningView<ExamMiniGameView>();
                if (v1 != null && v1.gameObject != null && v1.gameObject.activeInHierarchy && FiExam1Step != null)
                {
                    int cur = (int)FiExam1Step.GetValue(v1);
                    if (cur < 99)
                    {
                        bool wasZero = cur <= 0;
                        FiExam1Step.SetValue(v1, 99);
                        if (v1.txt_step != null) v1.txt_step.text = "99";
                        if (wasZero) RestoreReachableCellsInteractable(v1, FiExam1Cells, MiExam1SetCellState);
                        if (!silent) ModState.SetStatus("考试步数无限已生效：当前考场步数已锁定为 99", source: "考场");
                    }
                }

                Exam2MiniGameView v2 = UIMgr.GetOpeningView<Exam2MiniGameView>();
                if (v2 != null && v2.gameObject != null && v2.gameObject.activeInHierarchy && FiExam2Step != null)
                {
                    int cur = (int)FiExam2Step.GetValue(v2);
                    if (cur < 99)
                    {
                        bool wasZero = cur <= 0;
                        FiExam2Step.SetValue(v2, 99);
                        if (v2.txt_step != null) v2.txt_step.text = "99";
                        if (wasZero) RestoreReachableCellsInteractable(v2, FiExam2Cells, MiExam2SetCellState);
                        if (!silent) ModState.SetStatus("考试步数无限已生效：当前考场(二代)步数已锁定为 99", source: "考场");
                    }
                }
            }
            catch (Exception ex)
            {
                ModSelfCheck.ReportException("SyncInfiniteExamStepsNow", ex);
            }
        }

        private static void RestoreReachableCellsInteractable(object examView, FieldInfo fiCells, MethodInfo miSetCellState)
        {
            if (examView == null || fiCells == null || miSetCellState == null) return;
            try
            {
                if (!(fiCells.GetValue(examView) is IDictionary dict)) return;
                foreach (DictionaryEntry entry in dict)
                {
                    if (!(entry.Value is Cell_ExamItemUI cell)) continue;
                    if (!(cell.data is ExamData ed)) continue;
                    if (ed.state == CellState.Reachable)
                    {
                        miSetCellState.Invoke(examView, new object[] { cell, CellState.Reachable, false, true });
                    }
                }
            }
            catch { }
        }

        public static void OnExamClickCellPrefix(object examView, Cell_ExamItemUI cell, bool isExam2)
        {
            if (!ModState.InfiniteExamSteps || examView == null) return;
            try
            {
                FieldInfo fiStep = isExam2 ? FiExam2Step : FiExam1Step;
                if (fiStep == null) return;
                int stepCost = (cell != null && cell.data is ExamData ed && ed.step > 0) ? ed.step : 0;
                int cur = (int)fiStep.GetValue(examView);
                int targetBeforeSubtract = Math.Max(99, cur) + stepCost;
                fiStep.SetValue(examView, targetBeforeSubtract);
            }
            catch { }
        }

        public static void OnExamClickCellPostfix(object examView, bool isExam2)
        {
            if (!ModState.InfiniteExamSteps || examView == null) return;
            try
            {
                FieldInfo fiStep = isExam2 ? FiExam2Step : FiExam1Step;
                if (fiStep == null) return;
                int cur = (int)fiStep.GetValue(examView);
                int target = Math.Max(99, cur);
                fiStep.SetValue(examView, target);

                if (isExam2 && examView is Exam2MiniGameView v2 && v2.txt_step != null)
                    v2.txt_step.text = target.ToString();
                else if (!isExam2 && examView is ExamMiniGameView v1 && v1.txt_step != null)
                    v1.txt_step.text = target.ToString();
            }
            catch { }
        }

        public static void OnExamSetCellStatePostfix(object examView, Cell_ExamItemUI cell, bool isExam2)
        {
            if (!ModState.ExamBoardXRay || examView == null || cell == null) return;
            try
            {
                FieldInfo fiDebug = isExam2 ? FiExam2Debug : FiExam1Debug;
                if (fiDebug != null && !(bool)fiDebug.GetValue(examView))
                {
                    fiDebug.SetValue(examView, true);
                }
                ApplyExamCellXRayOverlay(examView, cell, isExam2);
            }
            catch { }
        }

        private static void RepaintExamCells(object examView, FieldInfo fiCells, MethodInfo miSetCellState, bool isExam2)
        {
            if (examView == null || fiCells == null || miSetCellState == null) return;
            try
            {
                if (!(fiCells.GetValue(examView) is IDictionary dict)) return;
                foreach (DictionaryEntry entry in dict)
                {
                    if (!(entry.Value is Cell_ExamItemUI cell)) continue;
                    if (!(cell.data is ExamData ed)) continue;
                    if (ed.state == CellState.Unknown)
                    {
                        bool interactable = cell.btn_click != null && cell.btn_click.interactable;
                        // SetCellState(Cell_ExamItemUI _cell, CellState _state, bool _isStart = false, bool _isForce = false)
                        miSetCellState.Invoke(examView, new object[] { cell, CellState.Unknown, interactable, true });
                        if (ModState.ExamBoardXRay)
                        {
                            ApplyExamCellXRayOverlay(examView, cell, isExam2);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ModSelfCheck.ReportException("RepaintExamCells", ex);
            }
        }

        private static void ApplyExamCellXRayOverlay(object examView, Cell_ExamItemUI cell, bool isExam2)
        {
            if (!ModState.ExamBoardXRay || examView == null || cell == null) return;
            if (!(cell.data is ExamData ed) || ed.state != CellState.Unknown) return;

            try
            {
                ExamBrickCfg cfg = null;
                if (Cfg.ExamBrickCfgMap != null && Cfg.ExamBrickCfgMap.TryGetValue(ed.id, out cfg))
                {
                    if (cell.icon_bg != null && !string.IsNullOrEmpty(cfg.icon))
                        cell.icon_bg.SetAtlasUrl(cfg.icon);
                }
                if (cell.img_unknown != null)
                    cell.img_unknown.gameObject.SetActive(false);

                if (cell.txt_name == null) return;

                int addScore = 0;
                int eqRank = 0;
                int healthRank = 0;
                FieldInfo fiAdd = isExam2 ? FiExam2AddScore : FiExam1AddScore;
                FieldInfo fiEq = isExam2 ? FiExam2EqRank : FiExam1EqRank;
                FieldInfo fiHp = isExam2 ? FiExam2HealthRank : FiExam1HealthRank;
                if (fiAdd != null) addScore = (int)fiAdd.GetValue(examView);
                if (fiEq != null) eqRank = (int)fiEq.GetValue(examView);
                if (fiHp != null) healthRank = (int)fiHp.GetValue(examView);

                string label = null;
                if (ed.type == 1)
                {
                    // 送分题(1)不吃深思熟虑加成，基础题(2/3/4)翻开时会叠加 addScore（只显示不改写 ed.score 避免重复叠加）
                    int displayScore = ed.id == 1 ? ed.score : (ed.score + addScore);
                    label = displayScore.ToString();
                }
                else if (ed.id == 5 || ed.id == 7)
                {
                    // 选择题(+10) / 深思熟虑(+1)
                    label = $"+{ed.score}";
                }
                else if (ed.id == 10)
                {
                    // 揣摩题意：情商等级 × value[0]
                    label = (ed.score * eqRank).ToString();
                }
                else if (ed.id == 11)
                {
                    // 集中精神：体魄等级 × value[0]
                    label = (ed.score * healthRank).ToString();
                }
                else if (ed.id == 12)
                {
                    // 压轴题：包围得分 15
                    label = ed.score.ToString();
                }
                else if (ed.id == 13 && cfg != null && cfg.value != null && cfg.value.Count >= 2)
                {
                    // 头脑风暴：随机区间 -5~20
                    label = $"{cfg.value[0]}~{cfg.value[1]}";
                }

                if (!string.IsNullOrEmpty(label))
                {
                    bool interactable = cell.btn_click != null && cell.btn_click.interactable;
                    cell.txt_name.text = label;
                    cell.txt_name.gameObject.SetActive(true);
                    cell.txt_name.SetAlpha(interactable ? 1f : 0.85f);
                }
                else
                {
                    cell.txt_name.gameObject.SetActive(false);
                }
            }
            catch { }
        }

        public static void ModifyActiveExamSteps(int delta)
        {
            try
            {
                ExamMiniGameView v1 = UIMgr.GetOpeningView<ExamMiniGameView>();
                if (v1 != null && v1.gameObject != null && v1.gameObject.activeInHierarchy)
                {
                    int cur = (int)FiExam1Step.GetValue(v1);
                    int next = Mathf.Max(0, cur + delta);
                    FiExam1Step.SetValue(v1, next);
                    if (v1.txt_step != null) v1.txt_step.text = next.ToString();
                    ModState.SetStatus($"考场剩余步数 {(delta >= 0 ? "+" : "")}{delta} → {next}", source: "考场");
                    return;
                }

                Exam2MiniGameView v2 = UIMgr.GetOpeningView<Exam2MiniGameView>();
                if (v2 != null && v2.gameObject != null && v2.gameObject.activeInHierarchy)
                {
                    int cur = (int)FiExam2Step.GetValue(v2);
                    int next = Mathf.Max(0, cur + delta);
                    FiExam2Step.SetValue(v2, next);
                    if (v2.txt_step != null) v2.txt_step.text = next.ToString();
                    ModState.SetStatus($"考场(二代)剩余步数 {(delta >= 0 ? "+" : "")}{delta} → {next}", source: "考场");
                    return;
                }

                ModState.SetStatus("当前未处于考场棋盘界面", isError: true, source: "考场");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("修改考场步数失败: " + ex.Message, isError: true, source: "考场");
            }
        }

        public static void ModifyActiveExamScore(float delta)
        {
            try
            {
                ExamMiniGameView v1 = UIMgr.GetOpeningView<ExamMiniGameView>();
                if (v1 != null && v1.gameObject != null && v1.gameObject.activeInHierarchy)
                {
                    float cur = (float)FiExam1Score.GetValue(v1);
                    float next = Mathf.Max(0f, cur + delta);
                    FiExam1Score.SetValue(v1, next);
                    if (v1.txt_score != null) v1.txt_score.text = Mathf.RoundToInt(next).ToString();
                    ModState.SetStatus($"考场当前分数 {(delta >= 0 ? "+" : "")}{delta:F0} → {next:F0}", source: "考场");
                    return;
                }

                Exam2MiniGameView v2 = UIMgr.GetOpeningView<Exam2MiniGameView>();
                if (v2 != null && v2.gameObject != null && v2.gameObject.activeInHierarchy)
                {
                    float cur = (float)FiExam2Score.GetValue(v2);
                    float next = Mathf.Max(0f, cur + delta);
                    FiExam2Score.SetValue(v2, next);
                    if (v2.txt_score != null) v2.txt_score.text = Mathf.RoundToInt(next).ToString();
                    ModState.SetStatus($"考场(二代)当前分数 {(delta >= 0 ? "+" : "")}{delta:F0} → {next:F0}", source: "考场");
                    return;
                }

                ModState.SetStatus("当前未处于考场棋盘界面", isError: true, source: "考场");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("修改考场分数失败: " + ex.Message, isError: true, source: "考场");
            }
        }

        // =====================================================================
        // 2. 属性乘区与每回合加成全来源透视 (#11)
        // =====================================================================

        public static List<IncreaserEntryInfo> QueryRoleIncreasers(int filterAttrId, int filterIncTypeInt = -1)
        {
            List<IncreaserEntryInfo> result = new List<IncreaserEntryInfo>();
            Role role = GameActions.GetMainRole();
            if (role == null || role.IncCtrl == null) return result;

            try
            {
                if (!(FiIncCtrlDict?.GetValue(role.IncCtrl) is Dictionary<RoleIncType, BaseIncreaserModel> ctrlDict))
                    return result;

                foreach (KeyValuePair<RoleIncType, BaseIncreaserModel> outer in ctrlDict)
                {
                    if (filterIncTypeInt >= 0 && (int)outer.Key != filterIncTypeInt)
                        continue;
                    if (outer.Value == null) continue;

                    if (!(FiIncModelDict?.GetValue(outer.Value) is Dictionary<int, BaseIncreaser> modelDict))
                        continue;

                    foreach (KeyValuePair<int, BaseIncreaser> inner in modelDict)
                    {
                        if (filterAttrId >= 0 && inner.Key != filterAttrId)
                            continue;

                        BaseIncreaser node = inner.Value;
                        int safety = 0;
                        while (node != null && ++safety < 512)
                        {
                            float selfVal = 0f;
                            string text = "";
                            try { selfVal = node.GetSelfValue(); } catch { }
                            try { text = GameActions.StripRichText(node.OnToString(1f, ToStringMode.Default_Tag_Value, 0)); } catch { }
                            string tagClean = string.IsNullOrEmpty(node.tag) ? "(无来源标签)" : GameActions.StripRichText(node.tag);

                            result.Add(new IncreaserEntryInfo
                            {
                                IncType = outer.Key,
                                TargetId = inner.Key,
                                Uid = node.uid,
                                Tag = tagClean,
                                SelfValue = selfVal,
                                DisplayText = string.IsNullOrEmpty(text) ? $"{tagClean}: {selfVal:0.###}" : text,
                                TypeName = node.GetType().Name
                            });
                            node = node.parent;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ModState.Log?.LogWarning("[IncCtrl查询] 异常: " + ex.Message);
            }
            return result;
        }

        public static bool RemoveIncreaserByUid(ulong uid)
        {
            Role role = GameActions.GetMainRole();
            if (role == null || role.IncCtrl == null) return false;
            try
            {
                bool ok = role.IncCtrl.Remove(uid);
                ModState.SetStatus(ok ? $"已成功卸载 Buff/增长器 (uid={uid})" : $"未找到或无法卸载 uid={uid}", isError: !ok, source: "乘区");
                return ok;
            }
            catch (Exception ex)
            {
                ModState.SetStatus("卸载增长器失败: " + ex.Message, isError: true, source: "乘区");
                return false;
            }
        }

        // =====================================================================
        // 2.5 主角状态 / Buff CRUD 闭环 (v2.2.0)
        // =====================================================================

        public static void RefreshRoleStateDuration(int stateId, int duration)
        {
            Role role = GameActions.GetMainRole();
            if (role == null || role.States == null) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                StateData sd = role.States.Find(s => s != null && s.id == stateId);
                if (sd == null)
                {
                    ModState.SetStatus($"主角当前未挂载状态 [{stateId}]", isError: true, source: "状态");
                    return;
                }
                int targetDur = duration;
                if (targetDur == 0)
                {
                    int cfgDur = (Cfg.PersonStateCfgMap != null && Cfg.PersonStateCfgMap.TryGetValue(stateId, out PersonStateCfg sc)) ? sc.duration : 0;
                    targetDur = cfgDur == 0 ? -1 : cfgDur;
                }
                sd.restRound = targetDur;
                EventMgr.Send(203);
                string name = (Cfg.PersonStateCfgMap != null && Cfg.PersonStateCfgMap.TryGetValue(stateId, out PersonStateCfg sc2)) ? sc2.name : $"#{stateId}";
                string durLabel = targetDur < 0 ? "永久" : $"{targetDur}回合";
                ModState.SetStatus($"已刷新主角状态 [{stateId}] {name} 剩余回合 → {durLabel}", source: "状态");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("刷新状态回合失败: " + ex.Message, isError: true, source: "状态");
            }
        }

        public static void ClearAllRoleStates()
        {
            Role role = GameActions.GetMainRole();
            if (role == null || role.States == null) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            ModState.SuppressBatchHintPopups = true;
            try
            {
                List<int> ids = new List<int>();
                for (int i = 0; i < role.States.Count; i++)
                {
                    if (role.States[i] != null) ids.Add(role.States[i].id);
                }
                if (ids.Count == 0)
                {
                    ModState.SetStatus("主角当前无生效状态", source: "状态");
                    return;
                }
                for (int i = 0; i < ids.Count; i++)
                {
                    role.DelState(ids[i]);
                }
                EventMgr.Send(203);
                ModState.SetStatus($"已一键清空主角全部 {ids.Count} 项生效状态并卸载对应 Buff", source: "状态");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("清空主角状态失败: " + ex.Message, isError: true, source: "状态");
            }
            finally
            {
                ModState.SuppressBatchHintPopups = false;
            }
        }

        // =====================================================================
        // 3. 兴趣技能与专长（校园之星）管理 (#6) — 严格过滤合法兴趣并遵守槽位上限
        // =====================================================================

        private static bool HasAchievementGroup(int skillId)
        {
            if (Cfg.AchievementCfgMap == null) return false;
            foreach (var kv in Cfg.AchievementCfgMap)
            {
                if (kv.Value != null && kv.Value.group == skillId)
                    return true;
            }
            return false;
        }

        private static bool IsValidPlayerSkill(SkillCfg sc)
        {
            // 仅保留拥有合法专长树与中文描述的 5 项标准兴趣技能（体能1/篮球2/羽毛球3/武术4/钓鱼5），
            // 严格排除手工(8/action=2007)与创作(10/action=2008)等无专长树且未开 Func 63/64 时会导致日记/手工界面空指针乱码卡死的内部入口
            return sc != null
                && !string.IsNullOrEmpty(sc.name)
                && !string.IsNullOrEmpty(sc.desc)
                && HasAchievementGroup(sc.id);
        }

        private static int CleanupInvalidHobbySkills(SkillData sd)
        {
            if (sd == null || sd.skills == null) return 0;
            int removed = 0;
            ActionData ad = Singleton<RoleMgr>.Ins.GetActionData();

            for (int i = sd.skills.Count - 1; i >= 0; i--)
            {
                int sid = sd.skills[i];
                bool invalid = false;
                if (Cfg.SkillCfgMap == null || !Cfg.SkillCfgMap.TryGetValue(sid, out SkillCfg sc))
                {
                    invalid = true;
                }
                else if (sid == 8 && !Singleton<FuncMgr>.Ins.IsFuncOpened(63))
                {
                    invalid = true;
                    RemoveActionIdSafely(ad, sc.action);
                }
                else if (sid == 10 && !Singleton<FuncMgr>.Ins.IsFuncOpened(64))
                {
                    invalid = true;
                    RemoveActionIdSafely(ad, sc.action);
                }
                else if (!IsValidPlayerSkill(sc) && sid != 8 && sid != 10)
                {
                    invalid = true;
                }

                if (invalid)
                {
                    sd.skills.RemoveAt(i);
                    removed++;
                }
            }
            return removed;
        }

        private static void RemoveActionIdSafely(ActionData ad, int actionId)
        {
            if (ad == null || actionId <= 0) return;
            try
            {
                ad.hasAddActionIds?.Remove(actionId);
                if (ad.actionDict != null)
                {
                    foreach (var kv in ad.actionDict)
                    {
                        kv.Value?.RemoveAll(a => a != null && a.id == actionId);
                    }
                }
            }
            catch { }
        }

        public static void UnlockAllHobbySkills()
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            ModState.SuppressBatchHintPopups = true;
            try
            {
                SkillData sd = Singleton<RoleMgr>.Ins.GetSkillData();
                int cleaned = CleanupInvalidHobbySkills(sd);

                List<int> validSkillIds = new List<int>();
                if (Cfg.SkillCfgMap != null)
                {
                    foreach (var kv in Cfg.SkillCfgMap)
                    {
                        if (IsValidPlayerSkill(kv.Value))
                            validSkillIds.Add(kv.Key);
                    }
                    validSkillIds.Sort();
                }

                // 严格遵守单局兴趣槽位上限（同时不超过合法玩家技能总数，严禁突破 UI 槽位上限）
                int maxCap = Mathf.Clamp(Singleton<RoleMgr>.Ins.GetMaxHobbyCnt(), 1, Math.Max(1, validSkillIds.Count));
                int currentValid = 0;
                for (int i = 0; i < validSkillIds.Count; i++)
                {
                    if (sd.HasSkill(validSkillIds[i])) currentValid++;
                }

                int added = 0;
                int skippedByCap = 0;
                for (int i = 0; i < validSkillIds.Count; i++)
                {
                    int sid = validSkillIds[i];
                    if (sd.HasSkill(sid)) continue;
                    if (currentValid >= maxCap)
                    {
                        skippedByCap++;
                        continue;
                    }
                    Singleton<RoleMgr>.Ins.AddNewHobby(sid);
                    currentValid++;
                    added++;
                }

                EventMgr.Send(105);
                string cleanTip = cleaned > 0 ? $"（已自动清理 {cleaned} 项未就绪内部入口）" : "";
                if (skippedByCap > 0)
                    ModState.SetStatus($"已按当前槽位上限({maxCap}槽)安全解锁 {added} 项合法兴趣技能{cleanTip}；另有 {skippedByCap} 项需先点【兴趣槽位上限 +1】后再解锁", source: "兴趣");
                else
                    ModState.SetStatus($"已安全解锁全部 {validSkillIds.Count} 项合法兴趣技能（本次新增 {added} 项）{cleanTip}", source: "兴趣");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("解锁兴趣技能失败: " + ex.Message, isError: true, source: "兴趣");
            }
            finally
            {
                ModState.SuppressBatchHintPopups = false;
            }
        }

        public static void MaxAllLearnedSkills()
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            ModState.SuppressBatchHintPopups = true;
            try
            {
                SkillData sd = Singleton<RoleMgr>.Ins.GetSkillData();
                CleanupInvalidHobbySkills(sd);
                if (sd.skills == null || sd.skills.Count == 0)
                {
                    ModState.SetStatus("尚未学会任何合法兴趣技能，请先点【一键解锁全部兴趣技能】", isError: true, source: "兴趣");
                    return;
                }
                int cnt = 0;
                for (int i = 0; i < sd.skills.Count; i++)
                {
                    int sid = sd.skills[i];
                    if (Cfg.SkillCfgMap == null || !Cfg.SkillCfgMap.TryGetValue(sid, out SkillCfg sc) || !IsValidPlayerSkill(sc))
                        continue;
                    // 循环注入经验直至满级
                    for (int step = 0; step < 12; step++)
                    {
                        if (!sd.AddExp(sid, 5000f)) break;
                    }
                    cnt++;
                }
                EventMgr.Send(105);
                ModState.SetStatus($"已将全部 {cnt} 项已学合法兴趣技能经验与等级拉满", source: "兴趣");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("拉满兴趣等级失败: " + ex.Message, isError: true, source: "兴趣");
            }
            finally
            {
                ModState.SuppressBatchHintPopups = false;
            }
        }

        public static void IncreaseHobbySlotCap(int addSlots = 5)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                RoleModel rm = FiRoleMgrModel?.GetValue(Singleton<RoleMgr>.Ins) as RoleModel;
                if (rm == null)
                {
                    ModState.SetStatus("无法读取 RoleModel 兴趣槽位上限", isError: true, source: "兴趣");
                    return;
                }
                // 最高安全封顶为 5（对应 5 项合法兴趣技能），防止超槽位引发 UI 溢出
                rm.maxHobbyCnt = Mathf.Clamp(rm.maxHobbyCnt + addSlots, 1, 5);
                EventMgr.Send(105);
                ModState.SetStatus($"兴趣槽位上限已调整为 {rm.maxHobbyCnt} 槽（最高安全上限 5 槽）", source: "兴趣");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("提升兴趣槽位上限失败: " + ex.Message, isError: true, source: "兴趣");
            }
        }

        public static void ActivateAllZhuangchangSilently()
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            ModState.SuppressBatchHintPopups = true;
            try
            {
                SkillData sd = Singleton<RoleMgr>.Ins.GetSkillData();
                AchievementData ach = Singleton<RoleMgr>.Ins.GetAchievementData();
                int activated = 0;
                if (Cfg.AchievementCfgMap != null)
                {
                    // 仅按等级升序点亮「当前已拥有合法兴趣技能」对应的专长节点，防止越界污染未解锁分支
                    List<AchievementCfg> ordered = new List<AchievementCfg>();
                    foreach (var kv in Cfg.AchievementCfgMap)
                    {
                        AchievementCfg ac = kv.Value;
                        if (ac != null && sd != null && sd.HasSkill(ac.group))
                            ordered.Add(ac);
                    }
                    ordered.Sort((a, b) => a.group != b.group ? a.group.CompareTo(b.group) : a.lv.CompareTo(b.lv));

                    for (int i = 0; i < ordered.Count; i++)
                    {
                        AchievementCfg ac = ordered[i];
                        bool already = ach.achievements != null && ach.achievements.TryGetValue(ac.id, out AchievementSubData sub) && sub != null && sub.finish;
                        if (!already)
                        {
                            ach.restUpgradeCnt = Math.Max(ach.restUpgradeCnt, 1);
                            ach.SetCurAchievement(ac.id, _isLevelUp: true);
                            activated++;
                        }
                    }
                }
                EventMgr.Send(2201);
                ModState.SetStatus($"已静默点亮当前已学兴趣对应的全部专长（本次新增 {activated} 项）", source: "专长");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("点亮全部专长失败: " + ex.Message, isError: true, source: "专长");
            }
            finally
            {
                ModState.SuppressBatchHintPopups = false;
            }
        }

        public static void AddAchievementUpgradePoints(int delta = 10)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            AchievementData ach = Singleton<RoleMgr>.Ins.GetAchievementData();
            ach.restUpgradeCnt += delta;
            ach.restUpgradeOptionCnt += delta;
            EventMgr.Send(2201);
            ModState.SetStatus($"专长升级点 +{delta}（当前剩余升级点 {ach.restUpgradeCnt}）", source: "专长");
        }

        public static List<SkillCfg> GetValidPlayerSkills()
        {
            List<SkillCfg> list = new List<SkillCfg>();
            if (Cfg.SkillCfgMap == null) return list;
            foreach (var kv in Cfg.SkillCfgMap)
            {
                if (IsValidPlayerSkill(kv.Value))
                    list.Add(kv.Value);
            }
            list.Sort((a, b) => a.id.CompareTo(b.id));
            return list;
        }

        public static void AddSingleHobbySkill(int skillId)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            ModState.SuppressBatchHintPopups = true;
            try
            {
                if (Cfg.SkillCfgMap == null || !Cfg.SkillCfgMap.TryGetValue(skillId, out SkillCfg sc) || !IsValidPlayerSkill(sc))
                {
                    ModState.SetStatus($"技能 [{skillId}] 非标准合法兴趣技能，已拦截以防界面异常", isError: true, source: "兴趣");
                    return;
                }
                SkillData sd = Singleton<RoleMgr>.Ins.GetSkillData();
                CleanupInvalidHobbySkills(sd);
                if (sd.HasSkill(skillId))
                {
                    ModState.SetStatus($"已学会兴趣技能 [{skillId}] {sc.name}", source: "兴趣");
                    return;
                }
                int maxCap = Mathf.Clamp(Singleton<RoleMgr>.Ins.GetMaxHobbyCnt(), 1, 5);
                if (sd.GetSkillCnt() >= maxCap)
                {
                    ModState.SetStatus($"兴趣槽位已满 ({sd.GetSkillCnt()}/{maxCap})，请先点【槽位+1】或遗忘一项兴趣", isError: true, source: "兴趣");
                    return;
                }
                Singleton<RoleMgr>.Ins.AddNewHobby(skillId);
                EventMgr.Send(105);
                ModState.SetStatus($"已学习兴趣技能 [{skillId}] {sc.name}", source: "兴趣");
            }
            catch (Exception ex)
            {
                ModState.SetStatus($"学习兴趣技能 [{skillId}] 失败: " + ex.Message, isError: true, source: "兴趣");
            }
            finally
            {
                ModState.SuppressBatchHintPopups = false;
            }
        }

        public static void LevelUpSingleSkillByOne(int skillId)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            ModState.SuppressBatchHintPopups = true;
            try
            {
                SkillData sd = Singleton<RoleMgr>.Ins.GetSkillData();
                if (!sd.HasSkill(skillId))
                {
                    ModState.SetStatus($"尚未学会技能 [{skillId}]", isError: true, source: "兴趣");
                    return;
                }
                SkillExpData expData = sd.GetSkillExp(skillId);
                int nextLv = expData.level + 1;
                if (Cfg.SkillLevelCfgMap == null || !Cfg.SkillLevelCfgMap.ContainsKey(nextLv))
                {
                    ModState.SetStatus($"兴趣 [{skillId}] 当前已满级 (Lv.{expData.level})", source: "兴趣");
                    return;
                }
                Role role = GameActions.GetMainRole();
                float mul = 0f;
                if (role != null && role.IncCtrl != null)
                {
                    mul = role.IncCtrl.GetValue(RoleIncType.SkillExpMul, skillId) + role.IncCtrl.GetValue(RoleIncType.SkillExpMul, 0);
                }
                float needRaw = Mathf.Max(1f, (expData.GetNextExp() - expData.exp) / Mathf.Max(0.1f, 1f + mul) + 0.5f);
                sd.AddExp(skillId, needRaw);
                EventMgr.Send(105);
                string sname = (Cfg.SkillCfgMap != null && Cfg.SkillCfgMap.TryGetValue(skillId, out SkillCfg sc)) ? sc.name : $"#{skillId}";
                ModState.SetStatus($"兴趣 [{skillId}] {sname} 升级 → Lv.{expData.level}", source: "兴趣");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("兴趣升级失败: " + ex.Message, isError: true, source: "兴趣");
            }
            finally
            {
                ModState.SuppressBatchHintPopups = false;
            }
        }

        public static void MaxSingleLearnedSkill(int skillId)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            ModState.SuppressBatchHintPopups = true;
            try
            {
                SkillData sd = Singleton<RoleMgr>.Ins.GetSkillData();
                if (!sd.HasSkill(skillId))
                {
                    ModState.SetStatus($"尚未学会技能 [{skillId}]", isError: true, source: "兴趣");
                    return;
                }
                for (int step = 0; step < 12; step++)
                {
                    if (!sd.AddExp(skillId, 5000f)) break;
                }
                EventMgr.Send(105);
                string sname = (Cfg.SkillCfgMap != null && Cfg.SkillCfgMap.TryGetValue(skillId, out SkillCfg sc)) ? sc.name : $"#{skillId}";
                ModState.SetStatus($"已将兴趣 [{skillId}] {sname} 拉满至 Lv.{sd.GetSkillLvl(skillId)}", source: "兴趣");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("拉满单项兴趣失败: " + ex.Message, isError: true, source: "兴趣");
            }
            finally
            {
                ModState.SuppressBatchHintPopups = false;
            }
        }

        public static void ForgetHobbySkill(int skillId)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            ModState.SuppressBatchHintPopups = true;
            try
            {
                SkillData sd = Singleton<RoleMgr>.Ins.GetSkillData();
                if (!sd.HasSkill(skillId))
                {
                    ModState.SetStatus($"当前未学会兴趣 [{skillId}]", isError: true, source: "兴趣");
                    return;
                }
                sd.skills?.Remove(skillId);
                sd.exps?.Remove(skillId);
                if (sd.GetPracticeSkill() == skillId)
                    sd.SetPracticeSkill(0);

                if (Cfg.SkillCfgMap != null && Cfg.SkillCfgMap.TryGetValue(skillId, out SkillCfg sc) && sc.action > 0)
                    RemoveActionIdSafely(Singleton<RoleMgr>.Ins.GetActionData(), sc.action);

                // 同步反激活属于该兴趣组的专长节点并卸载对应增益
                int removedAchs = 0;
                AchievementData ach = Singleton<RoleMgr>.Ins.GetAchievementData();
                if (ach != null && ach.achievements != null && Cfg.AchievementCfgMap != null)
                {
                    List<int> toRemove = new List<int>();
                    foreach (var kv in ach.achievements)
                    {
                        if (kv.Value != null && kv.Value.finish && Cfg.AchievementCfgMap.TryGetValue(kv.Key, out AchievementCfg ac) && ac.group == skillId)
                            toRemove.Add(kv.Key);
                    }
                    for (int i = 0; i < toRemove.Count; i++)
                    {
                        if (DeactivateSingleAchievementInternal(toRemove[i]))
                            removedAchs++;
                    }
                }

                EventMgr.Send(105);
                EventMgr.Send(2201);
                string sname = (Cfg.SkillCfgMap != null && Cfg.SkillCfgMap.TryGetValue(skillId, out SkillCfg sc2)) ? sc2.name : $"#{skillId}";
                ModState.SetStatus($"已遗忘兴趣技能 [{skillId}] {sname}（同步卸载关联专长 {removedAchs} 项）", source: "兴趣");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("遗忘兴趣技能失败: " + ex.Message, isError: true, source: "兴趣");
            }
            finally
            {
                ModState.SuppressBatchHintPopups = false;
            }
        }

        private static bool DeactivateSingleAchievementInternal(int achId)
        {
            AchievementData ach = Singleton<RoleMgr>.Ins.GetAchievementData();
            if (ach == null || ach.achievements == null) return false;
            if (!ach.achievements.TryGetValue(achId, out AchievementSubData sub) || sub == null || !sub.finish)
                return false;

            sub.finish = false;
            if (FiAchUnlockCnt != null)
            {
                int oldCnt = (int)FiAchUnlockCnt.GetValue(ach);
                FiAchUnlockCnt.SetValue(ach, Math.Max(0, oldCnt - 1));
            }

            // 按 AchievementData.SetCurAchievement 源码 Tag 规则卸载关联乘区/增益
            if (Cfg.AchievementCfgMap != null && Cfg.AchievementCfgMap.TryGetValue(achId, out AchievementCfg ac) && ac != null)
            {
                string funcPrefix = (Cfg.FuncCfgMap != null && Cfg.FuncCfgMap.TryGetValue(8, out FuncCfg fc)) ? fc.name : "";
                string expectedTag = funcPrefix + ac.name;
                Role role = GameActions.GetMainRole();
                if (role != null && role.IncCtrl != null && !string.IsNullOrEmpty(expectedTag))
                {
                    List<IncreaserEntryInfo> allIncs = QueryRoleIncreasers(-1, -1);
                    for (int i = 0; i < allIncs.Count; i++)
                    {
                        if (string.Equals(allIncs[i].Tag, expectedTag, StringComparison.Ordinal))
                        {
                            role.IncCtrl.Remove(allIncs[i].Uid);
                        }
                    }
                }
            }
            return true;
        }

        public static void DeactivateSingleAchievement(int achId)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                bool ok = DeactivateSingleAchievementInternal(achId);
                EventMgr.Send(2201);
                string name = (Cfg.AchievementCfgMap != null && Cfg.AchievementCfgMap.TryGetValue(achId, out AchievementCfg ac)) ? ac.name : $"#{achId}";
                ModState.SetStatus(ok ? $"已取消激活专长/称号 [{achId}] {name} 并卸载其增益" : $"专长 [{achId}] {name} 当前未处于激活状态", isError: !ok, source: "专长");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("取消激活专长失败: " + ex.Message, isError: true, source: "专长");
            }
        }

        public static void ActivateSingleAchievement(int achId)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            ModState.SuppressBatchHintPopups = true;
            try
            {
                AchievementData ach = Singleton<RoleMgr>.Ins.GetAchievementData();
                ach.restUpgradeCnt = Math.Max(ach.restUpgradeCnt, 1);
                ach.SetCurAchievement(achId, _isLevelUp: true);
                EventMgr.Send(2201);
                string name = (Cfg.AchievementCfgMap != null && Cfg.AchievementCfgMap.TryGetValue(achId, out AchievementCfg ac)) ? ac.name : $"#{achId}";
                ModState.SetStatus($"已激活专长/称号 [{achId}] {name}", source: "专长");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("激活专长失败: " + ex.Message, isError: true, source: "专长");
            }
            finally
            {
                ModState.SuppressBatchHintPopups = false;
            }
        }

        // =====================================================================
        // 4. 城市地图 NPC 雷达与手机热线补全 (#9)
        // =====================================================================

        public static Dictionary<int, List<int>> ScanNpcLocationsByMap()
        {
            Dictionary<int, List<int>> grouped = new Dictionary<int, List<int>>();
            if (!GameActions.IsInGame()) return grouped;

            try
            {
                MapData mapData = Singleton<FuncMgr>.Ins.GetMapData();
                if (mapData == null || Cfg.PersonCfgMap == null) return grouped;

                foreach (var kv in Cfg.PersonCfgMap)
                {
                    if (kv.Key == 0) continue;
                    int mapId = mapData.GetMapByNpc(kv.Key);
                    if (mapId <= 0) continue;
                    if (!grouped.TryGetValue(mapId, out List<int> list))
                    {
                        list = new List<int>();
                        grouped[mapId] = list;
                    }
                    list.Add(kv.Key);
                }
                foreach (var kv in grouped)
                    kv.Value.Sort();
            }
            catch { }
            return grouped;
        }

        public static string GetMapName(int mapId)
        {
            if (Cfg.MapCfgMap != null && Cfg.MapCfgMap.TryGetValue(mapId, out MapCfg mc))
                return !string.IsNullOrEmpty(mc.name) ? mc.name : (!string.IsNullOrEmpty(mc.shortName) ? mc.shortName : $"地图#{mapId}");
            return $"地图#{mapId}";
        }

        public static string FormatMapLabel(int mapId)
        {
            return $"{GetMapName(mapId)}【{mapId}】";
        }

        public static List<MapCfg> GetAllValidMaps()
        {
            List<MapCfg> list = new List<MapCfg>();
            if (Cfg.MapCfgMap == null) return list;
            foreach (var kv in Cfg.MapCfgMap)
            {
                MapCfg mc = kv.Value;
                if (mc != null && mc.id > 0 && (!string.IsNullOrEmpty(mc.name) || !string.IsNullOrEmpty(mc.shortName)))
                    list.Add(mc);
            }
            list.Sort((a, b) => a.id.CompareTo(b.id));
            return list;
        }

        /// <summary>
        /// 多维度检索角色专属事件（排除 type=50 通用与 type=131 推理社字段撞号）：
        /// 1. EvtCfg.npc == npcId（含 70/71 热线事件）
        /// 2. EvtCfg.condition 中关系/恋爱/角色专属条件引用该 npcId
        /// 3. EvtCfg.effect 或关联 OptionCfg.effect/effect2 中好感/关系/专属效果指向该 npcId
        /// </summary>
        public static List<NpcRelatedEventEntry> FindNpcRelatedEvents(int npcId)
        {
            List<NpcRelatedEventEntry> list = new List<NpcRelatedEventEntry>();
            if (Cfg.EvtCfgMap == null || npcId <= 0) return list;

            foreach (var kv in Cfg.EvtCfgMap)
            {
                EvtCfg ec = kv.Value;
                if (ec == null || ec.type == 50 || ec.type == 131) continue;

                bool isHotline = ec.type == 70 || ec.type == 71;
                string source = null;

                if (ec.npc == npcId)
                {
                    source = isHotline ? "热线" : "直属";
                }
                else if (ConditionReferencesNpc(ec.condition, npcId))
                {
                    source = "条件关联";
                }
                else if (EffectListReferencesNpc(ec.effect, npcId))
                {
                    source = "效果关联";
                }
                else if (OptionsReferenceNpc(ec.options, npcId))
                {
                    source = "选项关联";
                }

                if (source != null)
                {
                    list.Add(new NpcRelatedEventEntry
                    {
                        Cfg = ec,
                        MatchSource = source,
                        IsHotline = isHotline
                    });
                }
            }
            list.Sort((a, b) => a.Cfg.id.CompareTo(b.Cfg.id));
            return list;
        }

        private static bool ConditionReferencesNpc(List<List<double>> conds, int npcId)
        {
            if (conds == null || conds.Count == 0) return false;
            for (int i = 0; i < conds.Count; i++)
            {
                List<double> c = conds[i];
                if (c == null || c.Count < 2) continue;
                int mainType = (int)c[0];
                int subType = (int)c[1];

                // 严格白名单（逐条核对 ConditionerRelation.cs）：
                // 仅 subType 0(关系类型)/1(好感>=)/-1(好感<)/22(结识判断)/101(角色在指定地图) 时 c[2] 为 npcId；
                // 严格排除 subType 5(某关系人数>=cnt)、50(异性关系人数)、10/40/310 等非 npcId 子类型，杜绝 [2]表哥 误匹配「两个朋友」
                if (mainType == 7 && c.Count >= 3)
                {
                    if ((subType == 0 || subType == 1 || subType == -1 || subType == 22 || subType == 101) &&
                        (int)c[2] == npcId)
                        return true;
                }
                // 52 = ConditionerLove2（仅 subType==2 时 c[3] 为恋人 npcId）
                else if (mainType == 52 && subType == 2 && c.Count >= 4 && (int)c[3] == npcId)
                {
                    return true;
                }
                // 22 = ConditionerNpc（subType 即为 101/104/203 npcId）
                else if (mainType == 22 && subType == npcId)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool EffectListReferencesNpc(List<List<float>> effects, int npcId)
        {
            if (effects == null || effects.Count == 0) return false;
            for (int i = 0; i < effects.Count; i++)
            {
                List<float> e = effects[i];
                if (e == null || e.Count < 3) continue;
                int mainType = (int)e[0];
                int subType = (int)e[1];

                // 严格白名单（逐条核对 EffectorChangeRelation.cs）：
                // 仅明确以 npcId 作为目标参数位的子类型才比对（同时忽略 -100 等群体通配符）
                if (mainType == 20)
                {
                    if ((subType == 1 || subType == 2 || subType == 3 || subType == 10 || subType == 11 ||
                         subType == 22 || subType == 60 || subType == 63 || subType == 64) &&
                        (int)e[2] == npcId)
                        return true;
                    if (subType == 101 && e.Count >= 4 && (int)e[2] != 1 && (int)e[3] == npcId)
                        return true;
                }
                // 22 = EffectorNpc（subType 6/7/8 时 e[2] 为 npcId；subType 999 时 e[3] 为 npcId）
                if (mainType == 22)
                {
                    if ((subType == 6 || subType == 7 || subType == 8) && (int)e[2] == npcId)
                        return true;
                    if (subType == 999 && e.Count >= 4 && (int)e[3] == npcId)
                        return true;
                }
            }
            return false;
        }

        private static bool OptionsReferenceNpc(List<int> optionIds, int npcId)
        {
            if (optionIds == null || optionIds.Count == 0 || Cfg.OptionCfgMap == null) return false;
            for (int i = 0; i < optionIds.Count; i++)
            {
                if (!Cfg.OptionCfgMap.TryGetValue(optionIds[i], out OptionCfg oc) || oc == null) continue;
                if (EffectListReferencesNpc(oc.effect, npcId) || EffectListReferencesNpc(oc.effect2, npcId))
                    return true;
            }
            return false;
        }

        public static void MoveNpcToMap(int npcId, int targetMapId)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                MapData mapData = Singleton<FuncMgr>.Ins.GetMapData();
                mapData.UnlockMapScene(targetMapId);
                mapData.UpdateNpcMap(npcId, targetMapId, _showEvt: false);
                EventMgr.Send(7002);
                ModState.SetStatus($"已将 {GameActions.GetNpcName(npcId)}({npcId}) 移动至 [{targetMapId}] {GetMapName(targetMapId)}", source: "地图");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("移动 NPC 失败: " + ex.Message, isError: true, source: "地图");
            }
        }

        public static void RemoveRoleFromMap(int roleId, int mapId)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                MapData mapData = Singleton<FuncMgr>.Ins?.GetMapData();
                if (mapData == null)
                {
                    ModState.SetStatus("未获取到 MapData 容器", isError: true, source: "地图");
                    return;
                }
                int curMapId = mapData.GetMapByNpc(roleId);
                int displayMapId = mapId > 0 ? mapId : curMapId;
                mapData.RemoveNpcFromMap(roleId);
                EventMgr.Send(7002);
                EventMgr.Send(7001, arg: true);
                ModState.SetStatus($"已将 [{roleId}] {GameActions.GetNpcName(roleId)} 移出「{GetMapName(displayMapId)}」", source: "地图");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("移出地图失败: " + ex.Message, isError: true, source: "地图");
            }
        }

        public static void UnlockAllMapScenes()
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                MapData mapData = Singleton<FuncMgr>.Ins.GetMapData();
                int cnt = 0;
                if (Cfg.MapCfgMap != null)
                {
                    foreach (var kv in Cfg.MapCfgMap)
                    {
                        if (!mapData.IsUnlockMapScene(kv.Key))
                        {
                            mapData.UnlockMapScene(kv.Key);
                            cnt++;
                        }
                    }
                }
                EventMgr.Send(7002);
                ModState.SetStatus($"已解锁全部城市地图场景（本次新增 {cnt} 处）", source: "地图");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("解锁全地图失败: " + ex.Message, isError: true, source: "地图");
            }
        }

        public static void UnlockAllPhoneContacts()
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                TelephoneData tel = Singleton<RoleMgr>.Ins.GetTelephoneData();
                HashSet<int> phoneNpcIds = new HashSet<int>();
                if (Cfg.EvtCfgMap != null)
                {
                    foreach (var kv in Cfg.EvtCfgMap)
                    {
                        if ((kv.Value.type == 70 || kv.Value.type == 71) && kv.Value.npc > 0)
                            phoneNpcIds.Add(kv.Value.npc);
                    }
                }
                // 同时把所有已结识角色也确保可通话
                if (Cfg.PersonCfgMap != null)
                {
                    foreach (var kv in Cfg.PersonCfgMap)
                    {
                        if (kv.Key <= 0) continue;
                        Role npc = Singleton<RoleMgr>.Ins.GetRole(kv.Key);
                        if (npc != null && npc.Relation > 0)
                            phoneNpcIds.Add(kv.Key);
                    }
                }

                int added = 0;
                foreach (int nid in phoneNpcIds)
                {
                    bool existed = tel.Phones != null && tel.Phones.ContainsKey(nid);
                    if (!existed)
                    {
                        tel.AddPhone(nid);
                        added++;
                    }
                }
                EventMgr.Send(14001);
                ModState.SetStatus($"已补全手机热线联系人（本次新增 {added} 位，当前共 {(tel.Phones != null ? tel.Phones.Count : 0)} 位）", source: "热线");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("补全手机热线失败: " + ex.Message, isError: true, source: "热线");
            }
        }

        // =====================================================================
        // 5. [初阳 DLC] 推理社大型活动 / 线索传闻 / 角色隐藏数值 (#7)
        // =====================================================================

        private static Exception UnwrapException(Exception ex)
        {
            while (ex is TargetInvocationException tie && tie.InnerException != null)
                ex = tie.InnerException;
            return ex;
        }

        private static void EnsureClubBigActivityContainerReady(ClubData club)
        {
            if (club == null) return;
            if (club.departments == null || club.departments.Length < 5)
                club.departments = new ClubDepartmentData[5];
            if (club.bigActivityStepProgress == null || club.bigActivityStepProgress.Length < 3)
                club.bigActivityStepProgress = new float[3];
            if (club.historyBigActivity == null)
                club.historyBigActivity = new List<int>();
        }

        public static void StartClubBigActivity(int activityId)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                if (Cfg.ClubActivityCfgMap == null || !Cfg.ClubActivityCfgMap.TryGetValue(activityId, out ClubActivityCfg cfg) || cfg == null)
                {
                    ModState.SetStatus($"未在 ClubActivityCfgMap 找到大型活动 #{activityId}", isError: true, source: "推理社");
                    return;
                }

                ClubData club = Singleton<RoleMgr>.Ins.GetClubData();
                if (club == null)
                {
                    ModState.SetStatus("未获取到 ClubData 容器", isError: true, source: "推理社");
                    return;
                }

                EnsureClubBigActivityContainerReady(club);
                // 复刻 ClubData.SetBigActivity 核心写入逻辑（免消耗），并清理同 ID 历史完结标记方便重复测试
                club.historyBigActivity.Remove(activityId);
                club.curBigActivity = activityId;
                club.bigActivityStepIdx = 0;
                for (int i = 0; i < club.bigActivityStepProgress.Length; i++)
                    club.bigActivityStepProgress[i] = 0f;

                EventMgr.Send(28001);
                EventMgr.Send(105);
                ModState.SetStatus($"[推理社] 已免消耗立项大型活动 [{activityId}] {cfg.name}", source: "推理社");
            }
            catch (Exception rawEx)
            {
                Exception ex = UnwrapException(rawEx);
                ModState.Log?.LogError($"[推理社][StartClubBigActivity({activityId})] {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
                ModState.SetStatus("立项大型活动失败: " + ex.Message, isError: true, source: "推理社");
            }
        }

        public static void MaxClubBigActivityProgress()
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                ClubData club = Singleton<RoleMgr>.Ins.GetClubData();
                if (club == null || club.curBigActivity <= 0)
                {
                    ModState.SetStatus("当前尚未立项任何推理社大型活动", isError: true, source: "推理社");
                    return;
                }
                EnsureClubBigActivityContainerReady(club);
                club.bigActivityStepProgress[0] = 1f;
                club.bigActivityStepProgress[1] = 1f;
                club.bigActivityStepProgress[2] = 1f;
                club.bigActivityStepIdx = 3;
                EventMgr.Send(28001);
                ModState.SetStatus($"[推理社] 大型活动 #{club.curBigActivity} 三阶段进度已全部拉满 (100% / Step=3)", source: "推理社");
            }
            catch (Exception rawEx)
            {
                Exception ex = UnwrapException(rawEx);
                ModState.Log?.LogError($"[推理社][MaxClubBigActivityProgress] {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
                ModState.SetStatus("拉满大型活动进度失败: " + ex.Message, isError: true, source: "推理社");
            }
        }

        public static void FinishClubBigActivityNow()
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                ClubData club = Singleton<RoleMgr>.Ins.GetClubData();
                if (club == null || club.curBigActivity <= 0)
                {
                    ModState.SetStatus("当前尚未立项任何推理社大型活动", isError: true, source: "推理社");
                    return;
                }

                int actId = club.curBigActivity;
                if (Cfg.ClubActivityCfgMap == null || !Cfg.ClubActivityCfgMap.TryGetValue(actId, out ClubActivityCfg cfg) || cfg == null)
                {
                    ModState.SetStatus($"未找到大型活动配置 #{actId}", isError: true, source: "推理社");
                    return;
                }

                EnsureClubBigActivityContainerReady(club);
                // 结算前自动确保三阶段进度已拉满（防止立项后直接点结算时进度为 0% 导致随机波动后 rate=0）
                bool autoMaxed = false;
                if (club.bigActivityStepIdx < 3 || club.bigActivityStepProgress[0] < 1f || club.bigActivityStepProgress[1] < 1f || club.bigActivityStepProgress[2] < 1f)
                {
                    club.bigActivityStepProgress[0] = 1f;
                    club.bigActivityStepProgress[1] = 1f;
                    club.bigActivityStepProgress[2] = 1f;
                    club.bigActivityStepIdx = 3;
                    autoMaxed = true;
                }

                bool canRunNative = Cfg.ClubDepartmentCfgMap != null
                    && Cfg.ClubDepartmentCfgMap.ContainsKey(cfg.department)
                    && cfg.effect != null
                    && cfg.effect.Count > 0;

                if (canRunNative)
                {
                    try
                    {
                        club.DoBigActivity();
                        EventMgr.Send(28001);
                        EventMgr.Send(105);
                        string autoTip = autoMaxed ? "（已自动补满三阶段进度）" : "";
                        ModState.SetStatus($"[推理社] 已立即触发大型活动 [{actId}] {cfg.name} 结算{autoTip}", source: "推理社");
                        return;
                    }
                    catch (Exception nativeRawEx)
                    {
                        Exception nativeEx = UnwrapException(nativeRawEx);
                        ModState.Log?.LogError($"[推理社][FinishClubBigActivityNow->DoBigActivity(#{actId})] {nativeEx.GetType().Name}: {nativeEx.Message}\n{nativeEx.StackTrace}");
                        // 若原生 DoBigActivity 已把 curBigActivity 置 0 说明数据已发奖仅 UI 异常，否则降级走纯数据层兜底闭环
                        if (club.curBigActivity == 0)
                        {
                            EventMgr.Send(28001);
                            EventMgr.Send(105);
                            ModState.SetStatus($"[推理社] 活动 [{actId}] {cfg.name} 数据已结算（界面弹窗异常已记录日志）", source: "推理社");
                            return;
                        }
                    }
                }

                // 纯数据层安全兜底结算闭环（当部门配置/UI上下文缺失时直接发奖并记录完结）
                float avgProg = (club.bigActivityStepProgress[0] + club.bigActivityStepProgress[1] + club.bigActivityStepProgress[2]) / 3f;
                float randDelta = UnityEngine.Random.Range(-0.2f, 0.2f);
                float deptBonus = club.GetDepartment(cfg.department) != null ? 0.1f : 0f;
                float yantaoBonus = club.GetDepartment(4) != null
                    ? Singleton<RoleMgr>.Ins.GetRole().IncCtrl.GetValue(RoleIncType.OtherAttrMul, 4005)
                    : 0f;
                float finalRate = Mathf.Clamp01(avgProg + randDelta + deptBonus + yantaoBonus);

                if (cfg.effect != null && cfg.effect.Count > 0)
                {
                    CommonEvtMgr.RunEffector(cfg.effect, null, 0, 0, cfg.name, finalRate);
                }
                if (!club.historyBigActivity.Contains(actId))
                    club.historyBigActivity.Add(actId);
                club.curBigActivity = 0;
                club.bigActivityStepIdx = 0;
                EventMgr.Send(28001);
                EventMgr.Send(105);
                ModState.SetStatus($"[推理社] 已通过纯数据层兜底完成大型活动 [{actId}] {cfg.name} 结算（完成度 {finalRate * 100f:F0}%）", source: "推理社");
            }
            catch (Exception rawEx)
            {
                Exception ex = UnwrapException(rawEx);
                ModState.Log?.LogError($"[推理社][FinishClubBigActivityNow] {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
                ModState.SetStatus("结算大型活动失败: " + ex.Message, isError: true, source: "推理社");
            }
        }

        public static void CancelClubBigActivity()
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                ClubData club = Singleton<RoleMgr>.Ins.GetClubData();
                if (club.curBigActivity <= 0)
                {
                    ModState.SetStatus("[推理社] 当前无进行中的大型活动", source: "推理社");
                    return;
                }
                int oldId = club.curBigActivity;
                club.curBigActivity = 0;
                club.bigActivityStepIdx = 0;
                if (club.bigActivityStepProgress != null)
                {
                    for (int i = 0; i < club.bigActivityStepProgress.Length; i++)
                        club.bigActivityStepProgress[i] = 0f;
                }
                EventMgr.Send(28001);
                ModState.SetStatus($"[推理社] 已取消当前大型活动 #{oldId} 并清空三阶段进度", source: "推理社");
            }
            catch (Exception rawEx)
            {
                Exception ex = UnwrapException(rawEx);
                ModState.Log?.LogError($"[推理社][CancelClubBigActivity] {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
                ModState.SetStatus("取消大型活动失败: " + ex.Message, isError: true, source: "推理社");
            }
        }

        public static void ResetClubRoundLimits()
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                ClubData club = Singleton<RoleMgr>.Ins.GetClubData();
                club.doActvityThisRound?.Clear();
                FiClubMoveFundThisRound?.SetValue(club, 0);
                EventMgr.Send(28001);
                ModState.SetStatus("[推理社] 本回合日常活动次数与经费挪用限制已重置", source: "推理社");
            }
            catch (Exception rawEx)
            {
                Exception ex = UnwrapException(rawEx);
                ModState.Log?.LogError($"[推理社][ResetClubRoundLimits] {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
                ModState.SetStatus("重置社团回合限制失败: " + ex.Message, isError: true, source: "推理社");
            }
        }

        public static void UnlockAllClueRumors()
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            ModState.SuppressBatchHintPopups = true;
            try
            {
                if (Cfg.ClueRumorCfgMap == null || Cfg.ClueRumorCfgMap.Count == 0)
                {
                    ModState.SetStatus("ClueRumorCfgMap 为空", isError: true, source: "推理社");
                    return;
                }
                int executed = 0;
                int failed = 0;
                foreach (var kv in Cfg.ClueRumorCfgMap)
                {
                    if (TriggeredClueRumorIds.Contains(kv.Key)) continue;
                    ClueRumorCfg cfg = kv.Value;
                    try
                    {
                        if (cfg != null && cfg.effect != null && cfg.effect.Count > 0)
                        {
                            CommonEvtMgr.RunEffector(cfg.effect, null, 0, 0, cfg.desc, 1f, _isInc: false);
                        }
                        TriggeredClueRumorIds.Add(kv.Key);
                        executed++;
                    }
                    catch (Exception itemRawEx)
                    {
                        Exception itemEx = UnwrapException(itemRawEx);
                        failed++;
                        ModState.Log?.LogError($"[推理社][UnlockAllClueRumors(#{kv.Key})] {itemEx.GetType().Name}: {itemEx.Message}\n{itemEx.StackTrace}");
                    }
                }
                string failTip = failed > 0 ? $"，另有 {failed} 条异常已写入日志" : "";
                ModState.SetStatus(executed > 0
                    ? $"[推理社] 已执行并解锁 {executed} 条线索传闻效果（总计 {Cfg.ClueRumorCfgMap.Count} 条{failTip}）"
                    : $"[推理社] 全部 {Cfg.ClueRumorCfgMap.Count} 条线索传闻本局已处理完毕{failTip}", source: "推理社");
            }
            catch (Exception rawEx)
            {
                Exception ex = UnwrapException(rawEx);
                ModState.Log?.LogError($"[推理社][UnlockAllClueRumors] {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
                ModState.SetStatus("触发线索传闻失败: " + ex.Message, isError: true, source: "推理社");
            }
            finally
            {
                ModState.SuppressBatchHintPopups = false;
            }
        }

        public static void SetNpcSpecialValues(int kind, float value)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                NpcSpecialData nsd = Singleton<RoleMgr>.Ins.GetNpcSpecialData();
                switch (kind)
                {
                    case 0: // [101] 罗晓纯 - 环保支持度
                        nsd.SetChunSupport(value);
                        ModState.SetStatus($"[101] 罗晓纯 · 环保支持度已设为 {nsd.chunSupport:F1} (Lv.{nsd.chunSupportLv})", source: "角色专属");
                        break;
                    case 1: // [104] 谭梓君 - 躁动
                        nsd.SetJunChaos(value);
                        ModState.SetStatus($"[104] 谭梓君 · 躁动已设为 {nsd.junChaos:F1} (Lv.{nsd.junChaosLv})", source: "角色专属");
                        break;
                    case 2: // [203] 程良 - 课程进度
                        nsd.SetChengProgress(value);
                        nsd.RefreshChengScore();
                        ModState.SetStatus($"[203] 程良 · 课程进度已设为 {nsd.chengStudyProgress:F2}（预估总分 {nsd.chengTotalScore} / 排名 {nsd.chengExamRank}）", source: "角色专属");
                        break;
                }
            }
            catch (Exception ex)
            {
                ModState.SetStatus("修改角色专属隐藏数值失败: " + ex.Message, isError: true, source: "角色专属");
            }
        }

        // =====================================================================
        // 6. 全量条件逐条诊断器 (Cond X-Ray, #1)
        // =====================================================================

        public static CondDiagResult DiagnoseConditionTarget(int targetType, int targetId)
        {
            CondDiagResult res = new CondDiagResult { OverallMatched = true };
            if (!GameActions.IsInGame())
            {
                res.Error = "请先进入游戏对局后再执行条件诊断。";
                res.OverallMatched = false;
                return res;
            }

            try
            {
                List<(string label, List<List<double>> conds)> groups = new List<(string, List<List<double>>)>();

                switch (targetType)
                {
                    case 0: // EvtCfg
                        if (Cfg.EvtCfgMap == null || !Cfg.EvtCfgMap.TryGetValue(targetId, out EvtCfg ec))
                        { res.Error = $"未找到事件 EvtCfg [{targetId}]"; res.OverallMatched = false; return res; }
                        res.Header = $"事件 [{ec.id}] {(!string.IsNullOrEmpty(ec.title) ? ec.title : GameActions.Truncate(ec.desc, 26))} (type={ec.type})";
                        groups.Add(("触发条件 (condition)", ec.condition));
                        break;

                    case 1: // OptionCfg
                        if (Cfg.OptionCfgMap == null || !Cfg.OptionCfgMap.TryGetValue(targetId, out OptionCfg oc))
                        { res.Error = $"未找到选项 OptionCfg [{targetId}]"; res.OverallMatched = false; return res; }
                        res.Header = $"选项 [{oc.id}] {GameActions.Truncate(GameActions.StripRichText(oc.content), 28)}";
                        groups.Add(("前置出现条件 (precondition)", oc.precondition));
                        groups.Add(("点击检定条件 (check)", oc.check));
                        if (oc.stateCond != null && oc.stateCond.Count > 0)
                            groups.Add(("状态分支条件 (stateCond)", oc.stateCond));
                        break;

                    case 2: // JobUnlockCfg
                        if (Cfg.JobUnlockCfgMap == null || !Cfg.JobUnlockCfgMap.TryGetValue(targetId, out JobUnlockCfg juc))
                        { res.Error = $"未找到职业解锁条目 JobUnlockCfg [{targetId}]"; res.OverallMatched = false; return res; }
                        string jname = (Cfg.JobCfgMap != null && Cfg.JobCfgMap.TryGetValue(juc.job, out JobCfg jc)) ? jc.name : $"职业#{juc.job}";
                        res.Header = $"职业解锁 [{juc.id}] → {jname} (job={juc.job})";
                        groups.Add(("解锁条件 (cond)", juc.cond));
                        break;

                    case 3: // EndingPartCfg
                        if (Cfg.EndingPartCfgMap == null || !Cfg.EndingPartCfgMap.TryGetValue(targetId, out EndingPartCfg epc))
                        { res.Error = $"未找到结局片段 EndingPartCfg [{targetId}]"; res.OverallMatched = false; return res; }
                        res.Header = $"结局片段 [{epc.id}] {epc.title} (step={epc.step}, job={epc.job})";
                        groups.Add(("片段条件 (cond)", epc.cond));
                        break;

                    case 4: // GlobalAchCfg
                        if (Cfg.GlobalAchCfgMap == null || !Cfg.GlobalAchCfgMap.TryGetValue(targetId, out GlobalAchCfg gac))
                        { res.Error = $"未找到全局成就 GlobalAchCfg [{targetId}]"; res.OverallMatched = false; return res; }
                        res.Header = $"全局成就 [{gac.id}] {gac.name}";
                        groups.Add(("达成条件 (cond)", gac.cond));
                        if (gac.impossible != null && gac.impossible.Count > 0)
                            groups.Add(("互斥条件 (impossible)", gac.impossible));
                        break;
                }

                for (int g = 0; g < groups.Count; g++)
                {
                    string gLabel = groups[g].label;
                    List<List<double>> list = groups[g].conds;
                    if (list == null || list.Count == 0)
                    {
                        res.Items.Add(new CondDiagItem
                        {
                            GroupLabel = gLabel,
                            RawArray = "[]",
                            Description = "（无条件限制，默认通过）",
                            IsMatched = true,
                            Cur = 1f,
                            Total = 1f
                        });
                        continue;
                    }

                    for (int i = 0; i < list.Count; i++)
                    {
                        List<double> raw = list[i];
                        string rawStr = FormatDoubleArray(raw);
                        Conditioner c = null;
                        bool matched = false;
                        string desc = "";
                        float cur = 0f;
                        float total = 1f;

                        try
                        {
                            c = CommonEvtMgr.GenConditioner(raw, null);
                            if (c != null)
                            {
                                matched = c.OnIsMatch();
                                desc = GameActions.StripRichText(c.OnToString(0));
                                var prog = c.GetProgress();
                                cur = prog.cur;
                                total = prog.total;
                            }
                            else
                            {
                                desc = "未识别的条件类型";
                            }
                        }
                        catch (Exception ex)
                        {
                            desc = "解析异常: " + ex.Message;
                        }

                        if (!matched) res.OverallMatched = false;
                        res.Items.Add(new CondDiagItem
                        {
                            GroupLabel = gLabel,
                            RawArray = rawStr,
                            Description = string.IsNullOrEmpty(desc) ? $"条件数组 {rawStr}" : desc,
                            IsMatched = matched,
                            Cur = cur,
                            Total = total
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                res.Error = "诊断过程发生异常: " + ex.Message;
                res.OverallMatched = false;
            }
            return res;
        }

        private static string FormatDoubleArray(List<double> arr)
        {
            if (arr == null || arr.Count == 0) return "[]";
            StringBuilder sb = new StringBuilder("[");
            for (int i = 0; i < arr.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(arr[i].ToString("0.##", CultureInfo.InvariantCulture));
            }
            sb.Append("]");
            return sb.ToString();
        }

        // =====================================================================
        // 7. 历史 Flag 与延迟事件队列检视/篡改器 (#3)
        // =====================================================================

        public static CommonEvtModel GetCommonEvtModel()
        {
            if (!GameActions.IsInGame()) return null;
            return FiEvtMgrModel?.GetValue(Singleton<CommonEvtMgr>.Ins) as CommonEvtModel;
        }

        public static List<EvtFlagEntry> GetAllEvtFlags()
        {
            List<EvtFlagEntry> list = new List<EvtFlagEntry>();
            CommonEvtModel model = GetCommonEvtModel();
            if (model == null || model.HistoryEvtDataDict == null) return list;

            foreach (var kv in model.HistoryEvtDataDict)
            {
                CommonEvtData data = kv.Value;
                if (data == null || data.saveValues == null || data.saveValues.Count == 0) continue;
                string title = (Cfg.EvtCfgMap != null && Cfg.EvtCfgMap.TryGetValue(kv.Key, out EvtCfg ec))
                    ? (!string.IsNullOrEmpty(ec.title) ? ec.title : GameActions.Truncate(ec.desc, 18))
                    : $"Evt#{kv.Key}";
                foreach (var sv in data.saveValues)
                {
                    list.Add(new EvtFlagEntry
                    {
                        EvtId = kv.Key,
                        EvtTitle = title,
                        Pos = sv.Key,
                        Value = sv.Value
                    });
                }
            }
            list.Sort((a, b) => a.EvtId != b.EvtId ? a.EvtId.CompareTo(b.EvtId) : a.Pos.CompareTo(b.Pos));
            return list;
        }

        public static void SetEvtFlag(int evtId, int pos, float targetVal)
        {
            CommonEvtModel model = GetCommonEvtModel();
            if (model == null) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            if (model.HistoryEvtDataDict == null)
                model.HistoryEvtDataDict = new Dictionary<int, CommonEvtData>();
            if (!model.HistoryEvtDataDict.TryGetValue(evtId, out CommonEvtData data) || data == null)
            {
                data = new CommonEvtData { id = evtId };
                model.HistoryEvtDataDict[evtId] = data;
            }
            if (data.saveValues == null)
                data.saveValues = new Dictionary<int, float>();
            data.saveValues[pos] = targetVal;
            ModState.SetStatus($"已设置剧情 Flag: Evt={evtId}, pos={pos} → {targetVal:0.##}", source: "Flag");
        }

        public static void DeleteEvtFlag(int evtId, int pos)
        {
            CommonEvtModel model = GetCommonEvtModel();
            if (model?.HistoryEvtDataDict != null && model.HistoryEvtDataDict.TryGetValue(evtId, out CommonEvtData data) && data?.saveValues != null)
            {
                data.saveValues.Remove(pos);
                ModState.SetStatus($"已删除剧情 Flag: Evt={evtId}, pos={pos}", source: "Flag");
            }
        }

        public static void TriggerDelayEvtNow(CommonEvtDelayHappenData item)
        {
            try
            {
                CommonEvtModel model = GetCommonEvtModel();
                if (model == null || item == null) return;
                model.DelayHappenedEvtDatas?.Remove(item);
                DebugModRunner.NotifyStoryAutoHideIfNeeded();
                Singleton<CommonEvtMgr>.Ins.ShowEvent(item.id, 1f, () => { });
                ModState.SetStatus($"已提前触发并出队延迟事件 [{item.id}]", source: "延迟队列");
            }
            catch (Exception ex)
            {
                ModState.SetStatus($"触发延迟事件失败: {ex.Message}", isError: true, source: "延迟队列");
            }
        }

        public static void RemoveDelayEvt(CommonEvtDelayHappenData item)
        {
            CommonEvtModel model = GetCommonEvtModel();
            if (model?.DelayHappenedEvtDatas != null && item != null)
            {
                model.DelayHappenedEvtDatas.Remove(item);
                ModState.SetStatus($"已从延迟队列移除事件 [{item.id}]", source: "延迟队列");
            }
        }

        public static void ResetHistoryMark(int targetId, bool resetEvt, bool resetOpt, bool resetTalk)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                CommonEvtModel model = GetCommonEvtModel();
                if (model == null)
                {
                    ModState.SetStatus("未获取到 CommonEvtModel", isError: true, source: "历史");
                    return;
                }

                List<string> clearedParts = new List<string>();

                if (resetEvt && model.HistoryEvtDataDict != null && model.HistoryEvtDataDict.TryGetValue(targetId, out CommonEvtData evtData))
                {
                    if (evtData != null && evtData.saveValues != null && evtData.saveValues.Count > 0)
                    {
                        evtData.cnt = 0;
                        evtData.details?.Clear();
                        evtData.detailDataUid = 0;
                    }
                    else
                    {
                        model.HistoryEvtDataDict.Remove(targetId);
                    }
                    clearedParts.Add("事件触发");
                }

                if (resetOpt)
                {
                    int optCleared = 0;
                    if (model.HistoryEvtDataDict != null)
                    {
                        foreach (var kv in model.HistoryEvtDataDict)
                        {
                            if (kv.Value?.details == null) continue;
                            foreach (var d in kv.Value.details)
                            {
                                if (d.Value != null && d.Value.selectId == targetId)
                                {
                                    d.Value.selectId = 0;
                                    optCleared++;
                                }
                            }
                        }
                    }
                    if (model.HistoryTalkDataDict != null)
                    {
                        foreach (var kv in model.HistoryTalkDataDict)
                        {
                            if (kv.Value?.details == null) continue;
                            foreach (var d in kv.Value.details)
                            {
                                if (d.Value != null && d.Value.selectId == targetId)
                                {
                                    d.Value.selectId = 0;
                                    optCleared++;
                                }
                            }
                        }
                    }
                    if (optCleared > 0)
                        clearedParts.Add($"选项记录×{optCleared}");
                }

                if (resetTalk && model.HistoryTalkDataDict != null && model.HistoryTalkDataDict.TryGetValue(targetId, out CommonEvtData talkData))
                {
                    if (talkData != null && talkData.saveValues != null && talkData.saveValues.Count > 0)
                    {
                        talkData.cnt = 0;
                        talkData.details?.Clear();
                        talkData.detailDataUid = 0;
                    }
                    else
                    {
                        model.HistoryTalkDataDict.Remove(targetId);
                    }
                    clearedParts.Add("对话历史");
                }

                ModState.SetStatus(clearedParts.Count > 0
                    ? $"已重置 ID={targetId} 的历史标记：{string.Join(" / ", clearedParts)}"
                    : $"ID={targetId} 未发现可清除的对应历史记录", source: "历史");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("重置事件历史标记失败: " + ex.Message, isError: true, source: "历史");
            }
        }

        // =====================================================================
        // 8. 流水日志导出 (#10) & 功能模块/单条 Effect 试跑 (#4 / #12)
        // =====================================================================

        public static void ExportTraceLogToFile()
        {
            try
            {
                string dir = @"F:\StudentAgeDebugMod\logs";
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string fileName = $"trace_{DateTime.Now:yyyyMMdd_HHmmss}.txt";
                string fullPath = Path.Combine(dir, fileName);

                StringBuilder sb = new StringBuilder();
                sb.AppendLine($"# StudentAgeDebugMod 实时流水追踪日志 ({DateTime.Now:yyyy-MM-dd HH:mm:ss})");
                lock (ModState.TraceLock)
                {
                    for (int i = 0; i < ModState.TraceEntries.Count; i++)
                    {
                        TraceEntry t = ModState.TraceEntries[i];
                        sb.Append('[').Append(t.Time).Append("][").Append(t.Category).Append("] ").Append(t.Summary);
                        if (!string.IsNullOrEmpty(t.Detail))
                            sb.Append("  | RAW=").Append(t.Detail);
                        sb.AppendLine();
                    }
                }
                File.WriteAllText(fullPath, sb.ToString(), new UTF8Encoding(false));
                ModState.SetStatus($"流水日志已导出至: {fullPath}", source: "追踪");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("导出流水日志失败: " + ex.Message, isError: true, source: "追踪");
            }
        }

        public static bool TryParseFloatList(string raw, out List<float> values)
        {
            values = new List<float>();
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string cleaned = raw.Replace("[", "").Replace("]", "").Replace("，", ",").Trim();
            string[] parts = cleaned.Split(new[] { ',', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float f))
                    return false;
                values.Add(f);
            }
            return values.Count >= 2;
        }

        public static string PreviewRawEffect(string raw)
        {
            if (!TryParseFloatList(raw, out List<float> vals))
                return "格式错误：请输入以逗号分隔的数字，例如 1,101,50";
            try
            {
                string str = CommonEvtMgr.ToEffectorStr(vals, null, 0, 0, 1f, 0, "；");
                return string.IsNullOrEmpty(str) ? "（该 Effect 无中文预览文本，但仍可执行）" : GameActions.StripRichText(str);
            }
            catch (Exception ex)
            {
                return "解析异常: " + ex.Message;
            }
        }

        public static void RunRawEffect(string raw)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            if (!TryParseFloatList(raw, out List<float> vals))
            {
                ModState.SetStatus("Effect 格式错误，示例: 1,101,50", isError: true, source: "Effect");
                return;
            }
            try
            {
                Effector eff = CommonEvtMgr.RunEffector(vals, null, 0, 0, "调试试跑", 1f, _isInc: false);
                string desc = eff != null ? GameActions.StripRichText(eff.ToString()) : raw;
                ModState.SetStatus($"已执行 Effect [{raw}] → {(string.IsNullOrEmpty(desc) ? "完成" : desc)}", source: "Effect");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("执行 Effect 失败: " + ex.Message, isError: true, source: "Effect");
            }
        }

        // =====================================================================
        // 9. 职业结局与大学录取实时推演 + 直达结算 (#2)
        // =====================================================================

        public static List<JobSimEntry> BuildJobSimulationTable()
        {
            List<JobSimEntry> list = new List<JobSimEntry>();
            if (!GameActions.IsInGame() || Cfg.JobCfgMap == null) return list;

            EndingData ending = Singleton<ProfileMgr>.Ins?.GetEndingData();
            if (ending == null) return list;

            foreach (var kv in Cfg.JobCfgMap)
            {
                int jid = kv.Key;
                JobCfg jc = kv.Value;
                bool unlocked = ending.IsInUnlockList(jid);
                int total = 0, iq = 0, eq = 0, health = 0, study = 0, extra = 0, star = 0, resultId = 0;
                float rate = 0f;
                try
                {
                    var s = ending.GetJobScore(jid);
                    total = s.total;
                    rate = s.rate;
                    iq = s.iq;
                    eq = s.eq;
                    health = s.health;
                    study = s.study;
                    extra = s.extra;
                    var st = ending.GetJobStar(jid);
                    star = st.star;
                    resultId = st.resultId;
                }
                catch { }

                list.Add(new JobSimEntry
                {
                    JobId = jid,
                    JobName = jc.name,
                    Unlocked = unlocked,
                    TotalScore = total,
                    Rate = rate,
                    IqPart = iq,
                    EqPart = eq,
                    HealthPart = health,
                    StudyPart = study,
                    ExtraPart = extra,
                    Star = star,
                    ResultId = resultId
                });
            }
            list.Sort((a, b) => a.JobId.CompareTo(b.JobId));
            return list;
        }

        public static void ForceUnlockJob(int jobId)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            EndingData ending = Singleton<ProfileMgr>.Ins?.GetEndingData();
            if (ending == null) return;
            ending.AddUnlockJob(jobId, _hideHint: true);
            string jname = Cfg.JobCfgMap.TryGetValue(jobId, out JobCfg jc) ? jc.name : $"#{jobId}";
            ModState.SetStatus($"已强制解锁职业 [{jobId}] {jname}", source: "结局");
        }

        public static void AddJobExtraScore(int jobId, float delta = 50f)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                EndingData ending = Singleton<ProfileMgr>.Ins?.GetEndingData();
                if (ending == null) return;
                ending.AddJobScore(jobId, delta, _check: false, _toast: false);
                string jname = Cfg.JobCfgMap.TryGetValue(jobId, out JobCfg jc) ? jc.name : $"#{jobId}";
                ModState.SetStatus($"职业 [{jobId}] {jname} 额外加分 +{delta:F0} → 实时总分 {ending.GetJobScore(jobId).total}", source: "结局");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("修改职业额外加分失败: " + ex.Message, isError: true, source: "结局");
            }
        }

        public static void CancelUnlockJob(int jobId)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                EndingData ending = Singleton<ProfileMgr>.Ins?.GetEndingData();
                if (ending == null) return;
                List<int> list = FiEndingUnlockJobs?.GetValue(ending) as List<int>;
                bool ok = list != null && list.Remove(jobId);
                string jname = Cfg.JobCfgMap != null && Cfg.JobCfgMap.TryGetValue(jobId, out JobCfg jc) ? jc.name : $"#{jobId}";
                ModState.SetStatus(ok ? $"已取消解锁职业 [{jobId}] {jname}" : $"职业 [{jobId}] {jname} 当前不在解锁列表中", isError: !ok, source: "结局");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("取消职业解锁失败: " + ex.Message, isError: true, source: "结局");
            }
        }

        public static void ClearJobExtraScore(int jobId)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                EndingData ending = Singleton<ProfileMgr>.Ins?.GetEndingData();
                if (ending == null) return;
                Dictionary<int, float> dict = FiEndingJobScoreAdds?.GetValue(ending) as Dictionary<int, float>;
                if (dict != null && dict.ContainsKey(jobId))
                    dict.Remove(jobId);
                string jname = Cfg.JobCfgMap != null && Cfg.JobCfgMap.TryGetValue(jobId, out JobCfg jc) ? jc.name : $"#{jobId}";
                ModState.SetStatus($"已清零职业 [{jobId}] {jname} 的额外加分 → 实时总分 {ending.GetJobScore(jobId).total}", source: "结局");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("清零职业额外加分失败: " + ex.Message, isError: true, source: "结局");
            }
        }

        public static float GetUniversityRequiredScore(int rank)
        {
            if (Cfg.UnivercityRankCfgMap != null && Cfg.UnivercityRankCfgMap.TryGetValue(rank, out UnivercityRankCfg urc) && urc != null)
                return urc.score;
            return 0f;
        }

        public static void SetGaokaoScore(float score)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                EndingData ending = Singleton<ProfileMgr>.Ins?.GetEndingData();
                if (ending == null) return;
                float clamped = Mathf.Clamp(score, 0f, 750f);
                ending.gaoKaoScore = clamped;

                // 同步回填 StudyData.lastExamScores[0] 并扣除 gaoKaoAddScore 偏移，防止 CalcUnivercity 结算覆写
                StudyData study = Singleton<RoleMgr>.Ins.GetStudyData();
                if (study != null)
                {
                    if (ending.gaoKaoAddScore > clamped)
                        ending.gaoKaoAddScore = 0f;
                    if (study.lastExamScores == null)
                        study.lastExamScores = new Dictionary<int, float>();
                    study.lastExamScores[0] = Mathf.Clamp(clamped - ending.gaoKaoAddScore, 0f, 750f);
                }

                if (Cfg.UnivercityRankCfgMap != null)
                {
                    int rank = 0;
                    foreach (var kv in Cfg.UnivercityRankCfgMap)
                    {
                        if (ending.gaoKaoScore < kv.Value.score) break;
                        rank = kv.Key;
                    }
                    ending.univercityRank = rank;
                }
                ModState.SetStatus($"已设置高考总分为 {ending.gaoKaoScore:F1}（匹配大学档位 {ending.univercityRank}）", source: "结局");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("设置高考总分失败: " + ex.Message, isError: true, source: "结局");
            }
        }

        public static bool SetUniversity(int uniId, out float syncedScore)
        {
            syncedScore = 0f;
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return false; }
            try
            {
                EndingData ending = Singleton<ProfileMgr>.Ins?.GetEndingData();
                if (ending == null) return false;
                if (uniId <= 0)
                {
                    ending.univercityId = 0;
                    ending.univercityRank = 0;
                    syncedScore = ending.gaoKaoScore;
                    ModState.SetStatus("已清空指定录取大学（将按高考分自动结算）", source: "结局");
                    return true;
                }
                if (Cfg.UnivercityCfgMap != null && Cfg.UnivercityCfgMap.TryGetValue(uniId, out UnivercityCfg uc))
                {
                    float reqScore = Mathf.Clamp(GetUniversityRequiredScore(uc.rank), 0f, 750f);
                    ending.univercityId = uniId;
                    ending.univercityRank = uc.rank;
                    ending.gaoKaoScore = reqScore;

                    // 处理 gaoKaoAddScore 加分偏移并同步 StudyData.lastExamScores[0]，确保最终高考总分精准等于录取线
                    if (ending.gaoKaoAddScore > reqScore)
                    {
                        ending.gaoKaoAddScore = 0f;
                    }
                    float rawBase = Mathf.Clamp(reqScore - ending.gaoKaoAddScore, 0f, 750f);
                    StudyData study = Singleton<RoleMgr>.Ins.GetStudyData();
                    if (study != null)
                    {
                        if (study.lastExamScores == null)
                            study.lastExamScores = new Dictionary<int, float>();
                        study.lastExamScores[0] = rawBase;
                    }

                    syncedScore = reqScore;
                    ModState.SetStatus($"已指定录取大学 [{uc.id}] {uc.name}（档位{uc.rank}），高考总分已同步设为 {reqScore:F0} 分（裸分 {rawBase:F0} + 加分 {ending.gaoKaoAddScore:F0}）", source: "结局");
                    return true;
                }
                else
                {
                    ModState.SetStatus($"未找到大学配置 ID={uniId}", isError: true, source: "结局");
                    return false;
                }
            }
            catch (Exception ex)
            {
                ModState.SetStatus("设置录取大学失败: " + ex.Message, isError: true, source: "结局");
                return false;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using Config;
using HarmonyLib;
using Sdk;
using TheEntity;
using UnityEngine;

namespace StudentAgeDebugMod.Core
{
    /// <summary>
    /// 二期 4 个业务页签（学业与考试 / 伙伴与关系 / 物品与书库 / 机制实验室与原生控制台）的底层 Manager 调用封装
    /// </summary>
    public static class Phase2Actions
    {
        private static readonly FieldInfo FiCourseLvls = AccessTools.Field(typeof(CourseData), "lvls");
        private static readonly FieldInfo FiCourseProgress = AccessTools.Field(typeof(CourseData), "learningItemProgress");
        private static readonly FieldInfo FiStudyMethods = AccessTools.Field(typeof(StudyData), "methods");
        private static readonly FieldInfo FiCollegeCourse = AccessTools.Field(typeof(StudyData), "collegeCourse");
        private static readonly FieldInfo FiCollegeLearnedIds = AccessTools.Field(typeof(CourseData2), "learnedIds");
        private static readonly FieldInfo FiRsgPoints = AccessTools.Field(typeof(RenshengguanData), "points");
        private static readonly FieldInfo FiRsgSkills = AccessTools.Field(typeof(RenshengguanData), "skills");
        private static readonly FieldInfo FiRsgType = AccessTools.Field(typeof(RenshengguanData), "<Type>k__BackingField");
        private static readonly FieldInfo FiRsgLevel = AccessTools.Field(typeof(RenshengguanData), "<Level>k__BackingField");
        private static readonly FieldInfo FiRsgRestUpgrade = AccessTools.Field(typeof(RenshengguanData), "<RestUpgradeCnt>k__BackingField");
        private static readonly FieldInfo FiRsgTypeEffect = AccessTools.Field(typeof(RenshengguanData), "typeEffect");
        private static readonly FieldInfo FiBagModel = AccessTools.Field(typeof(BagMgr), "model");
        private static readonly FieldInfo FiClubDeptEffectUids = AccessTools.Field(typeof(ClubDepartmentData), "effectUids");
        private static readonly FieldInfo FiClubDeptRewardUids = AccessTools.Field(typeof(ClubDepartmentData), "rewardUids");
        private static HashSet<int> _exclusiveGiftItemIds;

        private static readonly FieldInfo FiExploreLvItems = AccessTools.Field(typeof(View.Main.ExploreView), "lvItems");
        private static readonly string[] ExploreLv1Keys = { "a", "b", "c", "d", "e", "f", "g", "h", "i", "j", "k", "l", "m", "n", "o", "p" };
        private static readonly string[] ExploreLv2Keys = { "ab", "cd", "ef", "gh", "ij", "kl", "mn", "op" };
        private static readonly string[] ExploreLv3Keys = { "abcd", "efgh", "ijkl", "mnop" };

        public static bool IsGiftableItem(ItemCfg ic)
        {
            if (ic == null) return false;
            // 对照原生 BagMgr.GetCanGiveItems：排除不可赠送(-1)、服装(6)与发型(7)
            return ic.value != -1f && ic.type != 6 && ic.type != 7;
        }

        public static bool IsExclusiveGiftItem(int itemId)
        {
            if (_exclusiveGiftItemIds == null)
            {
                _exclusiveGiftItemIds = new HashSet<int>();
                if (Cfg.GiftEvtCfgMap != null)
                {
                    foreach (var kv in Cfg.GiftEvtCfgMap)
                    {
                        if (kv.Value != null && kv.Value.item > 0)
                            _exclusiveGiftItemIds.Add(kv.Value.item);
                    }
                }
            }
            return _exclusiveGiftItemIds.Contains(itemId);
        }

        // =====================================================================
        // Tab 4: 学业与考试
        // =====================================================================

        public static void AddCourseProgress(int courseId, float amount)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                StudyData study = Singleton<RoleMgr>.Ins.GetStudyData();
                study.TryAddCourse(courseId);
                study.AddSubjectProgress(courseId, amount, "调试插件");
                study.UpdateScoreRank();
                EventMgr.Send(402);
                string cname = Cfg.KnowledgeCfgMap.TryGetValue(courseId, out KnowledgeCfg kc) ? kc.name : $"科目#{courseId}";
                int newScore = study.CourseDict.TryGetValue(courseId, out CourseData cd) ? cd.score : 0;
                ModState.SetStatus($"[{cname}] 进度 +{amount:F0} → 当前平时估分 {newScore}", source: "学业");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("增加科目进度失败: " + ex.Message, isError: true, source: "学业");
            }
        }

        public static void MaxCourseCurrentStage(int courseId)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                StudyData study = Singleton<RoleMgr>.Ins.GetStudyData();
                Role role = GameActions.GetMainRole();
                CourseData cd = study.TryAddCourse(courseId);
                // 按当前学段拉满全部新课（给足量进度由 CourseData.Learn 自动流转至当前学段末尾并触发章节结算）
                cd.Learn(50000f, role.GradeState);
                cd.RefreshScore();
                study.UpdateScoreRank();
                EventMgr.Send(402);
                string cname = Cfg.KnowledgeCfgMap.TryGetValue(courseId, out KnowledgeCfg kc) ? kc.name : $"科目#{courseId}";
                ModState.SetStatus($"[{cname}] 当前学段进度已一键拉满 → 平时估分 {cd.score}", source: "学业");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("拉满科目进度失败: " + ex.Message, isError: true, source: "学业");
            }
        }

        public static void MaxAllSelectedCourses()
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            StudyData study = Singleton<RoleMgr>.Ins.GetStudyData();
            int cnt = 0;
            foreach (int cid in study.SelectedCourses)
            {
                if (cid == 6) continue;
                MaxCourseCurrentStage(cid);
                cnt++;
            }
            ModState.SetStatus($"已拉满当前全部 {cnt} 门在修学科，总估分 {study.totalScore:F0}", source: "学业");
        }

        public static void JumpCourseToChapter(int courseId, int stage, int targetChapterLvl)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                StudyData study = Singleton<RoleMgr>.Ins.GetStudyData();
                CourseData cd = study.TryAddCourse(courseId);
                stage = Mathf.Clamp(stage, 0, 2);
                targetChapterLvl = Mathf.Clamp(targetChapterLvl, 1, 20);
                if (FiCourseLvls?.GetValue(cd) is int[] lvls && FiCourseProgress?.GetValue(cd) is float[] progs)
                {
                    lvls[stage] = targetChapterLvl;
                    progs[stage] = 0f;
                    cd.RefreshScore();
                    study.UpdateScoreRank();
                    EventMgr.Send(402);
                    string cname = Cfg.KnowledgeCfgMap.TryGetValue(courseId, out KnowledgeCfg kc) ? kc.name : $"科#{courseId}";
                    ModState.SetStatus($"已将 [{cname}] 学段{stage} 定位到第 {targetChapterLvl} 章 → 估分 {cd.score}", source: "学业");
                }
            }
            catch (Exception ex)
            {
                ModState.SetStatus("指定章节失败: " + ex.Message, isError: true, source: "学业");
            }
        }

        public static void ResetRoundStudyCounters()
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            StudyData study = Singleton<RoleMgr>.Ins.GetStudyData();
            study.studyCntThisRound = 0;
            study.freeStudyCntThisRound = 0;
            study.doReviewThisRound = false;
            study.doFreeReviewThisRound = false;
            study.doHomeworkThisRound = false;
            EventMgr.Send(402);
            ModState.SetStatus("本回合连学计数、复习与作业状态已全部重置归零", source: "学业");
        }

        public static void UnlockAndLearnCollegeCourses(int singleKnowledgeId = 0)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            ModState.SuppressBatchHintPopups = true;
            try
            {
                StudyData study = Singleton<RoleMgr>.Ins.GetStudyData();
                // 严禁把 6 塞进 SelectedCourses（6 为独立 collegeCourse 容器，写入会导致课程表重复条目与总分异常）
                if (study.SelectedCourses.Contains(6))
                    study.SelectedCourses.Remove(6);

                CourseData2 college = study.TryAddCourse(6) as CourseData2;
                if (college == null)
                    college = FiCollegeCourse?.GetValue(study) as CourseData2;
                if (college == null)
                {
                    ModState.SetStatus("无法初始化大学课程容器", isError: true, source: "学业");
                    return;
                }

                if (study.finishKnowledges == null)
                    study.finishKnowledges = new List<int>();

                Dictionary<int, float> learnedIds = FiCollegeLearnedIds?.GetValue(college) as Dictionary<int, float>;
                if (learnedIds == null)
                {
                    learnedIds = new Dictionary<int, float>();
                    FiCollegeLearnedIds?.SetValue(college, learnedIds);
                }

                int newlyFinished = 0;
                int totalTouched = 0;

                if (singleKnowledgeId > 0)
                {
                    if (MarkSingleCollegeCourseFinished(study, college, learnedIds, singleKnowledgeId))
                        newlyFinished++;
                    totalTouched = 1;
                    college.SelectLearningId(0);
                    EventMgr.Send(402);
                    string kname = Cfg.KnowledgeTreeCfgMap.TryGetValue(singleKnowledgeId, out KnowledgeTreeCfg ktc) ? ktc.name : $"#{singleKnowledgeId}";
                    ModState.SetStatus(newlyFinished > 0
                        ? $"大学选修课 [{singleKnowledgeId}]《{kname}》已置为最终掌握状态"
                        : $"大学选修课 [{singleKnowledgeId}]《{kname}》本就处于已掌握状态（已同步刷新）", source: "学业");
                }
                else
                {
                    foreach (var kv in Cfg.KnowledgeTreeCfgMap)
                    {
                        if (kv.Value.course != null && kv.Value.course.Contains(6))
                        {
                            totalTouched++;
                            if (MarkSingleCollegeCourseFinished(study, college, learnedIds, kv.Key))
                                newlyFinished++;
                        }
                    }
                    college.SelectLearningId(0);
                    EventMgr.Send(402);
                    ModState.SetStatus($"已将全部 {totalTouched} 门大学选修课置为最终掌握状态（本次新完成 {newlyFinished} 门）", source: "学业");
                }
            }
            catch (Exception ex)
            {
                ModState.SetStatus("解锁大学选修课异常: " + ex.Message, isError: true, source: "学业");
            }
            finally
            {
                ModState.SuppressBatchHintPopups = false;
            }
        }

        private static bool MarkSingleCollegeCourseFinished(StudyData study, CourseData2 college, Dictionary<int, float> learnedIds, int knowledgeId)
        {
            learnedIds[knowledgeId] = -1f;
            if (!study.finishKnowledges.Contains(knowledgeId))
            {
                study.finishKnowledges.Add(knowledgeId);
                college.Finish(knowledgeId);
                try
                {
                    Singleton<RoleMgr>.Ins.GetIntentData().UpdateIntentData(10, 6, 1f);
                    Singleton<RoleMgr>.Ins.UpdateConditionData(10, 4, 1f);
                }
                catch { }
                return true;
            }
            return false;
        }

        // =====================================================================
        // Tab 5: 伙伴与关系
        // =====================================================================

        public static void SetNpcRelation(int npcId, int relationId)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                RelationData rel = Singleton<RoleMgr>.Ins.GetRelationData();
                if (relationId > 0 && Singleton<RoleMgr>.Ins.GetRole(npcId)?.Relation <= 0)
                {
                    rel.MakeAcquaintances(npcId);
                }
                rel.ChangeRelation(npcId, relationId);
                string rName = Cfg.RelationCfgMap != null && Cfg.RelationCfgMap.TryGetValue(relationId, out RelationCfg rc) ? rc.name : $"关系#{relationId}";
                ModState.SetStatus($"已将 {GameActions.GetNpcName(npcId)}({npcId}) 关系设为 [{rName}]({relationId})", source: "伙伴");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("切换关系失败: " + ex.Message, isError: true, source: "伙伴");
            }
        }

        public static void ModifyNpcFavor(int npcId, float delta)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                Singleton<RoleMgr>.Ins.AddRoleFavor(npcId, delta);
                Role npc = Singleton<RoleMgr>.Ins.GetRole(npcId);
                float now = npc != null ? npc.GetFavor() : 0f;
                ModState.SetStatus($"{GameActions.GetNpcName(npcId)} 好感度 {(delta >= 0 ? "+" : "")}{delta:F1} → 当前 {now:F1}", source: "伙伴");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("修改好感度失败: " + ex.Message, isError: true, source: "伙伴");
            }
        }

        public static void ModifyLoveIntimacy(float targetOrDelta, bool isSet)
        {
            Role role = GameActions.GetMainRole();
            if (role == null) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            if (isSet) role.SetAttr(520, targetOrDelta);
            else role.UpdateAttr(520, targetOrDelta);
            ModState.SetStatus($"恋爱亲密度(520) → 当前 {role.GetAttr(520):F1}", source: "恋爱");
        }

        public static void ClearCurrentLover()
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            ModState.SuppressBatchHintPopups = true;
            try
            {
                LoveData love = Singleton<RoleMgr>.Ins.GetLoveData();
                if (love == null || love.loverId <= 0)
                {
                    ModState.SetStatus("当前没有恋人，无需清除", source: "恋爱");
                    return;
                }
                int oldId = love.loverId;
                string oldName = GameActions.GetNpcName(oldId);
                love.SetLover(0);
                EventMgr.Send(1601);
                ModState.SetStatus($"已解除与 {oldName}({oldId}) 的恋人关系（恋爱功能已关闭）", source: "恋爱");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("清除恋人失败: " + ex.Message, isError: true, source: "恋爱");
            }
            finally
            {
                ModState.SuppressBatchHintPopups = false;
            }
        }

        public static void ClearNpcPendingEvents(int npcId)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                Role npc = Singleton<RoleMgr>.Ins.GetRole(npcId);
                if (npc == null)
                {
                    ModState.SetStatus($"未找到角色 [{npcId}]", isError: true, source: "伙伴");
                    return;
                }
                int cleared = (npc.socialEvtId > 0 ? 1 : 0) + (npc.loveSocialEvtId > 0 ? 1 : 0) + (npc.taskEvtId > 0 ? 1 : 0);
                npc.socialEvtId = 0;
                npc.loveSocialEvtId = 0;
                npc.taskEvtId = 0;
                EventMgr.Send(7002);
                ModState.SetStatus(cleared > 0
                    ? $"已清除 {GameActions.GetNpcName(npcId)}({npcId}) 身上的 {cleared} 项挂起事件"
                    : $"{GameActions.GetNpcName(npcId)}({npcId}) 当前无挂起事件", source: "伙伴");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("清除挂起事件失败: " + ex.Message, isError: true, source: "伙伴");
            }
        }

        public static void TriggerNpcExclusiveEvent(int npcId, int evtId)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            if (evtId <= 0)
            {
                ModState.SetStatus("无效的事件 ID", isError: true, source: "伙伴");
                return;
            }
            if (Cfg.EvtCfgMap != null && Cfg.EvtCfgMap.TryGetValue(evtId, out EvtCfg ec) && (ec.type == 70 || ec.type == 71))
            {
                TriggerHotlineEvent(npcId, evtId);
                return;
            }
            if (!ModState.ForceBypassEventSafety && !GameActions.IsSafeToTriggerStory(out string reason))
            {
                ModState.SetStatus("安全拦截: " + reason, isError: true, source: "伙伴");
                return;
            }
            try
            {
                DebugModRunner.NotifyStoryAutoHideIfNeeded();
                Singleton<CommonEvtMgr>.Ins.ShowEvent(evtId, 1f, () => { });
                ModState.SetStatus($"已触发 {GameActions.GetNpcName(npcId)} 专属事件 [{evtId}]", source: "伙伴");
            }
            catch (Exception ex)
            {
                ModState.SetStatus($"触发专属事件 [{evtId}] 失败: {ex.Message}", isError: true, source: "伙伴");
            }
        }

        /// <summary>
        /// 打通热线专属事件（type=70 去电热线 / type=71 来电热线）原生模拟拨打/接听：
        /// 自动开启手机/电话功能入口（Func 402/46/708），补全通讯录联系人，并调用 TelephoneData.TelephoneSomebody / RecieveTelephone。
        /// </summary>
        public static void TriggerHotlineEvent(int npcId, int evtId)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            if (evtId <= 0 || Cfg.EvtCfgMap == null || !Cfg.EvtCfgMap.TryGetValue(evtId, out EvtCfg ec))
            {
                ModState.SetStatus($"未找到热线事件 [{evtId}]", isError: true, source: "热线");
                return;
            }
            if (!ModState.ForceBypassEventSafety && !GameActions.IsSafeToTriggerStory(out string reason))
            {
                ModState.SetStatus("安全拦截: " + reason, isError: true, source: "热线");
                return;
            }

            try
            {
                // 确保手机与电话功能入口均已在内存中开启（Func 402=打电话, 46=手机, 708=电话）
                FuncMgr funcMgr = Singleton<FuncMgr>.Ins;
                if (!funcMgr.IsFuncOpened(402)) funcMgr.OpenFunc(402);
                if (!funcMgr.IsFuncOpened(46)) funcMgr.OpenFunc(46);
                if (!funcMgr.IsFuncOpened(708)) funcMgr.OpenFunc(708);

                TelephoneData tel = Singleton<RoleMgr>.Ins.GetTelephoneData();
                int targetNpcId = ec.npc > 0 ? ec.npc : npcId;
                if (targetNpcId > 0)
                {
                    tel.AddPhone(targetNpcId);
                }

                DebugModRunner.NotifyStoryAutoHideIfNeeded();
                if (ec.type == 71)
                {
                    // 来电热线：注入 phoneEvtId 后走原生接听接口 RecieveTelephone()；异常时兜底清零避免存档残留死电话气泡
                    tel.phoneEvtId = evtId;
                    EventMgr.Send(14002);
                    try
                    {
                        tel.RecieveTelephone();
                    }
                    catch
                    {
                        tel.phoneEvtId = 0;
                        EventMgr.Send(14002);
                        throw;
                    }
                    ModState.SetStatus($"已模拟接听来电热线 [{evtId}] {ec.title}", source: "热线");
                }
                else
                {
                    // 去电热线 (type=70)：写入联系人挂起 evtId 后走原生拨号接口 TelephoneSomebody(npcId)
                    if (targetNpcId > 0 && tel.Phones != null && tel.Phones.TryGetValue(targetNpcId, out TelephoneNpcData pData))
                    {
                        pData.evtId = evtId;
                        EventMgr.Send(14001);
                        try
                        {
                            tel.TelephoneSomebody(targetNpcId);
                        }
                        catch
                        {
                            pData.evtId = 0;
                            EventMgr.Send(14001);
                            throw;
                        }
                        ModState.SetStatus($"已模拟拨打 {GameActions.GetNpcName(targetNpcId)} 热线 [{evtId}] {ec.title}", source: "热线");
                    }
                    else
                    {
                        Singleton<CommonEvtMgr>.Ins.ShowEvent(evtId, 1f, () => { });
                        ModState.SetStatus($"已直接触发热线事件 [{evtId}] {ec.title}", source: "热线");
                    }
                }
            }
            catch (Exception ex)
            {
                ModSelfCheck.ReportException($"TriggerHotlineEvent({npcId},{evtId})", ex);
            }
        }

        public static void CompleteActiveWishesSilently()
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            ModState.SuppressBatchHintPopups = true;
            try
            {
                IntentData idata = Singleton<RoleMgr>.Ins.GetIntentData();
                List<IntentSubData> activeList = idata != null ? idata.GetIntents() : null;
                if (activeList == null || activeList.Count == 0)
                {
                    ModState.SetStatus("当前没有进行中的已激活心愿/目标", source: "伙伴");
                    return;
                }

                // 拷贝一份避免 GetIntentReward 内部 DelIntent 修改集合
                List<IntentSubData> snapshot = new List<IntentSubData>(activeList);
                int completed = 0;
                int skipped = 0;
                for (int i = 0; i < snapshot.Count; i++)
                {
                    IntentSubData sub = snapshot[i];
                    if (sub == null || (sub.state != 0 && sub.state != 1)) continue;
                    if (Cfg.IntentCfgMap == null || !Cfg.IntentCfgMap.TryGetValue(sub.id, out IntentCfg cfg)) continue;

                    // 仅结算主角自身目标或当前已结识角色(Relation > 0)的心愿
                    if (cfg.npc > 0)
                    {
                        Role npc = Singleton<RoleMgr>.Ins.GetRole(cfg.npc);
                        if (npc == null || npc.Relation <= 0)
                        {
                            skipped++;
                            continue;
                        }
                    }

                    sub.state = 1;
                    idata.GetIntentReward(sub, _showTalk: false);
                    completed++;
                }

                EventMgr.Send(501);
                ModState.SetStatus(skipped > 0
                    ? $"已静默完成并领取 {completed} 项进行中心愿/目标（跳过 {skipped} 项未结识角色心愿）"
                    : $"已静默完成并领取当前 {completed} 项进行中心愿/目标奖励", source: "伙伴");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("批量结算进行中心愿失败: " + ex.Message, isError: true, source: "伙伴");
            }
            finally
            {
                ModState.SuppressBatchHintPopups = false;
            }
        }

        public static void GiveAllGiftItems(int countEach = 3)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            int cnt = 0;
            int exclusiveCnt = 0;
            foreach (var kv in Cfg.ItemCfgMap)
            {
                if (IsGiftableItem(kv.Value))
                {
                    Singleton<BagMgr>.Ins.AddItem(kv.Key, countEach);
                    cnt++;
                    if (IsExclusiveGiftItem(kv.Key)) exclusiveCnt++;
                }
            }
            ModState.SetStatus($"已将全部 {cnt} 种可赠送物品（含 {exclusiveCnt} 种角色专属赠礼）各发入背包 ×{countEach}", source: "赠礼");
        }

        // =====================================================================
        // Tab 6: 物品与书库
        // =====================================================================

        public static void AddItemToBag(int itemId, int count, bool alsoEquipCherish)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                Singleton<BagMgr>.Ins.AddItem(itemId, count);
                string name = Cfg.ItemCfgMap.TryGetValue(itemId, out ItemCfg cfg) ? cfg.name : $"物品#{itemId}";

                if (alsoEquipCherish && cfg != null && cfg.type == 2)
                {
                    // 确保珍视上限够用再装入珍视栏
                    Role role = GameActions.GetMainRole();
                    if (role != null && role.GetAttr(9002) < 99f)
                    {
                        role.SetAttr(9002, 99f);
                    }
                    Singleton<BagMgr>.Ins.EquipItem(itemId);
                    ModState.SetStatus($"已发放 [{itemId}] {name} 并直接装入珍视栏", source: "背包");
                }
                else
                {
                    ModState.SetStatus($"已发放 [{itemId}] {name} ×{count} 至背包", source: "背包");
                }
            }
            catch (Exception ex)
            {
                ModState.SetStatus($"发放物品 [{itemId}] 失败: " + ex.Message, isError: true, source: "背包");
            }
        }

        public static void GetItemOwnedInfo(int itemId, out long count, out bool isEquipped)
        {
            count = 0;
            isEquipped = false;
            try
            {
                BagMgr bag = Singleton<BagMgr>.Ins;
                if (bag == null) return;
                if (bag.GetBagData(100, itemId) is ItemData data)
                {
                    count = data.cnt;
                    isEquipped = data.equiped;
                }
            }
            catch { }
        }

        public static void RemoveItemFromBag(int itemId, long count)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            if (count <= 0) return;
            try
            {
                BagMgr bag = Singleton<BagMgr>.Ins;
                long before = bag.GetItemCnt(itemId);
                if (before <= 0)
                {
                    ModState.SetStatus($"背包内未持有物品 [{itemId}]", isError: true, source: "背包");
                    return;
                }
                long del = Math.Min(before, count);
                bag.DelItem(itemId, del);
                string name = Cfg.ItemCfgMap != null && Cfg.ItemCfgMap.TryGetValue(itemId, out ItemCfg cfg) ? cfg.name : $"物品#{itemId}";
                long after = bag.GetItemCnt(itemId);
                ModState.SetStatus($"已从背包移除 [{itemId}] {name} ×{del}（剩余 ×{after}）", source: "背包");
            }
            catch (Exception ex)
            {
                ModState.SetStatus($"移除物品 [{itemId}] 失败: " + ex.Message, isError: true, source: "背包");
            }
        }

        public static void ClearItemFromBag(int itemId)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                BagMgr bag = Singleton<BagMgr>.Ins;
                long before = bag.GetItemCnt(itemId);
                if (before <= 0)
                {
                    ModState.SetStatus($"背包内未持有物品 [{itemId}]", isError: true, source: "背包");
                    return;
                }
                bag.DelItem(itemId, before);
                string name = Cfg.ItemCfgMap != null && Cfg.ItemCfgMap.TryGetValue(itemId, out ItemCfg cfg) ? cfg.name : $"物品#{itemId}";
                ModState.SetStatus($"已清空背包物品 [{itemId}] {name}（共移除 ×{before}）", source: "背包");
            }
            catch (Exception ex)
            {
                ModState.SetStatus($"清空物品 [{itemId}] 失败: " + ex.Message, isError: true, source: "背包");
            }
        }

        public static void UnequipCherishItem(int itemId)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                BagMgr bag = Singleton<BagMgr>.Ins;
                if (!(bag.GetBagData(2, itemId) is ItemData data) || !data.equiped)
                {
                    ModState.SetStatus($"珍视物 [{itemId}] 当前未装备", isError: true, source: "背包");
                    return;
                }
                bag.UnEquipItem(itemId);
                string name = Cfg.ItemCfgMap != null && Cfg.ItemCfgMap.TryGetValue(itemId, out ItemCfg cfg) ? cfg.name : $"物品#{itemId}";
                ModState.SetStatus($"已卸下珍视物 [{itemId}] {name} 并卸载其装备加成", source: "背包");
            }
            catch (Exception ex)
            {
                ModState.SetStatus($"卸下珍视物 [{itemId}] 失败: " + ex.Message, isError: true, source: "背包");
            }
        }

        public static void RemoveBookFromBag(int bookId)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                BagMgr bag = Singleton<BagMgr>.Ins;
                if (!(bag.GetBagData(3, bookId) is BookData bd))
                {
                    ModState.SetStatus($"书架中未拥有书籍 [{bookId}]", isError: true, source: "书库");
                    return;
                }
                bag.DelBook(bookId, Math.Max(1L, bd.cnt));
                EventMgr.Send(902);
                string name = Cfg.BookCfgMap != null && Cfg.BookCfgMap.TryGetValue(bookId, out BookCfg cfg) ? cfg.name : $"书#{bookId}";
                ModState.SetStatus($"已从书架移除《{name}》[{bookId}]", source: "书库");
            }
            catch (Exception ex)
            {
                ModState.SetStatus($"移除书籍 [{bookId}] 失败: " + ex.Message, isError: true, source: "书库");
            }
        }

        public static void AddBookToBag(int bookId, bool finishAndUnderstand)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                BagMgr bag = Singleton<BagMgr>.Ins;
                if (!bag.HasBook(bookId))
                    bag.AddBook(bookId);

                string name = Cfg.BookCfgMap.TryGetValue(bookId, out BookCfg cfg) ? cfg.name : $"书#{bookId}";
                if (finishAndUnderstand)
                {
                    BookData bd = bag.GetBagData(3, bookId) as BookData;
                    if (bd != null && bd.state != BookState.Read)
                    {
                        bd.cur = bd.max;
                        bd.state = BookState.Understanding;
                        bag.UnderstandingBook(bookId, _tips: false);
                        EventMgr.Send(902);
                        ModState.SetStatus($"《{name}》已入包并一键读满领悟", source: "书库");
                        return;
                    }
                }
                ModState.SetStatus($"《{name}》已加入书架", source: "书库");
            }
            catch (Exception ex)
            {
                ModState.SetStatus($"操作书籍 [{bookId}] 失败: " + ex.Message, isError: true, source: "书库");
            }
        }

        public static void FinishAndUnderstandAllOwnedBooks(bool includeAllCfgBooks)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                BagMgr bag = Singleton<BagMgr>.Ins;
                if (includeAllCfgBooks && Cfg.BookCfgMap != null)
                {
                    foreach (var kv in Cfg.BookCfgMap)
                    {
                        if (!bag.HasBook(kv.Key))
                            bag.AddBook(kv.Key);
                    }
                }

                List<BagData> books = bag.GetBagDatas(3, false);
                int done = 0;
                if (books != null)
                {
                    for (int i = 0; i < books.Count; i++)
                    {
                        BookData bd = books[i] as BookData;
                        if (bd != null && bd.state != BookState.Read)
                        {
                            bd.cur = bd.max;
                            bd.state = BookState.Understanding;
                            try
                            {
                                bag.UnderstandingBook(bd.id, _tips: false);
                                done++;
                            }
                            catch { }
                        }
                    }
                }
                EventMgr.Send(902);
                ModState.SetStatus($"已一键读满并领悟 {done} 本书籍", source: "书库");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("批量领悟书籍异常: " + ex.Message, isError: true, source: "书库");
            }
        }

        public static void MaxCurrentThemeReading()
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            ThemeReadData theme = Singleton<BagMgr>.Ins.GetThemeData(false);
            if (theme == null || theme.curTheme <= 0)
            {
                ModState.SetStatus("当前未开启任何主题阅读", isError: true, source: "书库");
                return;
            }
            theme.curPage = theme.maxPage;
            EventMgr.Send(105);
            EventMgr.Send(902);
            ModState.SetStatus($"当前主题阅读 #{theme.curTheme} 已读满 ({theme.curPage:F1}/{theme.maxPage:F1})", source: "书库");
        }

        // =====================================================================
        // Tab 7: 机制实验室（探索49节点 / 价值观 / 方法论 / 人生观 / 推理社 / 原生控制台）
        // =====================================================================

        public static int CountUnlockedExploreTotal(ExploreData ed)
        {
            if (ed == null || Cfg.ExploreCfgMap == null) return 0;
            int count = 0;
            foreach (var kv in Cfg.ExploreCfgMap)
            {
                if (ed.IsUnlock(kv.Key, _includeBefore: true))
                    count++;
            }
            return count;
        }

        public static void UnlockAllExploreNodes()
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            ModState.SuppressBatchHintPopups = true;
            try
            {
                ExploreData ed = Singleton<RoleMgr>.Ins.GetExploreData();
                if (ed.datas == null) ed.datas = new Dictionary<string, int>();

                // 清理旧版本可能写入的无效 dbg_* 键
                List<string> badKeys = new List<string>();
                foreach (var kv in ed.datas)
                {
                    if (kv.Key != null && kv.Key.StartsWith("dbg_"))
                        badKeys.Add(kv.Key);
                }
                for (int i = 0; i < badKeys.Count; i++)
                    ed.datas.Remove(badKeys[i]);

                // 按等级整理真实探索节点 ID
                List<int> lv1Ids = new List<int>();
                List<int> lv2Ids = new List<int>();
                List<int> lv3Ids = new List<int>();
                int newlyEffected = 0;

                foreach (var kv in Cfg.ExploreCfgMap)
                {
                    int id = kv.Key;
                    ExploreCfg cfg = kv.Value;
                    if (cfg.lv == 1) lv1Ids.Add(id);
                    else if (cfg.lv == 2) lv2Ids.Add(id);
                    else if (cfg.lv == 3) lv3Ids.Add(id);

                    if (!Singleton<RoleMgr>.Ins.IsExploreUnlockBefore(id))
                    {
                        Singleton<RoleMgr>.Ins.AddExploreId(id);
                        CommonEvtMgr.RunEffector(cfg.effect, null, 0, 0, cfg.title, 1f, _isInc: true);
                        newlyEffected++;
                    }
                }
                lv1Ids.Sort();
                lv2Ids.Sort();
                lv3Ids.Sort();

                // 补全全部 4 棵探索金字塔树（28 个真实树槽，含 root_node_1~4；若当前打开了 ExploreView 则顺带合并动态发现的槽位键）
                List<string> lv1SlotKeys = new List<string>(ExploreLv1Keys);
                List<string> lv2SlotKeys = new List<string>(ExploreLv2Keys);
                List<string> lv3SlotKeys = new List<string>(ExploreLv3Keys);
                View.Main.ExploreView openExploreView = null;
                try
                {
                    openExploreView = UIMgr.GetOpeningView<View.Main.ExploreView>();
                    if (openExploreView != null && FiExploreLvItems?.GetValue(openExploreView) is System.Collections.IDictionary lvDict)
                    {
                        foreach (object kObj in lvDict.Keys)
                        {
                            if (!(kObj is string key) || string.IsNullOrEmpty(key)) continue;
                            int klv = ExploreData.KeyToLv(key);
                            if (klv == 1 && !lv1SlotKeys.Contains(key)) lv1SlotKeys.Add(key);
                            else if (klv == 2 && !lv2SlotKeys.Contains(key)) lv2SlotKeys.Add(key);
                            else if (klv == 3 && !lv3SlotKeys.Contains(key)) lv3SlotKeys.Add(key);
                        }
                    }
                }
                catch { }

                HashSet<int> usedInTree = new HashSet<int>(ed.datas.Values);
                int filledSlots = 0;
                filledSlots += FillExploreTreeSlots(ed.datas, lv1SlotKeys, lv1Ids, usedInTree);
                filledSlots += FillExploreTreeSlots(ed.datas, lv2SlotKeys, lv2Ids, usedInTree);
                filledSlots += FillExploreTreeSlots(ed.datas, lv3SlotKeys, lv3Ids, usedInTree);

                int totalSlots = lv1SlotKeys.Count + lv2SlotKeys.Count + lv3SlotKeys.Count;
                EventMgr.Send(23001);
                try
                {
                    if (openExploreView != null) openExploreView.Refresh();
                }
                catch { }

                ModState.SetStatus($"已点亮全部 {Cfg.ExploreCfgMap.Count} 项探索效果（本次新增 {newlyEffected} 项，同步补全 4 棵树 {filledSlots} 槽，当前树槽 {ed.datas.Count}/{totalSlots}）", source: "探索");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("点亮探索节点失败: " + ex.Message, isError: true, source: "探索");
            }
            finally
            {
                ModState.SuppressBatchHintPopups = false;
            }
        }

        private static int FillExploreTreeSlots(Dictionary<string, int> datas, IList<string> keys, List<int> candidateIds, HashSet<int> usedInTree)
        {
            int filled = 0;
            int cursor = 0;
            for (int i = 0; i < keys.Count; i++)
            {
                string key = keys[i];
                if (datas.ContainsKey(key) && datas[key] > 0) continue;

                int pick = -1;
                while (cursor < candidateIds.Count)
                {
                    int cand = candidateIds[cursor++];
                    if (!usedInTree.Contains(cand))
                    {
                        pick = cand;
                        break;
                    }
                }
                if (pick < 0 && candidateIds.Count > 0)
                    pick = candidateIds[i % candidateIds.Count];

                if (pick > 0)
                {
                    datas[key] = pick;
                    usedInTree.Add(pick);
                    filled++;
                }
            }
            return filled;
        }

        public static void ResetExploreNodes()
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            ExploreData ed = Singleton<RoleMgr>.Ins.GetExploreData();
            ed.datas?.Clear();
            EventMgr.Send(23001);
            try
            {
                View.Main.ExploreView view = UIMgr.GetOpeningView<View.Main.ExploreView>();
                if (view != null) view.Refresh();
            }
            catch { }
            ModState.SetStatus("已清空当前探索金字塔树槽记录（注：已生效的永久加成建议配合快照回档还原）", source: "探索");
        }

        public static void ActivateAllValueviews()
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            ModState.SuppressBatchHintPopups = true;
            try
            {
                ValueviewData vv = Singleton<RoleMgr>.Ins.GetValueviewData();
                vv.unlock = true;
                int cnt = 0;
                foreach (var kv in Cfg.ValueviewCfgMap)
                {
                    if (!vv.IsValueviewActivated(kv.Key))
                    {
                        vv.restUpgradeCnt = Math.Max(vv.restUpgradeCnt, 1);
                        vv.ActivateValueview(kv.Key);
                        cnt++;
                    }
                }
                ModState.SetStatus($"已静默激活 {cnt} 项价值观节点（当前已激活 {vv.GetActiveCnt()} 项）", source: "价值观");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("激活价值观失败: " + ex.Message, isError: true, source: "价值观");
            }
            finally
            {
                ModState.SuppressBatchHintPopups = false;
            }
        }

        public static void AddValueviewPoints(int delta)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            ValueviewData vv = Singleton<RoleMgr>.Ins.GetValueviewData();
            vv.unlock = true;
            vv.restUpgradeCnt += delta;
            vv.restEnhanceCnt += delta;
            vv.restForgetCnt += delta;
            vv.restDissCnt += delta;
            ModState.SetStatus($"价值观升级/强化/遗忘/批判点数各 +{delta}（当前升级点 {vv.restUpgradeCnt}）", source: "价值观");
        }

        public static void ResetAllValueviews()
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            ModState.SuppressBatchHintPopups = true;
            try
            {
                ValueviewData vv = Singleton<RoleMgr>.Ins.GetValueviewData();
                int removed = 0;
                foreach (var kv in Cfg.ValueviewCfgMap)
                {
                    if (vv.IsValueviewActivated(kv.Key))
                    {
                        vv.restForgetCnt = Math.Max(vv.restForgetCnt, 1);
                        vv.ForgetVlaueview(kv.Key);
                        removed++;
                    }
                }
                ModState.SetStatus($"已静默遗忘并重置 {removed} 项价值观节点", source: "价值观");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("重置价值观失败: " + ex.Message, isError: true, source: "价值观");
            }
            finally
            {
                ModState.SuppressBatchHintPopups = false;
            }
        }

        public static void AddStudyMethodPoints(int delta)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            StudyData study = Singleton<RoleMgr>.Ins.GetStudyData();
            study.AddUpgradeCnt(delta);
            study.restEnhanceCnt += delta;
            study.restForgetCnt += delta;
            study.restDissCnt += delta;
            ModState.SetStatus($"方法论升级/强化/遗忘/批判点数各 +{delta}（当前升级点 {study.restUpgradeCnt}）", source: "方法论");
        }

        public static void ActivateAllStudyMethods()
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            ModState.SuppressBatchHintPopups = true;
            try
            {
                StudyData study = Singleton<RoleMgr>.Ins.GetStudyData();
                int cnt = 0;
                foreach (var kv in Cfg.StudyMethodCfgMap)
                {
                    if (!study.IsStudyMethodUnlock(kv.Key))
                    {
                        study.restUpgradeCnt = Math.Max(study.restUpgradeCnt, 1);
                        study.ActiveMethod(kv.Key);
                        cnt++;
                    }
                }
                ModState.SetStatus($"已静默批量激活 {cnt} 项学习方法论（当前已解锁 {study.GetStudyMethodUnlockCnt()} 项）", source: "方法论");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("激活方法论失败: " + ex.Message, isError: true, source: "方法论");
            }
            finally
            {
                ModState.SuppressBatchHintPopups = false;
            }
        }

        public static void ResetAllStudyMethods()
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            ModState.SuppressBatchHintPopups = true;
            try
            {
                StudyData study = Singleton<RoleMgr>.Ins.GetStudyData();
                if (FiStudyMethods?.GetValue(study) is List<MethodData> list)
                {
                    int cnt = list.Count;
                    for (int i = list.Count - 1; i >= 0; i--)
                    {
                        study.restForgetCnt = Math.Max(study.restForgetCnt, 1);
                        study.ForgetStudyMethod(list[i].srcId);
                    }
                    ModState.SetStatus($"已静默遗忘重置 {cnt} 项方法论并卸载对应 Buff", source: "方法论");
                }
            }
            catch (Exception ex)
            {
                ModState.SetStatus("重置方法论失败: " + ex.Message, isError: true, source: "方法论");
            }
            finally
            {
                ModState.SuppressBatchHintPopups = false;
            }
        }

        /// <summary>
        /// 按当前已解锁的 memories 列表重新统计并回填 RenshengguanData.points（供 CanUnlockType / RenshengguanUnlock / 技能树前置判定读取）。
        /// </summary>
        private static void SyncRenshengguanPointsFromMemories(RenshengguanData rsg)
        {
            if (rsg == null || FiRsgPoints == null) return;
            Dictionary<int, int> pts = FiRsgPoints.GetValue(rsg) as Dictionary<int, int>;
            if (pts == null)
            {
                pts = new Dictionary<int, int>();
                FiRsgPoints.SetValue(rsg, pts);
            }
            pts.Clear();
            if (rsg.memories == null || Cfg.RenshengguanMemoryCfgMap == null) return;

            for (int i = 0; i < rsg.memories.Count; i++)
            {
                int memId = rsg.memories[i].id;
                if (Cfg.RenshengguanMemoryCfgMap.TryGetValue(memId, out RenshengguanMemoryCfg mc))
                {
                    if (!pts.ContainsKey(mc.type)) pts[mc.type] = 1;
                    else pts[mc.type]++;
                }
            }
        }

        private static void ClearRenshengguanActiveEffects(RenshengguanData rsg)
        {
            if (rsg == null) return;
            if (FiRsgTypeEffect?.GetValue(rsg) is List<ulong> uids && uids.Count > 0)
            {
                Singleton<RoleMgr>.Ins.RemoveEffect(uids);
                uids.Clear();
            }
            if (FiRsgSkills?.GetValue(rsg) is Dictionary<int, RenshengguanSkillData> skills && skills.Count > 0)
            {
                foreach (var kv in skills)
                {
                    if (kv.Value != null && kv.Value.uids != null && kv.Value.uids.Count > 0)
                        Singleton<RoleMgr>.Ins.RemoveEffect(kv.Value.uids);
                }
                skills.Clear();
            }
        }

        public static void SetRenshengguanRoute(int typeId)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                RenshengguanData rsg = Singleton<RoleMgr>.Ins.GetRenshengguanData();
                if (typeId == 0)
                {
                    // 未定(0) 不在 RenshengguanTypeCfgMap 中，严禁调用 SelectType(0)；改为安全清理已激活状态并回填各路线记忆点数
                    ClearRenshengguanActiveEffects(rsg);
                    FiRsgType?.SetValue(rsg, 0);
                    FiRsgLevel?.SetValue(rsg, 0);
                    FiRsgRestUpgrade?.SetValue(rsg, 0);
                    rsg.openViewInThisRound = false;
                    SyncRenshengguanPointsFromMemories(rsg);
                    EventMgr.Send(19001);
                    EventMgr.Send(302);
                    EventMgr.Send(105);
                    ModState.SetStatus($"已切回 未定(0) 并回填记忆点数（进步{rsg.GetPoint(1)}/陪伴{rsg.GetPoint(2)}/责任{rsg.GetPoint(3)}/洒脱{rsg.GetPoint(4)}），可在原生界面正常点击【开启】", source: "人生观");
                    return;
                }

                if (Cfg.RenshengguanTypeCfgMap == null || !Cfg.RenshengguanTypeCfgMap.ContainsKey(typeId))
                {
                    ModState.SetStatus($"无效的人生观路线 Type={typeId}", isError: true, source: "人生观");
                    return;
                }

                SyncRenshengguanPointsFromMemories(rsg);
                rsg.SelectType(typeId);
                rsg.AddUpgradeCnt(5);
                string title = Cfg.RenshengguanTypeCfgMap[typeId].title;
                ModState.SetStatus($"人生观路线已切换至 {title}({typeId}) 并附加 5 点升级次数", source: "人生观");
            }
            catch (Exception ex)
            {
                ModSelfCheck.ReportException($"SetRenshengguanRoute({typeId})", ex);
            }
        }

        public static void UnlockAllMemories()
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                RenshengguanData rsg = Singleton<RoleMgr>.Ins.GetRenshengguanData();
                int cnt = 0;
                if (Cfg.RenshengguanMemoryCfgMap != null)
                {
                    foreach (var kv in Cfg.RenshengguanMemoryCfgMap)
                    {
                        if (!rsg.HasMemory(kv.Key))
                        {
                            rsg.AddMemory(kv.Key, _toast: false);
                            cnt++;
                        }
                    }
                }
                // 无论记忆是否早已存在，均按 memories 全量重算并回填 points，修复历史重置导致的计数归零
                SyncRenshengguanPointsFromMemories(rsg);
                if (rsg.Type < 0 && rsg.GetCanUnlockType() > 0)
                {
                    FiRsgType?.SetValue(rsg, 0);
                }
                EventMgr.Send(19001);
                EventMgr.Send(105);
                ModState.SetStatus($"已静默解锁全部记忆（本次新增 {cnt} / 总计 {rsg.GetMemoryCnt()} | 点数: 进步{rsg.GetPoint(1)}/陪伴{rsg.GetPoint(2)}/责任{rsg.GetPoint(3)}/洒脱{rsg.GetPoint(4)}）", source: "人生观");
            }
            catch (Exception ex)
            {
                ModSelfCheck.ReportException("UnlockAllMemories", ex);
            }
        }

        public static void ResetRenshengguan()
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                RenshengguanData rsg = Singleton<RoleMgr>.Ins.GetRenshengguanData();
                ClearRenshengguanActiveEffects(rsg);
                FiRsgLevel?.SetValue(rsg, 0);
                FiRsgRestUpgrade?.SetValue(rsg, 0);
                rsg.openViewInThisRound = false;
                // 重置路线但保留已解锁记忆，并立即根据 memories 重新回填 points（避免 points=0 导致原生界面提示 0/3）
                SyncRenshengguanPointsFromMemories(rsg);
                int nextType = rsg.GetCanUnlockType() > 0 ? 0 : -1;
                FiRsgType?.SetValue(rsg, nextType);
                EventMgr.Send(19001);
                EventMgr.Send(302);
                EventMgr.Send(105);
                ModState.SetStatus($"人生观已重置至 {(nextType == 0 ? "未定(0·可开启)" : "未解锁(-1)")}，并按现有记忆回填点数（进步{rsg.GetPoint(1)}/陪伴{rsg.GetPoint(2)}/责任{rsg.GetPoint(3)}/洒脱{rsg.GetPoint(4)}）", source: "人生观");
            }
            catch (Exception ex)
            {
                ModSelfCheck.ReportException("ResetRenshengguan", ex);
            }
        }

        public static void ModifyClubAttr(int attrId, float delta)
        {
            Role role = GameActions.GetMainRole();
            if (role == null) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            role.UpdateAttr(attrId, delta);
            ModState.SetStatus($"[推理社] {GameActions.GetAttrName(attrId)}({attrId}) {(delta >= 0 ? "+" : "")}{delta:F1} → 当前 {role.GetAttr(attrId):F1}", source: "推理社");
        }

        private static void UnloadClubDepartmentEffects(ClubDepartmentData dep)
        {
            if (dep == null) return;
            try
            {
                Role role = GameActions.GetMainRole();
                if (role == null) return;
                if (FiClubDeptEffectUids?.GetValue(dep) is List<ulong> effUids && effUids.Count > 0)
                    role.RemoveEffect(effUids);
                if (FiClubDeptRewardUids?.GetValue(dep) is List<ulong> rewUids && rewUids.Count > 0)
                    role.RemoveEffect(rewUids);
            }
            catch { }
        }

        public static void CreateClubDepartment(int slotIdx, int deptId)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                ClubData club = Singleton<RoleMgr>.Ins.GetClubData();
                slotIdx = Mathf.Clamp(slotIdx, 0, 4);
                ClubDepartmentData oldDep = club.GetDepartmentByIdx(slotIdx);
                if (oldDep != null)
                    UnloadClubDepartmentEffects(oldDep);
                club.CreateDepartment(slotIdx, deptId);
                string dname = (Cfg.ClubDepartmentCfgMap != null && Cfg.ClubDepartmentCfgMap.TryGetValue(deptId, out ClubDepartmentCfg cdc)) ? cdc.name : $"部门#{deptId}";
                ModState.SetStatus($"[推理社] 已在槽位 {slotIdx + 1} 设立部门 [{deptId}] {dname}", source: "推理社");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("设立推理社部门失败: " + ex.Message, isError: true, source: "推理社");
            }
        }

        public static void ClearClubDepartment(int slotIdx)
        {
            if (!GameActions.IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            try
            {
                ClubData club = Singleton<RoleMgr>.Ins.GetClubData();
                slotIdx = Mathf.Clamp(slotIdx, 0, 4);
                ClubDepartmentData oldDep = club.GetDepartmentByIdx(slotIdx);
                if (oldDep == null)
                {
                    ModState.SetStatus($"[推理社] 槽位 {slotIdx + 1} 当前为空槽", source: "推理社");
                    return;
                }
                string dname = (Cfg.ClubDepartmentCfgMap != null && Cfg.ClubDepartmentCfgMap.TryGetValue(oldDep.id, out ClubDepartmentCfg cdc)) ? cdc.name : $"部门#{oldDep.id}";
                UnloadClubDepartmentEffects(oldDep);
                club.departments[slotIdx] = null;
                EventMgr.Send(28001);
                EventMgr.Send(10002);
                ModState.SetStatus($"[推理社] 已清空槽位 {slotIdx + 1} 的部门 [{oldDep.id}] {dname} 并卸载加成", source: "推理社");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("清空推理社部门失败: " + ex.Message, isError: true, source: "推理社");
            }
        }

        public static void ExecuteNativeConsoleCommand(string rawCmd)
        {
            if (string.IsNullOrWhiteSpace(rawCmd)) return;
            string trimmed = rawCmd.Trim();
            ModState.AppendLog("控制台>>", trimmed, false);

            if (DebugMgr.Ins == null)
            {
                ModState.SetStatus("DebugMgr 未就绪，无法执行控制台指令", isError: true, source: "控制台");
                return;
            }

            try
            {
                string[] parts = trimmed.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 0) return;

                // 本地二次拦截 ach -c
                if (parts[0] == "ach")
                {
                    ModState.BlockedDangerousCmds++;
                    ModState.SetStatus("高危指令 ach -c 已被永久屏蔽，防止清空 Steam 成就！", isError: true, source: "控制台");
                    return;
                }

                DebugMgr.Ins.InputConsole(parts);
                ModState.SetStatus("已提交原生指令: " + trimmed, source: "控制台");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("执行原生指令异常: " + ex.Message, isError: true, source: "控制台");
            }
        }
    }
}

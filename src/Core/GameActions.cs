using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Config;
using GenUI.Common;
using HarmonyLib;
using Sdk;
using TheEntity;
using UnityEngine;
using View.Evt;
using View.Main;
using View.Record;
using View.TheAction;

namespace StudentAgeDebugMod.Core
{
    public enum SearchCatalogType
    {
        Event,
        Talk,
        CG,
        PhoneMsg
    }

    public sealed class SearchEntry
    {
        public int Id;
        public string Title;
        public string Subtitle;
        public string SearchBlob;
        public int ExtraInt;      // EvtCfg.type 或 CGCfg.startTalks[0]
        public int ParentEvtId;   // 对 Talk 自动反查的所属 EvtId（0表示独立/未关联）
        public string ParentEvtTitle;
        public bool HasBranchOptions;
    }

    public sealed class MonitorSnapshot
    {
        public bool Valid;
        public int Round;
        public int Year;
        public string SeasonName;
        public int Grade;
        public int GradeState;
        public string StageName;

        // 核心三维 (1 智力, 2 情商, 4 体魄)
        public float[] AttrVal = new float[3];
        public float[] AttrBase = new float[3];
        public float[] AttrMax = new float[3];
        public int[] AttrRank = new int[3];
        public float[] AttrTotalMul = new float[3];

        // 专精反锁状态
        public List<int> ZhuanJingAttrIds = new List<int>();
        public bool IsSpecialtyLockActive;
        public int PrimarySpecialtyAttrId;
        public int PrimarySpecialtyRank;
        public float SpecialtyLockCap;
        public float NextSpecialtyRate;

        // 学习效率与连学计数
        public float StudyEfficiency;
        public int StudyCntThisRound;
        public int FreeStudyUsedThisRound;
        public int EnableFreeStudyCnt;
        public bool DoReviewThisRound;
        public bool DoHomeworkThisRound;
        public int ClassAnswerErrorCnt;
        public float TotalEstimatedScore;
        public float GaoKaoAddScore;
        public readonly List<string> CourseLines = new List<string>();

        // 资源与隐藏属性
        public float Energy;
        public float EnergyRestore;
        public float EnergyCap; // 精力恢复上限 (attr 9)
        public float Mood;
        public float Pressure;
        public float Motivation;
        public float StrategyPoint;
        public float Money;
        public readonly List<string> HiddenAttrLines = new List<string>();
    }

    public static class GameActions
    {
        private static readonly FieldInfo FiZhuanJingAttrs = AccessTools.Field(typeof(Role), "zhuanJingAttrs");
        private static readonly FieldInfo FiAttrRanks = AccessTools.Field(typeof(Role), "AttrRanks");
        private static readonly FieldInfo FiShopModel = AccessTools.Field(typeof(ShopMgr), "model");
        private static readonly FieldInfo FiUIMgrIns = AccessTools.Field(typeof(UIMgr), "ins");
        private static readonly FieldInfo FiUIMgrViewDict = AccessTools.Field(typeof(UIMgr), "viewDict");
        private static readonly FieldInfo FiUIMgrMask = AccessTools.Field(typeof(UIMgr), "mask");
        private static readonly FieldInfo FiTopViewRoleItem = AccessTools.Field(typeof(TopView), "roleItem");
        private static readonly FieldInfo FiMainViewActionPanel = AccessTools.Field(typeof(MainView), "actionPanel");
        private static readonly FieldInfo FiMainViewMainRole = AccessTools.Field(typeof(MainView), "mainRole");

        private static readonly HashSet<string> CorePreservedViewNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "View.Main.MainView",
            "View.Main.TopView",
            "View.Main.HotkeyView",
            "View.Main.EntryView"
        };

        private static readonly string[] OrphanPopupNameTokens =
        {
            "ActionTalkView",
            "ActionHintView",
            "ActionResultView",
            "ActionResultClubView",
            "CommonHintView",
            "CommonComfirmView",
            "CommonConfirmView",
            "CommonTalkView",
            "SocialHintView",
            "RewardSelectView",
            "StateEvtView",
            "NewTalkView",
            "CGView",
            "CG3View",
            "WritingDiaryView",
            "DIYCraftView",
            "DetailView",
            "DetailZhuangchangView",
            "EndingView",
            "ShareView",
            "EndingDatingView",
            "EndCreditView",
            "PhonePageMsgView",
            "LoadingView"
        };

        public static readonly int[] ThreeAttrIds = { 1, 2, 4 };
        public static readonly string[] ThreeAttrNames = { "智力", "情商", "体魄" };

        private static readonly int[] KeyHiddenAttrIds =
        {
            501, 502, 503, 504, 505, 506, 507, 508, 509, 510,
            9000, 9007, 9008, 9009, 9010, 9011
        };

        private static Dictionary<SearchCatalogType, List<SearchEntry>> _searchCache;
        private static bool _searchCacheIncludesDlc;
        public static int SearchCacheVersion { get; private set; }

        public static bool IsInGame()
        {
            return Game.GetGameState() == GameState.Running
                && Singleton<RoleMgr>.Ins != null
                && Singleton<RoleMgr>.Ins.GetRole() != null;
        }

        public static Role GetMainRole()
        {
            if (!IsInGame()) return null;
            return Singleton<RoleMgr>.Ins.GetRole(0);
        }

        public static bool IsDlcChuyangLoaded()
        {
            try
            {
                return Singleton<DLCCtrl>.Ins != null && Singleton<DLCCtrl>.Ins.IsDLCLoaded(DLC_IDX.Chuyang);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// 真实精力上限口径：优先取 精力恢复上限 (attr 9，如 201.7)，而非自然恢复量 (attr 8，如 190)
        /// </summary>
        public static float GetEnergyRealCap(Role role)
        {
            if (role == null) return 100f;
            float cap = role.GetAttr(9);
            if (cap > 0f) return cap;
            return Mathf.Max(role.GetAttr(8), 100f);
        }

        public static string GetAttrName(int attrId)
        {
            if (Cfg.PersonAttrCfgMap != null && Cfg.PersonAttrCfgMap.TryGetValue(attrId, out PersonAttrCfg cfg))
            {
                string n = cfg.Name();
                if (!string.IsNullOrEmpty(n)) return n;
                if (cfg.name != null && cfg.name.Count > 0 && !string.IsNullOrEmpty(cfg.name[0]))
                    return cfg.name[0];
            }
            return "属性#" + attrId;
        }

        public static string GetNpcName(int npcId)
        {
            if (npcId == 0) return "主角";
            if (Cfg.PersonCfgMap != null && Cfg.PersonCfgMap.TryGetValue(npcId, out PersonCfg cfg) && !string.IsNullOrEmpty(cfg.name))
                return cfg.name;
            return "NPC#" + npcId;
        }

        // =====================================================================
        // 状态安全校验与紧急弹窗关闭
        // =====================================================================

        public static bool IsSafeToTriggerStory(out string reason)
        {
            if (!IsInGame())
            {
                reason = "未进入游戏对局（当前在标题页或未加载完成）";
                return false;
            }

            if (Singleton<RoundMgr>.Ins == null || Singleton<RoundMgr>.Ins.RoundState != RoundState.FinishPrepare)
            {
                reason = "当前正在回合切换/结算过场中";
                return false;
            }

            if (UIMgr.IsShowingMask() || UIMgr.IsViewOpeningOrOpened<LoadingView>())
            {
                reason = "当前存在全屏遮罩或 Loading 界面";
                return false;
            }

            if (UIMgr.IsViewOpened<NewTalkView>() || UIMgr.IsViewOpened<StateEvtView>() || UIMgr.IsViewOpened<CGView>())
            {
                reason = "当前已有对话/事件/CG 界面打开，请先走完或点击【强制关闭当前卡死弹窗】";
                return false;
            }

            if (UIMgr.IsViewOpened<EndingView>() || UIMgr.IsViewOpened<EntryView>())
            {
                reason = "当前处于结局或系统菜单界面";
                return false;
            }

            MainView mainView = UIMgr.GetOpeningView<MainView>();
            if (mainView == null || !UIMgr.IsTopView(mainView))
            {
                BaseView top = UIMgr.GetTopView();
                string topName = top != null ? top.GetType().Name : "无";
                reason = $"当前顶层界面为 {topName}（非主界面 MainView）";
                return false;
            }

            reason = "主界面空闲，可安全触发";
            return true;
        }

        /// <summary>
        /// 检测当前游戏是否正处于对话、剧情演出、CG 预览、手机通话或模态遮罩/过场加载中。
        /// 供「剧情时自动隐藏控制台，彻底结束后自动恢复弹出」状态机使用。
        /// </summary>
        public static bool IsStoryOrModalActive()
        {
            try
            {
                if (!IsInGame()) return false;
                if (ModState.IsCustomCgPreviewActive) return true;

                if (UIMgr.IsViewOpeningOrOpened<NewTalkView>()
                    || UIMgr.IsViewOpeningOrOpened<StateEvtView>()
                    || UIMgr.IsViewOpeningOrOpened<CGView>()
                    || UIMgr.IsViewOpeningOrOpened<CG3View>()
                    || UIMgr.IsViewOpeningOrOpened<LoadingView>()
                    || UIMgr.IsViewOpeningOrOpened<PhoneView>())
                {
                    return true;
                }

                if (UIMgr.IsShowingMask()) return true;

                if (Singleton<CommonEvtMgr>.Ins != null && Singleton<CommonEvtMgr>.Ins.GetEvtCntInQueue() > 0)
                    return true;

                if (Singleton<RoundMgr>.Ins != null && Singleton<RoundMgr>.Ins.RoundState != RoundState.FinishPrepare)
                    return true;
            }
            catch { }
            return false;
        }

        public static void ResetTopViewL2DIfPresent()
        {
            try
            {
                TopView topView = UIMgr.GetOpeningView<TopView>();
                if (topView == null) return;
                Cell_NewTalkRoleItemUI roleItem = FiTopViewRoleItem?.GetValue(topView) as Cell_NewTalkRoleItemUI;
                if (roleItem != null && roleItem.l2d_role != null)
                {
                    if (ModHarmonyPatches.IsL2DModelAlive(roleItem.l2d_role))
                    {
                        try { roleItem.l2d_role.Destroy(); } catch { }
                    }
                    ModHarmonyPatches.ResetBrokenL2DModelState(roleItem.l2d_role);
                }
            }
            catch { }
        }

        /// <summary>
        /// 校验并自愈 TopView / MainView / ActionView 状态（修复异步初始化竞态、L2D 损坏或 OnOpen 中断导致的顶栏消失与家具交互 NRE）
        /// </summary>
        public static bool EnsureMainAndTopViewHealthy()
        {
            if (!IsInGame()) return false;
            bool repaired = false;
            try
            {
                // 1. 恢复/刷新 TopView 及其 L2D 与顶部状态栏
                TopView topView = UIMgr.GetOpeningView<TopView>();
                if (topView == null || topView.gameObject == null)
                {
                    UIMgr.OpenView<TopView>(UILayerType.None, null, Array.Empty<object>());
                    repaired = true;
                }
                else
                {
                    Cell_NewTalkRoleItemUI roleItem = FiTopViewRoleItem?.GetValue(topView) as Cell_NewTalkRoleItemUI;
                    if (roleItem != null && roleItem.l2d_role != null && !ModHarmonyPatches.IsL2DModelAlive(roleItem.l2d_role))
                    {
                        ModHarmonyPatches.ResetBrokenL2DModelState(roleItem.l2d_role);
                    }
                    if (topView.mask != null) topView.mask.gameObject.SetActive(false);
                    if (topView.group_top != null && !topView.group_top.gameObject.activeSelf)
                    {
                        topView.group_top.gameObject.SetActive(true);
                        repaired = true;
                    }
                    if (topView.group_base != null && !topView.group_base.gameObject.activeSelf)
                    {
                        topView.group_base.gameObject.SetActive(true);
                        repaired = true;
                    }
                }

                // 2. 恢复 MainView（补全中断时丢失的 mainRole、隐藏残留白块过渡遮罩 mask、重拉未就绪的 ActionView）
                MainView mainView = UIMgr.GetOpeningView<MainView>();
                if (mainView != null && mainView.gameObject != null)
                {
                    if (FiMainViewMainRole?.GetValue(mainView) == null)
                    {
                        FiMainViewMainRole?.SetValue(mainView, Singleton<RoleMgr>.Ins.GetRole());
                        repaired = true;
                    }
                    if (mainView.mask != null && mainView.mask.gameObject.activeSelf)
                    {
                        mainView.mask.gameObject.SetActive(false);
                        repaired = true;
                    }
                    if (mainView.canvasgroup_ui != null)
                    {
                        mainView.canvasgroup_ui.alpha = 1f;
                        mainView.canvasgroup_ui.interactable = true;
                        mainView.canvasgroup_ui.blocksRaycasts = true;
                    }

                    ActionView actionPanel = FiMainViewActionPanel?.GetValue(mainView) as ActionView;
                    if (actionPanel != null)
                    {
                        if (actionPanel.gameObject == null || actionPanel.group_study == null || actionPanel.group_content == null)
                        {
                            if (actionPanel.viewState == ViewState.Init || actionPanel.viewState == ViewState.Closed)
                            {
                                try { actionPanel.Show(); repaired = true; } catch { }
                            }
                        }
                        else
                        {
                            // 若手机遮罩卡住导致顶栏被 MainView.GetInfo() 隐藏，强制重置手机主页并收起动作面板
                            PhoneView pv = ModHarmonyPatches.FiActionPhoneView?.GetValue(actionPanel) as PhoneView;
                            if (pv != null && pv.gameObject != null)
                            {
                                try { pv.ShowHomePage(false); } catch { }
                                if (pv.btn_mask != null) pv.btn_mask.gameObject.SetActive(false);
                                if (pv.mask != null) pv.mask.gameObject.SetActive(false);
                                if (pv.mask_top != null) pv.mask_top.gameObject.SetActive(false);
                            }
                            try { actionPanel.HideAll(); } catch { }
                            if (actionPanel.group_content != null)
                                actionPanel.group_content.gameObject.SetActive(false);
                            try { ModHarmonyPatches.FiActionCurShowGroup?.SetValue(actionPanel, -1); } catch { }
                        }
                    }

                    try { mainView.Refresh(); } catch { }
                }

                // 3. 再次刷新 TopView，确保顶栏按最新 MainView.GetInfo() 完整显示
                topView = UIMgr.GetOpeningView<TopView>();
                if (topView != null && topView.gameObject != null)
                {
                    try { topView.Refresh(); } catch { }
                    if (topView.group_top != null) topView.group_top.gameObject.SetActive(true);
                }
            }
            catch { }
            return repaired;
        }

        public static void EmergencyCloseStuckPopups(bool silent = false)
        {
            int closedViews = 0;
            int destroyedOrphans = 0;
            bool clearedPhone = false;
            bool clearedMasks = false;
            try
            {
                ModState.IsCustomCgPreviewActive = false;

                // 1. 清空未弹出的批量结算/提示/成就弹窗队列
                if (Singleton<ToastCtrl>.Ins != null)
                {
                    Singleton<ToastCtrl>.Ins.Clear();
                    Singleton<ToastCtrl>.Ins.achQueue?.Clear();
                }

                // 2. 重置卡死的手机来电/电话气泡与挂起电话状态（抢救已保存坏状态的存档）
                if (IsInGame())
                {
                    try
                    {
                        TelephoneData tel = Singleton<RoleMgr>.Ins?.GetTelephoneData();
                        if (tel != null)
                        {
                            if (tel.phoneEvtId != 0)
                            {
                                tel.phoneEvtId = 0;
                                clearedPhone = true;
                            }
                            EventMgr.Send(14002);
                            EventMgr.Send(14001);
                        }
                        try { AudioMgrEx.PauseSceneSound(); } catch { }
                        MainView mv = UIMgr.GetOpeningView<MainView>();
                        if (mv != null && mv.btn_phone != null && mv.btn_phone.gameObject.activeSelf)
                        {
                            mv.btn_phone.gameObject.SetActive(false);
                            clearedPhone = true;
                        }
                    }
                    catch { }
                }

                // 3. 强关常见卡死弹窗/结局/日记/加载过渡/社团结算界面，并遍历 UIMgr 全部非核心活跃视图
                try { UIMgr.CloseView<LoadingView>(); } catch { }
                try { UIMgr.CloseView<PhoneView>(); } catch { }
                try { UIMgr.CloseView<View.Skill.WritingDiaryView>(); } catch { }
                try { UIMgr.CloseView<View.Skill.DIYCraftView>(); } catch { }
                try { UIMgr.CloseView<View.Main.DetailView>(); } catch { }
                try { UIMgr.CloseView<View.Main.EndingView>(); } catch { }
                try { UIMgr.CloseView<View.Main.ShareView>(); } catch { }
                try { UIMgr.CloseView<View.Main.EndingDatingView>(); } catch { }
                try { UIMgr.CloseView<View.Main.EndCreditView>(); } catch { }
                try { UIMgr.CloseView<View.Evt.CG3View>(); } catch { }

                object uiMgrIns = FiUIMgrIns?.GetValue(null);
                if (uiMgrIns != null && FiUIMgrViewDict?.GetValue(uiMgrIns) is Dictionary<string, BaseView> viewDict)
                {
                    var snapshotViews = new List<KeyValuePair<string, BaseView>>(viewDict);
                    for (int i = 0; i < snapshotViews.Count; i++)
                    {
                        string fullName = snapshotViews[i].Key;
                        BaseView bv = snapshotViews[i].Value;
                        if (bv == null || CorePreservedViewNames.Contains(fullName))
                            continue;

                        if (bv.viewState == ViewState.Opened || bv.viewState == ViewState.Loaded || bv.viewState == ViewState.Loading)
                        {
                            try
                            {
                                UIMgr.CloseView(bv, _sendCloseEvt: true, _closeInBackground: true);
                                closedViews++;
                            }
                            catch
                            {
                                try { bv.Destroy(); closedViews++; } catch { }
                            }
                        }
                    }
                }

                // 4. 兜底遍历全场景与 DontDestroyOnLoad 常驻 Canvas，清理孤儿残留弹窗/进度框节点
                Canvas[] allCanvases = Resources.FindObjectsOfTypeAll<Canvas>();
                for (int c = 0; c < allCanvases.Length; c++)
                {
                    Canvas cv = allCanvases[c];
                    if (cv == null || !cv.gameObject.scene.IsValid()) continue;
                    string cName = cv.gameObject.name;
                    if (cName == "StudentAgeDebugMod_InputBlockerCanvas" || cName == "DebugCanvas")
                        continue;

                    Transform[] children = cv.GetComponentsInChildren<Transform>(true);
                    for (int t = 0; t < children.Length; t++)
                    {
                        Transform tr = children[t];
                        if (tr == null || tr.gameObject == null || !tr.gameObject.activeInHierarchy)
                            continue;
                        string goName = tr.gameObject.name;
                        for (int k = 0; k < OrphanPopupNameTokens.Length; k++)
                        {
                            if (goName.IndexOf(OrphanPopupNameTokens[k], StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                try
                                {
                                    tr.gameObject.SetActive(false);
                                    UnityEngine.Object.Destroy(tr.gameObject);
                                    destroyedOrphans++;
                                }
                                catch { }
                                break;
                            }
                        }
                    }
                }

                // 5. 彻底清空 UIMgr 全屏遮罩（含 foreMaskXform，解除 UIMgr.IsShowingMask() 对原生 Esc 的封锁）与拦截层
                try
                {
                    if (uiMgrIns != null && FiUIMgrMask?.GetValue(uiMgrIns) is UIMask uiMask)
                    {
                        if ((uiMask.maskXform != null && uiMask.maskXform.gameObject.activeInHierarchy)
                            || (uiMask.foreMaskXform != null && uiMask.foreMaskXform.gameObject.activeInHierarchy))
                        {
                            clearedMasks = true;
                        }
                        uiMask.Clear();
                    }
                }
                catch { }
                try { UIMgr.HideMask(); } catch { }
                try { UIMgr.HideBlocker(); } catch { }
                try { UIMgr.SetMaskVisiable(false); } catch { }

                // 6. 重置卡住的剧情/模态输入锁、倍速与防穿透遮罩，恢复原生 Esc 系统菜单响应
                try { Game.LockDescView(false); } catch { }
                try { Game.TimeChange(1f); } catch { }
                Time.timeScale = 1f;
                try { Control.SwitchActionMapToUI(); } catch { }
                try { Control.ToggleActionMap(true); } catch { }
                try { DebugModRunner.ForceReleaseInputBlocker(); } catch { }

                // 7. 修复并重新激活顶部主界面状态栏 (TopView) 与主界面 (MainView / ActionView)
                bool hudRepaired = EnsureMainAndTopViewHealthy();

                if (!silent)
                {
                    var extras = new List<string>();
                    if (clearedPhone) extras.Add("已重置电话状态");
                    if (clearedMasks) extras.Add("已清全屏遮罩");
                    if (hudRepaired) extras.Add("已恢复顶栏与主界面");
                    string extraTxt = extras.Count > 0 ? "，" + string.Join("，", extras) : "";
                    ModState.SetStatus(
                        $"已清理卡死弹窗（关视图 {closedViews} 个，清残留 {destroyedOrphans} 个，已恢复 UI 输入与原生 Esc{extraTxt}）",
                        source: "弹窗清理");
                }
            }
            catch (Exception ex)
            {
                if (!silent)
                    ModState.SetStatus("清理卡死弹窗异常: " + ex.Message, isError: true, source: "弹窗清理");
            }
        }

        // =====================================================================
        // 快捷爽玩操作（精力统一使用 精力恢复上限 attr 9 且保留 1 位小数）
        // =====================================================================

        public static void ToggleOfficialDebug()
        {
            if (DebugMgr.Ins == null)
            {
                ModState.SetStatus("DebugMgr 尚未初始化", isError: true);
                return;
            }
            DebugMgr.Ins.enableDebug = !DebugMgr.Ins.enableDebug;
            ModState.SetStatus($"官方 Debug 模式已{(DebugMgr.Ins.enableDebug ? "开启（可用 ` 控制台 / F1小游戏必胜 / Alt跳对话）" : "关闭")}", source: "爽玩");
        }

        public static void OpenOfficialDebugRecordView()
        {
            if (!IsInGame())
            {
                ModState.SetStatus("请先进入对局再打开属性统计表", isError: true);
                return;
            }
            try
            {
                UIMgr.OpenView<DebugRecordView>(UILayerType.None, null, Array.Empty<object>());
                ModState.SetStatus("已打开官方属性收支统计面板 (DebugRecordView)", source: "爽玩");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("打开属性统计面板失败: " + ex.Message, isError: true);
            }
        }

        public static void FillEnergy()
        {
            Role role = GetMainRole();
            if (role == null) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            float cap = GetEnergyRealCap(role);
            role.SetAttr(7, cap);
            ModState.SetStatus($"精力已回满至恢复上限 {role.GetAttr(7):F1} (自然恢复 {role.GetAttr(8):F1})", source: "爽玩");
        }

        public static void ClearPressure()
        {
            Role role = GetMainRole();
            if (role == null) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            role.SetAttr(300, 0f);
            ModState.SetStatus("学习压力已清零 (0.0)", source: "爽玩");
        }

        public static void AddMoney(float delta)
        {
            Role role = GetMainRole();
            if (role == null) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            role.UpdateAttr(30, delta);
            ModState.SetStatus($"零花钱 +{delta:F1}（当前 {role.GetAttr(30):F1}）", source: "爽玩");
        }

        public static void AddMood(float delta)
        {
            Role role = GetMainRole();
            if (role == null) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            role.UpdateAttr(0, delta);
            ModState.SetStatus($"心情 +{delta:F1}（当前 {role.GetAttr(0):F1}）", source: "爽玩");
        }

        public static void AddMotivation(float delta)
        {
            Role role = GetMainRole();
            if (role == null) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            role.UpdateAttr(301, delta);
            ModState.SetStatus($"学习动力 +{delta:F1}（当前 {role.GetAttr(301):F1}）", source: "爽玩");
        }

        public static void AddExplorePoint(float delta)
        {
            Role role = GetMainRole();
            if (role == null) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            role.UpdateAttr(20, delta);
            ModState.SetStatus($"探索点 +{delta:F1}（当前 {role.GetAttr(20):F1}）", source: "爽玩");
        }

        /// <summary>
        /// 增强版强制刷新商店：先清空可移除货架并补满非单局限购库存，再触发真实重随；若限定商品已售罄则给出清晰提示
        /// </summary>
        public static void RefreshShop()
        {
            if (!IsInGame() || Singleton<ShopMgr>.Ins == null)
            {
                ModState.SetStatus("请先进入游戏对局", isError: true);
                return;
            }

            try
            {
                ShopModel model = FiShopModel?.GetValue(Singleton<ShopMgr>.Ins) as ShopModel;
                int removedCount = 0;
                if (model != null && model.datas != null)
                {
                    removedCount = model.datas.RemoveAll(d => d != null && d.canRemove);
                    // 对保留项中非单局限购的商品重置库存
                    for (int i = 0; i < model.datas.Count; i++)
                    {
                        ShopData sd = model.datas[i];
                        if (sd != null && Cfg.ShopCfgMap != null && Cfg.ShopCfgMap.TryGetValue(sd.id, out ShopCfg sc))
                        {
                            if (sc.limcount <= 0 && sd.cnt < sc.maxcount)
                                sd.cnt = sc.maxcount;
                        }
                    }
                }

                Singleton<ShopMgr>.Ins.RefreshShopDatas(_force: true);
                EventMgr.Send(1001);

                int buyableNow = 0;
                int limitedSoldOut = 0;
                if (model != null && model.datas != null)
                {
                    for (int i = 0; i < model.datas.Count; i++)
                    {
                        if (model.datas[i] != null && model.datas[i].showInThisYear && model.datas[i].cnt > 0)
                            buyableNow++;
                    }
                }

                if (Cfg.ShopCfgMap != null && Singleton<BagMgr>.Ins != null)
                {
                    int year = Singleton<RoundMgr>.Ins.NowSeason().year;
                    foreach (var kv in Cfg.ShopCfgMap)
                    {
                        ShopCfg sc = kv.Value;
                        if (year >= sc.time && sc.limcount > 0 && Singleton<BagMgr>.Ins.GetHisotryGetItemCnt(sc.id) >= sc.limcount)
                            limitedSoldOut++;
                    }
                }

                if (buyableNow == 0)
                {
                    ModState.SetStatus($"商店已重随，但当前时期单局限定商品已售罄（累计买空 {limitedSoldOut} 项限定商品，可去 Tab 6 直接发放）", isError: true, source: "商店");
                }
                else
                {
                    ModState.SetStatus($"商店已强制重随：清理旧货架 {removedCount} 项，当前可购 {buyableNow} 项（已售罄限定 {limitedSoldOut} 项）", source: "商店");
                }
            }
            catch (Exception ex)
            {
                ModState.SetStatus("刷新商店异常: " + ex.Message, isError: true, source: "商店");
            }
        }

        public static string GetCurrentReadingBookSummary()
        {
            if (!IsInGame() || Singleton<BagMgr>.Ins == null) return "未在对局中";
            try
            {
                int bookId = Singleton<BagMgr>.Ins.GetReadingBookId();
                if (bookId > 0)
                {
                    BookData book = Singleton<BagMgr>.Ins.GetBagData(3, bookId) as BookData;
                    string bookName = (Cfg.BookCfgMap != null && Cfg.BookCfgMap.TryGetValue(bookId, out BookCfg cfg)) ? cfg.name : $"书#{bookId}";
                    if (book != null)
                        return $"《{bookName}》({book.cur:F1}/{book.max:F1}, {book.state})";
                }

                ThemeReadData theme = Singleton<BagMgr>.Ins.GetThemeData(false);
                if (theme != null && theme.curTheme > 0 && theme.maxPage > 0)
                {
                    return $"主题阅读#{theme.curTheme} ({theme.curPage:F1}/{theme.maxPage:F1})";
                }
                return "当前未在读任何书籍";
            }
            catch
            {
                return "读取书籍信息失败";
            }
        }

        public static void FinishCurrentReadingBook(bool alsoUnderstandNow)
        {
            if (!IsInGame() || Singleton<BagMgr>.Ins == null)
            {
                ModState.SetStatus("请先进入游戏对局", isError: true);
                return;
            }

            try
            {
                bool didSomething = false;
                StringBuilder sb = new StringBuilder();

                int bookId = Singleton<BagMgr>.Ins.GetReadingBookId();
                if (bookId > 0)
                {
                    BookData book = Singleton<BagMgr>.Ins.GetBagData(3, bookId) as BookData;
                    if (book != null && (book.state == BookState.Reading || book.state == BookState.NotRead))
                    {
                        book.cur = book.max;
                        book.state = BookState.Understanding;
                        RedpointHelper.Active(1502, _active: true);
                        EventMgr.Send(902);
                        string bookName = (Cfg.BookCfgMap != null && Cfg.BookCfgMap.TryGetValue(bookId, out BookCfg cfg)) ? cfg.name : $"书#{bookId}";
                        sb.Append($"《{bookName}》已读满");
                        didSomething = true;

                        if (alsoUnderstandNow)
                        {
                            Singleton<BagMgr>.Ins.UnderstandingBook(bookId, _tips: true);
                            sb.Append("并触发领悟结算");
                        }
                    }
                }

                ThemeReadData theme = Singleton<BagMgr>.Ins.GetThemeData(false);
                if (theme != null && theme.curTheme > 0 && theme.maxPage > 0 && theme.curPage < theme.maxPage)
                {
                    theme.curPage = theme.maxPage;
                    EventMgr.Send(105);
                    if (didSomething) sb.Append("；");
                    sb.Append($"主题阅读#{theme.curTheme}已读满");
                    didSomething = true;
                }

                if (!didSomething)
                {
                    if (alsoUnderstandNow)
                    {
                        Singleton<BagMgr>.Ins.TryUnderstandingBook();
                        ModState.SetStatus("已尝试领悟待领悟书籍", source: "阅读");
                    }
                    else
                    {
                        ModState.SetStatus("当前没有正在阅读中的书籍（请先在书架选一本在读书，或去 Tab 6 操作全部书籍）", isError: true, source: "阅读");
                    }
                }
                else
                {
                    ModState.SetStatus(sb.ToString(), source: "阅读");
                }
            }
            catch (Exception ex)
            {
                ModState.SetStatus("当前书读满执行失败: " + ex.Message, isError: true, source: "阅读");
            }
        }

        public static void OpenCgLibrary()
        {
            try
            {
                UIMgr.OpenView<CGLibraryView>(UILayerType.None, null, Array.Empty<object>());
                ModState.SetStatus("已打开 CG 图鉴界面", source: "CG");
            }
            catch (Exception ex)
            {
                ModState.SetStatus("打开 CG 图鉴失败: " + ex.Message, isError: true, source: "CG");
            }
        }

        public static void TickResourceLocks()
        {
            if (!IsInGame()) return;
            Role role = GetMainRole();
            if (role == null) return;

            if (ModState.LockFullEnergy)
            {
                float cap = GetEnergyRealCap(role);
                if (role.GetAttr(7) < cap - 0.05f)
                    role.SetAttr(7, cap);
            }

            if (ModState.LockZeroPressure)
            {
                if (role.GetAttr(300) > 0f)
                    role.SetAttr(300, 0f);
            }

            if (ModState.LockHighMood)
            {
                float targetMood = Mathf.Max(role.GetAttr(1000), 100f);
                if (role.GetAttr(0) < targetMood - 0.05f)
                    role.SetAttr(0, targetMood);
            }
        }

        // =====================================================================
        // 高危操作（存入独立保护槽，绝不覆盖手动快照！）
        // =====================================================================

        public static void DangerSetRound(int targetRound)
        {
            if (!IsInGame()) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            targetRound = Mathf.Clamp(targetRound, 1, 61);
            if (!SnapshotManager.SaveAutoProtectSnapshot($"跳回合R{targetRound}", out string snap))
            {
                ModState.SetStatus("高危操作已中止：保护快照拍摄失败", isError: true, source: "高危");
                return;
            }
            Singleton<RoundMgr>.Ins.SetRound(targetRound);
            ModState.SetStatus($"[高危] 已修改回合为 R{targetRound}（独立保护快照: {snap}，未覆盖手动快照）", source: "高危");
        }

        public static void DangerSetGrade(int targetGrade)
        {
            Role role = GetMainRole();
            if (role == null) { ModState.SetStatus("请先进入游戏对局", isError: true); return; }
            targetGrade = Mathf.Clamp(targetGrade, 1, 12);
            if (!SnapshotManager.SaveAutoProtectSnapshot($"改年级G{targetGrade}", out string snap))
            {
                ModState.SetStatus("高危操作已中止：保护快照拍摄失败", isError: true, source: "高危");
                return;
            }
            role.SetGrade(targetGrade);
            ModState.SetStatus($"[高危] 已修改年级为 {targetGrade} 年级（独立保护快照: {snap}，未覆盖手动快照）", source: "高危");
        }

        // =====================================================================
        // 剧情 / 事件 / CG 触发（修复 CGView 占位字与点击关闭 + Talk 自动走关联 Evt）
        // =====================================================================

        public static void TriggerSearchEntry(SearchCatalogType catalog, SearchEntry entry, bool preferParentEvent = true)
        {
            if (entry == null) return;

            if (!ModState.ForceBypassEventSafety && catalog != SearchCatalogType.CG && !IsSafeToTriggerStory(out string reason))
            {
                ModState.SetStatus("安全拦截: " + reason, isError: true, source: "剧情");
                return;
            }

            try
            {
                switch (catalog)
                {
                    case SearchCatalogType.Event:
                        if (entry.ExtraInt == 50)
                        {
                            ModState.SetStatus($"事件 {entry.Id} 属于 type=50（游戏底层会忽略弹窗）", isError: true, source: "剧情");
                            return;
                        }
                        DebugModRunner.NotifyStoryAutoHideIfNeeded();
                        Singleton<CommonEvtMgr>.Ins.ShowEvent(entry.Id, 1f, () => { });
                        ModState.SetStatus($"已触发事件 [{entry.Id}] {entry.Title}", source: "剧情");
                        break;

                    case SearchCatalogType.Talk:
                        DebugModRunner.NotifyStoryAutoHideIfNeeded();
                        if (preferParentEvent && entry.ParentEvtId > 0)
                        {
                            Singleton<CommonEvtMgr>.Ins.ShowEvent(entry.ParentEvtId, 1f, () => { });
                            ModState.SetStatus($"已通过关联完整事件 [{entry.ParentEvtId}] {entry.ParentEvtTitle} 触发对话 #{entry.Id}", source: "剧情");
                        }
                        else
                        {
                            Singleton<CommonEvtMgr>.Ins.ShowTalk(entry.Id, () => { });
                            ModState.SetStatus($"已直接播放对话节点 [{entry.Id}] {entry.Title}", source: "剧情");
                        }
                        break;

                    case SearchCatalogType.CG:
                        // 跳转 CG 剧情前自动存独立保护快照（若当前允许拍快照）
                        if (entry.ExtraInt > 0)
                        {
                            if (!ModState.ForceBypassEventSafety && !IsSafeToTriggerStory(out string cgReason))
                            {
                                ModState.SetStatus("安全拦截: " + cgReason, isError: true, source: "CG");
                                return;
                            }
                            if (SnapshotManager.CanTakeOrLoadSnapshot(out _))
                                SnapshotManager.SaveAutoProtectSnapshot($"CG_{entry.Id}", out _);

                            DebugModRunner.NotifyStoryAutoHideIfNeeded();
                            Singleton<CommonEvtMgr>.Ins.ShowTalk(entry.ExtraInt, () => { });
                            ModState.SetStatus($"已跳转 CG [{entry.Id}]《{entry.Title}》起始对话 #{entry.ExtraInt}（已存独立保护快照）", source: "CG");
                        }
                        else
                        {
                            OpenCgDirectCleanPreview(entry.Id, entry.Title);
                        }
                        break;

                    case SearchCatalogType.PhoneMsg:
                        if (Cfg.PhoneMsgCfgMap != null && Cfg.PhoneMsgCfgMap.TryGetValue(entry.Id, out PhoneMsgCfg msgCfg))
                        {
                            Singleton<RoleMgr>.Ins.GetPhoneData(_force: true).PostMsg(msgCfg);
                            ModState.SetStatus($"已推送短信 [{entry.Id}] ({entry.Title})", source: "短信");
                        }
                        break;
                }
            }
            catch (Exception ex)
            {
                ModState.SetStatus($"触发失败 [{entry.Id}]: {ex.Message}", isError: true, source: "剧情");
            }
        }

        public static void OpenCgDirectCleanPreview(int cgId, string cgTitle = null)
        {
            try
            {
                DebugModRunner.NotifyStoryAutoHideIfNeeded();
                ModState.IsCustomCgPreviewActive = true;
                ModState.CustomCgPreviewOpenedFrame = Time.frameCount;

                UIMgr.OpenView<CGView>(UILayerType.None, () =>
                {
                    try
                    {
                        ModState.IsCustomCgPreviewActive = true;
                        ModState.CustomCgPreviewOpenedFrame = Time.frameCount;

                        CGView v = UIMgr.GetOpeningView<CGView>();
                        if (v != null)
                        {
                            if (v.mask_talk_cg != null) v.mask_talk_cg.gameObject.SetActive(false);
                            if (v.root_loading != null) v.root_loading.gameObject.SetActive(false);
                            if (v.txtex_talk_cg != null) v.txtex_talk_cg.text = string.Empty;
                            if (v.txt_name != null) v.txt_name.text = string.Empty;

                            v.enableCloseByRightClick = true;
                            if (v.btn_click != null)
                            {
                                v.btn_click.AddClick(() =>
                                {
                                    ModState.IsCustomCgPreviewActive = false;
                                    if (UIMgr.IsViewOpened<CGView>())
                                        UIMgr.CloseView<CGView>();
                                });
                            }
                        }
                    }
                    catch { }
                }, new object[] { cgId });
                ModState.SetStatus($"已打开纯净 CG 预览 [{cgId}]《{cgTitle ?? cgId.ToString()}》（点击屏幕左/右键或按 Esc 关闭）", source: "CG");
            }
            catch (Exception ex)
            {
                ModState.IsCustomCgPreviewActive = false;
                ModState.SetStatus($"直接预览 CG [{cgId}] 失败: " + ex.Message, isError: true, source: "CG");
            }
        }

        // =====================================================================
        // 内存配置表检索索引（自动关联 Talk -> ParentEvt）
        // =====================================================================

        public static List<SearchEntry> GetCatalog(SearchCatalogType type, bool forceRebuild = false)
        {
            if (Cfg.EvtCfgMap == null)
                return null;

            bool dlcLoaded = IsDlcChuyangLoaded();
            if (_searchCache == null || forceRebuild || _searchCacheIncludesDlc != dlcLoaded)
            {
                RebuildSearchCache(dlcLoaded);
            }
            return _searchCache.TryGetValue(type, out List<SearchEntry> list) ? list : null;
        }

        private static void RebuildSearchCache(bool dlcLoaded)
        {
            _searchCache = new Dictionary<SearchCatalogType, List<SearchEntry>>();
            _searchCacheIncludesDlc = dlcLoaded;
            SearchCacheVersion++;

            // 预先建立 TalkId -> 所属 EvtId 反向索引（涵盖入口 talkId 与 3 步内的后续链）
            Dictionary<int, int> talkToEvt = new Dictionary<int, int>(8192);
            if (Cfg.EvtCfgMap != null)
            {
                foreach (var kv in Cfg.EvtCfgMap)
                {
                    EvtCfg ec = kv.Value;
                    if (ec.type == 50 || ec.talkId == null || ec.talkId.Count == 0) continue;
                    for (int i = 0; i < ec.talkId.Count; i++)
                    {
                        int tid = ec.talkId[i];
                        if (tid > 0 && !talkToEvt.ContainsKey(tid))
                            talkToEvt[tid] = ec.id;
                    }
                }

                // 沿 nextTalk/nextTalk2/option 向下传递所属 EvtId（最多 60 步防环）
                if (Cfg.TalkCfgMap != null)
                {
                    var seeds = new List<KeyValuePair<int, int>>(talkToEvt);
                    for (int s = 0; s < seeds.Count; s++)
                    {
                        int evtId = seeds[s].Value;
                        Queue<int> q = new Queue<int>();
                        q.Enqueue(seeds[s].Key);
                        int steps = 0;
                        while (q.Count > 0 && steps < 60)
                        {
                            steps++;
                            int cur = q.Dequeue();
                            if (!Cfg.TalkCfgMap.TryGetValue(cur, out TalkCfg tc)) continue;

                            TryLinkNextTalks(tc.nextTalk, evtId, talkToEvt, q);
                            TryLinkNextTalks(tc.nextTalk2, evtId, talkToEvt, q);
                            if (tc.option != null && Cfg.OptionCfgMap != null)
                            {
                                for (int oi = 0; oi < tc.option.Count; oi++)
                                {
                                    if (Cfg.OptionCfgMap.TryGetValue(tc.option[oi], out OptionCfg oc))
                                    {
                                        TryLinkNextTalks(oc.talkId, evtId, talkToEvt, q);
                                        TryLinkNextTalks(oc.talkId2, evtId, talkToEvt, q);
                                    }
                                }
                            }
                        }
                    }
                }
            }

            // 1. EvtCfgMap
            var evtList = new List<SearchEntry>(Cfg.EvtCfgMap != null ? Cfg.EvtCfgMap.Count : 0);
            if (Cfg.EvtCfgMap != null)
            {
                foreach (var kv in Cfg.EvtCfgMap)
                {
                    EvtCfg c = kv.Value;
                    string title = !string.IsNullOrEmpty(c.title) ? c.title : (string.IsNullOrEmpty(c.desc) ? "(无标题事件)" : Truncate(StripRichText(c.desc), 160));
                    string npcStr = c.npc > 0 ? GetNpcName(c.npc) : "";
                    string snippet = !string.IsNullOrEmpty(c.content) ? Truncate(StripRichText(c.content), 160) : (c.talkId != null && c.talkId.Count > 0 ? $"入口对话:{string.Join(",", c.talkId)}" : "纯效果/无正文");
                    string sub = $"type={c.type}" + (string.IsNullOrEmpty(npcStr) ? "" : $" | {npcStr}") + $" | {snippet}";
                    evtList.Add(new SearchEntry
                    {
                        Id = c.id,
                        Title = title,
                        Subtitle = sub,
                        ExtraInt = c.type,
                        SearchBlob = $"{c.id} {title} {npcStr} {c.desc} {c.content}".ToLowerInvariant()
                    });
                }
                evtList.Sort((a, b) => a.Id.CompareTo(b.Id));
            }
            _searchCache[SearchCatalogType.Event] = evtList;

            // 2. TalkCfgMap（带所属事件反链）
            var talkList = new List<SearchEntry>(Cfg.TalkCfgMap != null ? Cfg.TalkCfgMap.Count : 0);
            if (Cfg.TalkCfgMap != null)
            {
                foreach (var kv in Cfg.TalkCfgMap)
                {
                    TalkCfg c = kv.Value;
                    string speaker = !string.IsNullOrEmpty(c.roleName) ? c.roleName : (c.roleIds != null && c.roleIds.Count > 0 ? GetNpcName(c.roleIds[0]) : "旁白");
                    string text = !string.IsNullOrEmpty(c.content) ? Truncate(StripRichText(c.content), 200) : "(空台词/节点跳转)";
                    bool hasOpt = c.option != null && c.option.Count > 0;
                    int parentEvtId = talkToEvt.TryGetValue(c.id, out int pid) ? pid : 0;
                    string parentTitle = "";
                    if (parentEvtId > 0 && Cfg.EvtCfgMap.TryGetValue(parentEvtId, out EvtCfg pec))
                    {
                        parentTitle = !string.IsNullOrEmpty(pec.title) ? pec.title : $"事件#{parentEvtId}";
                    }
                    string sub = (hasOpt ? $"含 {c.option.Count} 选项" : "普通节点")
                               + (parentEvtId > 0 ? $" | 所属事件 [{parentEvtId}] {parentTitle}" : " | 独立对话节点");
                    talkList.Add(new SearchEntry
                    {
                        Id = c.id,
                        Title = $"{speaker}: {text}",
                        Subtitle = sub,
                        ParentEvtId = parentEvtId,
                        ParentEvtTitle = parentTitle,
                        HasBranchOptions = hasOpt,
                        SearchBlob = $"{c.id} {speaker} {parentEvtId} {parentTitle} {c.content}".ToLowerInvariant()
                    });
                }
                talkList.Sort((a, b) => a.Id.CompareTo(b.Id));
            }
            _searchCache[SearchCatalogType.Talk] = talkList;

            // 3. CGCfgMap
            var cgList = new List<SearchEntry>(Cfg.CGCfgMap != null ? Cfg.CGCfgMap.Count : 0);
            if (Cfg.CGCfgMap != null)
            {
                foreach (var kv in Cfg.CGCfgMap)
                {
                    CGCfg c = kv.Value;
                    int startTalk = (c.startTalks != null && c.startTalks.Count > 0) ? c.startTalks[0] : 0;
                    string title = !string.IsNullOrEmpty(c.name) ? c.name : $"CG#{c.id}";
                    cgList.Add(new SearchEntry
                    {
                        Id = c.id,
                        Title = title,
                        Subtitle = startTalk > 0 ? $"剧情起始对话 #{startTalk} | 编号 #{c.idx:D3}" : $"无起始对话(仅纯图预览) | 编号 #{c.idx:D3}",
                        ExtraInt = startTalk,
                        SearchBlob = $"{c.id} {c.idx} {title} {startTalk}".ToLowerInvariant()
                    });
                }
                cgList.Sort((a, b) => a.Id.CompareTo(b.Id));
            }
            _searchCache[SearchCatalogType.CG] = cgList;

            // 4. PhoneMsgCfgMap
            var msgList = new List<SearchEntry>(Cfg.PhoneMsgCfgMap != null ? Cfg.PhoneMsgCfgMap.Count : 0);
            if (Cfg.PhoneMsgCfgMap != null)
            {
                foreach (var kv in Cfg.PhoneMsgCfgMap)
                {
                    PhoneMsgCfg c = kv.Value;
                    string npc = GetNpcName(c.role);
                    string content = !string.IsNullOrEmpty(c.content) ? Truncate(StripRichText(c.content), 180) : "(空短信)";
                    msgList.Add(new SearchEntry
                    {
                        Id = c.id,
                        Title = $"{npc}: {content}",
                        Subtitle = $"角色ID={c.role}",
                        SearchBlob = $"{c.id} {npc} {c.content}".ToLowerInvariant()
                    });
                }
                msgList.Sort((a, b) => a.Id.CompareTo(b.Id));
            }
            _searchCache[SearchCatalogType.PhoneMsg] = msgList;
        }

        private static void TryLinkNextTalks(List<int> nextList, int evtId, Dictionary<int, int> map, Queue<int> q)
        {
            if (nextList == null) return;
            for (int i = 0; i < nextList.Count; i++)
            {
                int nid = nextList[i];
                if (nid > 0 && !map.ContainsKey(nid))
                {
                    map[nid] = evtId;
                    q.Enqueue(nid);
                }
            }
        }

        public static bool MatchesMultiKeyword(string blob, string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return true;
            if (string.IsNullOrEmpty(blob)) return false;
            string[] tokens = query.Trim().ToLowerInvariant().Split(new[] { ' ', '　' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < tokens.Length; i++)
            {
                if (!blob.Contains(tokens[i]))
                    return false;
            }
            return true;
        }

        public static string Truncate(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            s = s.Replace("\r", " ").Replace("\n", " ");
            return s.Length <= maxLen ? s : s.Substring(0, maxLen) + "…";
        }

        public static string StripRichText(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf('<') < 0) return s ?? string.Empty;
            StringBuilder sb = new StringBuilder(s.Length);
            bool inside = false;
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch == '<') { inside = true; continue; }
                if (ch == '>') { inside = false; continue; }
                if (!inside) sb.Append(ch);
            }
            return sb.ToString();
        }

        // =====================================================================
        // 实时后台监控采样
        // =====================================================================

        public static void SampleMonitor(MonitorSnapshot dst)
        {
            dst.Valid = false;
            dst.ZhuanJingAttrIds.Clear();
            dst.CourseLines.Clear();
            dst.HiddenAttrLines.Clear();

            if (!IsInGame()) return;
            Role role = GetMainRole();
            if (role == null) return;

            try
            {
                dst.Valid = true;
                dst.Round = Singleton<RoundMgr>.Ins.GetRound();
                dst.Year = Singleton<RoundMgr>.Ins.GetYear();
                int season = Singleton<RoundMgr>.Ins.GetSeason();
                dst.SeasonName = (Cfg.SeasonCfgMap != null && Cfg.SeasonCfgMap.TryGetValue(season, out SeasonCfg sc)) ? sc.name : $"季{season}";
                dst.Grade = role.Grade;
                dst.GradeState = role.GradeState;
                dst.StageName = role.GradeState == 0 ? "小学" : (role.GradeState == 1 ? "初中" : "高中");

                for (int i = 0; i < 3; i++)
                {
                    int aid = ThreeAttrIds[i];
                    dst.AttrVal[i] = role.GetAttr(aid);
                    dst.AttrBase[i] = role.GetAttr(aid, isBase: true);
                    dst.AttrMax[i] = role.GetAttrMax(aid);
                    dst.AttrRank[i] = role.GetAttrRank(aid).rank;
                    dst.AttrTotalMul[i] = 1f + role.GetAttrMulValue(aid, 0);
                }

                dst.IsSpecialtyLockActive = false;
                dst.PrimarySpecialtyAttrId = 0;
                dst.PrimarySpecialtyRank = 0;
                dst.SpecialtyLockCap = 0f;
                dst.NextSpecialtyRate = role.NextZhuangjingAddRate;

                if (FiZhuanJingAttrs?.GetValue(role) is List<int> zjList && zjList.Count > 0)
                {
                    dst.ZhuanJingAttrIds.AddRange(zjList);
                    dst.PrimarySpecialtyAttrId = zjList[0];
                    dst.PrimarySpecialtyRank = role.GetAttrRank(dst.PrimarySpecialtyAttrId).rank;

                    if (FiAttrRanks?.GetValue(role) is Dictionary<int, (int rank, float src, float target, float cur)> rankDict
                        && rankDict.TryGetValue(dst.PrimarySpecialtyAttrId, out var rankTuple))
                    {
                        dst.PrimarySpecialtyRank = rankTuple.rank;
                    }

                    if (dst.PrimarySpecialtyRank >= 11 && zjList.Count < 3)
                    {
                        dst.IsSpecialtyLockActive = true;
                        dst.SpecialtyLockCap = role.GetAttr(dst.PrimarySpecialtyAttrId);
                    }
                }

                dst.StudyEfficiency = role.GetAttr(302);
                StudyData study = Singleton<RoleMgr>.Ins.GetStudyData(false);
                if (study != null)
                {
                    dst.StudyCntThisRound = study.studyCntThisRound;
                    dst.FreeStudyUsedThisRound = study.freeStudyCntThisRound;
                    dst.EnableFreeStudyCnt = study.enableFreeStudyCnt;
                    dst.DoReviewThisRound = study.doReviewThisRound;
                    dst.DoHomeworkThisRound = study.doHomeworkThisRound;
                    dst.ClassAnswerErrorCnt = study.classAnswerErrorCnt;
                    dst.TotalEstimatedScore = study.totalScore;

                    var courses = study.SelectedCourses;
                    if (courses != null)
                    {
                        foreach (int cid in courses)
                        {
                            if (cid == 6) continue;
                            string cname = (Cfg.KnowledgeCfgMap != null && Cfg.KnowledgeCfgMap.TryGetValue(cid, out KnowledgeCfg kc)) ? kc.name : $"科#{cid}";
                            float prog = study.GetAddProgressWhenStudySubject(cid, 0);
                            var se = study.GetSE(cid, 0);
                            int score = study.CourseDict.TryGetValue(cid, out CourseData cd) ? cd.score : 0;
                            string highTag = se.isHighest ? "★优势" : "";
                            dst.CourseLines.Add($"{cname}{highTag}: 估分{score} | 单次+{prog:F1} (SE+{se.total * 100f:F0}%)");
                        }
                    }
                }

                EndingData ending = Singleton<ProfileMgr>.Ins?.GetEndingData();
                dst.GaoKaoAddScore = ending != null ? ending.gaoKaoAddScore : 0f;

                dst.Energy = role.GetAttr(7);
                dst.EnergyRestore = role.GetAttr(8);
                dst.EnergyCap = GetEnergyRealCap(role);
                dst.Mood = role.GetAttr(0);
                dst.Pressure = role.GetAttr(300);
                dst.Motivation = role.GetAttr(301);
                dst.StrategyPoint = role.GetAttr(303);
                dst.Money = role.GetAttr(30);

                foreach (int hid in KeyHiddenAttrIds)
                {
                    float v = role.GetAttr(hid);
                    if (Mathf.Abs(v) > 0.001f || hid == 9000 || hid == 9011)
                    {
                        dst.HiddenAttrLines.Add($"{GetAttrName(hid)}({hid}): {v:F1}");
                    }
                }
            }
            catch (Exception ex)
            {
                ModState.Log?.LogDebug("Monitor sample error: " + ex.Message);
            }
        }
    }
}

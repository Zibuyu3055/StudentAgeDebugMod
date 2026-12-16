using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using MiniGame.Exam;
using Sdk;
using TheEntity;
using UnityEngine;

namespace StudentAgeDebugMod.Core
{
    /// <summary>
    /// 启动期全量反射自检 + 热键/按钮/UI 回调全局异常拦截与完整调用栈打印
    /// </summary>
    public static class ModSelfCheck
    {
        private static bool _hasRunSelfCheck;

        /// <summary>
        /// 在插件初始化完成（Main.OnInit Postfix，Steam 与游戏程序集就绪）后自动执行：
        /// 1. 显式核验全部已知私有字段/方法反射清单；
        /// 2. 自动反射扫描本插件程序集内所有类声明的 static FieldInfo / MethodInfo / PropertyInfo 字段，
        ///    凡有任一返回 null，立即向控制台与日志输出 [SelfCheck FAIL] 未找到 xxx 字段/方法。
        /// </summary>
        public static void RunReflectionSelfCheck()
        {
            if (_hasRunSelfCheck) return;
            _hasRunSelfCheck = true;

            int checkedCount = 0;
            int failCount = 0;

            try
            {
                // 1. 显式核验清单（精确标注目标类名与成员名，输出可读定位信息）
                (Type targetType, string memberName, bool isMethod)[] manifest =
                {
                    (typeof(Role), "zhuanJingAttrs", false),
                    (typeof(Role), "AttrRanks", false),
                    (typeof(ShopMgr), "model", false),
                    (typeof(UIMgr), "ins", false),
                    (typeof(UIMgr), "viewDict", false),
                    (typeof(UIMgr), "mask", false),
                    (typeof(View.Main.TopView), "roleItem", false),
                    (typeof(View.Main.MainView), "actionPanel", false),
                    (typeof(View.Main.MainView), "mainRole", false),
                    (typeof(View.TheAction.ActionView), "curShowGroup", false),
                    (typeof(View.TheAction.ActionView), "phoneView", false),
                    (typeof(L2DModel), "<url>k__BackingField", false),
                    (typeof(L2DModel), "<model>k__BackingField", false),
                    (typeof(L2DModel), "loadState", false),
                    (typeof(L2DModel), "renderCheckIdx", false),
                    (typeof(L2DModel), "animator", false),
                    (typeof(L2DModel), "motionCtrl", false),
                    (typeof(L2DModel), "renderCtrl", false),
                    (typeof(L2DModel), "blend", false),
                    (typeof(L2DModel), "expressionCtrl", false),
                    (typeof(L2DModel), "lookCtrl", false),
                    (typeof(L2DModel), "raycaster", false),
                    (typeof(L2DModel), "parmStore", false),
                    (typeof(CourseData), "lvls", false),
                    (typeof(CourseData), "learningItemProgress", false),
                    (typeof(StudyData), "methods", false),
                    (typeof(StudyData), "collegeCourse", false),
                    (typeof(CourseData2), "learnedIds", false),
                    (typeof(RenshengguanData), "points", false),
                    (typeof(RenshengguanData), "skills", false),
                    (typeof(RenshengguanData), "<Type>k__BackingField", false),
                    (typeof(RenshengguanData), "<Level>k__BackingField", false),
                    (typeof(RenshengguanData), "<RestUpgradeCnt>k__BackingField", false),
                    (typeof(RenshengguanData), "typeEffect", false),
                    (typeof(BagMgr), "model", false),
                    (typeof(View.Main.ExploreView), "lvItems", false),
                    (typeof(ExamMiniGameView), "debug", false),
                    (typeof(ExamMiniGameView), "restStepCnt", false),
                    (typeof(ExamMiniGameView), "score", false),
                    (typeof(ExamMiniGameView), "addScore", false),
                    (typeof(ExamMiniGameView), "eqRank", false),
                    (typeof(ExamMiniGameView), "healthRank", false),
                    (typeof(ExamMiniGameView), "cellDict", false),
                    (typeof(ExamMiniGameView), "SetCellState", true),
                    (typeof(Exam2MiniGameView), "debug", false),
                    (typeof(Exam2MiniGameView), "restStepCnt", false),
                    (typeof(Exam2MiniGameView), "score", false),
                    (typeof(Exam2MiniGameView), "addScore", false),
                    (typeof(Exam2MiniGameView), "eqRank", false),
                    (typeof(Exam2MiniGameView), "healthRank", false),
                    (typeof(Exam2MiniGameView), "cellDict", false),
                    (typeof(Exam2MiniGameView), "SetCellState", true),
                    (typeof(RoleIncreaserCtrl), "dict", false),
                    (typeof(Increase.BaseIncreaserModel), "dict", false),
                    (typeof(RoleMgr), "model", false),
                    (typeof(CommonEvtMgr), "model", false),
                    (typeof(ClubData), "moveFundThisRound", false),
                    (typeof(View.Evt.NewTalkView), "cfg", false),
                    (typeof(Increase.IncreaserOther), "OnGetSelfValue", true)
                };

                for (int i = 0; i < manifest.Length; i++)
                {
                    var item = manifest[i];
                    checkedCount++;
                    MemberInfo member = item.isMethod
                        ? (MemberInfo)AccessTools.Method(item.targetType, item.memberName)
                        : (MemberInfo)AccessTools.Field(item.targetType, item.memberName);

                    if (member == null)
                    {
                        failCount++;
                        string kind = item.isMethod ? "方法" : "字段";
                        string msg = $"[SelfCheck FAIL] 未找到 {item.targetType.FullName}.{item.memberName} {kind}";
                        ModState.Log?.LogError(msg);
                        Debug.LogError(msg);
                        ModState.AppendLog("自检", msg, isError: true);
                    }
                }

                // 2. 自动扫描本插件所有核心类中的 static FieldInfo / MethodInfo / PropertyInfo 字段，防止漏查未来新增反射
                Type[] ownerTypes =
                {
                    typeof(GameActions),
                    typeof(Phase2Actions),
                    typeof(Phase3Actions),
                    typeof(ModHarmonyPatches),
                    typeof(ModHarmonyPatches.Patch_NewTalkView_ShowOption)
                };

                const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                for (int t = 0; t < ownerTypes.Length; t++)
                {
                    Type owner = ownerTypes[t];
                    FieldInfo[] fields = owner.GetFields(flags);
                    for (int f = 0; f < fields.Length; f++)
                    {
                        FieldInfo fi = fields[f];
                        if (!typeof(MemberInfo).IsAssignableFrom(fi.FieldType))
                            continue;

                        checkedCount++;
                        object val = fi.GetValue(null);
                        if (val == null)
                        {
                            failCount++;
                            string msg = $"[SelfCheck FAIL] 未找到 {owner.Name}.{fi.Name} 字段（静态反射缓存为 null）";
                            ModState.Log?.LogError(msg);
                            Debug.LogError(msg);
                            ModState.AppendLog("自检", msg, isError: true);
                        }
                    }
                }

                if (failCount == 0)
                {
                    string okMsg = $"[SelfCheck PASS] 全项目反射自检通过（共核验 {checkedCount} 项私有字段/方法，0 项为 null）";
                    ModState.Log?.LogInfo(okMsg);
                    ModState.AppendLog("自检", okMsg, isError: false);
                }
                else
                {
                    string errSummary = $"[SelfCheck FAIL] 反射自检发现 {failCount} 项缺失（共核验 {checkedCount} 项），请检查游戏更新！";
                    ModState.Log?.LogError(errSummary);
                    Debug.LogError(errSummary);
                    ModState.SetStatus(errSummary, isError: true, source: "自检");
                }
            }
            catch (Exception ex)
            {
                ReportException("RunReflectionSelfCheck", ex);
            }
        }

        /// <summary>
        /// 统一拦截普通回调/热键/定时任务异常，打印完整调用栈到 BepInEx 控制台与 Unity 日志。
        /// </summary>
        public static void SafeRun(string context, Action action)
        {
            if (action == null) return;
            try
            {
                action();
            }
            catch (ExitGUIException)
            {
                throw;
            }
            catch (Exception ex)
            {
                ReportException(context, ex);
            }
        }

        /// <summary>
        /// 统一拦截 IMGUI 窗口与按钮回调异常（严格放行 Unity 内部 ExitGUIException），打印完整调用栈。
        /// </summary>
        public static void SafeGuiCall(string context, Action action)
        {
            if (action == null) return;
            try
            {
                action();
            }
            catch (ExitGUIException)
            {
                throw;
            }
            catch (Exception ex)
            {
                ReportException(context, ex);
            }
        }

        public static void ReportException(string context, Exception ex)
        {
            if (ex == null) return;
            string tag = string.IsNullOrEmpty(context) ? "未知回调" : context;
            string fullReport = $"[ModException] [{tag}] {ex.GetType().Name}: {ex.Message}\n{ex}";
            ModState.Log?.LogError(fullReport);
            Debug.LogError(fullReport);
            ModState.SetStatus($"[{tag}] 发生异常: {ex.Message}（完整调用栈已输出至控制台）", isError: true, source: "异常拦截");
        }
    }
}

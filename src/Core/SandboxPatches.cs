using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Config;
using Effect;
using GenUI.Common;
using GenUI.MiniGame;
using HarmonyLib;
using Increase;
using MiniGame.Exam;
using Sdk;
using Sdk.PlatformAPI;
using TheEntity;
using UnityEngine;
using View.Common;

namespace StudentAgeDebugMod.Core
{
    /// <summary>
    /// 分阶段延迟补丁架构：
    /// 1. 启动期 (Plugin.Awake) 仅安装 Main.OnInit Postfix，绝不提前触碰 SaveMgrEx / PathDefine，
    ///    防止 PathDefine.SAVE_PATH 在 Steam 初始化前被静态构造锁死为 Saves\user！
    /// 2. Steam 初始化完成后 (Main.OnInit Postfix)，再校验 PathDefine.SAVE_PATH 并安装全部沙盒与功能补丁。
    /// </summary>
    public static class ModPatchCoordinator
    {
        private static Harmony _bootstrapHarmony;
        private static Harmony _runtimeHarmony;
        private static bool _runtimePatchesApplied;

        public static void InstallBootstrapPatch()
        {
            if (_bootstrapHarmony != null) return;
            _bootstrapHarmony = new Harmony(ModState.PluginGuid + ".bootstrap");
            MethodInfo onInit = AccessTools.Method(typeof(Main), nameof(Main.OnInit));
            MethodInfo postfix = AccessTools.Method(typeof(ModPatchCoordinator), nameof(OnMainInitPostfix));
            _bootstrapHarmony.Patch(onInit, postfix: new HarmonyMethod(postfix));
            ModState.Log?.LogInfo("[Bootstrap] 已挂载 Main.OnInit 延迟补丁钩子（等待 Steam 初始化完成后再加载沙盒补丁）");
        }

        private static void OnMainInitPostfix()
        {
            try
            {
                EnsureSavePathMatchesSteamUser();
                ApplyRuntimePatchesOnce();
                ModSelfCheck.RunReflectionSelfCheck();
                DebugModRunner.EnsureAlive();
            }
            catch (Exception ex)
            {
                ModSelfCheck.ReportException("Main.OnInit Postfix", ex);
            }
        }

        private static void EnsureSavePathMatchesSteamUser()
        {
            try
            {
                string userId = Platform.Current != null ? Platform.Current.GetUserId() : "user";
                string expectedSavePath = Path.Combine(Application.persistentDataPath, "Saves", userId);

                if (!string.Equals(PathDefine.SAVE_PATH, expectedSavePath, StringComparison.OrdinalIgnoreCase))
                {
                    ModState.Log?.LogWarning($"[路径修正] 检测到 PathDefine.SAVE_PATH 异常 ({PathDefine.SAVE_PATH})，修正为 {expectedSavePath}");
                    PathDefine.SAVE_PATH = expectedSavePath;
                    PathDefine.TEST_SAVE_PATH = Path.Combine(Application.persistentDataPath, "Saves_Test", userId);
                    PathDefine.IMG_PATH = Path.Combine(PathDefine.SAVE_PATH, "Images");
                    PathDefine.MUSIC_PATH = Path.Combine(PathDefine.SAVE_PATH, "Musics");
                }
                else
                {
                    ModState.Log?.LogInfo($"[路径核验] 正式存档路径正常: {PathDefine.SAVE_PATH} (UserId={userId})");
                }
            }
            catch (Exception ex)
            {
                ModState.Log?.LogWarning("[路径核验] 检查 PathDefine.SAVE_PATH 异常: " + ex.Message);
            }
        }

        private static void ApplyRuntimePatchesOnce()
        {
            if (_runtimePatchesApplied) return;
            _runtimePatchesApplied = true;

            _runtimeHarmony = new Harmony(ModState.PluginGuid + ".runtime");
            Type[] patchTypes =
            {
                typeof(ModHarmonyPatches.Patch_Game_SaveGameAsync),
                typeof(ModHarmonyPatches.Patch_SaveMgrEx_SaveAsync),
                typeof(ModHarmonyPatches.Patch_SaveMgrEx_SaveGlobal),
                typeof(ModHarmonyPatches.Patch_SaveMgrEx_SaveGlobalAsync),
                typeof(ModHarmonyPatches.Patch_SaveMgrEx_Save),
                typeof(ModHarmonyPatches.Patch_Steam_SetAchievement),
                typeof(ModHarmonyPatches.Patch_Steam_StoreStat),
                typeof(ModHarmonyPatches.Patch_Steam_ResetAllStat),
                typeof(ModHarmonyPatches.Patch_BasePlatform_ResetAllStat),
                typeof(ModHarmonyPatches.Patch_GlobalMgr_ClearAchievement),
                typeof(ModHarmonyPatches.Patch_ConsoleCodeMgr_OnCode),
                typeof(ModHarmonyPatches.Patch_GlobalMgr_AddAchievement),
                typeof(ModHarmonyPatches.Patch_GlobalMgr_AddCG),
                typeof(ModHarmonyPatches.Patch_GlobalMgr_GameCompelete),
                typeof(ModHarmonyPatches.Patch_GlobalMgr_VoidMutators),
                typeof(ModHarmonyPatches.Patch_GlobalMgr_HasCG),
                typeof(ModHarmonyPatches.Patch_CommonOptionItem_OnCellRender),
                typeof(ModHarmonyPatches.Patch_CommonEvtMgr_SelectOption),
                typeof(ModHarmonyPatches.Patch_CommonEvtMgr_IsMatchConditionThenToast),
                typeof(ModHarmonyPatches.Patch_NewTalkView_ShowOption),
                typeof(ModHarmonyPatches.Patch_ToastCtrl_Hint),
                typeof(ModHarmonyPatches.Patch_HintHelper_ShowTalk),
                typeof(ModHarmonyPatches.Patch_DebugMgr_Print),
                typeof(ModHarmonyPatches.Patch_DebugMgr_PrintError),
                // v2.1.0 全局只读内存模拟 (#5 / #16)
                typeof(ModHarmonyPatches.Patch_GlobalMgr_HasMinigamePlayed),
                typeof(ModHarmonyPatches.Patch_GlobalMgr_GetWeeksCnt),
                typeof(ModHarmonyPatches.Patch_GlobalMgr_IsHonorUnlock),
                typeof(ModHarmonyPatches.Patch_GlobalMgr_GetHonorState),
                // v2.1.0 事件/选项/效果/属性实时流水追踪 (#10)
                typeof(ModHarmonyPatches.Patch_Trace_ShowEvent),
                typeof(ModHarmonyPatches.Patch_Trace_ShowTalkList),
                typeof(ModHarmonyPatches.Patch_Trace_ShowTalkSingle),
                typeof(ModHarmonyPatches.Patch_Trace_SelectOption),
                typeof(ModHarmonyPatches.Patch_Trace_RunEffectorList),
                typeof(ModHarmonyPatches.Patch_Trace_RunEffectorSingle),
                typeof(ModHarmonyPatches.Patch_Trace_AddEvtSaveData),
                typeof(ModHarmonyPatches.Patch_Trace_RoleUpdateAttr),
                // 考场棋盘 X-Ray 分值同步 & 考场步数无限拦截
                typeof(ModHarmonyPatches.Patch_Exam1_SetCellState),
                typeof(ModHarmonyPatches.Patch_Exam2_SetCellState),
                typeof(ModHarmonyPatches.Patch_Exam1_OnClickCell),
                typeof(ModHarmonyPatches.Patch_Exam2_OnClickCell),
                // IncreaserOther.OnGetSelfValue 空引用防护（修复 case 3003 恋人 Role 为空 / case 229 无陌生人列表等导致三维增益与推理社活动结算 NRE）
                typeof(ModHarmonyPatches.Patch_IncreaserOther_OnGetSelfValue),
                // Live2D / TopView / ActionView 生命周期空引用防护（彻底根治读档/回档后 L2DModel.SetUrl 崩溃、僵尸 TopView、顶栏消失与家具交互 NRE）
                typeof(ModHarmonyPatches.Patch_L2DModel_SetUrl),
                typeof(ModHarmonyPatches.Patch_TopView_Refresh),
                typeof(ModHarmonyPatches.Patch_ActionView_Show),
                typeof(ModHarmonyPatches.Patch_ActionView_HideAll)
            };

            int okCount = 0;
            foreach (Type t in patchTypes)
            {
                try
                {
                    _runtimeHarmony.CreateClassProcessor(t).Patch();
                    okCount++;
                }
                catch (Exception ex)
                {
                    ModState.Log?.LogError($"[Harmony] 补丁 {t.Name} 应用失败: {ex}");
                }
            }
            ModState.Log?.LogInfo($"[Harmony] 运行期补丁全部应用完成 ({okCount}/{patchTypes.Length}) | 沙盒模式={(ModState.SandboxEnabled ? "开启" : "关闭")}");
        }
    }

    /// <summary>
    /// 读放行、写隔离：
    /// - 正常放行所有对原正式存档与 _global 的读取；
    /// - 沙盒开启时拦截对正式存档槽的覆盖写入（重定向至 DebugSandboxSaves 且不污染 LatestSaveKey）、
    ///   拦截 _global 落盘、拦截 Steam 成就写入、拦截 GlobalMgr 内存写入；
    /// - 永久封禁 ach -c / ClearAchievement / ResetAllStat。
    /// </summary>
    public static class ModHarmonyPatches
    {
        [ThreadStatic]
        private static bool _inSelectOption;

        private const string ForceOpenTag = "<color=#FF9900>[强开]</color> ";

        private static bool IsOfficialSaveDirectory(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return false;
            try
            {
                string normDir = Path.GetFullPath(dir).TrimEnd('\\', '/');
                string normOfficial = Path.GetFullPath(PathDefine.SAVE_PATH).TrimEnd('\\', '/');
                return string.Equals(normDir, normOfficial, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return string.Equals(dir, PathDefine.SAVE_PATH, StringComparison.OrdinalIgnoreCase);
            }
        }

        // =====================================================================
        // Layer 0: 正式存档槽覆盖写入隔离（允许读原档，写操作重定向至沙盒目录）
        // =====================================================================

        [HarmonyPatch(typeof(Game), "SaveGameAsync", new Type[] { typeof(string), typeof(string), typeof(string), typeof(Action<bool>) })]
        internal static class Patch_Game_SaveGameAsync
        {
            private static bool Prefix(string _saveName, string _replaceSaveName, string _info, Action<bool> _callback)
            {
                if (!ModState.SandboxEnabled)
                    return true;

                ModState.BlockedOfficialSaves++;
                try
                {
                    if (!Directory.Exists(ModState.SandboxSaveDir))
                        Directory.CreateDirectory(ModState.SandboxSaveDir);

                    // 将本次保存改写到独立沙盒目录，绝不覆盖正式存档槽、绝不删除原存档、绝不改 LatestSaveKey
                    SaveMgrEx.SaveAsync(ModState.SandboxSaveDir, _saveName, _info, (bool ok) =>
                    {
                        ModState.Log?.LogInfo($"[沙盒重定向] 已拦下对正式存档槽的写入，改存至 {Path.Combine(ModState.SandboxSaveDir, _saveName)} (ok={ok})");
                        try { _callback?.Invoke(false); } catch { }
                    });
                }
                catch (Exception ex)
                {
                    ModState.Log?.LogWarning("[沙盒重定向] 保存至沙盒目录异常: " + ex.Message);
                    try { _callback?.Invoke(false); } catch { }
                }

                return false;
            }
        }

        [HarmonyPatch(typeof(SaveMgrEx), nameof(SaveMgrEx.SaveAsync))]
        internal static class Patch_SaveMgrEx_SaveAsync
        {
            private static void Prefix(ref string _directory)
            {
                if (ModState.SandboxEnabled && IsOfficialSaveDirectory(_directory))
                {
                    ModState.BlockedOfficialSaves++;
                    if (!Directory.Exists(ModState.SandboxSaveDir))
                        Directory.CreateDirectory(ModState.SandboxSaveDir);
                    _directory = ModState.SandboxSaveDir;
                }
            }
        }

        // =====================================================================
        // Layer 1: 全局磁盘落盘门禁 (SaveMgrEx)
        // =====================================================================

        [HarmonyPatch(typeof(SaveMgrEx), nameof(SaveMgrEx.SaveGlobal))]
        internal static class Patch_SaveMgrEx_SaveGlobal
        {
            private static bool Prefix()
            {
                if (!ModState.SandboxEnabled)
                    return true;

                ModState.BlockedGlobalSaves++;
                return false;
            }
        }

        [HarmonyPatch(typeof(SaveMgrEx), nameof(SaveMgrEx.SaveGlobalAsync))]
        internal static class Patch_SaveMgrEx_SaveGlobalAsync
        {
            private static bool Prefix(Action<bool> _finish)
            {
                if (!ModState.SandboxEnabled)
                    return true;

                ModState.BlockedGlobalSaves++;
                try { _finish?.Invoke(false); } catch { }
                return false;
            }
        }

        [HarmonyPatch(typeof(SaveMgrEx), nameof(SaveMgrEx.Save), new Type[] { typeof(bool), typeof(string), typeof(string) })]
        internal static class Patch_SaveMgrEx_Save
        {
            private static bool Prefix(bool _isGlobal, ref string _directory, ref bool __result)
            {
                if (!ModState.SandboxEnabled)
                    return true;

                if (_isGlobal)
                {
                    ModState.BlockedGlobalSaves++;
                    __result = false;
                    return false;
                }

                // 若非全局同步保存指向正式存档目录，也重定向至沙盒目录（SnapshotManager 用 DebugSnapshots 不受影响）
                if (IsOfficialSaveDirectory(_directory))
                {
                    ModState.BlockedOfficialSaves++;
                    if (!Directory.Exists(ModState.SandboxSaveDir))
                        Directory.CreateDirectory(ModState.SandboxSaveDir);
                    _directory = ModState.SandboxSaveDir;
                }
                return true;
            }
        }

        // =====================================================================
        // Layer 2: Steam / 平台成就与统计门禁 + 永久屏蔽 ResetAllStat
        // =====================================================================

        [HarmonyPatch(typeof(SteamPlatform), nameof(SteamPlatform.SetAchievement))]
        internal static class Patch_Steam_SetAchievement
        {
            private static bool Prefix(string _ach, ref bool __result)
            {
                if (!ModState.SandboxEnabled)
                    return true;

                ModState.BlockedSteamCalls++;
                ModState.Log?.LogInfo($"[沙盒拦截] 已阻止 Steam SetAchievement({_ach})");
                __result = false;
                return false;
            }
        }

        [HarmonyPatch(typeof(SteamPlatform), nameof(SteamPlatform.StoreStat))]
        internal static class Patch_Steam_StoreStat
        {
            private static bool Prefix(ref bool __result)
            {
                if (!ModState.SandboxEnabled)
                    return true;

                ModState.BlockedSteamCalls++;
                __result = false;
                return false;
            }
        }

        [HarmonyPatch(typeof(SteamPlatform), nameof(SteamPlatform.ResetAllStat))]
        internal static class Patch_Steam_ResetAllStat
        {
            private static bool Prefix(bool _includeAchievements, ref bool __result)
            {
                ModState.BlockedDangerousCmds++;
                ModState.Log?.LogWarning($"[高危永久屏蔽] 已拦截 SteamPlatform.ResetAllStat({_includeAchievements})");
                __result = false;
                return false;
            }
        }

        [HarmonyPatch(typeof(BasePlatform), nameof(BasePlatform.ResetAllStat))]
        internal static class Patch_BasePlatform_ResetAllStat
        {
            private static bool Prefix(bool _includeAchievements, ref bool __result)
            {
                ModState.BlockedDangerousCmds++;
                ModState.Log?.LogWarning($"[高危永久屏蔽] 已拦截 BasePlatform.ResetAllStat({_includeAchievements})");
                __result = false;
                return false;
            }
        }

        // =====================================================================
        // 高危控制台指令与清空成就永久屏蔽 (无论沙盒是否开启)
        // =====================================================================

        [HarmonyPatch(typeof(GlobalMgr), nameof(GlobalMgr.ClearAchievement))]
        internal static class Patch_GlobalMgr_ClearAchievement
        {
            private static bool Prefix()
            {
                ModState.BlockedDangerousCmds++;
                ModState.SetStatus("已永久屏蔽 ClearAchievement（防清空 Steam 与本地全局成就）", isError: true);
                try { EventMgr.Send(1000003, "[调试插件安全拦截] 高危指令 ach -c / ClearAchievement 已被永久屏蔽！"); } catch { }
                return false;
            }
        }

        [HarmonyPatch(typeof(ConsoleCodeMgr), "OnCode", new Type[] { typeof(int), typeof(string[]) })]
        internal static class Patch_ConsoleCodeMgr_OnCode
        {
            private static bool Prefix(int _id)
            {
                if (_id == 2901) // ach -c
                {
                    ModState.BlockedDangerousCmds++;
                    ModState.SetStatus("已永久屏蔽控制台高危指令 ach -c (2901)", isError: true);
                    try { EventMgr.Send(1000003, "[调试插件安全拦截] 高危指令 ach -c (2901) 已被永久屏蔽！"); } catch { }
                    return false;
                }
                return true;
            }
        }

        // =====================================================================
        // Layer 3: GlobalMgr 内存写入点拦截 (沙盒开启时)
        // =====================================================================

        [HarmonyPatch(typeof(GlobalMgr), nameof(GlobalMgr.AddAchievement))]
        internal static class Patch_GlobalMgr_AddAchievement
        {
            private static bool Prefix(int _id)
            {
                if (!ModState.SandboxEnabled)
                    return true;

                try
                {
                    if (Game.GetGameState() == GameState.Running)
                        Singleton<RecordMgr>.Ins.AddAchievement(_id);
                }
                catch { }
                ModState.BlockedGlobalMutations++;
                return false;
            }
        }

        [HarmonyPatch(typeof(GlobalMgr), nameof(GlobalMgr.AddCG))]
        internal static class Patch_GlobalMgr_AddCG
        {
            private static bool Prefix(string _url)
            {
                if (!ModState.SandboxEnabled)
                    return true;

                try
                {
                    if (Game.GetGameState() == GameState.Running)
                        Singleton<RecordMgr>.Ins.AddCG(_url);
                }
                catch { }
                ModState.BlockedGlobalMutations++;
                return false;
            }
        }

        [HarmonyPatch(typeof(GlobalMgr), nameof(GlobalMgr.GameCompelete))]
        internal static class Patch_GlobalMgr_GameCompelete
        {
            private static bool Prefix(ref int __result)
            {
                if (!ModState.SandboxEnabled)
                    return true;

                ModState.BlockedGlobalMutations++;
                __result = 0;
                return false;
            }
        }

        [HarmonyPatch]
        internal static class Patch_GlobalMgr_VoidMutators
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                string[] names =
                {
                    nameof(GlobalMgr.UpdateHonor),
                    nameof(GlobalMgr.UnlockHonor),
                    nameof(GlobalMgr.ActivateHonor),
                    nameof(GlobalMgr.ClearHonor),
                    nameof(GlobalMgr.AddEvtToHistory),
                    nameof(GlobalMgr.AddTalkToHistory),
                    nameof(GlobalMgr.AddDNDTalkToHistory),
                    nameof(GlobalMgr.AddOptionToHistory),
                    nameof(GlobalMgr.AddMinigameToHistory),
                    nameof(GlobalMgr.AddGuide),
                    nameof(GlobalMgr.ClearGuides),
                    nameof(GlobalMgr.SetGuideType)
                };

                foreach (string name in names)
                {
                    MethodInfo mi = AccessTools.Method(typeof(GlobalMgr), name);
                    if (mi != null)
                        yield return mi;
                }
            }

            private static bool Prefix()
            {
                if (!ModState.SandboxEnabled)
                    return true;

                ModState.BlockedGlobalMutations++;
                return false;
            }
        }

        // =====================================================================
        // CG 图鉴零污染全透视预览
        // =====================================================================

        [HarmonyPatch(typeof(GlobalMgr), nameof(GlobalMgr.HasCG))]
        internal static class Patch_GlobalMgr_HasCG
        {
            private static void Postfix(ref bool __result)
            {
                if (ModState.PreviewAllCGs)
                {
                    __result = true;
                }
            }
        }

        // =====================================================================
        // 对话 / 事件选项强制可点 (无视 precondition 与 check，标注 [强开])
        // =====================================================================

        [HarmonyPatch(typeof(CommonOptionItem), nameof(CommonOptionItem.OnCellRender))]
        internal static class Patch_CommonOptionItem_OnCellRender
        {
            private static void Postfix(UICell _cell)
            {
                if (!ModState.ForceUnlockOptions)
                    return;

                Cell_CommonOptionItemUI cell = _cell as Cell_CommonOptionItemUI;
                if (cell == null)
                    return;

                CommonEvtOptionData option = cell.data as CommonEvtOptionData;
                if (option == null)
                    return;

                bool preFailed = cell.btn_click != null && !cell.btn_click.interactable;
                bool checkFailed = false;
                try
                {
                    if (option.cfg != null && option.cfg.check != null && option.cfg.check.Count > 0)
                    {
                        checkFailed = !CommonEvtMgr.IsMatchCondition(option.cfg.check, _emptyIsTrue: true);
                    }
                }
                catch { }

                if (preFailed && cell.btn_click != null)
                {
                    cell.btn_click.interactable = true;
                }

                if ((preFailed || checkFailed) && cell.txtex_content != null)
                {
                    string curText = cell.txtex_content.text ?? string.Empty;
                    if (!curText.StartsWith(ForceOpenTag, StringComparison.Ordinal))
                    {
                        cell.txtex_content.text = ForceOpenTag + curText;
                    }
                }
            }
        }

        [HarmonyPatch(typeof(CommonEvtMgr), nameof(CommonEvtMgr.SelectOption))]
        internal static class Patch_CommonEvtMgr_SelectOption
        {
            private static void Prefix()
            {
                if (ModState.ForceUnlockOptions)
                    _inSelectOption = true;
            }

            private static void Finalizer()
            {
                _inSelectOption = false;
            }
        }

        [HarmonyPatch(typeof(CommonEvtMgr), nameof(CommonEvtMgr.IsMatchConditionThenToast))]
        internal static class Patch_CommonEvtMgr_IsMatchConditionThenToast
        {
            private static bool Prefix(ref bool __result)
            {
                if (ModState.ForceUnlockOptions && _inSelectOption)
                {
                    __result = true;
                    return false;
                }
                return true;
            }
        }

        // =====================================================================
        // 特殊分支对话无可用选项兜底自动结束 + 批量静默结算弹窗屏蔽
        // =====================================================================

        [HarmonyPatch(typeof(View.Evt.NewTalkView), "ShowOption")]
        internal static class Patch_NewTalkView_ShowOption
        {
            private static readonly FieldInfo FiCfg = AccessTools.Field(typeof(View.Evt.NewTalkView), "cfg");

            private static void Postfix(View.Evt.NewTalkView __instance)
            {
                try
                {
                    if (__instance == null) return;
                    TalkCfg cfg = FiCfg?.GetValue(__instance) as TalkCfg;
                    if (cfg == null) return;

                    List<CommonEvtOptionData> opts = Singleton<CommonEvtMgr>.Ins.GetTalkOptions(cfg.id, 1f, null, _isNew: true);
                    bool hasAnyClickable = false;
                    if (opts != null && opts.Count > 0)
                    {
                        if (ModState.ForceUnlockOptions)
                        {
                            hasAnyClickable = true;
                        }
                        else
                        {
                            for (int i = 0; i < opts.Count; i++)
                            {
                                if (opts[i] != null && (opts[i].conditioner == null || opts[i].conditioner.IsMatch()))
                                {
                                    hasAnyClickable = true;
                                    break;
                                }
                            }
                        }
                    }

                    if (!hasAnyClickable && cfg.GetNextTalk() == 0)
                    {
                        __instance.CloseView();
                        ModState.SetStatus($"对话 [{cfg.id}] 依赖专属流程上下文（无可用选项），已自动结束", source: "剧情");
                    }
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(ToastCtrl), nameof(ToastCtrl.Hint))]
        internal static class Patch_ToastCtrl_Hint
        {
            private static bool Prefix(HintData _data)
            {
                if (!ModState.SuppressBatchHintPopups)
                    return true;

                // 静默批量执行期间直接同步执行回调（确保价值观/方法论 Effector 真实生效），不入队弹窗
                try { _data?.callback?.Invoke(); } catch { }
                return false;
            }
        }

        [HarmonyPatch(typeof(HintHelper), nameof(HintHelper.ShowTalk))]
        internal static class Patch_HintHelper_ShowTalk
        {
            private static bool Prefix(Action _callback)
            {
                if (!ModState.SuppressBatchHintPopups)
                    return true;

                try { _callback?.Invoke(); } catch { }
                return false;
            }
        }

        // =====================================================================
        // 原生控制台输出回显捕获（供 Tab 7 日志面板显示）
        // =====================================================================

        [HarmonyPatch(typeof(DebugMgr), nameof(DebugMgr.Print))]
        internal static class Patch_DebugMgr_Print
        {
            private static void Postfix(string _txt)
            {
                if (!string.IsNullOrEmpty(_txt))
                    ModState.AppendLog("原生回显", _txt, false);
            }
        }

        [HarmonyPatch(typeof(DebugMgr), nameof(DebugMgr.PrintError))]
        internal static class Patch_DebugMgr_PrintError
        {
            private static void Postfix(string _txt)
            {
                if (!string.IsNullOrEmpty(_txt))
                    ModState.AppendLog("原生报错", _txt, true);
            }
        }

        // =====================================================================
        // v2.1.0 全局只读内存模拟：小游戏全跳过(#5) & 多周目与全荣誉(#16)（零污染 _global）
        // =====================================================================

        [HarmonyPatch(typeof(GlobalMgr), nameof(GlobalMgr.HasMinigamePlayed))]
        internal static class Patch_GlobalMgr_HasMinigamePlayed
        {
            private static bool Prefix(ref bool __result)
            {
                if (!ModState.UnlockAllMinigameSkip)
                    return true;

                __result = true;
                return false;
            }
        }

        [HarmonyPatch(typeof(GlobalMgr), nameof(GlobalMgr.GetWeeksCnt))]
        internal static class Patch_GlobalMgr_GetWeeksCnt
        {
            private static void Postfix(ref int __result)
            {
                if (ModState.SimMultiWeekAndHonor)
                {
                    int target = Mathf.Clamp(ModState.SimTargetWeek, 1, 99);
                    if (__result < target)
                        __result = target;
                }
            }
        }

        [HarmonyPatch(typeof(GlobalMgr), nameof(GlobalMgr.IsHonorUnlock))]
        internal static class Patch_GlobalMgr_IsHonorUnlock
        {
            private static bool Prefix(ref bool __result)
            {
                if (!ModState.SimMultiWeekAndHonor)
                    return true;

                __result = true;
                return false;
            }
        }

        [HarmonyPatch(typeof(GlobalMgr), nameof(GlobalMgr.GetHonorState))]
        internal static class Patch_GlobalMgr_GetHonorState
        {
            private static bool Prefix(ref int __result)
            {
                if (!ModState.SimMultiWeekAndHonor)
                    return true;

                __result = 2; // 2 = 已解锁且已激活
                return false;
            }
        }

        // =====================================================================
        // v2.1.0 事件 / 对话 / 选项 / 效果 / Flag / 属性 实时流水追踪器 (#10)
        // 带 [ThreadStatic] 防递归重入守卫，避免 ToEffectorStr 等内部调用二次触发
        // =====================================================================

        [ThreadStatic]
        private static int _traceDepth;

        private static string FormatFloatArray(List<float> arr)
        {
            if (arr == null || arr.Count == 0) return "[]";
            StringBuilder sb = new StringBuilder("[");
            for (int i = 0; i < arr.Count; i++)
            {
                if (i > 0) sb.Append(",");
                sb.Append(arr[i].ToString("0.##"));
            }
            sb.Append("]");
            return sb.ToString();
        }

        private static string FormatEffectMatrix(List<List<float>> matrix)
        {
            if (matrix == null || matrix.Count == 0) return "[]";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < matrix.Count; i++)
            {
                if (i > 0) sb.Append(" ");
                sb.Append(FormatFloatArray(matrix[i]));
            }
            return sb.ToString();
        }

        [HarmonyPatch(typeof(CommonEvtMgr), nameof(CommonEvtMgr.ShowEvent))]
        internal static class Patch_Trace_ShowEvent
        {
            private static void Prefix(int _id, float _rate)
            {
                if (!ModState.LiveTraceEnabled || _traceDepth > 0) return;
                _traceDepth++;
                try
                {
                    string title = "";
                    int type = 0;
                    if (Cfg.EvtCfgMap != null && Cfg.EvtCfgMap.TryGetValue(_id, out EvtCfg ec))
                    {
                        title = !string.IsNullOrEmpty(ec.title) ? ec.title : GameActions.Truncate(ec.desc, 22);
                        type = ec.type;
                    }
                    ModState.AddTrace("Evt", $"触发事件 [{_id}] {title} (type={type}, rate={_rate:0.##})");
                }
                catch { }
                finally { _traceDepth--; }
            }
        }

        [HarmonyPatch(typeof(CommonEvtMgr), nameof(CommonEvtMgr.ShowTalk), new Type[] { typeof(List<int>), typeof(Action), typeof(int), typeof(bool), typeof(bool), typeof(string) })]
        internal static class Patch_Trace_ShowTalkList
        {
            private static void Prefix(List<int> _ids)
            {
                if (!ModState.LiveTraceEnabled || _traceDepth > 0 || _ids == null || _ids.Count == 0) return;
                _traceDepth++;
                try
                {
                    int first = _ids[0];
                    string txt = "";
                    if (Cfg.TalkCfgMap != null && Cfg.TalkCfgMap.TryGetValue(first, out TalkCfg tc))
                        txt = GameActions.Truncate(GameActions.StripRichText(tc.content), 28);
                    string idsJoined = string.Join(",", _ids);
                    ModState.AddTrace("Talk", $"播放对话列 [{idsJoined}] {txt}");
                }
                catch { }
                finally { _traceDepth--; }
            }
        }

        [HarmonyPatch(typeof(CommonEvtMgr), nameof(CommonEvtMgr.ShowTalk), new Type[] { typeof(int), typeof(Action), typeof(int), typeof(bool), typeof(bool), typeof(string) })]
        internal static class Patch_Trace_ShowTalkSingle
        {
            private static void Prefix(int _id)
            {
                if (!ModState.LiveTraceEnabled || _traceDepth > 0 || _id <= 0) return;
                _traceDepth++;
                try
                {
                    string txt = "";
                    if (Cfg.TalkCfgMap != null && Cfg.TalkCfgMap.TryGetValue(_id, out TalkCfg tc))
                        txt = GameActions.Truncate(GameActions.StripRichText(tc.content), 28);
                    ModState.AddTrace("Talk", $"播放对话 [{_id}] {txt}");
                }
                catch { }
                finally { _traceDepth--; }
            }
        }

        [HarmonyPatch(typeof(CommonEvtMgr), nameof(CommonEvtMgr.SelectOption))]
        internal static class Patch_Trace_SelectOption
        {
            private static void Prefix(CommonEvtOptionData _option)
            {
                if (!ModState.LiveTraceEnabled || _traceDepth > 0 || _option == null || _option.cfg == null) return;
                _traceDepth++;
                try
                {
                    string txt = GameActions.Truncate(GameActions.StripRichText(_option.cfg.content), 26);
                    string next = _option.cfg.nextEvtId > 0 ? $" → nextEvt={_option.cfg.nextEvtId}" : "";
                    ModState.AddTrace("Opt", $"选择选项 [{_option.cfg.id}] {txt}{next}");
                }
                catch { }
                finally { _traceDepth--; }
            }
        }

        [HarmonyPatch(typeof(CommonEvtMgr), nameof(CommonEvtMgr.RunEffector), new Type[] { typeof(List<List<float>>), typeof(Effector), typeof(int), typeof(int), typeof(string), typeof(float), typeof(bool) })]
        internal static class Patch_Trace_RunEffectorList
        {
            private static void Prefix(List<List<float>> _effects, string _tag, float _rate)
            {
                if (!ModState.LiveTraceEnabled || _traceDepth > 0 || _effects == null || _effects.Count == 0) return;
                _traceDepth++;
                try
                {
                    string desc = "";
                    try { desc = GameActions.StripRichText(CommonEvtMgr.ToEffectorStr(_effects, null, 0, 0, _rate, 0, "；")); }
                    catch { }
                    string raw = FormatEffectMatrix(_effects);
                    string tagStr = string.IsNullOrEmpty(_tag) ? "" : $" | 来源:{GameActions.StripRichText(_tag)}";
                    ModState.AddTrace("Eff", $"执行效果({(string.IsNullOrEmpty(desc) ? "无译文" : desc)}){tagStr} (rate={_rate:0.##})", raw);
                }
                catch { }
                finally { _traceDepth--; }
            }
        }

        [HarmonyPatch(typeof(CommonEvtMgr), nameof(CommonEvtMgr.RunEffector), new Type[] { typeof(List<float>), typeof(Effector), typeof(int), typeof(int), typeof(string), typeof(float), typeof(bool) })]
        internal static class Patch_Trace_RunEffectorSingle
        {
            private static void Prefix(List<float> _effects, string _tag, float _rate)
            {
                if (!ModState.LiveTraceEnabled || _traceDepth > 0 || _effects == null || _effects.Count == 0) return;
                _traceDepth++;
                try
                {
                    string desc = "";
                    try { desc = GameActions.StripRichText(CommonEvtMgr.ToEffectorStr(_effects, null, 0, 0, _rate, 0, "；")); }
                    catch { }
                    string raw = FormatFloatArray(_effects);
                    string tagStr = string.IsNullOrEmpty(_tag) ? "" : $" | 来源:{GameActions.StripRichText(_tag)}";
                    ModState.AddTrace("Eff", $"执行单条效果({(string.IsNullOrEmpty(desc) ? "无译文" : desc)}){tagStr} (rate={_rate:0.##})", raw);
                }
                catch { }
                finally { _traceDepth--; }
            }
        }

        [HarmonyPatch(typeof(CommonEvtMgr), nameof(CommonEvtMgr.AddEvtSaveData))]
        internal static class Patch_Trace_AddEvtSaveData
        {
            private static void Prefix(int _evtId, int _pos, float _value)
            {
                if (!ModState.LiveTraceEnabled || _traceDepth > 0) return;
                _traceDepth++;
                try
                {
                    ModState.AddTrace("Flag", $"写入剧情 Flag: Evt={_evtId}, pos={_pos}, delta={_value:0.##}");
                }
                catch { }
                finally { _traceDepth--; }
            }
        }

        [HarmonyPatch(typeof(Role), nameof(Role.UpdateAttr))]
        internal static class Patch_Trace_RoleUpdateAttr
        {
            private static void Postfix(Role __instance, int _key, float _addValue, float _efficiency, string _tag, float __result)
            {
                if (!ModState.LiveTraceEnabled || !ModState.TraceIncludeAttrs || _traceDepth > 0) return;
                if (__instance == null || __instance.id != 0 || Mathf.Abs(_addValue) < 0.0001f) return;
                _traceDepth++;
                try
                {
                    string attrName = GameActions.GetAttrName(_key);
                    string tagStr = string.IsNullOrEmpty(_tag) ? "" : $" [{GameActions.StripRichText(_tag)}]";
                    ModState.AddTrace("Attr", $"主角属性 [{_key}]{attrName} {(_addValue >= 0 ? "+" : "")}{_addValue:0.##} (实际 {(__result >= 0 ? "+" : "")}{__result:0.##}, eff={_efficiency:0.##}){tagStr}");
                }
                catch { }
                finally { _traceDepth--; }
            }
        }

        // =====================================================================
        // 考场棋盘透视 X-Ray 即时同步未翻开格子分值（防止首步/重绘时 txt_name 被隐藏）
        // =====================================================================

        [HarmonyPatch(typeof(ExamMiniGameView), "SetCellState")]
        internal static class Patch_Exam1_SetCellState
        {
            private static void Postfix(ExamMiniGameView __instance, Cell_ExamItemUI _cell)
            {
                if (!ModState.ExamBoardXRay) return;
                Phase3Actions.OnExamSetCellStatePostfix(__instance, _cell, isExam2: false);
            }
        }

        [HarmonyPatch(typeof(Exam2MiniGameView), "SetCellState")]
        internal static class Patch_Exam2_SetCellState
        {
            private static void Postfix(Exam2MiniGameView __instance, Cell_ExamItemUI _cell)
            {
                if (!ModState.ExamBoardXRay) return;
                Phase3Actions.OnExamSetCellStatePostfix(__instance, _cell, isExam2: true);
            }
        }

        // =====================================================================
        // 考场步数无限拦截：OnClickCell 前置补偿 + 后置锁定 99 步，关闭后恢复正常扣减
        // =====================================================================

        [HarmonyPatch(typeof(ExamMiniGameView), "OnClickCell")]
        internal static class Patch_Exam1_OnClickCell
        {
            private static void Prefix(ExamMiniGameView __instance, Cell_ExamItemUI cell)
            {
                if (!ModState.InfiniteExamSteps) return;
                Phase3Actions.OnExamClickCellPrefix(__instance, cell, isExam2: false);
            }

            private static void Postfix(ExamMiniGameView __instance)
            {
                if (!ModState.InfiniteExamSteps) return;
                Phase3Actions.OnExamClickCellPostfix(__instance, isExam2: false);
            }
        }

        [HarmonyPatch(typeof(Exam2MiniGameView), "OnClickCell")]
        internal static class Patch_Exam2_OnClickCell
        {
            private static void Prefix(Exam2MiniGameView __instance, Cell_ExamItemUI cell)
            {
                if (!ModState.InfiniteExamSteps) return;
                Phase3Actions.OnExamClickCellPrefix(__instance, cell, isExam2: true);
            }

            private static void Postfix(Exam2MiniGameView __instance)
            {
                if (!ModState.InfiniteExamSteps) return;
                Phase3Actions.OnExamClickCellPostfix(__instance, isExam2: true);
            }
        }

        // =====================================================================
        // IncreaserOther.OnGetSelfValue 空引用兜底防护：
        // 防止全价值观/全探索点亮后，case 3003 (GetRole(loverId)==null)、case 208/211/212/215/3101 (NPC Role 为空)
        // 或 case 229 (GetRelationship(0)==null) 在计算三维(1/2/4)加成或推理社大型活动结算时抛出 NullReferenceException
        // =====================================================================

        [HarmonyPatch(typeof(IncreaserOther), "OnGetSelfValue")]
        internal static class Patch_IncreaserOther_OnGetSelfValue
        {
            private static Exception Finalizer(Exception __exception, IncreaserOther __instance, ref float __result)
            {
                if (__exception is NullReferenceException)
                {
                    __result = 0f;
                    return null;
                }
                return __exception;
            }
        }

        // =====================================================================
        // Live2D / TopView / ActionView 生命周期空引用防护：
        // 1. L2DModel.SetUrl：当宿主 GameObject 已销毁时直接跳过；当 url 相同且 !IsLoading 但 model 已被 Unity 销毁时，
        //    清空 url/loadState 与缓存组件引用使其重新加载，彻底杜绝 Component.get_gameObject NullReferenceException。
        // 2. TopView.Refresh：拦截已被销毁却仍挂在 EventMgr(10001/4001/4002) 上的僵尸 TopView，自动卸载监听并跳过，
        //    防止其抛出异常打断正常 TopView.Refresh 与 MainView.OnOpen。
        // 3. ActionView.Show / HideAll：防止异步子视图尚未完成 InitUI（canvasgroup_content/group_study 为空）时抛出 NRE。
        // =====================================================================

        internal static void ResetBrokenL2DModelState(L2DModel l2d)
        {
            if (l2d == null) return;
            try
            {
                FiL2DUrl?.SetValue(l2d, null);
                FiL2DModel?.SetValue(l2d, null);
                FiL2DLoadState?.SetValue(l2d, 0);
                FiL2DRenderCheckIdx?.SetValue(l2d, -1);
                FiL2DAnimator?.SetValue(l2d, null);
                FiL2DMotionCtrl?.SetValue(l2d, null);
                FiL2DRenderCtrl?.SetValue(l2d, null);
                FiL2DBlend?.SetValue(l2d, null);
                FiL2DExpressionCtrl?.SetValue(l2d, null);
                FiL2DLookCtrl?.SetValue(l2d, null);
                FiL2DRaycaster?.SetValue(l2d, null);
                FiL2DParmStore?.SetValue(l2d, null);
            }
            catch { }
        }

        internal static readonly FieldInfo FiL2DUrl = AccessTools.Field(typeof(L2DModel), "<url>k__BackingField");
        internal static readonly FieldInfo FiL2DModel = AccessTools.Field(typeof(L2DModel), "<model>k__BackingField");
        internal static readonly FieldInfo FiL2DLoadState = AccessTools.Field(typeof(L2DModel), "loadState");
        internal static readonly FieldInfo FiL2DRenderCheckIdx = AccessTools.Field(typeof(L2DModel), "renderCheckIdx");
        internal static readonly FieldInfo FiL2DAnimator = AccessTools.Field(typeof(L2DModel), "animator");
        internal static readonly FieldInfo FiL2DMotionCtrl = AccessTools.Field(typeof(L2DModel), "motionCtrl");
        internal static readonly FieldInfo FiL2DRenderCtrl = AccessTools.Field(typeof(L2DModel), "renderCtrl");
        internal static readonly FieldInfo FiL2DBlend = AccessTools.Field(typeof(L2DModel), "blend");
        internal static readonly FieldInfo FiL2DExpressionCtrl = AccessTools.Field(typeof(L2DModel), "expressionCtrl");
        internal static readonly FieldInfo FiL2DLookCtrl = AccessTools.Field(typeof(L2DModel), "lookCtrl");
        internal static readonly FieldInfo FiL2DRaycaster = AccessTools.Field(typeof(L2DModel), "raycaster");
        internal static readonly FieldInfo FiL2DParmStore = AccessTools.Field(typeof(L2DModel), "parmStore");
        internal static readonly FieldInfo FiActionCurShowGroup = AccessTools.Field(typeof(View.TheAction.ActionView), "curShowGroup");
        internal static readonly FieldInfo FiActionPhoneView = AccessTools.Field(typeof(View.TheAction.ActionView), "phoneView");

        internal static bool IsL2DModelAlive(L2DModel l2d)
        {
            if (l2d == null || FiL2DModel == null) return false;
            try
            {
                UnityEngine.Object modelObj = FiL2DModel.GetValue(l2d) as UnityEngine.Object;
                return modelObj != null;
            }
            catch { return false; }
        }

        [HarmonyPatch(typeof(L2DModel), nameof(L2DModel.SetUrl))]
        internal static class Patch_L2DModel_SetUrl
        {
            private static bool Prefix(L2DModel __instance, string _url)
            {
                if (__instance == null || string.IsNullOrEmpty(_url))
                    return true;

                // 宿主 GameObject 已被销毁（僵尸视图）：直接拦截，避免后续操作已销毁 Transform/Component
                if (__instance.gameObject == null || __instance.transform == null)
                    return false;

                // 当目标 url 与缓存 url 相同且不处于加载中（loadState != 1），但底层 CubismModel 已被 Unity 销毁（model == null）时，
                // 清空缓存状态，让原生 SetUrl 自然走入重新加载分支而非在 model.gameObject 上崩溃
                int loadState = FiL2DLoadState != null ? (int)FiL2DLoadState.GetValue(__instance) : 0;
                if (!IsL2DModelAlive(__instance) && !string.IsNullOrEmpty(__instance.url) && loadState != 1)
                {
                    ResetBrokenL2DModelState(__instance);
                }

                return true;
            }
        }

        [HarmonyPatch(typeof(View.Main.TopView), nameof(View.Main.TopView.Refresh))]
        internal static class Patch_TopView_Refresh
        {
            private static bool Prefix(View.Main.TopView __instance)
            {
                if (__instance == null)
                    return false;

                if (__instance.gameObject == null || __instance.group_top == null)
                {
                    try { __instance.RemoveAllListener(); } catch { }
                    return false;
                }

                return true;
            }
        }

        [HarmonyPatch(typeof(View.TheAction.ActionView), nameof(View.TheAction.ActionView.Show), new Type[] { typeof(int) })]
        internal static class Patch_ActionView_Show
        {
            private static bool Prefix(View.TheAction.ActionView __instance, int _group)
            {
                if (__instance == null)
                    return false;

                if (__instance.gameObject == null || __instance.group_study == null || __instance.group_content == null)
                {
                    try
                    {
                        if (__instance.viewState == ViewState.Init || __instance.viewState == ViewState.Closed)
                            __instance.Show();
                    }
                    catch { }
                    ModState.Log?.LogWarning($"[UI防护] 拦截到未就绪的 ActionView.Show({_group})（viewState={__instance.viewState}），已触发重新加载并避免 NRE");
                    return false;
                }

                return true;
            }
        }

        [HarmonyPatch(typeof(View.TheAction.ActionView), nameof(View.TheAction.ActionView.HideAll))]
        internal static class Patch_ActionView_HideAll
        {
            private static bool Prefix(View.TheAction.ActionView __instance, ref bool __result)
            {
                if (__instance == null)
                {
                    __result = true;
                    return false;
                }

                if (__instance.gameObject == null || __instance.canvasgroup_content == null || __instance.group_content == null)
                {
                    try { FiActionCurShowGroup?.SetValue(__instance, -1); } catch { }
                    __result = true;
                    return false;
                }

                // 防止 curShowGroup == 46 但 phoneView 为 null 时触发 phoneView.Back() 空引用
                int curGroup = FiActionCurShowGroup != null ? (int)FiActionCurShowGroup.GetValue(__instance) : -1;
                if (curGroup == 46 && FiActionPhoneView != null && FiActionPhoneView.GetValue(__instance) == null)
                {
                    try { FiActionCurShowGroup?.SetValue(__instance, -2); } catch { }
                }

                return true;
            }
        }
    }
}

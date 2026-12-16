using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using MiniGame.DND;
using Sdk;
using UnityEngine;
using View.Evt;
using View.Main;

namespace StudentAgeDebugMod.Core
{
    public sealed class SnapshotSlotInfo
    {
        public string FileName;
        public string DisplayLabel;
        public bool IsAutoProtect;
        public DateTime CreatedAt;
    }

    /// <summary>
    /// 多槽位独立历史栈快照管理器：
    /// - 手动快照栈：保留最近 5 条带时间戳与回合标签的手动快照（manual_*.snap），供下拉自由回档；
    /// - 高危保护栈：独立保存高危操作前自动快照（protect_*.snap，保留最近 5 条），严禁覆盖手动快照！
    /// </summary>
    public static class SnapshotManager
    {
        private const int MaxManualSlots = 5;
        private const int MaxProtectSlots = 5;

        public static string SnapshotDir => Path.Combine(Application.persistentDataPath, "DebugSnapshots");

        private static readonly List<SnapshotSlotInfo> _allSlots = new List<SnapshotSlotInfo>();
        private static bool _scanned;
        private static string _lastThrottleTag;
        private static float _lastThrottleTime = -999f;
        private static string _lastThrottleFile;

        public static List<SnapshotSlotInfo> GetSlots(bool rescan = false)
        {
            if (!_scanned || rescan)
            {
                RescanDisk();
            }
            return _allSlots;
        }

        public static SnapshotSlotInfo GetLatestManualSlot()
        {
            var list = GetSlots();
            for (int i = 0; i < list.Count; i++)
            {
                if (!list[i].IsAutoProtect)
                    return list[i];
            }
            return list.Count > 0 ? list[0] : null;
        }

        public static string GetLatestSummary()
        {
            SnapshotSlotInfo latest = GetLatestManualSlot();
            return latest != null ? latest.DisplayLabel : "暂无手动快照";
        }

        public static bool CanTakeOrLoadSnapshot(out string reason)
        {
            if (Game.GetGameState() != GameState.Running)
            {
                reason = "当前不在对局中（需先进入游戏存档）";
                return false;
            }

            if (Singleton<RoundMgr>.Ins == null || Singleton<RoundMgr>.Ins.RoundState != RoundState.FinishPrepare)
            {
                reason = "回合正在结算/过场动画中，请稍候";
                return false;
            }

            if (UIMgr.IsShowingMask() || UIMgr.IsViewOpeningOrOpened<LoadingView>())
            {
                reason = "当前正在加载或存在遮罩，请稍候";
                return false;
            }

            if (UIMgr.IsViewOpened<NewTalkView>() || UIMgr.IsViewOpened<StateEvtView>() || UIMgr.IsViewOpened<EndingView>() || UIMgr.IsViewOpened<CGView>())
            {
                reason = "请先结束当前对话/事件/CG/结局界面再操作快照";
                return false;
            }

            reason = null;
            return true;
        }

        public static bool SaveManualSnapshot(string customNote = null)
        {
            string tag = string.IsNullOrWhiteSpace(customNote) ? "手动" : customNote.Trim();
            return SaveSnapshotInternal(isAutoProtect: false, tag: tag, out _);
        }

        public static bool SaveAutoProtectSnapshot(string actionName, out string savedFile)
        {
            // 存入独立保护槽，绝不覆盖任何手动快照！
            return SaveSnapshotInternal(isAutoProtect: true, tag: "保护-" + actionName, out savedFile);
        }

        /// <summary>
        /// L2 破坏性操作专用：30 秒内同类操作复用最近保护快照，避免连点冲刷 5 个独立保护槽。
        /// </summary>
        public static bool SaveAutoProtectSnapshotThrottled(string actionName, out string savedFile, float throttleSeconds = 30f)
        {
            string tag = string.IsNullOrWhiteSpace(actionName) ? "操作" : actionName.Trim();
            if (string.Equals(_lastThrottleTag, tag, StringComparison.Ordinal)
                && (Time.unscaledTime - _lastThrottleTime) < throttleSeconds
                && !string.IsNullOrEmpty(_lastThrottleFile))
            {
                savedFile = _lastThrottleFile;
                return true;
            }

            if (SaveAutoProtectSnapshot(tag, out savedFile))
            {
                _lastThrottleTag = tag;
                _lastThrottleTime = Time.unscaledTime;
                _lastThrottleFile = savedFile;
                return true;
            }
            return false;
        }

        private static bool SaveSnapshotInternal(bool isAutoProtect, string tag, out string savedFileName)
        {
            savedFileName = null;
            if (!CanTakeOrLoadSnapshot(out string reason))
            {
                ModState.SetStatus("快照失败: " + reason, isError: true, source: "快照");
                return false;
            }

            try
            {
                if (!Directory.Exists(SnapshotDir))
                    Directory.CreateDirectory(SnapshotDir);

                int round = Singleton<RoundMgr>.Ins.GetRound();
                int year = Singleton<RoundMgr>.Ins.GetYear();
                int grade = Singleton<RoleMgr>.Ins.GetRole() != null ? Singleton<RoleMgr>.Ins.GetRole().Grade : 0;
                DateTime now = DateTime.Now;
                string prefix = isAutoProtect ? "protect_" : "manual_";
                string fileName = $"{prefix}{now:yyyyMMdd_HHmmss_fff}.snap";

                bool ok = SaveMgrEx.Save(_isGlobal: false, SnapshotDir, fileName);
                if (!ok)
                {
                    ModState.SetStatus("SaveMgrEx.Save 返回 false，请查看日志", isError: true, source: "快照");
                    return false;
                }

                string kindPrefix = isAutoProtect ? "[保护]" : "[手动]";
                string label = $"{kindPrefix} R{round}({year}年/G{grade}) {tag} {now:HH:mm:ss}";
                WriteMetaSidecar(fileName, label);

                PruneOldSlots(isAutoProtect ? "protect_*.snap" : "manual_*.snap", isAutoProtect ? MaxProtectSlots : MaxManualSlots);
                RescanDisk();

                savedFileName = fileName;
                ModState.SetStatus($"快照已保存: {label}", source: "快照");
                return true;
            }
            catch (Exception ex)
            {
                ModState.SetStatus("快照保存异常: " + ex.Message, isError: true, source: "快照");
                return false;
            }
        }

        private static void WriteMetaSidecar(string snapFileName, string label)
        {
            try
            {
                string metaPath = Path.Combine(SnapshotDir, snapFileName + ".meta");
                File.WriteAllText(metaPath, label, Encoding.UTF8);
            }
            catch { }
        }

        private static void PruneOldSlots(string pattern, int keepCount)
        {
            try
            {
                string[] files = Directory.GetFiles(SnapshotDir, pattern);
                if (files.Length <= keepCount) return;

                Array.Sort(files, (a, b) => File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));
                for (int i = keepCount; i < files.Length; i++)
                {
                    try { File.Delete(files[i]); } catch { }
                    string meta = files[i] + ".meta";
                    if (File.Exists(meta))
                    {
                        try { File.Delete(meta); } catch { }
                    }
                }
            }
            catch { }
        }

        public static void RescanDisk()
        {
            _scanned = true;
            _allSlots.Clear();
            if (!Directory.Exists(SnapshotDir))
                return;

            try
            {
                string[] files = Directory.GetFiles(SnapshotDir, "*.snap");
                Array.Sort(files, (a, b) => File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)));

                for (int i = 0; i < files.Length; i++)
                {
                    string fn = Path.GetFileName(files[i]);
                    bool isProtect = fn.StartsWith("protect_", StringComparison.OrdinalIgnoreCase)
                                  || fn.StartsWith("_auto_", StringComparison.OrdinalIgnoreCase);
                    string metaPath = files[i] + ".meta";
                    string label = null;
                    if (File.Exists(metaPath))
                    {
                        try { label = File.ReadAllText(metaPath, Encoding.UTF8).Trim(); } catch { }
                    }
                    DateTime dt = File.GetLastWriteTime(files[i]);
                    if (string.IsNullOrEmpty(label))
                    {
                        label = $"{(isProtect ? "[保护]" : "[手动]")} {fn} ({dt:MM-dd HH:mm:ss})";
                    }

                    _allSlots.Add(new SnapshotSlotInfo
                    {
                        FileName = fn,
                        DisplayLabel = label,
                        IsAutoProtect = isProtect,
                        CreatedAt = dt
                    });
                }
            }
            catch { }
        }

        public static bool DeleteSlot(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return false;
            try
            {
                string full = Path.Combine(SnapshotDir, fileName);
                if (File.Exists(full)) File.Delete(full);
                if (File.Exists(full + ".meta")) File.Delete(full + ".meta");
                RescanDisk();
                ModState.SetStatus("已删除快照: " + fileName, source: "快照");
                return true;
            }
            catch (Exception ex)
            {
                ModState.SetStatus("删除快照失败: " + ex.Message, isError: true, source: "快照");
                return false;
            }
        }

        public static bool LoadLatestManualOrFirst()
        {
            SnapshotSlotInfo slot = GetLatestManualSlot();
            if (slot == null)
            {
                ModState.SetStatus("尚无可用快照，请先点击【一键快照】", isError: true, source: "快照");
                return false;
            }
            return LoadSnapshot(slot.FileName, slot.DisplayLabel);
        }

        public static bool LoadSnapshot(string fileName, string displayLabel = null)
        {
            string fullPath = Path.Combine(SnapshotDir, fileName);
            if (!File.Exists(fullPath))
            {
                ModState.SetStatus("快照文件不存在: " + fileName, isError: true, source: "快照");
                RescanDisk();
                return false;
            }

            if (Game.GetGameState() != GameState.Running)
            {
                ModState.SetStatus("回档失败: 请先进入游戏对局后再使用快照回档", isError: true, source: "快照");
                return false;
            }

            if (UIMgr.IsViewOpeningOrOpened<LoadingView>())
            {
                ModState.SetStatus("回档失败: 当前正在加载画面中，请稍候", isError: true, source: "快照");
                return false;
            }

            try
            {
                // 回档前先主动清理任何残留弹窗、遮罩与常驻画布队列
                GameActions.EmergencyCloseStuckPopups(silent: true);

                AudioMgrEx.StopAllMusic();
                try { DNDCtrl.Ins?.Clear(); } catch { }
                // 关闭全部视图前先安全回收顶栏 Live2D，避免 Destroy(TopView) 后遗留悬空 CubismModel
                try { GameActions.ResetTopViewL2DIfPresent(); } catch { }
                UIMgr.CloseAllView();
                UIMgr.OpenView<LoadingView>(UILayerType.None, null, new object[] { 1f });
                Singleton<ToastCtrl>.Ins?.Clear();

                bool ok = SaveMgrEx.Load(_isGlobal: false, SnapshotDir, fileName);
                if (!ok)
                {
                    ModState.SetStatus("快照反序列化失败，正在返回主标题", isError: true, source: "快照");
                    AudioMgrEx.PlayBgm();
                    UIMgr.OpenView<EntryView>(UILayerType.None, null, Array.Empty<object>());
                    return false;
                }

                string label = string.IsNullOrEmpty(displayLabel) ? fileName : displayLabel;
                Singleton<TimerMgr>.Ins.FrameDelay(() =>
                {
                    try
                    {
                        L2DCtrl.Clear();
                        RedpointMgr.Clear();
                        UIMgr.OpenView<TopView>(UILayerType.None, null, Array.Empty<object>());
                        Singleton<FuncMgr>.Ins.Start(Singleton<CommonEvtMgr>.Ins.ShowNewRoundEvent);
                        RedpointHelper.CheckRedpoint();
                        Singleton<ToastCtrl>.Ins.Start();
                        Singleton<ProfileMgr>.Ins.GetEndingData().CheckJobUnlock();
                        Singleton<ProfileMgr>.Ins.HonorEnableWhenLoadGame();
                        // 回档重建后延时校验一次主界面与 ActionView 状态，防止异步加载竞态残留半初始化态
                        Singleton<TimerMgr>.Ins.FrameDelay(() =>
                        {
                            try { GameActions.EnsureMainAndTopViewHealthy(); } catch { }
                        }, 3);
                        ModState.SetStatus($"快照回档成功 -> {label}（当前 R{Singleton<RoundMgr>.Ins.GetRound()}）", source: "快照");
                    }
                    catch (Exception rebuildEx)
                    {
                        ModState.SetStatus("回档后重建 UI 异常: " + rebuildEx.Message, isError: true, source: "快照");
                    }
                }, 2);

                return true;
            }
            catch (Exception ex)
            {
                ModState.SetStatus("快照回档异常: " + ex.Message, isError: true, source: "快照");
                return false;
            }
        }
    }
}

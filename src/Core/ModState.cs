using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace StudentAgeDebugMod.Core
{
    public sealed class LogLineEntry
    {
        public string Time;
        public string Source;
        public string Message;
        public bool IsError;
    }

    public sealed class TraceEntry
    {
        public string Time;
        public string Category; // Evt / Talk / Opt / Eff / Flag / Attr
        public string Summary;
        public string Detail;
    }

    public static class ModState
    {
        public const string PluginGuid = "com.zibuyu3055.studentage.debugmod";
        public const string PluginName = "学生时代可视化调试控制台";
        public const string PluginVersion = "2.2.1";

        public static ManualLogSource Log { get; internal set; }

        public static string SandboxSaveDir => Path.Combine(Application.persistentDataPath, "DebugSandboxSaves");

        // 默认与边界窗口尺寸常数
        public const float DefaultWindowWidth = 1040f;
        public const float DefaultWindowHeight = 720f;
        public const float MinWindowWidth = 860f;
        public const float MinWindowHeight = 520f;
        public const float DefaultMiddlePaneRatio = 0.36f;

        // BepInEx 配置项
        public static ConfigEntry<KeyCode> MenuHotkey { get; internal set; }
        public static ConfigEntry<KeyCode> HudHotkey { get; internal set; }
        public static ConfigEntry<bool> DefaultSandboxOnStart { get; internal set; }
        public static ConfigEntry<bool> ShowHudOnStart { get; internal set; }
        public static ConfigEntry<float> UiScaleConfig { get; internal set; }
        public static ConfigEntry<bool> AutoHideMenuDuringStoryConfig { get; internal set; }
        public static ConfigEntry<float> CustomWindowWidthConfig { get; internal set; }
        public static ConfigEntry<float> CustomWindowHeightConfig { get; internal set; }
        public static ConfigEntry<float> MiddlePaneRatioConfig { get; internal set; }

        // 缩放比例 (1.0 / 1.15 / 1.3)
        public static float UiScale
        {
            get => UiScaleConfig != null ? Mathf.Clamp(UiScaleConfig.Value, 1.0f, 1.3f) : 1.0f;
            set
            {
                float clamped = Mathf.Clamp(value, 1.0f, 1.3f);
                if (UiScaleConfig != null) UiScaleConfig.Value = clamped;
            }
        }

        // 剧情/对话/CG/热线进行时自动隐藏主控制台，彻底结束后自动恢复弹出（默认 true，持久化写入 BepInEx 配置）
        private static bool _autoHideMenuDuringStory = true;
        public static bool AutoHideMenuDuringStory
        {
            get => AutoHideMenuDuringStoryConfig != null ? AutoHideMenuDuringStoryConfig.Value : _autoHideMenuDuringStory;
            set
            {
                _autoHideMenuDuringStory = value;
                if (AutoHideMenuDuringStoryConfig != null) AutoHideMenuDuringStoryConfig.Value = value;
                if (!value)
                {
                    WasMenuOpenBeforeStory = false;
                    StoryEndIdleTimer = 0f;
                }
            }
        }

        // 剧情自动隐藏/回弹状态机运行态（不写入配置文件）
        public static bool WasMenuOpenBeforeStory { get; set; }
        public static float StoryEndIdleTimer { get; set; }

        // 主窗口自定义宽高与中栏比例（拖拽期间仅更新内存态，松手后 CommitLayoutConfig 写盘）
        private static float _customWindowWidth = DefaultWindowWidth;
        private static float _customWindowHeight = DefaultWindowHeight;
        private static float _middlePaneRatio = DefaultMiddlePaneRatio;

        public static float CustomWindowWidth
        {
            get => Mathf.Clamp(_customWindowWidth, MinWindowWidth, 3840f);
            set => _customWindowWidth = Mathf.Clamp(value, MinWindowWidth, 3840f);
        }

        public static float CustomWindowHeight
        {
            get => Mathf.Clamp(_customWindowHeight, MinWindowHeight, 2160f);
            set => _customWindowHeight = Mathf.Clamp(value, MinWindowHeight, 2160f);
        }

        public static float MiddlePaneRatio
        {
            get => Mathf.Clamp(_middlePaneRatio, 0.20f, 0.72f);
            set => _middlePaneRatio = Mathf.Clamp(value, 0.20f, 0.72f);
        }

        public static void LoadLayoutFromConfig()
        {
            if (CustomWindowWidthConfig != null)
                _customWindowWidth = Mathf.Clamp(CustomWindowWidthConfig.Value, MinWindowWidth, 3840f);
            if (CustomWindowHeightConfig != null)
                _customWindowHeight = Mathf.Clamp(CustomWindowHeightConfig.Value, MinWindowHeight, 2160f);
            if (MiddlePaneRatioConfig != null)
                _middlePaneRatio = Mathf.Clamp(MiddlePaneRatioConfig.Value, 0.20f, 0.72f);
        }

        public static void CommitLayoutConfig()
        {
            if (CustomWindowWidthConfig != null) CustomWindowWidthConfig.Value = CustomWindowWidth;
            if (CustomWindowHeightConfig != null) CustomWindowHeightConfig.Value = CustomWindowHeight;
            if (MiddlePaneRatioConfig != null) MiddlePaneRatioConfig.Value = MiddlePaneRatio;
        }

        public static void ResetWindowLayoutToDefault()
        {
            CustomWindowWidth = DefaultWindowWidth;
            CustomWindowHeight = DefaultWindowHeight;
            MiddlePaneRatio = DefaultMiddlePaneRatio;
            CommitLayoutConfig();
        }

        // 窗口可见状态
        public static bool ShowMainMenu { get; set; }
        public static bool ShowMonitorHud { get; set; }

        // 沙盒与机制开关
        public static bool SandboxEnabled { get; set; } = true;
        public static bool ForceUnlockOptions { get; set; } = false;
        public static bool PreviewAllCGs { get; set; } = false;
        public static bool ForceBypassEventSafety { get; set; } = false;

        // v2.1.0 全局只读内存模拟与透视开关（零污染 _global）
        public static bool UnlockAllMinigameSkip { get; set; } = false;
        public static bool ExamBoardXRay { get; set; } = false;
        public static bool InfiniteExamSteps { get; set; } = false;
        public static bool SimMultiWeekAndHonor { get; set; } = false;
        public static int SimTargetWeek { get; set; } = 3;

        // v2.1.0 事件/选项/效果实时流水追踪
        public static bool LiveTraceEnabled { get; set; } = false;
        public static bool TraceIncludeAttrs { get; set; } = false;
        public const int MaxTraceEntries = 300;
        public static readonly List<TraceEntry> TraceEntries = new List<TraceEntry>(MaxTraceEntries);
        public static readonly object TraceLock = new object();

        public static void AddTrace(string category, string summary, string detail = "")
        {
            if (!LiveTraceEnabled) return;
            lock (TraceLock)
            {
                if (TraceEntries.Count >= MaxTraceEntries)
                    TraceEntries.RemoveAt(0);
                TraceEntries.Add(new TraceEntry
                {
                    Time = DateTime.Now.ToString("HH:mm:ss.fff"),
                    Category = category ?? "Trace",
                    Summary = summary ?? string.Empty,
                    Detail = detail ?? string.Empty
                });
            }
        }

        public static void ClearTraces()
        {
            lock (TraceLock)
            {
                TraceEntries.Clear();
            }
        }

        // 内部运行态控制标志
        public static bool SuppressBatchHintPopups { get; set; } = false;
        public static bool IsCustomCgPreviewActive { get; set; } = false;
        public static int CustomCgPreviewOpenedFrame { get; set; } = -1;

        // 爽玩资源锁定开关
        public static bool LockFullEnergy { get; set; } = false;
        public static bool LockZeroPressure { get; set; } = false;
        public static bool LockHighMood { get; set; } = false;

        // 后台监控浮窗显示项勾选
        public static bool HudShowThreeAttrs { get; set; } = true;
        public static bool HudShowSpecialtyLock { get; set; } = true;
        public static bool HudShowStudyEfficiency { get; set; } = true;
        public static bool HudShowStudyCounts { get; set; } = true;
        public static bool HudShowHiddenAttrs { get; set; } = true;

        // 拦截统计计数
        public static int BlockedOfficialSaves { get; internal set; }
        public static int BlockedGlobalSaves { get; internal set; }
        public static int BlockedSteamCalls { get; internal set; }
        public static int BlockedGlobalMutations { get; internal set; }
        public static int BlockedDangerousCmds { get; internal set; }

        // 底部状态提示条与 Tab 7 共享操作日志环形缓冲
        public static string LastStatusMessage { get; private set; } = "就绪（沙盒保护已开启：可正常读取原档，仅拦截覆盖写盘与 Steam 成就）";
        public static bool LastStatusIsError { get; private set; }
        public static string LastStatusTime { get; private set; } = DateTime.Now.ToString("HH:mm:ss");

        private const int MaxLogEntries = 200;
        public static readonly List<LogLineEntry> OperationLogs = new List<LogLineEntry>(MaxLogEntries);

        public static void SetStatus(string message, bool isError = false, string source = "插件")
        {
            LastStatusMessage = message ?? string.Empty;
            LastStatusIsError = isError;
            LastStatusTime = DateTime.Now.ToString("HH:mm:ss");

            AppendLog(source, LastStatusMessage, isError);

            if (Log != null)
            {
                if (isError)
                    Log.LogWarning($"[{source}] " + LastStatusMessage);
                else
                    Log.LogInfo($"[{source}] " + LastStatusMessage);
            }
        }

        public static void AppendLog(string source, string message, bool isError = false)
        {
            if (OperationLogs.Count >= MaxLogEntries)
                OperationLogs.RemoveAt(0);

            OperationLogs.Add(new LogLineEntry
            {
                Time = DateTime.Now.ToString("HH:mm:ss"),
                Source = source ?? "系统",
                Message = message ?? string.Empty,
                IsError = isError
            });
        }
    }
}

# AGENTS.md — StudentAgeDebugMod 工程常驻开发规范

本文件为 `F:\StudentAgeDebugMod\` 工程的常驻铁律，所有功能迭代、重构与 Bug 修复必须严格遵守。

## 1. 工程路径与构建部署
- **游戏反编译源码目录**：`E:\下载\GameStudy\`（含 C# 源码与 `Data/Assets/Res/Cfgs/zh-cn/` 配置表）。
- **Mod 编译脚本**：`F:\StudentAgeDebugMod\build.bat`（输出 `bin\StudentAgeDebugMod.dll`）。
- **游戏部署路径**：`F:\SteamLibrary\steamapps\common\StudentAge\BepInEx\plugins\StudentAgeDebugMod.dll`（可使用 `更新部署DLL.bat` 覆盖部署）。

## 2. UI 控件与窗口规范
- **布尔开关铁律**：所有布尔开关必须使用 `UiTheme.DrawToggle(...)`，**严禁**使用原生 `GUILayout.Toggle`。
- **主窗口标题铁律**：主窗口顶栏标题固定维持 `学生时代可视化调试控制台（菜单:F9 / 浮窗:F10）`（动态读取热键配置，**不带版本号后缀**）。
- **排版防裁切红线**：
  - 严禁嵌套 `ScrollView`：每个页签及子页签严格采用「顶部固定控制头 + 底部唯一全高主 `ScrollView`」结构，各子页签独立持有 `Vector2` 滚动位置，切换子页签时必须释放键盘焦点并清除待确认态。
  - 卡片内部净宽上限 **`≤ 692px`**，右侧操作按钮组总宽（含间距）严格 **`≤ 268px`**，卡片行内紧凑按钮统一使用 `CompactButtonStyle` / `CompactGreenButtonStyle` / `CompactDangerButtonStyle`（`fontSize = 14`，`padding = (8, 8, 3, 3)`，`Height = 26f`），确保 `1.0x / 1.15x / 1.3x` 缩放下均无文字裁切。

## 3. 安全沙盒与防呆保护规范
- **全局防污染**：严禁向 `_global` 全局存档或 Steam 成就系统写入脏数据。
- **三阶破坏性操作分级**：
  - **L1（轻度单项移除）**：使用 `CompactDangerButtonStyle` 红底警示色，单点直执行并在底部状态栏回显。
  - **L2（中度批量清理 / 结构性重置）**：使用 `UiTheme.DrawConfirmDangerButton` 原地行内二次确认（`[确认]` + `[×]`，5 秒超时或切页/点击他处自动复位），执行前联动 `SnapshotManager.SaveAutoProtectSnapshotThrottled`（30 秒同类节流，写入独立保护槽，绝不覆盖手动快照）。
  - **L3（重度状态机高危 / 全局写盘）**：折叠隔离 + `DangerBoxStyle` 警示横幅二次确认 + 强制前置 `SnapshotManager.SaveAutoProtectSnapshot`（拍照失败则直接熔断中止）。

## 4. 源码零猜测核验铁律
- 所有反射调用（`AccessTools` / `GetField` / `GetMethod`）、游戏底层字段名、方法签名、枚举值与配置表中文名称，**必须先在 `E:\下载\GameStudy\` 中查阅实证**，严禁按拼音或记忆猜测。
- 所有写游戏数据的调试方法外层必须包裹 `try-catch`，异常统一通过 `ModState.SetStatus(..., isError: true)` 回显，严禁未捕获异常导致游戏主循环中断。

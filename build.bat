@echo off
setlocal

set "CSC=C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\Roslyn\csc.exe"
set "GAME_MANAGED=F:\SteamLibrary\steamapps\common\StudentAge\StudentAge_Data\Managed"
set "BEPINEX_CORE=F:\StudentAgeDebugMod\deps\BepInEx_5.4.23.2_x64\BepInEx\core"
set "OUT_DIR=F:\StudentAgeDebugMod\bin"
set "OUT_DLL=%OUT_DIR%\StudentAgeDebugMod.dll"

if not exist "%CSC%" goto err_csc
if not exist "%GAME_MANAGED%\Assembly-CSharp.dll" goto err_game
if not exist "%BEPINEX_CORE%\BepInEx.dll" goto err_bep
if not exist "%OUT_DIR%" mkdir "%OUT_DIR%"

echo [Build] Compiling StudentAgeDebugMod.dll ...
"%CSC%" ^
  /nologo ^
  /target:library ^
  /langversion:latest ^
  /optimize+ ^
  /nostdlib+ ^
  /noconfig ^
  /utf8output ^
  /out:"%OUT_DLL%" ^
  /r:"%GAME_MANAGED%\mscorlib.dll" ^
  /r:"%GAME_MANAGED%\netstandard.dll" ^
  /r:"%GAME_MANAGED%\System.dll" ^
  /r:"%GAME_MANAGED%\System.Core.dll" ^
  /r:"%GAME_MANAGED%\Assembly-CSharp.dll" ^
  /r:"%GAME_MANAGED%\Assembly-CSharp-firstpass.dll" ^
  /r:"%GAME_MANAGED%\UnityEngine.dll" ^
  /r:"%GAME_MANAGED%\UnityEngine.CoreModule.dll" ^
  /r:"%GAME_MANAGED%\UnityEngine.IMGUIModule.dll" ^
  /r:"%GAME_MANAGED%\UnityEngine.InputLegacyModule.dll" ^
  /r:"%GAME_MANAGED%\UnityEngine.TextRenderingModule.dll" ^
  /r:"%GAME_MANAGED%\UnityEngine.UI.dll" ^
  /r:"%GAME_MANAGED%\UnityEngine.UIModule.dll" ^
  /r:"%GAME_MANAGED%\Unity.TextMeshPro.dll" ^
  /r:"%GAME_MANAGED%\Unity.InputSystem.dll" ^
  /r:"%BEPINEX_CORE%\BepInEx.dll" ^
  /r:"%BEPINEX_CORE%\0Harmony.dll" ^
  "F:\StudentAgeDebugMod\src\Plugin.cs" ^
  "F:\StudentAgeDebugMod\src\Core\ModState.cs" ^
  "F:\StudentAgeDebugMod\src\Core\ModSelfCheck.cs" ^
  "F:\StudentAgeDebugMod\src\Core\SandboxPatches.cs" ^
  "F:\StudentAgeDebugMod\src\Core\SnapshotManager.cs" ^
  "F:\StudentAgeDebugMod\src\Core\GameActions.cs" ^
  "F:\StudentAgeDebugMod\src\Core\Phase2Actions.cs" ^
  "F:\StudentAgeDebugMod\src\Core\Phase3Actions.cs" ^
  "F:\StudentAgeDebugMod\src\UI\UiTheme.cs" ^
  "F:\StudentAgeDebugMod\src\UI\InputBlocker.cs" ^
  "F:\StudentAgeDebugMod\src\UI\MonitorHudWindow.cs" ^
  "F:\StudentAgeDebugMod\src\UI\Tab4StudyView.cs" ^
  "F:\StudentAgeDebugMod\src\UI\Tab5RelationView.cs" ^
  "F:\StudentAgeDebugMod\src\UI\Tab6BagBookView.cs" ^
  "F:\StudentAgeDebugMod\src\UI\Tab7LabConsoleView.cs" ^
  "F:\StudentAgeDebugMod\src\UI\Tab8StoryDiagView.cs" ^
  "F:\StudentAgeDebugMod\src\UI\Tab9EndingJobView.cs" ^
  "F:\StudentAgeDebugMod\src\UI\MainMenuWindow.cs"

if errorlevel 1 goto err_build
echo [OK] Build succeeded: %OUT_DLL%
exit /b 0

:err_csc
echo [Error] Roslyn csc.exe not found: %CSC%
exit /b 1

:err_game
echo [Error] Game Managed dir not found: %GAME_MANAGED%
exit /b 1

:err_bep
echo [Error] BepInEx core dir not found: %BEPINEX_CORE%
exit /b 1

:err_build
echo [Error] Compilation failed.
exit /b 1
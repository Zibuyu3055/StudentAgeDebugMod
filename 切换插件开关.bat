@echo off
setlocal

set "GAME_DIR=F:\SteamLibrary\steamapps\common\StudentAge"
set "DLL_ON=%GAME_DIR%\winhttp.dll"
set "DLL_OFF=%GAME_DIR%\winhttp.dll.off"

echo ========================================================
echo   学生时代 BepInEx 调试插件 一键纯净切换脚本
echo   Target: %GAME_DIR%
echo ========================================================
echo.

tasklist /FI "IMAGENAME eq StudentAge.exe" 2>nul | find /I "StudentAge.exe" >nul
if not errorlevel 1 goto game_running

if exist "%DLL_ON%" goto do_disable
if exist "%DLL_OFF%" goto do_enable
goto not_installed

:do_disable
if exist "%DLL_OFF%" goto both_exist
ren "%DLL_ON%" "winhttp.dll.off"
if errorlevel 1 goto ren_failed
echo [已切换] 插件已禁用 -^> 当前为【纯净原版模式】
echo          (winhttp.dll -^> winhttp.dll.off)
goto done

:do_enable
ren "%DLL_OFF%" "winhttp.dll"
if errorlevel 1 goto ren_failed
echo [已切换] 插件已启用 -^> 当前为【BepInEx 调试插件模式】
echo          (winhttp.dll.off -^> winhttp.dll)
goto done

:game_running
echo [提示] 检测到 StudentAge.exe 正在运行，请先退出游戏后再切换！
goto done

:both_exist
echo [警告] 游戏目录同时存在 winhttp.dll 与 winhttp.dll.off，请手动清理！
goto done

:ren_failed
echo [失败] 重命名失败，请检查文件权限或安全软件占用。
goto done

:not_installed
echo [提示] 尚未检测到 winhttp.dll 或 winhttp.dll.off，请先安装 BepInEx 5 (x64)。
goto done

:done
echo.
pause
exit /b 0
@echo off
setlocal

set "SRC=F:\StudentAgeDebugMod\bin\StudentAgeDebugMod.dll"
set "DST=F:\SteamLibrary\steamapps\common\StudentAge\BepInEx\plugins\StudentAgeDebugMod.dll"

echo ========================================================
echo   学生时代 调试插件 DLL 一键更新部署脚本
echo ========================================================
echo.

if not exist "%SRC%" goto no_src

tasklist /FI "IMAGENAME eq StudentAge.exe" 2>nul | find /I "StudentAge.exe" >nul
if not errorlevel 1 goto game_running

copy /Y "%SRC%" "%DST%" >nul
if errorlevel 1 goto copy_failed

echo [成功] 已将最新 StudentAgeDebugMod.dll 部署至游戏 plugins 目录！
goto done

:no_src
echo [失败] 未找到编译产物: %SRC%
echo        请先运行 build.bat 编译。
goto done

:game_running
echo [提示] 检测到 StudentAge.exe 正在运行，请先退出游戏后再双击本脚本覆盖 DLL！
goto done

:copy_failed
echo [失败] 覆盖复制失败，请检查文件占用或目录权限。
goto done

:done
echo.
pause
exit /b 0
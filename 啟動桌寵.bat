@echo off
chcp 65001 >nul
cd /d "%~dp0"
if exist "unity\Build\Chico.exe" (
  start "" "unity\Build\Chico.exe"
) else (
  echo 還沒建置 Unity 版，先用 Python 版啟動。建置請執行 build_chico_exe.bat
  start "" pythonw chico_pet.pyw
)
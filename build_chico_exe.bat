@echo off
chcp 65001 >nul
cd /d "%~dp0"
rem 建置 Unity 版 Chico（桌寵＋小遊戲同一個 exe）到 unity\Build\Chico.exe
set "UNITY=C:\Program Files\Unity\Hub\Editor\6000.5.7f1\Editor\Unity.exe"
if not exist "%UNITY%" (
  echo 找不到 Unity 6000.5.7f1：%UNITY%
  echo 請用 Unity Hub 安裝，或修改這個檔案裡的 UNITY 路徑。
  exit /b 1
)
echo 匯入 PSD 素材 ...
"%UNITY%" -batchmode -quit -projectPath "unity\ChicoGames" -executeMethod Chico.Import.ChicoImporter.ImportBatch -logFile "unity\import.log"
if errorlevel 1 (
  echo 匯入失敗，請看 unity\import.log
  exit /b 1
)
echo 建置 Chico.exe ...
"%UNITY%" -batchmode -quit -projectPath "unity\ChicoGames" -executeMethod BuildScript.Build -logFile "unity\build.log"
if errorlevel 1 (
  echo 建置失敗，請看 unity\build.log
  exit /b 1
)
echo.
echo Done: unity\Build\Chico.exe
exit /b 0
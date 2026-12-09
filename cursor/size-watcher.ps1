# Chico 洋裝游標：背景小程式，讓游標在每個螢幕上都是 84px
#
# Windows 的實際游標大小 = CursorBaseSize × 游標所在螢幕的縮放比例，
# 但 CursorBaseSize 全電腦只有一個。所以這支程式每 0.15 秒看一次游標在哪個螢幕，
# 一跨到縮放不同的螢幕，就把 CursorBaseSize 改成 84 ÷ 那個螢幕的縮放比例，再叫 Windows 重新載入游標。
#
# 由安裝檔啟動，並登記為每次登入自動執行；解除安裝會把它關掉並移除。
$ErrorActionPreference = 'Stop'
$Target   = 84       # 想要的實際游標大小（px）
$Interval = 150      # 檢查間隔（毫秒）

$Cursors = 'HKCU:\Control Panel\Cursors'
$Access  = 'HKCU:\Software\Microsoft\Accessibility'
$RunKey  = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$RunName = 'ChicoCursorSize'
$Dest    = Join-Path $env:LOCALAPPDATA 'ChicoCursor'
$Backup  = Join-Path $Dest 'backup.json'
$PidFile = Join-Path $Dest 'watcher.pid'
$Watcher = Join-Path $Dest 'size-watcher.ps1'
$Roles   = 'Arrow','Help','AppStarting','Wait','IBeam','Hand'
function Get-RegValue($path, $name) { (Get-ItemProperty -Path $path -Name $name -ErrorAction SilentlyContinue).$name }
if (-not ('Chico.Native' -as [type])) {
Add-Type -Namespace Chico -Name Native -MemberDefinition @"
[DllImport("user32.dll", SetLastError = true)]
public static extern bool SystemParametersInfo(uint uiAction, uint uiParam, System.IntPtr pvParam, uint fWinIni);
"@
}
function Update-Cursors([uint32]$flags = 3) { [Chico.Native]::SystemParametersInfo(0x57, 0, [IntPtr]::Zero, $flags) | Out-Null }  # SPI_SETCURSORS
function Stop-Watcher {
    if (Test-Path $PidFile) {
        $id = [int](Get-Content $PidFile -ErrorAction SilentlyContinue)
        $p = Get-Process -Id $id -ErrorAction SilentlyContinue
        if ($p -and $p.ProcessName -eq 'powershell') { Stop-Process -Id $id -Force -ErrorAction SilentlyContinue }
        Remove-Item $PidFile -Force -ErrorAction SilentlyContinue
    }
}

Add-Type -Namespace Chico -Name Screen -MemberDefinition @"
[StructLayout(LayoutKind.Sequential)] public struct POINT { public int X; public int Y; }
[DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
[DllImport("user32.dll")] public static extern System.IntPtr MonitorFromPoint(POINT p, uint flags);
[DllImport("shcore.dll")] public static extern int GetDpiForMonitor(System.IntPtr hmon, int type, out uint dpiX, out uint dpiY);
[DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(System.IntPtr value);
[DllImport("shcore.dll")] public static extern int SetProcessDpiAwareness(int value);
"@

# 只允許一個在跑
$created = $false
$mutex = [System.Threading.Mutex]::new($true, 'Local\ChicoCursorSizeWatcher', [ref]$created)
if (-not $created) { exit }
Set-Content -Path $PidFile -Value $PID

# 讓這個程式看得到每個螢幕真正的縮放（不然 Windows 一律回報 100%）
try { [Chico.Screen]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null } catch { }   # Per-Monitor V2
try { [Chico.Screen]::SetProcessDpiAwareness(2) | Out-Null } catch { }                     # 舊版 Windows 備用

function Get-ScaleAtCursor {
    $pt = New-Object Chico.Screen+POINT
    [Chico.Screen]::GetCursorPos([ref]$pt) | Out-Null
    $mon = [Chico.Screen]::MonitorFromPoint($pt, 2)                     # MONITOR_DEFAULTTONEAREST
    [uint32]$dx = 96; [uint32]$dy = 96
    if ([Chico.Screen]::GetDpiForMonitor($mon, 0, [ref]$dx, [ref]$dy) -ne 0) { $dx = 96 }   # MDT_EFFECTIVE_DPI
    return @{ Monitor = $mon; Scale = $dx / 96.0 }
}

$lastMon = [IntPtr]::Zero
while ($true) {
    # 解除安裝後（游標檔不在了）就自動結束
    if (-not (Test-Path (Join-Path $Dest 'Chico_Normal.ani'))) { break }
    # 如果使用者自己換成別的游標配置，就不去動大小
    $usingChico = "$(Get-RegValue $Cursors 'Arrow')" -like "$Dest*"
    $s = Get-ScaleAtCursor
    if ($usingChico -and $s.Monitor -ne $lastMon) {
        $base = [int][Math]::Round($Target / $s.Scale)
        if ((Get-RegValue $Cursors 'CursorBaseSize') -ne $base) {
            New-ItemProperty -Path $Cursors -Name 'CursorBaseSize' -Value $base -PropertyType DWord -Force | Out-Null
            Update-Cursors 0          # 只重新載入游標，不廣播給所有視窗
        }
        $lastMon = $s.Monitor
    }
    Start-Sleep -Milliseconds $Interval
}
Remove-Item $PidFile -Force -ErrorAction SilentlyContinue

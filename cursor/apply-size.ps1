# Chico 洋裝游標：不管螢幕縮放是多少，都把游標實際大小固定在 84px
# Windows 的實際游標大小 = CursorBaseSize × 螢幕縮放比例，所以反推 CursorBaseSize = 84 ÷ 縮放比例
# 安裝時執行一次，之後每次登入也會自動執行（縮放改了也會重新算）
param([switch]$Quiet)
$ErrorActionPreference = 'Stop'
$Target = 84

$Cursors = 'HKCU:\Control Panel\Cursors'
$Access  = 'HKCU:\Software\Microsoft\Accessibility'
$RunKey  = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$RunName = 'ChicoCursorSize'
$Dest    = Join-Path $env:LOCALAPPDATA 'ChicoCursor'
$Backup  = Join-Path $Dest 'backup.json'
$Roles   = 'Arrow','Help','AppStarting','Wait','IBeam','Hand'
function Get-RegValue($path, $name) { (Get-ItemProperty -Path $path -Name $name -ErrorAction SilentlyContinue).$name }

if (-not ('Chico.Native' -as [type])) {
Add-Type -Namespace Chico -Name Native -MemberDefinition @"
[DllImport("user32.dll", SetLastError = true)]
public static extern bool SystemParametersInfo(uint uiAction, uint uiParam, System.IntPtr pvParam, uint fWinIni);
[DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
[DllImport("user32.dll")] public static extern uint GetDpiForSystem();
"@
}
function Update-Cursors { [Chico.Native]::SystemParametersInfo(0x57, 0, [IntPtr]::Zero, 3) | Out-Null }  # SPI_SETCURSORS

# 1. 讀取主螢幕的 DPI（96 = 100%）
$dpi = 0
try { [Chico.Native]::SetProcessDPIAware() | Out-Null; $dpi = [int][Chico.Native]::GetDpiForSystem() } catch { }
if ($dpi -le 0) { $dpi = [int](Get-RegValue 'HKCU:\Control Panel\Desktop\WindowMetrics' 'AppliedDPI') }
if ($dpi -le 0) { $dpi = 96 }
$scale = $dpi / 96.0

# 2. 反推設定值
$base = [int][Math]::Round($Target / $scale)

# 3. 寫入並叫 Windows 重新載入游標
New-ItemProperty -Path $Cursors -Name 'CursorBaseSize' -Value $base -PropertyType DWord -Force | Out-Null
Update-Cursors

if (-not $Quiet) {
    $actual = [Math]::Round($base * $scale, 1)
    Write-Host ("螢幕縮放 {0}%  →  設定值 {1}  →  實際游標大小約 {2}px" -f [Math]::Round($scale * 100), $base, $actual)
}

# Chico 洋裝游標 安裝（只改目前這個使用者，不需要系統管理員）
$ErrorActionPreference = 'Stop'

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

New-Item -ItemType Directory -Force -Path $Dest | Out-Null
Copy-Item -Path (Join-Path $PSScriptRoot '*.ani') -Destination $Dest -Force
Copy-Item -Path (Join-Path $PSScriptRoot 'apply-size.ps1') -Destination $Dest -Force

# 第一次安裝時備份原本的設定，解除安裝時還原
if (-not (Test-Path $Backup)) {
    $b = [ordered]@{ Scheme = Get-RegValue $Cursors '(default)'; CursorBaseSize = Get-RegValue $Cursors 'CursorBaseSize'; CursorSize = Get-RegValue $Access 'CursorSize' }
    foreach ($r in $Roles) { $b[$r] = Get-RegValue $Cursors $r }
    $b | ConvertTo-Json | Set-Content -Path $Backup -Encoding UTF8
}

$map = @{ Arrow = 'Chico_Normal.ani'; Hand = 'Chico_Normal.ani'; Help = 'Chico_Help.ani'
          AppStarting = 'Chico_Busy.ani'; Wait = 'Chico_Busy.ani'; IBeam = 'Chico_Text.ani' }
foreach ($r in $Roles) { Set-ItemProperty -Path $Cursors -Name $r -Value (Join-Path $Dest $map[$r]) }
Set-ItemProperty -Path $Cursors -Name '(default)' -Value 'Chico 洋裝'

# 游標配置清單（指標視窗的「配置」下拉選單會出現「Chico 洋裝」）
$order = 'Arrow','Help','AppStarting','Wait','Crosshair','IBeam','NWPen','No','SizeNS','SizeWE','SizeNWSE','SizeNESW','SizeAll','UpArrow','Hand','Pin','Person'
$list = ($order | ForEach-Object { if ($map.ContainsKey($_)) { Join-Path $Dest $map[$_] } else { '' } }) -join ','
New-Item -Path "$Cursors\Schemes" -Force -ErrorAction SilentlyContinue | Out-Null
New-ItemProperty -Path "$Cursors\Schemes" -Name 'Chico 洋裝' -Value $list -PropertyType String -Force | Out-Null

# 每次登入自動重算大小（螢幕縮放改了也維持 84px）
$cmd = 'powershell.exe -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File "{0}" -Quiet' -f (Join-Path $Dest 'apply-size.ps1')
New-ItemProperty -Path $RunKey -Name $RunName -Value $cmd -PropertyType String -Force | Out-Null

# 現在就套用
& (Join-Path $Dest 'apply-size.ps1')
Write-Host ''
Write-Host 'Chico 洋裝游標安裝好了！'
Write-Host '如果游標或大小沒有馬上變，登出再登入一次就會套用。'

# Chico 洋裝游標 安裝（只改目前這個使用者，不需要系統管理員）
$ErrorActionPreference = 'Stop'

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

Stop-Watcher                                   # 重新安裝時先關掉舊的背景程式
New-Item -ItemType Directory -Force -Path $Dest | Out-Null
Copy-Item -Path (Join-Path $PSScriptRoot '*.ani') -Destination $Dest -Force
Copy-Item -Path (Join-Path $PSScriptRoot 'size-watcher.ps1') -Destination $Dest -Force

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
Update-Cursors

# 背景程式：每次登入自動執行，現在也先啟動
$args_ = '-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File "{0}"' -f $Watcher
New-ItemProperty -Path $RunKey -Name $RunName -Value ("powershell.exe " + $args_) -PropertyType String -Force | Out-Null
Start-Process -FilePath 'powershell.exe' -ArgumentList $args_ -WindowStyle Hidden

Write-Host ''
Write-Host 'Chico 洋裝游標安裝好了！每個螢幕上都會是 84px。'
Write-Host '如果游標沒有馬上變，登出再登入一次就會套用。'

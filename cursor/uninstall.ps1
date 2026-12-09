# Chico 洋裝游標 解除安裝：關掉背景程式、還原安裝前的設定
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

Remove-ItemProperty -Path $RunKey -Name $RunName -ErrorAction SilentlyContinue      # 不再登入自動執行
Stop-Watcher
$b = $null
if (Test-Path $Backup) { $b = Get-Content -Path $Backup -Raw -Encoding UTF8 | ConvertFrom-Json }
foreach ($r in $Roles) {
    $v = ''; if ($b -and $b.$r) { $v = $b.$r }          # 空白 = Windows 預設游標
    Set-ItemProperty -Path $Cursors -Name $r -Value $v
}
$scheme = 'Windows 預設'; if ($b -and $b.Scheme) { $scheme = $b.Scheme }
Set-ItemProperty -Path $Cursors -Name '(default)' -Value $scheme
$base = 32; if ($b -and $b.CursorBaseSize) { $base = [int]$b.CursorBaseSize }
New-ItemProperty -Path $Cursors -Name 'CursorBaseSize' -Value $base -PropertyType DWord -Force | Out-Null
if ($b -and $b.CursorSize -and (Test-Path $Access)) { New-ItemProperty -Path $Access -Name 'CursorSize' -Value ([int]$b.CursorSize) -PropertyType DWord -Force | Out-Null }
Remove-ItemProperty -Path "$Cursors\Schemes" -Name 'Chico 洋裝' -ErrorAction SilentlyContinue
Update-Cursors
Remove-Item -Path $Dest -Recurse -Force -ErrorAction SilentlyContinue
Write-Host ''
Write-Host '已還原成安裝前的游標和大小。'

# Chico 洋裝游標 解除安裝：還原安裝前的設定
$ErrorActionPreference = 'Stop'

$Cursors = 'HKCU:\Control Panel\Cursors'
$Access  = 'HKCU:\Software\Microsoft\Accessibility'
$Dest    = Join-Path $env:LOCALAPPDATA 'ChicoCursor'
$Backup  = Join-Path $Dest 'backup.json'
$Roles   = 'Arrow','Help','AppStarting','Wait','IBeam','Hand'
Add-Type -Namespace Chico -Name Native -MemberDefinition @"
[DllImport("user32.dll", SetLastError = true)]
public static extern bool SystemParametersInfo(uint uiAction, uint uiParam, System.IntPtr pvParam, uint fWinIni);
"@
function Update-Cursors { [Chico.Native]::SystemParametersInfo(0x57, 0, [IntPtr]::Zero, 3) | Out-Null }  # SPI_SETCURSORS
function Get-RegValue($path, $name) { (Get-ItemProperty -Path $path -Name $name -ErrorAction SilentlyContinue).$name }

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
$size = 1; if ($b -and $b.CursorSize) { $size = [int]$b.CursorSize }
if (Test-Path $Access) { New-ItemProperty -Path $Access -Name 'CursorSize' -Value $size -PropertyType DWord -Force | Out-Null }
Remove-ItemProperty -Path "$Cursors\Schemes" -Name 'Chico 洋裝' -ErrorAction SilentlyContinue
Update-Cursors
Remove-Item -Path $Dest -Recurse -Force -ErrorAction SilentlyContinue
Write-Host ''
Write-Host '已還原成安裝前的游標和大小。'

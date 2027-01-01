[CmdletBinding()]
param([switch]$Online,[switch]$Model,[switch]$NoPanel,[switch]$UpgradeLegacy)
$ErrorActionPreference='Stop'
& "$PSScriptRoot\Build.ps1"
$homeDir=Join-Path $env:LOCALAPPDATA 'WallpaperKeeper'
$root=Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) '壁纸收藏'
$exe=Join-Path $homeDir 'Keeper.exe'
$task='WallpaperKeeperDaily'
$account=[Security.Principal.WindowsIdentity]::GetCurrent().Name
$ws=New-Object -ComObject WScript.Shell
$marker=Join-Path $homeDir 'installed-v3.txt'
if((Test-Path -LiteralPath $exe) -and !(Test-Path -LiteralPath $marker) -and !$UpgradeLegacy){
 throw '目标目录已存在同名程序，请先检查。'
}
if($UpgradeLegacy){
 $matches=@(Get-ScheduledTask | Where-Object { $_.Actions.Count -eq 1 -and $_.Actions[0].Execute -eq $exe -and $_.Actions[0].Arguments -eq 'daily' })
 if($matches.Count -ne 1){throw '未找到唯一的旧版计划任务。'}
 $task=$matches[0].TaskName
}elseif(Test-Path -LiteralPath $marker){$task=(Get-Content -LiteralPath $marker -First 1)}
$existing=Get-ScheduledTask -TaskName $task -ErrorAction SilentlyContinue
if($existing -and ($existing.Actions.Count -ne 1 -or $existing.Actions[0].Execute -ne $exe)){throw '同名任务已存在。'}
[void][IO.Directory]::CreateDirectory($homeDir)
[void][IO.Directory]::CreateDirectory($root)
function Invoke-KeeperSetup([string]$Mode){
 $proc=Start-Process -FilePath $exe -ArgumentList $Mode -PassThru -Wait -WindowStyle Hidden
 if($proc.ExitCode -ne 0){throw "启动失败，请检查 $homeDir\daily.log"}
}
if($Model){& "$PSScriptRoot\Vision\Get-VisionModel.ps1" -Destination $homeDir}
if(Test-Path -LiteralPath $marker){
 Invoke-KeeperSetup 'stop'
 Start-Sleep -Milliseconds 900
}
Copy-Item -LiteralPath "$PSScriptRoot\bin\Keeper.exe","$PSScriptRoot\bin\Vision.dll" -Destination $homeDir -Force
Copy-Item -LiteralPath "$PSScriptRoot\bin\Shijing.ico" -Destination "$homeDir\Shijing-Pixel.ico" -Force
Set-Content -LiteralPath $marker -Value $task -Encoding UTF8
if($Online){Invoke-KeeperSetup 'init --online'}else{Invoke-KeeperSetup 'init'}
function New-KeeperLink([string]$Path,[string]$Mode,[string]$Description,[int]$Icon){
 $link=$ws.CreateShortcut($Path)
 if((Test-Path -LiteralPath $Path) -and $link.TargetPath -ne $exe){throw "已有不同的快捷方式 $Path"}
 $link.TargetPath=$exe
 $link.Arguments=$Mode
 $link.WorkingDirectory=$homeDir
 $link.Description=$Description
 $link.IconLocation="$homeDir\Shijing-Pixel.ico,0"
 if($Path -eq $hotkey){$link.Hotkey='CTRL+ALT+W'}
 $link.Save()
}
$hotkey=Join-Path ([Environment]::GetFolderPath('Programs')) '收藏当前壁纸.lnk'
$start=Join-Path ([Environment]::GetFolderPath('Startup')) 'WallpaperKeeper.lnk'
New-KeeperLink "$root\拾景.lnk" 'panel' '拾景' 67
# Keep only the main entry in the desktop folder. Retire links created by older versions.
$previousLinks=@{'拾景 · 壁纸偏好.lnk'='panel';'双击收藏当前壁纸.lnk'=''}
foreach($name in $previousLinks.Keys){
 $path=Join-Path $root $name
 if(!(Test-Path -LiteralPath $path -PathType Leaf)){continue}
 $oldLink=$ws.CreateShortcut($path)
 if($oldLink.TargetPath -eq $exe -and $oldLink.Arguments -eq $previousLinks[$name]){
  $backup=Join-Path $homeDir ('previous-shortcuts\'+[Guid]::NewGuid().ToString('N'))
  [void][IO.Directory]::CreateDirectory($backup)
  Move-Item -LiteralPath $path -Destination $backup
 }
}
New-KeeperLink $hotkey '' '收藏当前壁纸并记为喜欢' 102
New-KeeperLink $start 'watch' '检测桌面背景变化并在本机学习偏好' 67
$action=New-ScheduledTaskAction -Execute $exe -Argument 'daily' -WorkingDirectory $homeDir
$trigger=New-ScheduledTaskTrigger -Daily -At ([datetime]::Today.AddHours(10))
$principal=New-ScheduledTaskPrincipal -UserId $account -LogonType Interactive -RunLevel Limited
$settings=New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -StartWhenAvailable -ExecutionTimeLimit (New-TimeSpan -Minutes 5)
$desc='拾景每天上午 10 点按偏好推荐一张壁纸，保留全部已用图片。'
if($existing){
 $existing.Actions=@($action);$existing.Description=$desc
 Set-ScheduledTask -InputObject $existing | Out-Null
}else{
 Register-ScheduledTask -TaskName $task -Action $action -Trigger $trigger -Principal $principal -Settings $settings -Description $desc | Out-Null
}
Start-Process -FilePath $exe -ArgumentList 'watch' -WindowStyle Hidden
if(!$NoPanel){Start-Process -FilePath $exe -ArgumentList 'panel' -WindowStyle Normal}
Write-Output "已安装到 $homeDir"

# Stop automatic changes and remove this program's shortcuts. Leave the user's images and records alone.
$ErrorActionPreference='Stop'
$folder=Join-Path $env:LOCALAPPDATA 'WallpaperKeeper'
$exe=Join-Path $folder 'Keeper.exe'
$marker=Join-Path $folder 'installed-v3.txt'
if(!(Test-Path -LiteralPath $marker)){throw '找不到安装记录。'}
$taskName=Get-Content -LiteralPath $marker -First 1
$task=Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
if($task -and $task.Actions.Count -eq 1 -and $task.Actions[0].Execute -eq $exe -and $task.Actions[0].Arguments -eq 'daily'){
 Unregister-ScheduledTask -InputObject $task -Confirm:$false
}
if(Test-Path -LiteralPath $exe){Start-Process -FilePath $exe -ArgumentList stop -WindowStyle Hidden -Wait}
$root=Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) '壁纸收藏'
$ws=New-Object -ComObject WScript.Shell
$links=@("$root\拾景.lnk","$root\双击收藏当前壁纸.lnk","$root\拾景 · 壁纸偏好.lnk",
 (Join-Path ([Environment]::GetFolderPath('Programs')) '收藏当前壁纸.lnk'),
 (Join-Path ([Environment]::GetFolderPath('Startup')) 'WallpaperKeeper.lnk'))
foreach($path in $links){
 if((Test-Path -LiteralPath $path) -and $ws.CreateShortcut($path).TargetPath -eq $exe){
  Remove-Item -LiteralPath $path
 }
}
Write-Output '已停用自动换图、观察和快捷键。图片、偏好及程序文件均已保留。'

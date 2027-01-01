$ErrorActionPreference = 'Stop'
$bin = Join-Path $PSScriptRoot 'bin'
[void][IO.Directory]::CreateDirectory($bin)
& "$PSScriptRoot\Vision\Build-Vision.ps1"
Copy-Item -LiteralPath "$PSScriptRoot\Vision\Vision.dll" -Destination $bin -Force
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /define:BRAND /out:"$bin\ExportIcon.exe" "$PSScriptRoot\Art.cs"
if ($LASTEXITCODE -ne 0){throw 'Icon build failed.'}
& "$bin\ExportIcon.exe" "$bin\Shijing.ico"
if ($LASTEXITCODE -ne 0){throw 'Icon export failed.'}
$files = 'Program.cs','Shell.cs','Art.cs','Surface.cs','Storage.cs','Favorites.cs','Background.cs','Panel.cs','Taste.cs','Library.cs','Sources.cs','Feeds.cs','Met.cs','Cleveland.cs','RecentNature.cs','Recommend.cs' | ForEach-Object { Join-Path $PSScriptRoot $_ }
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /optimize+ /platform:x64 /target:winexe /win32icon:"$bin\Shijing.ico" /r:System.Web.Extensions.dll /r:"$bin\Vision.dll" /out:"$bin\Keeper.exe" $files
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

$ErrorActionPreference = 'Stop'
$bin = Join-Path $PSScriptRoot 'bin'
[void][IO.Directory]::CreateDirectory($bin)
& "$PSScriptRoot\Vision\Build-Vision.ps1"
Copy-Item -LiteralPath "$PSScriptRoot\Vision\Vision.dll" -Destination $bin -Force
$files = 'Program.cs','Storage.cs','Background.cs','Panel.cs','Taste.cs','Library.cs','Sources.cs','Recommend.cs' | ForEach-Object { Join-Path $PSScriptRoot $_ }
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /optimize+ /platform:x64 /target:winexe /r:System.Web.Extensions.dll /r:"$bin\Vision.dll" /out:"$bin\Keeper.exe" $files
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

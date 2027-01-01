# Offline integration tests. Build an isolated executable, never the installed app.
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$name = 'WallpaperKeeper.Tests.' + [Guid]::NewGuid().ToString('N')
$work = Join-Path $tempRoot $name
[void][IO.Directory]::CreateDirectory($work)
try {
    $exe = Join-Path $work 'Tests.exe'
    # Tests.cs supplies the desktop, image service and vision model doubles.
    $files = 'Storage.cs','Favorites.cs','Feeds.cs','Library.cs','Recommend.cs','Taste.cs','Panel.cs','Program.cs','Shell.cs','Art.cs','Surface.cs','Tests.cs' |
        ForEach-Object { Join-Path $PSScriptRoot $_ }
    & $compiler /nologo /codepage:65001 /platform:x64 /target:exe /main:TestRunner /r:System.Web.Extensions.dll /out:"$exe" $files
    if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'WallpaperKeeper tests failed.' }
}
finally {
    $folder = Get-Item -LiteralPath $work -Force
    if ($folder.Parent.FullName -eq [IO.DirectoryInfo]::new($tempRoot).FullName.TrimEnd('\') -and
        $folder.Name -eq $name -and -not ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        Remove-Item -LiteralPath $folder.FullName -Recurse -Force
    }
}

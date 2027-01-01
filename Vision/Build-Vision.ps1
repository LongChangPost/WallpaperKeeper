$ErrorActionPreference='Stop'
$ref="$env:WINDIR\System32\WinMetadata"
$csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /optimize+ /target:library /platform:x64 /r:System.Runtime.dll /r:System.Runtime.WindowsRuntime.dll /r:"$ref\Windows.AI.winmd" /r:"$ref\Windows.Foundation.winmd" /out:"$PSScriptRoot\Vision.dll" "$PSScriptRoot\Vision.cs"
if($LASTEXITCODE -ne 0){ throw "Could not compile the WinML adapter." }

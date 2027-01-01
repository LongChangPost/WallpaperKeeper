# Standalone opt-in download for the MobileNetV2-12 model. No runtime downloads.
[CmdletBinding()]
param([string]$Destination=$PSScriptRoot)
$ErrorActionPreference='Stop'
$target=Join-Path $Destination 'mobilenetv2-12.onnx'
$uri='https://media.githubusercontent.com/media/onnx/models/main/validated/vision/classification/mobilenet/model/mobilenetv2-12.onnx'
$digest='C0C3F76D93FA3FD6580652A45618618A220FCED18BABF65774ED169DE0432AD5'
if (Test-Path -LiteralPath $target) {
    if ((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash -eq $digest) {
        Write-Output 'Verified existing MobileNetV2-12 model.'
        return
    }
    throw 'A different file already exists. Not replacing it.'
}
$tempFile=Join-Path $Destination ([Guid]::NewGuid().ToString('N')+'.download')
try {
    Invoke-WebRequest -UseBasicParsing -Uri $uri -OutFile $tempFile -TimeoutSec 90
    if ((Get-FileHash -LiteralPath $tempFile -Algorithm SHA256).Hash -ne $digest) {
        throw 'Model integrity check failed. Download cancelled.'
    }
    [IO.File]::Move($tempFile,$target)
    Write-Output 'Verified and installed MobileNetV2-12.'
} finally {
    if (Test-Path -LiteralPath $tempFile) { Remove-Item -LiteralPath $tempFile }
}

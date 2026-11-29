$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
& ./build.ps1
New-Item -ItemType Directory -Force work | Out-Null
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
foreach($suite in @('Tests','PaintRegression','UpdateTests')){
    & $compiler /nologo /target:exe "/main:$suite" "/out:work\$suite.exe" /resource:background.png,background.png /resource:brand.png,brand.png /resource:update-public.xml,update-public.xml /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll GridMerger.cs UiV2.cs Updater.cs "$suite.cs"
    if($LASTEXITCODE -ne 0){throw "$suite compilation failed"}
    & ".\work\$suite.exe"
    if($LASTEXITCODE -ne 0){throw "$suite failed"}
}

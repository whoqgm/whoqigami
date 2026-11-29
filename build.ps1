$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
New-Item -ItemType Directory -Force outputs | Out-Null
& $compiler /nologo /target:winexe /platform:anycpu /optimize+ /win32icon:app.ico /resource:background.png,background.png /resource:brand.png,brand.png /resource:update-public.xml,update-public.xml /out:outputs\whoqigami_grid_merger.exe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll GridMerger.cs UiV2.cs Updater.cs
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }







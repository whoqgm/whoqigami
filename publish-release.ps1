param([Parameter(Mandatory=$true)][string]$Version,[switch]$Upload)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
& ./build.ps1
$exe=Join-Path $PSScriptRoot 'outputs\whoqigami_grid_merger.exe'
$actual=[Reflection.AssemblyName]::GetAssemblyName($exe).Version.ToString()
if(([Version]$Version).ToString(3) -ne ([Version]$actual).ToString(3)){throw "Requested version $Version differs from assembly $actual"}
$releaseDir=Join-Path $PSScriptRoot ('work\release-'+$Version)
New-Item -ItemType Directory -Force $releaseDir | Out-Null
Copy-Item -LiteralPath $exe -Destination (Join-Path $releaseDir 'whoqigami.exe')
$tag='v'+$Version
$manifest=[ordered]@{version=$actual;url="https://github.com/whoqgm/whoqigami/releases/download/$tag/whoqigami.exe";sha256=(Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant();size=(Get-Item -LiteralPath $exe).Length}
$payload="whoqigami-update-v1`n$($manifest.version)`n$($manifest.url)`n$($manifest.sha256)`n$($manifest.size)"
$rsa=New-Object Security.Cryptography.RSACryptoServiceProvider
try{
    $rsa.PersistKeyInCsp=$false
    $rsa.FromXmlString([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'work\update-signing-private.xml')))
    $manifest.signature=[Convert]::ToBase64String($rsa.SignData([Text.Encoding]::UTF8.GetBytes($payload),[Security.Cryptography.CryptoConfig]::MapNameToOID('SHA256')))
}finally{$rsa.Dispose()}
[IO.File]::WriteAllText((Join-Path $releaseDir 'update.json'),($manifest|ConvertTo-Json),[Text.UTF8Encoding]::new($false))
if($Upload){
    & gh release create $tag (Join-Path $releaseDir 'whoqigami.exe') (Join-Path $releaseDir 'update.json') --repo whoqgm/whoqigami --title "whoqigami $Version" --notes "Обновление whoqigami. Один exe без установки." --latest
    if($LASTEXITCODE -ne 0){throw 'GitHub release upload failed'}
}
Write-Output "Release files: $releaseDir"


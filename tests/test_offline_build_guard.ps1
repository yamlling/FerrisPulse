# tests\test_offline_build_guard.ps1
# 3.0 离线构建守护：源码不得出现网络客户端，build.bat 不得内嵌资源
$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "..\tools\TestHarness.ps1")
$root = Get-FerrisPulseRoot

Invoke-TestCase "Offline.NoNetworkClients" {
    $hits = Get-ChildItem (Join-Path $root "src") -Recurse -Filter *.cs | Where-Object {
        (Get-Content $_.FullName -Raw -Encoding UTF8) -match "HttpWebRequest|WebClient|ServerCertificateValidationCallback|WebRequest\s*\("
    }
    Assert-Equal 0 @($hits).Count "no network client types in src"
}

Invoke-TestCase "Offline.NoEmbeddedResourceInBuild" {
    $bat = [IO.File]::ReadAllText((Join-Path $root "build.bat"), [Text.Encoding]::UTF8)
    Assert-True (-not $bat.Contains("/resource:")) "build.bat carries no embedded resource"
    Assert-True (-not (Test-Path (Join-Path $root "version.json"))) "version.json removed"
    Assert-True (-not (Test-Path (Join-Path $root "release-notes.json"))) "release-notes.json removed"
}

Write-Host "`nOFFLINE BUILD GUARD PASSED." -ForegroundColor Green
exit 0

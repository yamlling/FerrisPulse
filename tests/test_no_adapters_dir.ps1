# tests\test_no_adapters_dir.ps1
# 3.0 守护：不再创建/保留 adapters 目录
$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "..\tools\TestHarness.ps1")
$asm = Load-FerrisPulseAssembly
$BF = [System.Reflection.BindingFlags]"Public,NonPublic,Instance,Static"
$root = Get-FerrisPulseRoot

Invoke-TestCase "NoAdapters.ResetManagerHasNoPreservedFolder" {
    $t = $asm.GetType("RazerBatteryTray.CacheResetManager", $true)
    Assert-True ($null -eq $t.GetField("PreservedAdaptersFolderName", $BF)) "CacheResetManager no longer preserves adapters"
    Assert-True ($null -eq $t.GetMethod("IsPreservedRoamingEntry", $BF)) "no preserved-entry rules remain"
}

Invoke-TestCase "NoAdapters.SourceDoesNotCreateDir" {
    $hits = Get-ChildItem (Join-Path $root "src") -Recurse -Filter *.cs | Where-Object {
        (Get-Content $_.FullName -Raw -Encoding UTF8) -match "CreateDirectory\([^)]*adapters"
    }
    Assert-Equal 0 @($hits).Count "no source creates adapters dir"
    Assert-True (-not (Test-Path (Join-Path $root "adapters"))) "workspace adapters dir removed"
}

Write-Host "`nNO ADAPTERS DIR GUARD PASSED." -ForegroundColor Green
exit 0

# tests\test_v3_scope_guard.ps1
# 3.0 范围守护：已剔除的类型不得回潮
$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "..\tools\TestHarness.ps1")
$asm = Load-FerrisPulseAssembly

Invoke-TestCase "V3.RemovedTypesAreGone" {
    foreach ($t in @("RazerBatteryTray.UpdateManager", "RazerBatteryTray.FdasRuntimeHelper", "RazerBatteryTray.CsScriptDriverLoader", "RazerBatteryTray.ThreeLocksHudControl", "RazerBatteryTray.UniversalWinLockHelper", "RazerBatteryTray.DonateQrAssets", "RazerBatteryTray.HeadsetStatusTile")) {
        Assert-True ($null -eq $asm.GetType($t)) "type removed: $t"
    }
}

Invoke-TestCase "V3.CategoryAndDriverContract" {
    $tCat = $asm.GetType("RazerBatteryTray.DeviceCategory", $true)
    $names = [Enum]::GetNames($tCat)
    Assert-Equal 3 $names.Count "DeviceCategory has exactly 3 values"
    foreach ($n in @("Mouse", "Keyboard", "Generic")) { Assert-True ($names -contains $n) "DeviceCategory keeps $n" }
    $tIface = $asm.GetType("RazerBatteryTray.IHardwareDriver", $true)
    Assert-True ($null -eq $tIface.GetProperty("Priority")) "IHardwareDriver has no Priority"
    Assert-True ($null -eq $tIface.GetProperty("IsExternalPackage")) "IHardwareDriver has no IsExternalPackage"
    Assert-True ($null -eq $tIface.GetProperty("SourceFilePath")) "IHardwareDriver has no SourceFilePath"
}

Write-Host "`nV3 SCOPE GUARD PASSED." -ForegroundColor Green
exit 0

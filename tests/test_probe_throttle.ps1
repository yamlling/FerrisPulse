# tests\test_probe_throttle.ps1
# 3.0 负结果节流守护：空结果进入 30s 窗口，Reset 立即解除
$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "..\tools\TestHarness.ps1")
$asm = Load-FerrisPulseAssembly
$BF = [System.Reflection.BindingFlags]"Public,NonPublic,Instance,Static"
$t = $asm.GetType("RazerBatteryTray.ProbeThrottle", $true)

Invoke-TestCase "Throttle.EmptyResultIsShortCircuited" {
    $t.GetMethod("Reset", $BF).Invoke($null, @()) | Out-Null
    $t.GetProperty("Enabled", $BF).SetValue($null, $true, $null)
    Assert-True (-not [bool]$t.GetMethod("ShouldSkip", $BF).Invoke($null, @("unit.probe"))) "fresh probe not skipped"
    $t.GetMethod("RecordResult", $BF).Invoke($null, @("unit.probe", $true, [int]30000)) | Out-Null
    Assert-True ([bool]$t.GetMethod("ShouldSkip", $BF).Invoke($null, @("unit.probe"))) "empty result skipped within TTL"
}

Invoke-TestCase "Throttle.ResetClearsWindow" {
    $t.GetMethod("Reset", $BF).Invoke($null, @()) | Out-Null
    Assert-True (-not [bool]$t.GetMethod("ShouldSkip", $BF).Invoke($null, @("unit.probe"))) "reset clears window"
}

Invoke-TestCase "Throttle.NonEmptyResultClears" {
    $t.GetMethod("RecordResult", $BF).Invoke($null, @("unit.probe2", $true, [int]30000)) | Out-Null
    $t.GetMethod("RecordResult", $BF).Invoke($null, @("unit.probe2", $false, [int]30000)) | Out-Null
    Assert-True (-not [bool]$t.GetMethod("ShouldSkip", $BF).Invoke($null, @("unit.probe2"))) "non-empty result clears window"
}

Write-Host "`nPROBE THROTTLE GUARD PASSED." -ForegroundColor Green
exit 0

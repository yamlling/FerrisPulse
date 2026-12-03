# tests\test_app_update_startup_and_reset.ps1
# 整合测试套件 (3.0 离线版)：离线边界守卫、本地更新日志解析、开机自启自愈、桌面快捷方式规范、应用重置接管、AboutForm 形态与注册表防污染守卫
$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "..\tools\TestHarness.ps1")

$asm = Load-FerrisPulseAssembly
$root = Get-FerrisPulseRoot
$env:FERRISPULSE_CHANGELOG_DIR = $root
$BF = [System.Reflection.BindingFlags]"Public,NonPublic,Instance,Static"

Invoke-TestCase "1. 3.0 离线边界：在线更新与作者资源类型、配置成员全部物理删除" {
    foreach ($t in @("RazerBatteryTray.UpdateManager", "RazerBatteryTray.UpdateNoticeForm", "RazerBatteryTray.ChangelogHistoryForm", "RazerBatteryTray.UpdateInfo", "RazerBatteryTray.DonateQrAssets", "RazerBatteryTray.EasterEggQuoteForm")) {
        Assert-True ($null -eq $asm.GetType($t)) "type removed: $t"
    }
    $tCfg = $asm.GetType("RazerBatteryTray.ConfigManager", $true)
    foreach ($m in @("GetAutoCheckUpdate", "SetAutoCheckUpdate", "GetLastUpdateCheckTime", "SetLastUpdateCheckTime", "IsOnlineUpdateDisabled")) {
        Assert-True ($null -eq $tCfg.GetMethod($m, $BF)) "config member removed: $m"
    }
    $bat = [IO.File]::ReadAllText((Join-Path $root "build.bat"), [Text.Encoding]::UTF8)
    Assert-True (-not $bat.Contains("/resource:")) "build.bat carries no embedded resource"
    Assert-True ($bat -notmatch "Obfuscar\.Console\.exe") "Open-source un-obfuscated build"
    Assert-True (-not (Test-Path (Join-Path $root "version.json"))) "version.json deleted"
    Assert-True (-not (Test-Path (Join-Path $root "release-notes.json"))) "release-notes.json deleted"
    $netHits = Get-ChildItem (Join-Path $root "src") -Recurse -Filter *.cs | Where-Object { (Get-Content $_.FullName -Raw -Encoding UTF8) -match "HttpWebRequest|WebClient|ServerCertificateValidationCallback" }
    Assert-Equal 0 @($netHits).Count "no network client types in src"
}

Invoke-TestCase "2. ReleaseNotesService 只读本地 CHANGELOG.md（无网络、无下载校验）" {
    $tRel = $asm.GetType("RazerBatteryTray.ReleaseNotesService", $true)
    Assert-True ($null -eq $tRel.GetMethod("GetReleaseDownloadUrl", $BF)) "no download url resolver"
    Assert-True ($null -eq $tRel.GetMethod("ValidateDownloadedExecutable", $BF)) "no executable validation"
    Assert-True ($null -eq $tRel.GetMethod("BuildCumulativeChangelogLines", $BF)) "no cross-version aggregation"
    $entries = $tRel.GetMethod("LoadLocalReleaseNotes", $BF).Invoke($null, @())
    Assert-True ($entries.Count -ge 5) ("local changelog entries >= 5, actual=" + $entries.Count)
    Assert-True (-not [string]::IsNullOrEmpty($entries[0].Version)) "first entry has version"
    $banner = [string]$tRel.GetMethod("FormatVersionBanner", $BF).Invoke($null, @("v2.4.2", "2026-11-27", ""))
    Assert-True ($banner.StartsWith("@@VERSION@@v2.4.2|2026-11-27")) ("banner shape: " + $banner)
    $invArgs = New-Object "object[]" 1
    $invArgs[0] = $entries
    $lines = $tRel.GetMethod("BuildDisplayLines", $BF).Invoke($null, $invArgs)
    Assert-True ($lines.Count -gt $entries.Count) "display lines include bullets"
}

Invoke-TestCase "3. StartupManager 自启双通道自愈与桌面快捷方式绝不静默生成" {
    $tStartup = $asm.GetType("RazerBatteryTray.StartupManager", $true)
    $mIsCfg = $tStartup.GetMethod("IsAutoStartConfigured", $BF)
    $mSet = $tStartup.GetMethod("SetAutoStart", $BF)
    $mFirstRun = $tStartup.GetMethod("EnsureDesktopShortcutFirstRun", $BF)
    $mAumid = $tStartup.GetMethod("EnsureAppShortcutWithAumid", $BF)
    $mCreateDesk = $tStartup.GetMethod("CreateDesktopShortcut", $BF)

    $origAuto = [bool]$mIsCfg.Invoke($null, @())
    try {
        $appKey = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey("Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run")
        if ($null -ne $appKey) {
            $appKey.SetValue("RazerBatteryTray", [byte[]]@(0x03,0,0,0,0,0,0,0,0,0,0,0), [Microsoft.Win32.RegistryValueKind]::Binary)
            $appKey.Close()
        }
        $a = [object[]]@($true, $null)
        Assert-True ([bool]$mSet.Invoke($null, $a)) "SetAutoStart(true)"
        Assert-True ([bool]$mIsCfg.Invoke($null, @())) "IsAutoStartConfigured true"

        $aOff = [object[]]@($false, $null)
        Assert-True ([bool]$mSet.Invoke($null, $aOff)) "SetAutoStart(false)"
        Assert-True (-not [bool]$mIsCfg.Invoke($null, @())) "IsAutoStartConfigured false"
    } finally {
        $mSet.Invoke($null, [object[]]@($origAuto, $null)) | Out-Null
    }

    $desktop = [Environment]::GetFolderPath([Environment+SpecialFolder]::Desktop)
    $lnk = Join-Path $desktop "FerrisPulse · 灵脉.lnk"
    $legacyLnk = Join-Path $desktop "RazerBatteryTray.lnk"
    $hadLnk = Test-Path -LiteralPath $lnk
    $bakLnk = Join-Path $env:TEMP ("fp_desk_bak_" + [Guid]::NewGuid().ToString("N") + ".lnk")
    if ($hadLnk) { Copy-Item -LiteralPath $lnk -Destination $bakLnk -Force; Remove-Item -LiteralPath $lnk -Force }
    try {
        $rk = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey("Software\FerrisPulse")
        $rk.SetValue("DesktopShortcutInitialized", 0, [Microsoft.Win32.RegistryValueKind]::DWord); $rk.Close()
        $mFirstRun.Invoke($null, @($false)) | Out-Null
        Assert-True (-not (Test-Path -LiteralPath $lnk) -and -not (Test-Path -LiteralPath $legacyLnk)) "FirstRun(false) never creates Desktop shortcut"
        $mFirstRun.Invoke($null, @($true)) | Out-Null
        Assert-True (-not (Test-Path -LiteralPath $lnk)) "FirstRun(true) never creates Desktop shortcut"
        $mAumid.Invoke($null, $null) | Out-Null
        Assert-True (-not (Test-Path -LiteralPath $lnk)) "EnsureAppShortcutWithAumid never touches Desktop"
        Assert-True ([bool]$mCreateDesk.Invoke($null, @($false))) "Manual CreateDesktopShortcut works"
        Assert-True (Test-Path -LiteralPath $lnk) "Manual Desktop shortcut created"
    } finally {
        Remove-Item -LiteralPath $lnk -Force -ErrorAction SilentlyContinue
        if ($hadLnk -and (Test-Path -LiteralPath $bakLnk)) { Move-Item -LiteralPath $bakLnk -Destination $lnk -Force }
    }
}

Invoke-TestCase "4. AppResetManager 接管/隔离清理、纯净二进制与 TestRegistryGuard 验证" {
    $tReset = $asm.GetType("RazerBatteryTray.AppResetManager", $true)
    $mTake = $tReset.GetMethod("ShouldTakeOverProcess", $BF)
    $vOld = [Version]::Parse("2.0.1.0"); $vNew = [Version]::Parse("2.0.5.0")
    Assert-True ([bool]$mTake.Invoke($null, [object[]]@("C:\Old\FerrisPulse.exe", $vNew.PSObject.BaseObject, "D:\New\FerrisPulse.exe", $vNew.PSObject.BaseObject, "FerrisPulse"))) "Takeover diff path"
    Assert-True ([bool]$mTake.Invoke($null, [object[]]@("D:\New\FerrisPulse.exe", $vOld.PSObject.BaseObject, "D:\New\FerrisPulse.exe", $vNew.PSObject.BaseObject, "FerrisPulse"))) "Takeover old version"
    Assert-True (-not [bool]$mTake.Invoke($null, [object[]]@("D:\New\FerrisPulse.exe", $vNew.PSObject.BaseObject, "D:\New\FerrisPulse.exe", $vNew.PSObject.BaseObject, "FerrisPulse"))) "Skip identical process"

    $fRoot = $tReset.GetField("RegistryRootOverride", $BF)
    $vr = "Software\FerrisPulse_Reset_" + [Guid]::NewGuid().ToString("N")
    $vl = $vr + "_Legacy"
    $oR = $fRoot.GetValue($null)
    try {
        $fRoot.SetValue($null, $vr)
        [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($vr + "\Probe").Close()
        [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($vl + "\Hidden").Close()
        $tReset.GetMethod("ClearAllRegistryData", $BF).Invoke($null, @()) | Out-Null
        Assert-True ($null -eq [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($vr, $false)) "Virtual root deleted"
        Assert-True ($null -eq [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($vl, $false)) "Legacy virtual root deleted"
    } finally {
        $fRoot.SetValue($null, $oR)
        try { [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree($vr, $false) } catch {}
        try { [Microsoft.Win32.Registry]::CurrentUser.DeleteSubKeyTree($vl, $false) } catch {}
    }

    Assert-True ($null -ne $asm.GetType("RazerBatteryTray.Program")) "Clear Program type"

    . (Join-Path $root "tools\TestRegistryGuard.ps1")
    $testReg = "HKCU:\Software\FerrisPulse_GuardSelfTest"
    if (Test-Path $testReg) { Remove-Item $testReg -Recurse -Force }
    New-Item -Path $testReg -Force | Out-Null
    Set-ItemProperty -Path $testReg -Name "KeepKey" -Value "orig"
    $snap = Save-TestRegistrySnapshot -Roots @($testReg)
    try {
        Set-ItemProperty -Path $testReg -Name "KeepKey" -Value "dirty"
        New-Item -Path ($testReg + "\SubDirty") -Force | Out-Null
    } finally {
        Restore-TestRegistrySnapshot -Snapshot $snap
    }
    Assert-Equal "orig" ((Get-ItemProperty -Path $testReg).KeepKey) "TestRegistryGuard restored key"
    Assert-True (-not (Test-Path ($testReg + "\SubDirty"))) "TestRegistryGuard deleted dirty subkey"
    Remove-Item $testReg -Recurse -Force
}

Invoke-TestCase "5. AboutForm 3.0 形态：600x668、无更新入口、无作者与收款入口" {
    $tAbout = $asm.GetType("RazerBatteryTray.AboutForm", $true)
    $about = [Activator]::CreateInstance($tAbout, @([float]1.0))
    try {
        Assert-True ($about.ClientSize.Width -eq 600 -and $about.ClientSize.Height -eq 668) ("AboutForm 600x668, actual=" + $about.ClientSize)
        foreach ($fld in @("lblProduct", "lblVersion", "lblTagline", "cardScope", "cardChangelog", "scrollChangelog", "btnClearCache", "btnReset", "btnClose")) {
            Assert-True ($null -ne $tAbout.GetField($fld, $BF)) "field present: $fld"
        }
        foreach ($gone in @("cardDonate", "btnCheckUpdate", "lblUpdateStatus", "lnkQQ", "lnkGithub", "qrPanelWeChat", "lnkResetApp")) {
            Assert-True ($null -eq $tAbout.GetField($gone, $BF)) "legacy field removed: $gone"
        }
        $joined = [string]$tAbout.GetField("lblProduct", $BF).GetValue($about).Text
        $verText = [string]$tAbout.GetField("lblVersion", $BF).GetValue($about).Text
        Assert-True ($joined -match "FerrisPulse") "About shows product name"
        Assert-True ($verText -match "版本") "About shows version line"
        Assert-True ($null -eq $tAbout.GetMethod("BtnCheckUpdate_ClickCore", $BF)) "no update click handler"
    } finally { $about.Dispose() }
}

Write-Host "`nALL OFFLINE, STARTUP & RESET TESTS PASSED." -ForegroundColor Green
exit 0

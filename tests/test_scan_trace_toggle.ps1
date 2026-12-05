# tests\test_scan_trace_toggle.ps1
# 3.0 扫描遥测开关守护：scan_trace.log 默认不写盘，开关固定在「关于」页，配置持久化到 HKCU\Software\FerrisPulse
$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "..\tools\TestHarness.ps1")
$asm = Load-FerrisPulseAssembly
$BF = [System.Reflection.BindingFlags]"Public,NonPublic,Instance,Static"
$root = Split-Path -Parent $PSScriptRoot

$tCfg = $asm.GetType("RazerBatteryTray.ConfigManager", $true)
$tTel = $asm.GetType("RazerBatteryTray.ScanTelemetry", $true)
$tAbout = $asm.GetType("RazerBatteryTray.AboutForm", $true)

$regKey = "HKCU:\Software\FerrisPulse"
$cfgName = "ScanTraceEnabled"
$tracePath = Join-Path $root "scan_trace.log"

# 用例前后还原用户真实配置与静态开关，禁止污染实机环境
$telEnabledProp = $tTel.GetProperty("Enabled", $BF)
$origEnabled = [bool]$telEnabledProp.GetValue($null, $null)
$hadValue = $false
$origValue = $null
if (Test-Path $regKey) {
    $existing = Get-ItemProperty -Path $regKey -Name $cfgName -ErrorAction SilentlyContinue
    if ($null -ne $existing) { $hadValue = $true; $origValue = $existing.$cfgName }
}

try {
    Invoke-TestCase "1. 默认关闭：无配置时 GetScanTraceEnabled=false，Begin() 返回 inactive 计时器" {
        if (Test-Path $regKey) { Remove-ItemProperty -Path $regKey -Name $cfgName -ErrorAction SilentlyContinue }
        $telEnabledProp.SetValue($null, $false, $null)
        Assert-True (-not [bool]$tCfg.GetMethod("GetScanTraceEnabled", $BF).Invoke($null, @())) "GetScanTraceEnabled 默认 false"
        $timer = $tTel.GetMethod("Begin", $BF).Invoke($null, @())
        $active = [bool]$timer.GetType().GetProperty("IsActive", $BF).GetValue($timer, $null)
        Assert-True (-not $active) "关闭态 Begin() 不计时"
    }

    Invoke-TestCase "2. 配置持久化：SetScanTraceEnabled 写入注册表后可读回" {
        $tCfg.GetMethod("SetScanTraceEnabled", $BF).Invoke($null, @($true)) | Out-Null
        Assert-True ([bool]$tCfg.GetMethod("GetScanTraceEnabled", $BF).Invoke($null, @())) "写入 true 后读回 true"
        $tCfg.GetMethod("SetScanTraceEnabled", $BF).Invoke($null, @($false)) | Out-Null
        Assert-True (-not [bool]$tCfg.GetMethod("GetScanTraceEnabled", $BF).Invoke($null, @())) "写入 false 后读回 false"
    }

    Invoke-TestCase "3. 关闭态 Complete() 不落盘：scan_trace.log 时间戳不变且不新建" {
        $telEnabledProp.SetValue($null, $false, $null)
        $before = -1
        if (Test-Path $tracePath) { $before = (Get-Item $tracePath).LastWriteTimeUtc.Ticks }
        $timer = $tTel.GetMethod("Begin", $BF).Invoke($null, @())
        $tTel.GetMethod("Complete", $BF).Invoke($null, @($timer, [int]2)) | Out-Null
        $after = -1
        if (Test-Path $tracePath) { $after = (Get-Item $tracePath).LastWriteTimeUtc.Ticks }
        Assert-True ($before -eq $after) ("关闭态不得写日志，before=" + $before + " after=" + $after)
    }

    Invoke-TestCase "4. 开启态 Begin() 计时器激活（开关真正驱动扫描计时）" {
        $telEnabledProp.SetValue($null, $true, $null)
        $timer = $tTel.GetMethod("Begin", $BF).Invoke($null, @())
        $active = [bool]$timer.GetType().GetProperty("IsActive", $BF).GetValue($timer, $null)
        Assert-True ($active) "开启态 Begin() 必须计时"
        $telEnabledProp.SetValue($null, $false, $null)
    }

    Invoke-TestCase "5. 关于页入口：chkScanTrace 存在、默认未勾选、文案指向日志文件、窗体尺寸不变" {
        $telEnabledProp.SetValue($null, $false, $null)
        $about = [Activator]::CreateInstance($tAbout, $BF, $null, [object[]]@([float]1.0), $null)
        try {
            $fld = $tAbout.GetField("chkScanTrace", $BF)
            Assert-True ($null -ne $fld) "AboutForm 必须有 chkScanTrace 字段"
            $chk = $fld.GetValue($about)
            Assert-True ($null -ne $chk) "chkScanTrace 已实例化"
            Assert-True ($chk.Text -match "scan_trace\.log") ("复选框文案需点名日志文件，actual=" + $chk.Text)
            Assert-True (-not $chk.Checked) "默认状态必须未勾选"
            Assert-True ($about.ClientSize.Width -eq 600 -and $about.ClientSize.Height -eq 668) ("窗体尺寸不变 600x668, actual=" + $about.ClientSize)
        } finally { $about.Dispose() }
    }

    Invoke-TestCase "6. 源码契约：默认值 false、开关写入注册表、关于页直连静态开关" {
        $telSrc = Get-Content (Join-Path $root "src\Core\ScanTelemetry.cs") -Raw -Encoding UTF8
        Assert-True ($telSrc.Contains("private static volatile bool enabled = false;")) "ScanTelemetry 默认关闭"
        $cfgSrc = Get-Content (Join-Path $root "src\Core\ConfigManager.cs") -Raw -Encoding UTF8
        Assert-True ($cfgSrc.Contains("GetBool(ScanTraceEnabledKey, false)")) "ConfigManager 默认值 false"
        $aboutSrc = Get-Content (Join-Path $root "src\UI\Forms\AboutForm.cs") -Raw -Encoding UTF8
        Assert-True ($aboutSrc.Contains("ConfigManager.SetScanTraceEnabled(on)")) "关于页落盘开关"
        Assert-True ($aboutSrc.Contains("ScanTelemetry.Enabled = on")) "关于页直连运行时开关"
        $mainSrc = Get-Content (Join-Path $root "src\UI\Forms\MainForm.cs") -Raw -Encoding UTF8
        Assert-True ($mainSrc.Contains("ScanTelemetry.Enabled = ConfigManager.GetScanTraceEnabled();")) "启动时应用配置"
    }
}
finally {
    $telEnabledProp.SetValue($null, $origEnabled, $null)
    if (Test-Path $regKey) {
        if ($hadValue) {
            Set-ItemProperty -Path $regKey -Name $cfgName -Value $origValue
        } else {
            Remove-ItemProperty -Path $regKey -Name $cfgName -ErrorAction SilentlyContinue
        }
    }
}

Write-Host "`nSCAN TRACE TOGGLE GUARD PASSED." -ForegroundColor Green
exit 0

# ⚠️ AI 维护准则 (AI MAINTENANCE DIRECTIVE - DO NOT REMOVE) ⚠️
# 控制面板"可见期轻量充电态探测"（A 方案）回归测试。
#
# 回归的 BUG：键盘插拔 USB 充电线后卡片不刷新，而鼠标立刻刷新。
# 根因：键盘充电线只取电、不枚举任何设备节点 → 无 WM_DEVICECHANGE → 事件链不触发；
#       全局 updateTimer 合法档位只有 30s / 60s / 300s（最长 5 分钟）。
# 修复：面板可见期每 5 秒只发一帧 0x4A（QueryDeviceCore(false)），
#       充电位 / 在线态 / 休眠态 / 电量真变化时才发起一次全量刷新。
#
# 零实机 I/O：全部为反射契约 + 源码契约断言。

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
. (Join-Path $PSScriptRoot "..\tools\TestHarness.ps1")

$asm = Load-FerrisPulseAssembly
$BF = [System.Reflection.BindingFlags]"Public,NonPublic,Instance,Static"
$root = Get-FerrisPulseRoot

Invoke-TestCase "PanelProbe.IntervalConstants" {
    $tForm = $asm.GetType("RazerBatteryTray.MainForm", $true)
    Assert-True ($null -ne $tForm) "MainForm type exists"
    $bfConst = [System.Reflection.BindingFlags]"NonPublic,Static"
    $fActive = $tForm.GetField("PanelProbeActiveIntervalMs", $bfConst)
    $fIdle = $tForm.GetField("PanelProbeIdleIntervalMs", $bfConst)
    Assert-True ($null -ne $fActive) "PanelProbeActiveIntervalMs exists"
    Assert-True ($null -ne $fIdle) "PanelProbeIdleIntervalMs exists"
    Assert-Equal 5000 ([int]$fActive.GetValue($null)) "active interval is 5s"
    Assert-Equal 30000 ([int]$fIdle.GetValue($null)) "unresponsive interval degrades to 30s"
}

Invoke-TestCase "PanelProbe.MethodSurface" {
    $tForm = $asm.GetType("RazerBatteryTray.MainForm", $true)
    foreach ($name in @("IsPanelProbeAllowed", "UpdatePanelProbe", "StopPanelProbe", "ApplyPanelProbeResult")) {
        Assert-True ($null -ne $tForm.GetMethod($name, $BF)) ($name + " exists")
    }
    $allowed = $tForm.GetMethod("IsPanelProbeAllowed", $BF)
    Assert-Equal "Boolean" ([string]$allowed.ReturnType.Name) "IsPanelProbeAllowed returns bool"
}

Invoke-TestCase "PanelProbe.LightQueryOnlyNeverFullScan" {
    $src = [System.IO.File]::ReadAllText((Join-Path $root "src\UI\Forms\MainForm.PanelProbe.cs"), [System.Text.Encoding]::UTF8)
    Assert-True ($src.Contains("CompxFa09KeyboardHelper.QueryDeviceCore(false)")) "probe uses the light keyboard query"
    $codeLines = @($src -split "\r?\n" | Where-Object { $t = $_.Trim(); $t -ne "" -and -not $t.StartsWith("//") })
    Assert-True (-not (($codeLines -join " ") -like "*QueryAllDevices*")) "probe never runs a full scan"
    Assert-True ($src.Contains("ThreadPool.QueueUserWorkItem")) "HID work is dispatched to a worker thread"
    Assert-True ($src.Contains("RunPanelProbeWorker")) "worker body exists"
    Assert-True ($src.Contains("Interlocked.CompareExchange(ref panelProbeInFlight")) "in-flight gate exists"
    Assert-True ($src.Contains("if (!changed) return;")) "refresh is gated on real state change"
    Assert-True ($src.Contains("RefreshBatteryStatus(false);")) "changed state triggers one full refresh"
    Assert-True ($src.Contains("HardwareCommandBus.IsHardwareSandboxActive")) "hardware sandbox never probes"
    Assert-True ($src.Contains("this.Visible")) "hidden panel never probes"
    Assert-True ($src.Contains("this.WindowState == FormWindowState.Minimized")) "minimized panel never probes"
}

Invoke-TestCase "PanelProbe.MountedOnVisibilityAndResize" {
    $mf = [System.IO.File]::ReadAllText((Join-Path $root "src\UI\Forms\MainForm.cs"), [System.Text.Encoding]::UTF8)
    $cnt = ([regex]::Matches($mf, [regex]::Escape("UpdatePanelProbe();"))).Count
    Assert-True ($cnt -ge 2) ("UpdatePanelProbe mounted at VisibleChanged and ShowWindow, got " + $cnt)
    Assert-True ($mf.Contains("protected override void OnResize(EventArgs e)")) "OnResize override exists"
    Assert-True ($mf.Contains("panelProbeLastWindowState")) "resize hook only reacts to window state change"
}

Invoke-TestCase "PanelProbe.QueryWithoutRegistryWrite" {
    $t = $asm.GetType("RazerBatteryTray.CompxFa09KeyboardHelper", $true)
    Assert-True ($null -ne $t) "CompxFa09KeyboardHelper exists"
    $core = $t.GetMethod("QueryDeviceCore", [System.Reflection.BindingFlags]"NonPublic,Static")
    Assert-True ($null -ne $core) "QueryDeviceCore exists"
    $ps = $core.GetParameters()
    Assert-Equal 1 $ps.Length "QueryDeviceCore takes exactly one flag"
    Assert-Equal "Boolean" ([string]$ps[0].ParameterType.Name) "flag is bool persistCache"

    $src = [System.IO.File]::ReadAllText((Join-Path $root "src\Hardware\CompxFa09KeyboardHelper.cs"), [System.Text.Encoding]::UTF8)
    Assert-True ($src.Contains("return QueryDeviceCore(true);")) "public entry keeps persisting the cache"
    Assert-True ($src.Contains("if (!persistCache) return;")) "light path skips the registry write"
    Assert-True ($src.Contains("SaveCache(subtypeKnown, subtype, battery, charging, info.DeviceName, selected.InstanceId, persistCache);")) "cache writer honours the flag"
}

# tests\test_core_driver_architecture.ps1
# 整合测试套件：核心驱动架构、能力契约、HardwareCommandBus 总线、诊断快照、UI 零硬编码、高刷防卡死与重叠 I/O 契约
# 外部端点归属与缓存复用、UI 零硬编码解耦、VHF 虚拟 HID 过滤、HidTransport 异步寿命、AI 提示词与探针安全锁
$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "..\tools\TestHarness.ps1")

$asm = Load-FerrisPulseAssembly
$root = Get-FerrisPulseRoot
$BF = [System.Reflection.BindingFlags]"Public,NonPublic,Instance,Static"

Invoke-TestCase "1. DeviceCapabilities 与 CustomDeviceAction 模型契约" {
    $tActType = $asm.GetType("RazerBatteryTray.CustomActionType", $true)
    $tAct = $asm.GetType("RazerBatteryTray.CustomDeviceAction", $true)
    $tDev = $asm.GetType("RazerBatteryTray.MouseBatteryInfo", $true)

    $act = [Activator]::CreateInstance($tAct)
    $act.ActionId = "auto_sleep"
    $act.Title = "自动休眠"
    $act.ActionType = [Enum]::Parse($tActType, "Toggle")
    $act.ActiveText = "休眠: 开启"; $act.InactiveText = "休眠: 关闭"
    $act.BoolValue = $true
    Assert-Equal "休眠: 开启" $act.GetFormattedButtonText() "Toggle true text"
    $act.BoolValue = $false
    Assert-Equal "休眠: 关闭" $act.GetFormattedButtonText() "Toggle false text"

    $dev = [Activator]::CreateInstance($tDev)
    Assert-True ($null -ne $dev.Capabilities) "Capabilities auto-initialized"
    $dev.DriverId = "ext.futurebrand.x1"
    $dev.Capabilities.CustomActions.Add($act)
    $dev.Capabilities.ThemeColorHex = "#FF55AA"
    Assert-Equal 255 $dev.BrandColor.R "ThemeColorHex R"
    Assert-Equal 85 $dev.BrandColor.G "ThemeColorHex G"
    Assert-Equal 170 $dev.BrandColor.B "ThemeColorHex B"
}

Invoke-TestCase "2. BuiltInDrivers 能力矩阵、通用池隔离、Merge 与 HardwareCommandBus 路由仲裁" {
    $tBuiltIn = $asm.GetType("RazerBatteryTray.BuiltInDrivers", $true)
    $tBuiltIn.GetMethod("EnsureRegistered").Invoke($null, @()) | Out-Null
    $tReg = $asm.GetType("RazerBatteryTray.HardwareDriverRegistry", $true)
    $tBus = $asm.GetType("RazerBatteryTray.HardwareCommandBus", $true)
    $tStore = $asm.GetType("RazerBatteryTray.DriverStateStore", $true)
    $tInfo = $asm.GetType("RazerBatteryTray.MouseBatteryInfo", $true)
    $tCat = $asm.GetType("RazerBatteryTray.DeviceCategory", $true)

    $mchose = [Activator]::CreateInstance($tInfo)
    $mchose.Brand = "Mchose"; $mchose.DeviceId = "Mchose:3837:0042"; $mchose.Category = [Enum]::Parse($tCat, "Mouse")
    $tReg.GetMethod("EnsureCapabilitiesInitialized").Invoke($null, @($mchose)) | Out-Null
    Assert-True ($mchose.Capabilities.SupportsDpi -and $mchose.Capabilities.SupportsDpiStages -and $mchose.Capabilities.SupportsPollingRate -and $mchose.Capabilities.SupportsXyIndependence) "MCHOSE full caps"

    $nuphy = [Activator]::CreateInstance($tInfo)
    $nuphy.Brand = "NuPhy"; $nuphy.DeviceId = "NuPhy:WH80"; $nuphy.Category = [Enum]::Parse($tCat, "Keyboard")
    $tReg.GetMethod("EnsureCapabilitiesInitialized").Invoke($null, @($nuphy)) | Out-Null
    Assert-Equal 4 $nuphy.Capabilities.CustomActions.Count "NuPhy 4 custom actions (3.0 去除 Win锁定)"

    $tUniv = $asm.GetType("RazerBatteryTray.UniversalGamingDeviceHelper", $true)
    $mIsSup = $tUniv.GetMethod("IsSupportedGamingDevice")
    Assert-True (-not [bool]$mIsSup.Invoke($null, @([int]0x3837, [string]"\\?\hid#vid_3837&pid_0042", [string]"MCHOSE A5"))) "Reject 0x3837"
    Assert-True (-not [bool]$mIsSup.Invoke($null, @([int]0x1038, [string]"\\?\hid#vid_1038&pid_2232", [string]"SteelSeries"))) "Reject 0x1038"
    Assert-True ([bool]$mIsSup.Invoke($null, @([int]0x37B0, [string]"\\?\hid#vid_37b0&pid_0010", [string]"LAMZU 8K"))) "Accept LAMZU"

    # DriverStateStore roundtrip
    $tk = "UNIT_TEST:9999:0001"
    try {
        $tStore.GetMethod("SaveBatteryState").Invoke($null, @($tk, 87, $true, "MockDevice")) | Out-Null
        $la = @($tk, [int]0, [bool]$false, [string]"", [DateTime]::MinValue)
        $ok = [bool]$tStore.GetMethod("TryLoadBatteryState").Invoke($null, $la)
        Assert-True ($ok -and $la[1] -eq 87 -and $la[2]) "DriverStateStore battery roundtrip"
        $tStore.GetMethod("SaveCustomActionValue").Invoke($null, @($tk, "win_lock", 1)) | Out-Null
        $aa = @($tk, "win_lock", [int]0)
        $ok2 = [bool]$tStore.GetMethod("TryLoadCustomActionValue").Invoke($null, $aa)
        Assert-True ($ok2 -and $aa[2] -eq 1) "DriverStateStore custom action roundtrip"
    } finally {
        $tStore.GetMethod("ClearDeviceState").Invoke($null, @($tk)) | Out-Null
    }


}


Invoke-TestCase "8. 只读外设诊断快照引擎、隐私脱敏、大厂白名单识别与诊断弹窗 UI" {
    $tDiagSvc = $asm.GetType("RazerBatteryTray.HardwareDiagnosticService", $true)
    $tSnap = $asm.GetType("RazerBatteryTray.HidEndpointSnapshot", $true)
    $tGen = $asm.GetType("RazerBatteryTray.GenericHidHelper", $true)
    $tDiagDlg = $asm.GetType("RazerBatteryTray.DiagnosticReportDialog", $true)
    $tAbout = $asm.GetType("RazerBatteryTray.AboutForm", $true)

    $rawPath = '\\?\hid#vid_1532&pid_0528&mi_03&col02#8&serial123456&0&0001#{4d1e55b2-f16f-11cf-88cb-001111000030}'
    $san = [string]$tDiagSvc.GetMethod("SanitizeDevicePath").Invoke($null, @($rawPath))
    Assert-True ($san.Contains("vid_1532") -and $san.Contains("pid_0528") -and $san.Contains("mi_03") -and $san.Contains("col02") -and (-not $san.Contains("serial123456")) -and (-not $san.Contains("4d1e55b2"))) "SanitizeDevicePath removes serial/GUID"

    $tDiagSvc.GetMethod("ClearDriverTraces").Invoke($null, @()) | Out-Null
    $tDiagSvc.GetMethod("RecordDriverTrace").Invoke($null, @("RazerHeadset", "1532:0528", "SKIPPED: PID 未适配")) | Out-Null
    $traces = $tDiagSvc.GetMethod("GetRecentDriverTraces").Invoke($null, @())
    Assert-True ($traces.Count -eq 1 -and $traces[0].Contains("1532:0528") -and $traces[0].Contains("SKIPPED")) "Driver trace ring buffer"

    $epListType = [System.Collections.Generic.List`1].MakeGenericType($tSnap)
    $eps = [Activator]::CreateInstance($epListType)
    $ep = [Activator]::CreateInstance($tSnap)
    $ep.VendorId = [uint16]0x1532; $ep.ProductId = [uint16]0x0528; $ep.VidPidKey = "1532:0528"
    $ep.ProductString = "Razer BlackShark V2 Pro"; $ep.SanitizedPath = $san
    $ep.UsagePage = [uint16]0xFF00; $ep.Usage = [uint16]0x0001; $ep.InputLength = 64; $ep.OutputLength = 64; $ep.FeatureLength = 0
    $eps.Add($ep)

    $tDevInfo = $asm.GetType("RazerBatteryTray.MouseBatteryInfo", $true)
    $activeListType = [System.Collections.Generic.List`1].MakeGenericType($tDevInfo)
    $act = [Activator]::CreateInstance($activeListType)
    $mFmt = $tDiagSvc.GetMethod("FormatSnapshotText", $BF)
    $txt = [string]$mFmt.Invoke($null, @("v2.3.2", "Win11", $act, $eps, $traces, 1, 2))
    Assert-True ($txt.Contains("[未匹配内置驱动]") -and $txt.Contains("1532:0528") -and $txt.Contains("过滤虚拟 HID: 1") -and $txt.Contains("过滤内置触控板: 2")) "Diagnostic report format"

    $mMajor = $tGen.GetMethod("IsMajorPeripheralVendorId", $BF)
    Assert-True ([bool]$mMajor.Invoke($null, @([uint16]0x1532)) -and [bool]$mMajor.Invoke($null, @([uint16]0x046D)) -and (-not [bool]$mMajor.Invoke($null, @([uint16]0x1234)))) "IsMajorPeripheralVendorId"

    $dlg = [Activator]::CreateInstance($tDiagDlg, @([float]1.0))
    try {
        Assert-True ($dlg.ClientSize.Width -eq 620 -and $dlg.ClientSize.Height -eq 520) "DiagnosticReportDialog size"
        $cardRep = $tDiagDlg.GetField("cardReport", $BF).GetValue($dlg)
        $scrollRep = $tDiagDlg.GetField("scrollReport", $BF).GetValue($dlg)
        $lblSt = $tDiagDlg.GetField("lblStatus", $BF).GetValue($dlg)
        $btnCp = $tDiagDlg.GetField("btnCopy", $BF).GetValue($dlg)
        Assert-True ($null -ne $scrollRep -and $scrollRep.GetType().Name -eq "ModernDarkScrollPanel") "DiagnosticReportDialog uses ModernDarkScrollPanel"
        Assert-True ($cardRep.Bottom -le $lblSt.Top -and $lblSt.Bottom -le $btnCp.Top) "DiagnosticReportDialog zero bottom overlap"
        $scrollRep.SetDiagnosticText($txt, [float]1.0)
        Add-Type -AssemblyName System.Drawing
        $bmp = New-Object System.Drawing.Bitmap(560, 320)
        try { $scrollRep.DrawToBitmap($bmp, (New-Object System.Drawing.Rectangle(0, 0, 560, 320))) } finally { $bmp.Dispose() }
    } finally { $dlg.Dispose() }

    $about = [Activator]::CreateInstance($tAbout, @([float]1.0))
    try {
        Assert-True ($null -eq $tAbout.GetField("lnkDiagnostic", $BF)) "AboutForm removed lnkDiagnostic"
        Assert-True ($null -eq $tAbout.GetField("lnkChangelogHistory", $BF)) "AboutForm removed lnkChangelogHistory"
        Assert-True ($null -eq $tAbout.GetField("btnCheckUpdate", $BF)) "AboutForm removed update button"
        Assert-True ($null -ne $tAbout.GetField("cardChangelog", $BF)) "AboutForm has local changelog card"
        Assert-True ($null -ne $tAbout.GetField("btnClearCache", $BF)) "AboutForm keeps cache reset entry"
        Assert-True ($about.ClientSize.Width -eq 600 -and $about.ClientSize.Height -eq 668) "AboutForm keeps invariant 600x668 size"
    } finally { $about.Dispose() }
}

Invoke-TestCase "7. VHF 虚拟 HID 过滤与 HidTransport 重叠 I/O 取消寿命" {
    $tVhf = $asm.GetType("RazerBatteryTray.VirtualHidFilter", $true)
    Assert-True ([bool]$tVhf.GetMethod("IsVirtualHidPath").Invoke($null, @('HID\HID_DEVICE_SYSTEM_VHF&COL01\2&88D67F4&0&0000'))) "VHF path rejected"
    Assert-True (-not [bool]$tVhf.GetMethod("IsVirtualHidPath").Invoke($null, @('HID\VID_249A&PID_5C2F&MI_02\7&2955FD3&0&0000'))) "Physical Acer path allowed"

    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class FpPipeHelper {
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    public static extern IntPtr CreateNamedPipe(string lpName, uint dwOpenMode, uint dwPipeMode, uint nMaxInstances, uint nOutBufferSize, uint nInBufferSize, uint nDefaultTimeOut, IntPtr lpSecurityAttributes);
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern bool CloseHandle(IntPtr hObject);
}
"@
    $hid = $asm.GetType("RazerBatteryTray.HidTransport", $true)
    $readR = $hid.GetMethod("ReadReport", [System.Reflection.BindingFlags]"Public,Static", $null, @([IntPtr], [int], [int], [byte[]].MakeByRefType()), $null)
    $writeR = $hid.GetMethod("WriteReport", [System.Reflection.BindingFlags]"Public,Static")
    $pipe = "\\.\pipe\FerrisPulse-test-" + [Guid]::NewGuid().ToString("N")
    $h = [FpPipeHelper]::CreateNamedPipe($pipe, 0x40000003, 0, 1, 4096, 4096, 1000, [IntPtr]::Zero)
    $cli = New-Object IO.Pipes.NamedPipeClientStream('.', $pipe.Replace("\\.\pipe\", ""), [IO.Pipes.PipeDirection]::InOut, [IO.Pipes.PipeOptions]::Asynchronous)
    try {
        $cli.Connect(1000)
        for ($i = 0; $i -lt 5; $i++) {
            $p = [object[]]@($h, 64, 5, $null)
            Assert-True (-not [bool]$readR.Invoke($null, $p)) "Empty pipe unreadable"
            [GC]::Collect()
        }
        [byte[]]$pay = @(4, 1, 26)
        $wt = $cli.WriteAsync($pay, 0, 3)
        $p = [object[]]@($h, 64, 200, $null)
        Assert-True ([bool]$readR.Invoke($null, $p)) "Read after cancel succeeds"
        Assert-True ($wt.Wait(500) -and $p[3].Length -eq 3 -and $p[3][2] -eq 26) "Exact unpadded length"
    } finally {
        try { $cli.Dispose() } catch {}
        [FpPipeHelper]::CloseHandle($h) | Out-Null
    }
}

Invoke-TestCase "8. AddDeviceWizardForm 跨驱动前缀去重与高优先级包覆盖" {
    $tWiz = $asm.GetType("RazerBatteryTray.AddDeviceWizardForm", $true)
    $tCfg = $asm.GetType("RazerBatteryTray.CustomDeviceConfig", $true)
    $tList = [System.Collections.Generic.List`1].MakeGenericType($tCfg)
    $list = [Activator]::CreateInstance($tList)
    $mMerge = $tWiz.GetMethod("MergeScannedConfig", $BF)

    $vgn = [Activator]::CreateInstance($tCfg)
    $vgn.DeviceId = "VGN:3554:FB3E"
    $vgn.OriginalName = "VGN Dragonfly F2 Pro Max"
    $vgn.CustomName = "蜻蜓 F2 Pro Max"
    $vgn.HardwareFingerprint = "VGN:3554:FB3E"

    $fdas = [Activator]::CreateInstance($tCfg)
    $fdas.DeviceId = "FDAS:3554:FB3E"
    $fdas.OriginalName = "VGN Dragonfly F2 Pro Max"
    $fdas.CustomName = ""
    $fdas.HardwareFingerprint = "HID:3554:FB3E"

    $hidDup = [Activator]::CreateInstance($tCfg)
    $hidDup.DeviceId = "HID:3554:FB3E"
    $hidDup.OriginalName = "VGN Dragonfly F2 Pro Max"
    $hidDup.HardwareFingerprint = "HID:3554:FB3E"

    $mMerge.Invoke($null, @($list, $vgn, $false)) | Out-Null
    $mMerge.Invoke($null, @($list, $fdas, $true)) | Out-Null
    $mMerge.Invoke($null, @($list, $hidDup, $false)) | Out-Null

    Assert-Equal 1 $list.Count "Built-in VGN + FDAS + HID same VID:PID deduplicated into 1 wizard item"
    Assert-Equal "FDAS:3554:FB3E" $list[0].DeviceId "Higher-priority FDAS package overrides built-in entry"
    Assert-Equal "蜻蜓 F2 Pro Max" $list[0].CustomName "Nickname preserved across priority override"

    $logi1 = [Activator]::CreateInstance($tCfg)
    $logi1.DeviceId = "Logitech:046D:C52B:1"
    $logi1.OriginalName = "Logitech Slot 1"
    $logi2 = [Activator]::CreateInstance($tCfg)
    $logi2.DeviceId = "Logitech:046D:C52B:2"
    $logi2.OriginalName = "Logitech Slot 2"

    $listLogi = [Activator]::CreateInstance($tList)
    $mMerge.Invoke($null, @($listLogi, $logi1, $false)) | Out-Null
    $mMerge.Invoke($null, @($listLogi, $logi2, $false)) | Out-Null
    Assert-Equal 2 $listLogi.Count "Distinct multi-slot receiver channels remain separate"
}

Invoke-TestCase "9. 全品牌高刷鼠标防卡死契约 (零越界强开/零盲发 EP0/有界 Drain/启动避让)" {
    # 1. UniversalGamingDeviceHelper: excludes Razer(0x1532) & dedicated VIDs, checks FeatureReportByteLength before ProductString, ATK filters vid_373b first
    $ugSrc = [IO.File]::ReadAllText((Join-Path $root "src\Hardware\UniversalGamingDeviceHelper.cs"), [Text.Encoding]::UTF8)
    Assert-True ($ugSrc.Contains("IsDedicatedOtherBrandOrInternalVid")) "UniversalGaming defines dedicated VID filter"
    Assert-True ($ugSrc.Contains("case 0x1532:")) "UniversalGaming excludes Razer VID 0x1532"
    $qGamingIdx = $ugSrc.IndexOf("public static List<MouseBatteryInfo> QueryAllGamingDevices()")
    $qGamingBody = $ugSrc.Substring($qGamingIdx, $ugSrc.IndexOf("private static List<string> EnumerateHidInterfacePaths()") - $qGamingIdx)
    Assert-True (-not $qGamingBody.Contains("GENERIC_READ | GENERIC_WRITE")) "UniversalGaming probes with FILE_READ_ATTRIBUTES (0) instead of GENERIC_READ|WRITE"
    Assert-True ($qGamingBody.IndexOf("caps.FeatureReportByteLength == 0") -lt $qGamingBody.IndexOf("HidD_GetProductString")) "UniversalGaming filters empty FeatureReport before ProductString"
    $qAtkIdx = $ugSrc.IndexOf("private static void QueryAtkOutputEndpointDevices")
    $qAtkBody = $ugSrc.Substring($qAtkIdx)
    Assert-True ($qAtkBody.IndexOf("vid_373b") -gt 0 -and $qAtkBody.IndexOf("vid_373b") -lt $qAtkBody.IndexOf("CreateFileW")) "ATK 0xFF02 scan pre-filters vid_373b before CreateFileW"

    # 2. AppleDeviceHelper: pre-filters Apple/05AC/004C paths before CreateFile and opens with 0 access (not GENERIC_WRITE)
    $apSrc = [IO.File]::ReadAllText((Join-Path $root "src\Hardware\AppleDeviceHelper.cs"), [Text.Encoding]::UTF8)
    $qApIdx = $apSrc.IndexOf("// 4. 扫描 USB 或蓝牙 HID 直连的 Apple Magic 键鼠设备")
    $qApBody = $apSrc.Substring($qApIdx)
    Assert-True ($qApBody.IndexOf("vid_05ac") -gt 0 -and $qApBody.IndexOf("vid_05ac") -lt $qApBody.IndexOf("CreateFile(")) "Apple HID scan pre-filters vid_05ac/vid_004c before CreateFile"
    Assert-True (-not $qApBody.Contains("0x40000000, // GENERIC_WRITE")) "Apple HID scan does not open all interfaces with GENERIC_WRITE"

    # 3. HidTransport: GetCaps before ProductString, skips pure motion/keyboard collections, no ManufacturerString/SerialNumber EP0 spam
    $htSrc = [IO.File]::ReadAllText((Join-Path $root "src\Hardware\HidTransport.cs"), [Text.Encoding]::UTF8)
    $htEnumIdx = $htSrc.IndexOf("public static List<HidDeviceDescriptor> Enumerate")
    $htEnumBody = $htSrc.Substring($htEnumIdx, $htSrc.IndexOf("public static HIDP_CAPS GetCaps") - $htEnumIdx)
    Assert-True ($htEnumBody.IndexOf("GetCaps(handle)") -lt $htEnumBody.IndexOf("HidD_GetProductString")) "HidTransport calls GetCaps before ProductString"
    Assert-True (-not $htEnumBody.Contains("HidD_GetManufacturerString") -and -not $htEnumBody.Contains("HidD_GetSerialNumberString")) "HidTransport removes unused Manufacturer/Serial EP0 transfers"

    # 4. VgnDeviceHelper: bounded drain loops + 0-access 0xFF02 check before GENERIC_READ|WRITE
    $vgnSrc = [IO.File]::ReadAllText((Join-Path $root "src\Hardware\VgnDeviceHelper.cs"), [Text.Encoding]::UTF8)
    Assert-True (-not $vgnSrc.Contains("while (true)")) "VgnDeviceHelper has no unbounded while(true) drain loops"
    Assert-True ($vgnSrc.Contains("probeHandle")) "VgnDeviceHelper probes 0xFF02 endpoint with 0 access before GENERIC_READ|WRITE"


    # 6. RazerDeviceHelper FastQueryDpi cooldown guard + MainForm WM_INPUT zero-alloc fast path
    $rzSrc = [IO.File]::ReadAllText((Join-Path $root "src\Hardware\RazerDeviceHelper.cs"), [Text.Encoding]::UTF8)
    Assert-True ($rzSrc.Contains("fastDpiCooldownUntilUtc")) "RazerDeviceHelper FastQueryDpi implements failure cooldown backoff"
    $evSrc = [IO.File]::ReadAllText((Join-Path $root "src\UI\Forms\MainForm.Events.cs"), [Text.Encoding]::UTF8)
    Assert-True ($evSrc.IndexOf("TryGetValue(hDev, out anyTargetMatched)") -lt $evSrc.IndexOf("() => ResolveRawInputDeviceName")) "HandleMouseWakeInput checks cache before allocating closure delegate"
}

Invoke-TestCase "10. 异步 Overlapped P0 安全契约 / UI 刷新合并 / GenericHid 内存安全" {
    foreach ($rel in @(
        "src\\Hardware\\VgnDeviceHelper.cs",
        "src\\Hardware\\LogitechDeviceHelper.cs",
        "src\\Hardware\\EndgameGearDeviceHelper.cs",
        "src\\Hardware\\UniversalGamingDeviceHelper.cs",
        "src\\Hardware\\CorsairDeviceHelper.cs"
    )) {
        $src = [IO.File]::ReadAllText((Join-Path $root $rel), [Text.Encoding]::UTF8)
        Assert-True ($src.Contains("GCHandleType.Pinned")) ("$rel pins overlapped buffers via GCHandleType.Pinned")
        $cancelIdx = $src.LastIndexOf("CancelIo(handle);")
        Assert-True ($cancelIdx -gt 0) ("$rel calls CancelIo(handle)")
        $afterCancel = $src.Substring($cancelIdx, [Math]::Min(220, $src.Length - $cancelIdx))
        Assert-True ($afterCancel.Contains("GetOverlappedResult") -and $afterCancel.Contains("true)")) ("$rel waits GetOverlappedResult(..., true) after CancelIo")
    }

    $mhSrc = [IO.File]::ReadAllText((Join-Path $root "src\UI\Forms\MainForm.Hardware.cs"), [Text.Encoding]::UTF8)
    Assert-True ($mhSrc.Contains("refreshBatteryInFlight") -and $mhSrc.Contains("refreshBatteryPending")) "RefreshBatteryStatus coalesces overlapping scans"
    Assert-True ($mhSrc.Contains("var devicesSnapshot = activeDevices;")) "DpiMonitorWorker snapshots activeDevices"
    $kbSleepIdx = $mhSrc.IndexOf("// 休眠缓存不是当前遥测：保留数值与采样时间，停止充电动画。")
    Assert-True ($kbSleepIdx -gt 0) "Keyboard sleeping block marker present"
    $kbSleepSnippet = $mhSrc.Substring($kbSleepIdx, 260)
    Assert-True (-not $kbSleepSnippet.Contains("isMouseSleeping = true;")) "Keyboard sleeping path does not pollute isMouseSleeping"

    $ghSrc = [IO.File]::ReadAllText((Join-Path $root "src\Hardware\GenericHidHelper.cs"), [Text.Encoding]::UTF8)
    Assert-True ($ghSrc.Contains("if (reqSize == 0)")) "GenericHidHelper guards reqSize == 0"
    Assert-True ($ghSrc.IndexOf("MoondropDeviceHelper.IsManagedDevice") -lt $ghSrc.IndexOf("HidD_GetProductString(handle, sbProd")) "ScanGenericHidMice skips ProductString for already-managed devices"
}



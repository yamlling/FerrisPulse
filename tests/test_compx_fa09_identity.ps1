# ⚠️ AI 维护准则 (AI MAINTENANCE DIRECTIVE - DO NOT REMOVE) ⚠️
# CompX 公版 0x3554:0xFA09 键盘族归属判定回归测试。
#
# 回归的 BUG：软件把 LEOBOG Hi98 Pro 识别成 MCHOSE G75 PRO。
# 根因：0xFA09 是 CompX 公版参考固件 PID，MCHOSE G75 PRO / KZZI K75 / LEOBOG Hi98 Pro
# 共用同一套接收器，USB 产品串恒为 "2.4G Wireless Receiver"、电量帧完全同质；
# 旧实现把该 PID 硬编码成 MCHOSE G75 PRO，导致整机型误标。
# 现由固件 0x05 状态帧的子型号字节 RX[5] 判定归属，未收录值一律中性名。
#
# 零实机 I/O：全部为离线回放断言（真实抓包样本 + 反射契约 + 前缀归一）。

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
. (Join-Path $PSScriptRoot "..\tools\TestHarness.ps1")

$asm = Load-FerrisPulseAssembly
$bfPubStatic = [System.Reflection.BindingFlags]"Public,Static"

function Parse-HexBytes([string]$hex) {
    $tokens = $hex.Trim().Split(" ", [System.StringSplitOptions]::RemoveEmptyEntries)
    $arr = New-Object byte[] $tokens.Length
    for ($i = 0; $i -lt $tokens.Length; $i++) { $arr[$i] = [Convert]::ToByte($tokens[$i], 16) }
    return ,$arr
}

Invoke-TestCase "CompXFa09.SubtypeFingerprintFromRealCapture" {
    $tFamily = $asm.GetType("RazerBatteryTray.CompxFa09KeyboardHelper")
    Assert-True ($null -ne $tFamily) "CompxFa09KeyboardHelper exists"

    $parseStatus = $tFamily.GetMethod("TryParseStatusSubtype", $bfPubStatic)

    # 真实抓包（本机 LEOBOG Hi98 Pro，2026-11-26）：
    #   TX 13 05 01 00 02 00 ... 1B
    #   RX 13 05 01 00 0A 03 00 00 00 01 21 01 ... 49
    [byte[]]$leobog = Parse-HexBytes "13 05 01 00 0A 03 00 00 00 01 21 01 00 00 00 00 00 00 00 49"
    $argsLeobog = [object[]]@($leobog.PSObject.BaseObject, 20, [byte]0)
    $okLeobog = [bool]$parseStatus.Invoke($null, $argsLeobog)
    Assert-True $okLeobog "LEOBOG status frame parsed"
    Assert-Equal 3 ([int]$argsLeobog[2]) "LEOBOG subtype = 0x03"

    # KZZI K75 历史样本：13 05 01 00 0A 02 ... 5D（子型号 0x02）
    [byte[]]$kzzi = Parse-HexBytes "13 05 01 00 0A 02 00 00 00 00 37 00 01 00 00 00 00 00 00 5D"
    $argsKzzi = [object[]]@($kzzi.PSObject.BaseObject, 20, [byte]0)
    Assert-True ([bool]$parseStatus.Invoke($null, $argsKzzi)) "KZZI status frame parsed"
    Assert-Equal 2 ([int]$argsKzzi[2]) "KZZI subtype = 0x02"

    # 结构字节缺失：把 [4] 的 0x0A 改成 0x0B 必须拒绝
    [byte[]]$badMagic = Parse-HexBytes "13 05 01 00 0B 03 00 00 00 01 21 01 00 00 00 00 00 00 00 4A"
    $argsBad = [object[]]@($badMagic.PSObject.BaseObject, 20, [byte]0)
    Assert-True (-not [bool]$parseStatus.Invoke($null, $argsBad)) "reject wrong magic [4]"

    # 校验和错误必须拒绝
    [byte[]]$badSum = Parse-HexBytes "13 05 01 00 0A 03 00 00 00 01 21 01 00 00 00 00 00 00 00 4A"
    $argsBadSum = [object[]]@($badSum.PSObject.BaseObject, 20, [byte]0)
    Assert-True (-not [bool]$parseStatus.Invoke($null, $argsBadSum)) "reject wrong checksum"

    # 20 字节以下的截断帧必须拒绝
    [byte[]]$shortFrame = Parse-HexBytes "13 05 01 00 0A 03 00 00 00 00"
    $argsShort = [object[]]@($shortFrame.PSObject.BaseObject, 10, [byte]0)
    Assert-True (-not [bool]$parseStatus.Invoke($null, $argsShort)) "reject truncated frame"
}

Invoke-TestCase "CompXFa09.ModelMappingAndNeutralFallback" {
    $tFamily = $asm.GetType("RazerBatteryTray.CompxFa09KeyboardHelper")
    $classify = $tFamily.GetMethod("ClassifySubtype", $bfPubStatic)
    $getName = $tFamily.GetMethod("GetModelName", $bfPubStatic)
    $getBrand = $tFamily.GetMethod("GetBrand", $bfPubStatic)

    $modelKzzi = $classify.Invoke($null, @([byte]0x02, $true))
    $modelLeobogOrAula = $classify.Invoke($null, @([byte]0x03, $true))
    $modelUnknown = $classify.Invoke($null, @([byte]0x01, $true))
    $modelKnownMissing = $classify.Invoke($null, @([byte]0x03, $false))

    Assert-Equal "KzziK75" ([string]$modelKzzi) "0x02 -> KzziK75"
    # 0x03 被 LEOBOG 与狼蛛(AULA)同代工方案共用，必须回退中性名而非硬编码单一品牌
    Assert-Equal "Unknown" ([string]$modelLeobogOrAula) "0x03 (shared OEM LEOBOG/AULA) -> Unknown neutral"
    Assert-Equal "Unknown" ([string]$modelUnknown) "0x01 -> Unknown"
    Assert-Equal "Unknown" ([string]$modelKnownMissing) "probe failure -> Unknown"

    Assert-Equal "CompX 2.4G 无线键盘" ([string]$getName.Invoke($null, @($modelLeobogOrAula))) "0x03 neutral model name"
    Assert-Equal "CompX" ([string]$getBrand.Invoke($null, @($modelLeobogOrAula))) "0x03 neutral brand"
    Assert-Equal "CompX 2.4G 无线键盘" ([string]$getName.Invoke($null, @($modelUnknown))) "neutral model name"
    Assert-Equal "CompX" ([string]$getBrand.Invoke($null, @($modelUnknown))) "neutral brand"

    # 回归断言：MchoseDeviceHelper.GetModelName(0xFA09, ...) 不得再返回 MCHOSE G75 PRO
    $tMchose = $asm.GetType("RazerBatteryTray.MchoseDeviceHelper")
    $mchoseName = [string]$tMchose.GetMethod("GetModelName", [System.Reflection.BindingFlags]"Public,Static", $null, [type[]]@([int], [string]), $null).Invoke($null, @(0xFA09, "2.4G Wireless Receiver"))
    Assert-Equal "CompX 2.4G 无线键盘" $mchoseName "FA09 no longer hardcoded to MCHOSE G75 PRO"
}

Invoke-TestCase "CompXFa09.BatteryFrameReplay" {
    $tFamily = $asm.GetType("RazerBatteryTray.CompxFa09KeyboardHelper")
    $build = $tFamily.GetMethod("BuildBatteryQueryFrame", $bfPubStatic)
    $parse = $tFamily.GetMethod("TryParseBatteryResponse", $bfPubStatic)

    [byte[]]$tx = $build.Invoke($null, @())
    Assert-Equal 20 $tx.Length "battery query length 20"
    Assert-Equal 0x13 ([int]$tx[0]) "battery query report id 0x13"
    Assert-Equal 0x4A ([int]$tx[1]) "battery query command 0x4A"
    Assert-Equal 0x5D ([int]$tx[19]) "battery query checksum 0x5D"

    # 本机实测回包（LEOBOG Hi98 Pro，94% 电池供电）
    [byte[]]$rx = Parse-HexBytes "13 4A 01 00 02 5E 01 00 00 00 00 00 00 00 00 00 00 00 00 BF"
    $argsRx = [object[]]@($rx.PSObject.BaseObject, 20, 0, $false)
    Assert-True ([bool]$parse.Invoke($null, $argsRx)) "battery response parsed"
    Assert-Equal 94 ([int]$argsRx[2]) "battery 94%"
    Assert-True (-not [bool]$argsRx[3]) "battery discharging (0x01)"

    # 充电位 0x10：仅解析协议，不作为 UI 充电声明依据
    [byte[]]$chg = Parse-HexBytes "13 4A 01 00 02 5D 10 00 00 00 00 00 00 00 00 00 00 00 00 CD"
    $argsChg = [object[]]@($chg.PSObject.BaseObject, 20, 0, $true)
    Assert-True ([bool]$parse.Invoke($null, $argsChg)) "charging frame parsed"
    Assert-Equal 93 ([int]$argsChg[2]) "charging frame 93%"
    Assert-True ([bool]$argsChg[3]) "charging flag 0x10"

    # 越界电量必须拒绝（防 0xE4 之类位域值被当成百分比）
    [byte[]]$overflow = Parse-HexBytes "13 4A 01 00 02 E4 01 00 00 00 00 00 00 00 00 00 00 00 00 45"
    $argsOf = [object[]]@($overflow.PSObject.BaseObject, 20, 0, $false)
    Assert-True (-not [bool]$parse.Invoke($null, $argsOf)) "reject battery > 100"

    # 兼容别名契约（旧测试与外部脚本仍在用）
    $tMchose = $asm.GetType("RazerBatteryTray.MchoseDeviceHelper")
    [byte[]]$aliasTx = $tMchose.GetMethod("BuildG75BatteryFrame", $bfPubStatic).Invoke($null, @())
    Assert-Equal 0x5D ([int]$aliasTx[19]) "legacy BuildG75BatteryFrame still valid"
}

Invoke-TestCase "CompXFa09.DriverIdentityIsolation" {
    $tFamily = $asm.GetType("RazerBatteryTray.CompxFa09KeyboardHelper")
    $tDriver = $asm.GetType("RazerBatteryTray.CompxFa09KeyboardDriver")
    $tInfo = $asm.GetType("RazerBatteryTray.MouseBatteryInfo")
    $tCat = $asm.GetType("RazerBatteryTray.DeviceCategory")
    Assert-True ($null -ne $tDriver) "CompxFa09KeyboardDriver exists"

    $driver = [Activator]::CreateInstance($tDriver)

    function New-KeyboardCard([string]$id, [string]$brand) {
        $info = [Activator]::CreateInstance($tInfo)
        $info.DeviceId = $id
        $info.Brand = $brand
        $info.Category = [Enum]::Parse($tCat, "Keyboard")
        return $info
    }

    $leobogCard = New-KeyboardCard "LEOBOG:3554:FA09" "LEOBOG"
    $neutralCard = New-KeyboardCard "CompX:3554:FA09" "CompX"
    $kzziCard = New-KeyboardCard "KZZI:3554:FA09" "KZZI"
    $mchoseG87Card = New-KeyboardCard "MCHOSE:3837:3033" "MCHOSE"
    # 另一套公版键盘：05AC:024F（CompxWirelessKeyboardHelper），报告长度与协议完全不同
    $compXAppleCard = New-KeyboardCard "CompX:05AC:024F" "CompX"

    Assert-True ($driver.CanHandle($leobogCard)) "driver handles LEOBOG FA09"
    Assert-True ($driver.CanHandle($neutralCard)) "driver handles neutral FA09"
    Assert-True (-not $driver.CanHandle($kzziCard)) "driver rejects KZZI card"
    Assert-True (-not $driver.CanHandle($mchoseG87Card)) "driver rejects MCHOSE 3837:3033"
    Assert-True (-not $driver.CanHandle($compXAppleCard)) "driver rejects CompX 05AC:024F"

    # 驱动解析：LEOBOG 卡必须落到公版族驱动，KZZI 卡必须仍由 KZZI 驱动接管
    [RazerBatteryTray.BuiltInDrivers]::EnsureRegistered() | Out-Null
    $resolvedLeobog = [RazerBatteryTray.HardwareDriverRegistry]::ResolveDriver($leobogCard)
    $resolvedKzzi = [RazerBatteryTray.HardwareDriverRegistry]::ResolveDriver($kzziCard)
    Assert-Equal "BuiltIn:CompxFa09Keyboard" ([string]$resolvedLeobog.DriverId) "LEOBOG resolves to CompX family driver"
    Assert-Equal "BuiltIn:KzziKeyboard" ([string]$resolvedKzzi.DriverId) "KZZI still resolves to KZZI driver"

    # 能力降级：只声明电量，绝不暴露 DPI / 回报率
    $driver.PopulateCapabilities($leobogCard)
    Assert-True ($leobogCard.Capabilities.SupportsBattery) "battery supported"
    Assert-True (-not $leobogCard.Capabilities.SupportsDpi) "DPI not claimed"
    Assert-True (-not $leobogCard.Capabilities.SupportsPollingRate) "polling rate not claimed"
    # 0x10 已实测为插线充电位（2026-12-02 真帧），能力契约不得再降级成「仅 USB 供电」。
    Assert-True (-not $leobogCard.Capabilities.ChargingFlagMeansUsbPoweredOnly) "charging flag is a real charging bit"
}

Invoke-TestCase "CompXFa09.DuplicateCardNamespaceNormalization" {
    # 同一台物理接收器可能被记成 CompX: / HID: / LEOBOG: 三种前缀，
    # 前缀归一必须能互相命中，否则主界面裂成两张卡。
    $variants = [RazerBatteryTray.DeviceManager]::GetDeviceIdVariants("LEOBOG:3554:FA09")
    Assert-True ($variants -contains "CompX:3554:FA09") "LEOBOG variant covers CompX namespace"
    Assert-True ($variants -contains "HID:3554:FA09") "LEOBOG variant covers legacy HID namespace"
    Assert-True ($variants -contains "LEOBOG:3554:FA09") "LEOBOG variant keeps itself"

    $variants2 = [RazerBatteryTray.DeviceManager]::GetDeviceIdVariants("CompX:3554:FA09")
    Assert-True ($variants2 -contains "LEOBOG:3554:FA09") "CompX variant covers LEOBOG namespace"
    Assert-True ($variants2 -contains "HID:3554:FA09") "CompX variant covers HID namespace"
}

Invoke-TestCase "CompXFa09.StaleHiddenMarkerDoesNotHideRenamedIdentity" {
    # 用户隐藏过历史上那张「错标为 MCHOSE G75 PRO」的卡片时，HideOrDeleteDevice 会把
    # 30 个命名空间变体一并写成隐藏标记；身份修正后这些旧变体不得再连带隐藏新卡片。
    $regPath = "HKCU:\Software\RazerBatteryTray\HiddenDevices"
    if (-not (Test-Path $regPath)) { New-Item -Path $regPath -Force | Out-Null }
    $markerKey = "MCHOSE:3554:FA09"
    $original = $null
    try { $original = (Get-ItemProperty -Path $regPath -Name $markerKey -ErrorAction Stop).($markerKey) } catch { $original = $null }
    $exactKey = "LEOBOG:3554:FA09"
    $exactOriginal = $null
    try { $exactOriginal = (Get-ItemProperty -Path $regPath -Name $exactKey -ErrorAction Stop).($exactKey) } catch { $exactOriginal = $null }
    try {
        Remove-ItemProperty -Path $regPath -Name $exactKey -ErrorAction SilentlyContinue
        New-ItemProperty -Path $regPath -Name $markerKey -Value 1 -PropertyType DWord -Force | Out-Null
        [RazerBatteryTray.DeviceManager]::InvalidateHiddenDevicesCache()
        Assert-True ([RazerBatteryTray.DeviceManager]::IsDeviceHidden("LEOBOG:3554:FA09")) "variant lookup still sees legacy marker"
        Assert-True (-not [RazerBatteryTray.DeviceManager]::IsHiddenExplicitly("LEOBOG:3554:FA09")) "exact lookup ignores stale cross-namespace marker"
    } finally {
        if ($null -ne $original) {
            Set-ItemProperty -Path $regPath -Name $markerKey -Value ([int]$original)
        } else {
            Remove-ItemProperty -Path $regPath -Name $markerKey -ErrorAction SilentlyContinue
        }
        if ($null -ne $exactOriginal) {
            Set-ItemProperty -Path $regPath -Name $exactKey -Value ([int]$exactOriginal)
        }
        [RazerBatteryTray.DeviceManager]::InvalidateHiddenDevicesCache()
    }
}

Invoke-TestCase "CompXFa09.VgnEndpointStrictIsolationAndExternalOwnership" {
    Assert-True (-not [RazerBatteryTray.VgnDeviceHelper]::IsVgnProtocolEndpoint(0x3554, 0xFA09, 0xFF02, 0x0002, 20, 20)) "VGN helper must reject 3554:FA09 20/20B CompX keyboard endpoint"
    Assert-True (-not [RazerBatteryTray.VgnDeviceHelper]::IsVgnProtocolEndpoint(0x3554, 0xFA09, 0xFF02, 0x0002, 17, 17)) "VGN helper must reject 0xFA09 even at 17/17B"
    Assert-True ([RazerBatteryTray.VgnDeviceHelper]::IsVgnProtocolEndpoint(0x3554, 0xF527, 0xFF02, 0x0002, 17, 17)) "VGN helper accepts real VGN/Zaopin 17/17B endpoint"

    $root = Get-FerrisPulseRoot
    $vgnSrc = [System.IO.File]::ReadAllText((Join-Path $root "src\Hardware\VgnDeviceHelper.cs"), [System.Text.Encoding]::UTF8)
    $callCount = ([regex]::Matches($vgnSrc, "IsVgnProtocolEndpoint\(")).Count
    Assert-True ($callCount -ge 6) ("All 5 VGN scan/write sites must call IsVgnProtocolEndpoint (found $callCount occurrences including def)")
    Assert-True (-not $vgnSrc.Contains("InputReportByteLength >= 17")) "VGN helper must not retain loose >= 17 input length check"
    Assert-True (-not $vgnSrc.Contains("OutputReportByteLength >= 17")) "VGN helper must not retain loose >= 17 output length check"

    $fa09Src = [System.IO.File]::ReadAllText((Join-Path $root "src\Hardware\CompxFa09KeyboardHelper.cs"), [System.Text.Encoding]::UTF8)
    Assert-True ($fa09Src.Contains("IsExternallyOwnedPath")) "CompxFa09KeyboardHelper respects external driver path ownership"
}
Invoke-TestCase "CompXFa09.ZeroStateAcceptedAndSleepDebounced" {
    # 回归 BUG（2026-11-30 实机取证）：Hi98 Pro 在「电池供电 + 无附加状态」时回 state=0x00，
    # 历史实现只认 0x01/0x10 → 解析失败 → 倒推成休眠；且单次丢帧即置休眠、并把 IsConnected 打成 false，
    # 表现为键盘明明在用却显示离线休眠、点立即刷新也无效。
    $tFamily = $asm.GetType("RazerBatteryTray.CompxFa09KeyboardHelper")
    $parse = $tFamily.GetMethod("TryParseBatteryResponse", $bfPubStatic)

    # 本机实测帧型（13 4A 01 00 02 5B 01 ... BC），把状态位改成 0x00 并重算校验和 -> 0xBB
    [byte[]]$zero = Parse-HexBytes "13 4A 01 00 02 5B 00 00 00 00 00 00 00 00 00 00 00 00 00 BB"
    $argsZero = [object[]]@($zero.PSObject.BaseObject, 20, 0, $false)
    Assert-True ([bool]$parse.Invoke($null, $argsZero)) "state 0x00 accepted"
    Assert-Equal 91 ([int]$argsZero[2]) "state 0x00 battery 91%"
    Assert-True (-not [bool]$argsZero[3]) "state 0x00 means battery powered, not charging"

    # 未定义状态位必须继续拒绝，不能靠放宽校验把脏帧放进来
    [byte[]]$odd = Parse-HexBytes "13 4A 01 00 02 5B 11 00 00 00 00 00 00 00 00 00 00 00 00 CC"
    $argsOdd = [object[]]@($odd.PSObject.BaseObject, 20, 0, $false)
    Assert-True (-not [bool]$parse.Invoke($null, $argsOdd)) "undefined state 0x11 still rejected"

    # 防抖常量契约：连续 2 次未应答才置休眠，单次丢帧不得翻状态
    $bfLiteral = [System.Reflection.BindingFlags]"NonPublic,Static"
    $threshold = $tFamily.GetField("SleepMissThreshold", $bfLiteral)
    Assert-True ($null -ne $threshold) "SleepMissThreshold const exists"
    Assert-Equal 2 ([int]$threshold.GetRawConstantValue()) "sleep requires 2 consecutive misses"

    $guardField = $tFamily.GetField("RepeatGuardMs", $bfLiteral)
    Assert-True ($null -ne $guardField) "RepeatGuardMs const exists"
    Assert-True ([int]$guardField.GetRawConstantValue() -gt 0) "repeat guard window is positive"

    $missField = $tFamily.GetField("consecutiveMisses", $bfLiteral)
    Assert-True ($null -ne $missField) "consecutiveMisses counter exists"

    # 源码契约：失败分支不得再把接收器判成断连，且禁止正数预排（会吃掉本轮应答）
    $root = Get-FerrisPulseRoot
    $fa09Src = [System.IO.File]::ReadAllText((Join-Path $root "src\Hardware\CompxFa09KeyboardHelper.cs"), [System.Text.Encoding]::UTF8)
    Assert-True (-not $fa09Src.Contains("info.IsConnected = false;")) "failure path must not mark receiver as disconnected"
    Assert-True ($fa09Src.Contains("ResolvePresence(false, consecutiveMisses")) "failure path must gate presence on consecutive misses via ResolvePresence"
    Assert-True (-not [regex]::IsMatch($fa09Src, "DrainReports\(handle, ReportLength, [1-9]")) "no positive-report drain left on the 0xFA09 private endpoint"
}
Invoke-TestCase "CompXFa09.OfflineAfterSilenceThreshold" {
    # 实测（2026-11-30）：键盘休眠与键盘断电在该公版接收器上表现完全一致 ——
    # 0x05 与 0x4A 双通道都无应答、接收器 PnP 节点一个不少、写操作仍然成功。
    # 因此只能用「静默持续多久」推断：短于阈值 = 休眠待机（可被按键唤醒），超过阈值 = 离线。
    $tFamily = $asm.GetType("RazerBatteryTray.CompxFa09KeyboardHelper")
    $bfNonPub = [System.Reflection.BindingFlags]"NonPublic,Static"
    $resolve = $tFamily.GetMethod("ResolvePresence", $bfNonPub)
    Assert-True ($null -ne $resolve) "ResolvePresence exists"

    function Resolve-Case([bool]$ok, [int]$misses, [double]$silent, [int]$threshold) {
        $a = [object[]]@($ok, $misses, $silent, $threshold, $false, $false)
        $resolve.Invoke($null, $a) | Out-Null
        return @($a[4], $a[5])
    }

    $r1 = Resolve-Case $true 0 0.0 120
    Assert-True ($r1[0]) "ok -> connected"
    Assert-True (-not $r1[1]) "ok -> awake"

    $r2 = Resolve-Case $false 1 5.0 120
    Assert-True ($r2[0]) "single miss -> still connected"
    Assert-True (-not $r2[1]) "single miss -> not sleeping"

    $r3 = Resolve-Case $false 2 30.0 120
    Assert-True ($r3[0]) "two misses -> connected"
    Assert-True ($r3[1]) "two misses -> sleeping standby"

    $r4 = Resolve-Case $false 3 119.0 120
    Assert-True ($r4[0]) "just under threshold -> connected"
    Assert-True ($r4[1]) "just under threshold -> sleeping"

    $r5 = Resolve-Case $false 3 120.0 120
    Assert-True (-not $r5[0]) "threshold reached -> offline"
    Assert-True (-not $r5[1]) "offline is distinct from sleeping"

    $r6 = Resolve-Case $false 9 900.0 120
    Assert-True (-not $r6[0]) "long silence -> offline"

    # 档位契约：只接受 1/3/10 分钟，非法值回落默认 120 秒
    $getSec = $tFamily.GetProperty("OfflineAfterSeconds", $bfPubStatic)
    Assert-True ($null -ne $getSec) "OfflineAfterSeconds property exists"
    $setSec = $tFamily.GetMethod("SetOfflineAfterSeconds", $bfPubStatic)
    $setSec.Invoke($null, @([int]60))
    Assert-Equal 60 ([int]$getSec.GetValue($null, $null)) "60 accepted"
    $setSec.Invoke($null, @([int]120))
    Assert-Equal 120 ([int]$getSec.GetValue($null, $null)) "120 (default) accepted"
    $setSec.Invoke($null, @([int]180))
    Assert-Equal 180 ([int]$getSec.GetValue($null, $null)) "180 accepted"
    $setSec.Invoke($null, @([int]600))
    Assert-Equal 600 ([int]$getSec.GetValue($null, $null)) "600 accepted"
    $setSec.Invoke($null, @([int]777))
    Assert-Equal 120 ([int]$getSec.GetValue($null, $null)) "illegal value falls back to 120"
    $setSec.Invoke($null, @([int]120))
}
Invoke-TestCase "CompXFa09.SharedEndpointWithKzzi" {
    # 实测（2026-12-01 日志）：Kzzi 与 CompxFa09 各自下发 0x05/0x4A 会互吃同一输入队列的应答，
    # 表现为 CompX 每轮 978~993ms（3 次读全空）、Kzzi 每轮 361~429ms 同时扑空。
    # 修复要求：Kzzi 不再自己写端点，统一走 CompxFa09 的共享读取，并共用同一把锁。
    $tFamily = $asm.GetType("RazerBatteryTray.CompxFa09KeyboardHelper")
    $bfNonPubStatic = [System.Reflection.BindingFlags]"NonPublic,Static"
    Assert-True ($null -ne $tFamily.GetMethod("TryReadSharedSubtype", $bfNonPubStatic)) "TryReadSharedSubtype exists"
    Assert-True ($null -ne $tFamily.GetProperty("SharedEndpointLock", $bfNonPubStatic)) "SharedEndpointLock exists"

    $root = Get-FerrisPulseRoot
    $kzziSrc = [System.IO.File]::ReadAllText((Join-Path $root "src\Hardware\KzziDeviceHelper.cs"), [System.Text.Encoding]::UTF8)
    Assert-True ($kzziSrc.Contains("CompxFa09KeyboardHelper.TryReadSharedSubtype")) "Kzzi delegates subtype read to CompX helper"
    Assert-True (-not $kzziSrc.Contains("HidTransport.WriteReport")) "Kzzi no longer writes the shared endpoint"
    Assert-True (-not $kzziSrc.Contains("HidTransport.ReadReport")) "Kzzi no longer reads the shared endpoint"
    Assert-True ($kzziSrc.Contains("SubtypeKzziK75")) "Kzzi identifies its own subtype constant"

    $fa09Src = [System.IO.File]::ReadAllText((Join-Path $root "src\Hardware\CompxFa09KeyboardHelper.cs"), [System.Text.Encoding]::UTF8)
    Assert-True ($fa09Src.Contains("QueryReadAttempts")) "battery query keeps the single-write multi-read window"
    Assert-True ($fa09Src.Contains("QueryMaxRounds = 2")) "battery query retries the whole write+read round at most twice"
    Assert-True ($fa09Src.Contains("ReadTimeoutMs = 320") -and $fa09Src.Contains("WriteTimeoutMs = 650")) "protocol timeouts and frame bytes stay frozen"
    Assert-True ($fa09Src.Contains("StaleBatteryMaxAgeSeconds")) "stale cached battery expires instead of posing as the current reading"
    Assert-True ($fa09Src.Contains("info.BatteryStale = staleExpired;")) "stale flag set for downstream cache merge"
}

Invoke-TestCase "CompXFa09.KeyboardActivityBeatsQueryFailure" {
    # 实测（2026-12-01）：键盘在 2.4G 下打字正常，但接收器厂商命令通道会长时间不响应
    # 0x4A（0x05/0x4A 全部超时、PnP 节点齐全、写操作成功）。此时若只按查询结果判定，
    # 会把正在使用的键盘误标成「休眠待机 / 已离线」。判据必须以键盘输入活动为准。
    $tActivity = $asm.GetType("RazerBatteryTray.KeyboardActivity")
    Assert-True ($null -ne $tActivity) "KeyboardActivity exists"
    $record = $tActivity.GetMethod("RecordActivity", [System.Reflection.BindingFlags]"Public,Static")
    $secProp = $tActivity.GetProperty("SecondsSinceActivity", [System.Reflection.BindingFlags]"Public,Static")
    Assert-True ($null -ne $record) "RecordActivity exists"
    Assert-True ($null -ne $secProp) "SecondsSinceActivity exists"

    $before = [double]$secProp.GetValue($null, $null)
    Assert-True ($before -ge 0) "seconds is measurable on cold start"
    $record.Invoke($null, @()) | Out-Null
    $after = [double]$secProp.GetValue($null, $null)
    Assert-True ($after -lt 2) "recorded activity resets the silence window"

    $root = Get-FerrisPulseRoot
    $eventsSrc = [System.IO.File]::ReadAllText((Join-Path $root "src\UI\Forms\MainForm.Events.cs"), [System.Text.Encoding]::UTF8)
    Assert-True ($eventsSrc.Contains("RecordKeyboardActivityIfAny")) "WM_INPUT records keyboard activity"
    Assert-True ($eventsSrc.Contains("EnsureKeyboardActivityDetector")) "keyboard raw input is registered"
    Assert-True ($eventsSrc.Contains("HID_USAGE_GENERIC_KEYBOARD")) "keyboard usage page id is used"

    $fa09 = [System.IO.File]::ReadAllText((Join-Path $root "src\Hardware\CompxFa09KeyboardHelper.cs"), [System.Text.Encoding]::UTF8)
    Assert-True ($fa09.Contains("KeyboardActivity.SecondsSinceActivity")) "driver consults keyboard activity before flipping state"
}
Invoke-TestCase "CompXFa09.ChargingFlagFromRealCapture" {
    # 实测（2026-12-02，LEOBOG Hi98 Pro 实机）：键盘插 USB 线充电 + 2.4G 接收器同时在线时，
    # 0x4A 回包 [6] 稳定为 0x10（连发三轮一致）；拔线回落 0x00/0x01。
    # 历史实现把 [6] 一律丢弃（IsCharging 恒 false + IsChargingUnknown=true），
    # 导致卡片只显示「2.4G 无线 · 充电状态未知」——即用户报的「插线充电不显示充电」BUG。
    $tFamily = $asm.GetType("RazerBatteryTray.CompxFa09KeyboardHelper")
    $parse = $tFamily.GetMethod("TryParseBatteryResponse", $bfPubStatic)
    Assert-True ($null -ne $parse) "TryParseBatteryResponse exists"

    # 插线充电真帧：13 4A 01 00 02 58 10 ... C8 → 88% 且充电
    [byte[]]$chg = Parse-HexBytes "13 4A 01 00 02 58 10 00 00 00 00 00 00 00 00 00 00 00 00 C8"
    $aChg = [object[]]@($chg.PSObject.BaseObject, 20, [int]0, [bool]$false)
    Assert-True ([bool]$parse.Invoke($null, $aChg)) "charging frame parsed"
    Assert-Equal 88 ([int]$aChg[2]) "charging frame battery = 88"
    Assert-True ([bool]$aChg[3]) "charging flag = true when [6]=0x10"

    # 电池供电真帧：13 4A 01 00 02 5E 01 ... BF → 94%，不充电
    [byte[]]$bat = Parse-HexBytes "13 4A 01 00 02 5E 01 00 00 00 00 00 00 00 00 00 00 00 00 BF"
    $aBat = [object[]]@($bat.PSObject.BaseObject, 20, [int]0, [bool]$true)
    Assert-True ([bool]$parse.Invoke($null, $aBat)) "battery frame parsed"
    Assert-Equal 94 ([int]$aBat[2]) "battery frame = 94"
    Assert-True (-not [bool]$aBat[3]) "charging flag = false when [6]=0x01"

    # 0x00 与 0x01 等价（电池供电）：13 4A 01 00 02 5E 00 ... BE
    [byte[]]$zero = Parse-HexBytes "13 4A 01 00 02 5E 00 00 00 00 00 00 00 00 00 00 00 00 00 BE"
    $aZero = [object[]]@($zero.PSObject.BaseObject, 20, [int]0, [bool]$true)
    Assert-True ([bool]$parse.Invoke($null, $aZero)) "0x00 state accepted"
    Assert-True (-not [bool]$aZero[3]) "0x00 is not charging"

    # 契约：充电位必须真的上抛，能力声明不得再把 0x10 降级成「仅 USB 供电」
    $root = Get-FerrisPulseRoot
    $fa09 = [System.IO.File]::ReadAllText((Join-Path $root "src\Hardware\CompxFa09KeyboardHelper.cs"), [System.Text.Encoding]::UTF8)
    Assert-True ($fa09.Contains("info.IsCharging = charging;")) "QueryDevice propagates the parsed charging flag"
    Assert-True (-not $fa09.Contains("ChargingFlagMeansUsbPoweredOnly = true")) "capability no longer downgrades [6]=0x10"
}

Invoke-TestCase "CompXFa09.FrameDropKeepsChargingState" {
    # 单次丢帧不得翻充电态：沿用缓存结论，避免充电动画闪烁。
    $root = Get-FerrisPulseRoot
    $fa09 = [System.IO.File]::ReadAllText((Join-Path $root "src\Hardware\CompxFa09KeyboardHelper.cs"), [System.Text.Encoding]::UTF8)
    Assert-True ($fa09.Contains("info.IsCharging = hasMemory && cachedCharging;")) "failure branch reuses cached charging state"
    Assert-True ($fa09.Contains("info.IsChargingUnknown = !hasMemory;")) "unknown only when nothing is cached"
}
Invoke-TestCase "OfflineBuild.NoOnlineUpdateChainRemains" {
    # 3.0 离线化：在线更新整链已物理删除，不再依赖任何门禁短路。
    Assert-True ($null -eq $asm.GetType("RazerBatteryTray.UpdateManager")) "UpdateManager removed"
    $tCfg = $asm.GetType("RazerBatteryTray.ConfigManager", $true)
    Assert-True ($null -eq $tCfg.GetMethod("IsOnlineUpdateDisabled", [System.Reflection.BindingFlags]"Public,Static")) "offline gate flag removed"

    $root = Get-FerrisPulseRoot
    foreach ($f in @("src\Services\UpdateManager.cs", "src\UI\Forms\UpdateNoticeForm.cs", "src\UI\Forms\ChangelogHistoryForm.cs", "version.json", "release-notes.json")) {
        Assert-True (-not (Test-Path (Join-Path $root $f))) "deleted: $f"
    }

    $mui = [System.IO.File]::ReadAllText((Join-Path $root "src\UI\Forms\MainForm.UI.cs"), [System.Text.Encoding]::UTF8)
    Assert-True (-not $mui.Contains("StartPeriodicUpdateCheck")) "periodic update check removed"
    Assert-True (-not $mui.Contains("UpdateNoticeForm")) "update notice dialog removed from UI"

    $aboutSrc = [System.IO.File]::ReadAllText((Join-Path $root "src\UI\Forms\AboutForm.cs"), [System.Text.Encoding]::UTF8)
    Assert-True (-not $aboutSrc.Contains("btnCheckUpdate")) "about page has no update button"

    $traySrc = [System.IO.File]::ReadAllText((Join-Path $root "src\UI\Forms\MainForm.Tray.cs"), [System.Text.Encoding]::UTF8)
    Assert-True (-not $traySrc.Contains("checkUpdateMenuItem")) "tray menu has no update item"
}




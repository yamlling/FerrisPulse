// ============================================================================
// 模块名称: CompxFa09KeyboardHelper.cs
// 所属区域: Hardware (硬件驱动层)
// 核心职责:
//   CompX（康普讯）公版 `0x3554:0xFA09` 2.4G 键盘接收器的「品牌/型号归属判定」与电量读取。
//
//   【为什么必须单独成模块】
//   0xFA09 是 CompX 公版参考固件的 PID，MCHOSE G75 PRO / KZZI K75 / LEOBOG Hi98 Pro /
//   MARVO Titan 98 / AULA F75 / YUNZII 等厂商共用同一套公版接收器：
//     · USB 描述符完全同质：产品串恒为 "2.4G Wireless Receiver"，制造商 "CX"；
//     · 电量协议完全同质：TX `13 4A 00 ... <前19字节和&0xFF>`，
//       RX `[5]=电量(0..100)`、`[6]=状态(0x00/0x01 电池供电 / 0x10 USB 供电充电中)`。
//   因此「VID + PID + UsagePage + 20/20 报告长度 + 电量帧」这一整套指纹**都无法区分品牌**，
//   绝不能把 0xFA09 直接等同某个品牌。历史实现在 MchoseDeviceHelper 里把 0xFA09 硬编码为
//   MCHOSE G75 PRO，导致 LEOBOG Hi98 Pro 被整机型误标（BUG 已确证，见 CHANGELOG）。
//
//   【唯一可用的物理事实：0x05 状态帧的子型号字节】
//   固件在同一家族的 0x05 状态查询帧回包里携带一个子型号码 `RX[5]`：
//     TX 13 05 01 00 02 00 ... 1B
//     RX 13 05 01 00 0A <子型号> ... <前19字节和&0xFF>
//   已用真实抓包核验（2026-11-26）：
//     0x02 = KZZI K75（沿用 KzziDeviceHelper 的历史判定，行为不变）
//     0x03 = LEOBOG Hi98 Pro / AULA 狼蛛等索艾系代工公版共用同一子型号码，无法单一归属
//   因此除 0x02 (KZZI K75) 外，0x03 及未收录子型号**一律按中性名** "CompX 2.4G 无线键盘" 展示，
//   避免把狼蛛误标成 LEOBOG（或反向误标）；用户可随时在界面中自行改名为真实型号。
//
//   【离线记忆与缓存隔离】
//   键盘休眠时接收器可能不再转发电量帧，此时用缓存兜底；但缓存必须绑定**接收器实例路径**，
//   否则把 A 键盘的记忆电量/型号套到同 PID 的 B 键盘上，等于制造第二次误标。
//
//   【单发与防抖（2026-11-30 实机取证）】
//   同一接收器在一轮扫描里会被 CompxFa09KeyboardDriver 与 MchoseDeviceHelper.AppendG75Device
//   两次调进 QueryDevice；公版固件对紧密连发的 0x4A 会静默丢帧，历史实现对单次无应答
//   直接置 IsSleeping=true 并把 IsConnected 打成 false，表现为「键盘明明在用却显示离线休眠、
//   点立即刷新也无效」。现改为：300ms 重复闸门 + 健康态 1.2s 软节流 + 连续 2 次未应答才置休眠
//   + 失败保持 IsConnected=true + 禁 DrainReports 预排 + 0x00 状态位视同电池供电。
//
//   【充电位 0x10 实测确证（2026-12-02 实机取证）】
//   键盘插 USB 线充电 + 2.4G 接收器同时在线时，0x4A 回包 `13 4A 01 00 02 58 10 ... C8`
//   的 `[6]` 稳定为 `0x10`（连发三轮一致），拔线后回落 `0x00`/`0x01`。
//   历史实现因「未实测」把 `[6]` 一律丢弃（IsCharging 恒 false + IsChargingUnknown=true），
//   导致插线充电时卡片只显示「2.4G 无线 · 充电状态未知」，即用户报的 BUG。
//
//   【整轮重试与陈旧电量作废（2026-12-07 实机取证）】
//   1) 单轮「写一次 + 多读」仍有失手率（注入运行期 QueryDevice 连续 10 次仅 2 次刷新），
//      现按「写 + 多读」为一轮、最多 QueryMaxRounds=2 轮重发，轮间 120ms 静默规避连发丢帧；
//      报文字节、校验和、ReadTimeoutMs / WriteTimeoutMs 全部沿用实测值，协议参数未改动。
//      改后同机 12 次调用 11 次读到新值（30%，与实物一致）。
//   2) 失败时缓存电量超过 StaleBatteryMaxAgeSeconds=600 秒即作废（-1 + BatteryStale），
//      杜绝「三天前的 72% 冒充当前电量」；DeviceManager 的 CachedBattery 回填同步跳过 BatteryStale。
// 依赖关系: HidTransport.cs, MouseBatteryInfo.cs, HardwareDriverBase.cs, Microsoft.Win32
//
// ⚠️ AI 维护准则 (AI MAINTENANCE DIRECTIVE - DO NOT REMOVE) ⚠️:
// 1. [契约同步更新]: 修改子型号表、帧格式或缓存策略时必须同步更新上方说明与
//    docs/HARDWARE_PROTOCOLS.md 1.5 节，并为新增子型号补充真实回放样本测试。
// 2. [C# 5 兼容铁律]: 严禁使用 C# 6+ 语法（禁止 $"..." 插值、禁止 ?. 空条件运算符、禁止 nameof）。
// 3. [编码格式锁定]: 本文件必须严格保存为【UTF-8 with BOM】编码。
// 4. [物理事实优先]: 未实测的子型号宁可留空走中性名，严禁凭猜测把 PID 指向某个品牌。
// ============================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Win32;

namespace RazerBatteryTray
{
    /// <summary>
    /// CompX 公版 0xFA09 键盘族中「已由真实抓包确证」的子型号。
    /// 取值刻意与固件 0x05 状态帧的 RX[5] 一致，便于追查。
    /// </summary>
    public enum CompxFa09Model
    {
        /// <summary>子型号未收录或固件未上报 → 中性名展示，不猜测品牌。</summary>
        Unknown = 0,
        /// <summary>KZZI K75（RX[5] = 0x02），由 KzziDeviceHelper 独立接管。</summary>
        KzziK75 = 2,
        /// <summary>LEOBOG Hi98 Pro（RX[5] = 0x03），本机实测确证。</summary>
        LeobogHi98Pro = 3
    }

    public static class CompxFa09KeyboardHelper
    {
        public const int VendorId = 0x3554;
        public const int ProductId = 0xFA09;

        public const int ReportLength = 20;
        public const byte ReportId = 0x13;
        public const byte StatusCommand = 0x05;
        public const byte BatteryCommand = 0x4A;

        /// <summary>0x05 状态回包里子型号码所在的偏移。</summary>
        public const int StatusSubtypeOffset = 5;
        /// <summary>0x05 状态回包中必须命中的结构字节：`[2]=0x01`、`[4]=0x0A`。</summary>
        private const byte StatusReplyMagic2 = 0x01;
        private const byte StatusReplyMagic4 = 0x0A;

        public const byte SubtypeKzziK75 = 0x02;
        public const byte SubtypeLeobogHi98Pro = 0x03;

        public const string NeutralBrand = "CompX";
        public const string NeutralModelName = "CompX 2.4G 无线键盘";
        public const string LeobogBrand = "LEOBOG";
        public const string LeobogModelName = "LEOBOG Hi98 Pro";
        public const string KzziBrand = "KZZI";
        public const string KzziModelName = "KZZI K75";

        public const string DriverIdValue = "BuiltIn:CompxFa09Keyboard";
        public const string TransportName = "2.4G 无线 (CompX 公版)";

        private const string CacheRegistryKey = @"Software\RazerBatteryTray\CompXFa09Cache";
        private const int ReadTimeoutMs = 320;
        private const int WriteTimeoutMs = 650;

        /// <summary>单次查询最多重发轮数（一轮 = 写一帧 0x4A + 多读）。</summary>
        private const int QueryMaxRounds = 2;
        /// <summary>重发前的静默间隔（毫秒）：固件对紧密连发的 0x4A 会静默丢帧。</summary>
        private const int QueryRetryGapMs = 120;
        /// <summary>每轮应答窗口内的读取次数（× ReadTimeoutMs 构成窗口）。</summary>
        private const int QueryReadAttempts = 4;
        /// <summary>缓存电量最长信任时长（秒）：超过即作废，避免陈旧读数冒充当前电量。</summary>
        private const int StaleBatteryMaxAgeSeconds = 600;

        /// <summary>
        /// 同轮重复调用的硬闸门（毫秒）：同一轮扫描里 CompxFa09KeyboardDriver 与
        /// MchoseDeviceHelper.AppendG75Device 都会命中本方法，公版固件对紧密连发的 0x4A
        /// 会静默丢帧，故该窗口内的第二次调用直接复用上一次结果，绝不二次下发。
        /// </summary>
        private const int RepeatGuardMs = 300;

        /// <summary>
        /// 健康态软节流（毫秒）：上一次成功读到电量时，该窗口内的重复调用复用缓存，
        /// 避免定时器 / 托盘重建 / 页签切换造成的密集轮询。失败态不受此闸门约束，
        /// 保证用户点「立即刷新」能真实重发，而不是回放一次失败快照。
        /// </summary>
        private const int HealthyThrottleMs = 1200;

        /// <summary>
        /// 连续未应答次数达到该值才允许置休眠：单次丢帧只保留上次状态，
        /// 杜绝「一次读不到就翻成休眠待机」的误报。
        /// </summary>
        private const int SleepMissThreshold = 2;

        /// <summary>离线判定默认时长（秒）：无应答短于该值判「休眠待机」，超过判「离线」。</summary>
        public const int DefaultOfflineAfterSeconds = 120;
        /// <summary>离线判定的三个合法档位：1 分钟 / 3 分钟 / 10 分钟。</summary>
        public const int OfflineAfterShort = 60;
        public const int OfflineAfterMedium = 180;
        public const int OfflineAfterLong = 600;
        /// <summary>UI 设置的持久化值名（与 MainForm.SetCompxOfflineAfterSeconds 共用）。</summary>
        public const string OfflineAfterValueName = "CompxOfflineAfterSeconds";

        private static readonly object hidLock = new object();

        /// <summary>上一次真实下发 0x4A 的时刻。</summary>
        private static DateTime lastLiveQueryUtc = DateTime.MinValue;
        /// <summary>连续未应答次数；读到合法 0x4A 帧即清零。</summary>
        private static int consecutiveMisses = 0;
        /// <summary>复用同一实例：UI 与托盘持有引用，避免每轮换对象造成状态跳动。</summary>
        private static MouseBatteryInfo cachedInfo = null;
        /// <summary>当前生效的离线判定时长（秒）。</summary>
        private static int offlineAfterSeconds = DefaultOfflineAfterSeconds;
        /// <summary>上一次成功读到合法 0x4A 帧的时刻；用于区分「休眠可唤醒」与「断电离线」。</summary>
        private static DateTime lastLinkSuccessUtc = DateTime.UtcNow;

        /// <summary>缓存的子型号；-1 表示从未成功取证。</summary>
        private static int cachedSubtype = -1;
        private static int cachedBattery = -1;
        private static bool cachedCharging = false;
        private static string cachedDeviceName = null;
        private static string cachedInstanceId = null;
        private static DateTime cachedLastUpdated = DateTime.MinValue;

        static CompxFa09KeyboardHelper()
        {
            LoadCache();
            LoadOfflineAfterSeconds();
        }

        /// <summary>
        /// 公版 0xFA09 的私有控制端点：`UsagePage 0xFF02 / Usage 0x0002`，输入输出严格 20/20 字节。
        /// 与 VGN 鼠标（17/17）必须互斥，严禁使用 &gt;= 判定。
        /// </summary>
        public static bool IsVendorEndpoint(HidDeviceDescriptor descriptor)
        {
            if (descriptor == null) return false;
            return descriptor.VendorId == VendorId &&
                   descriptor.ProductId == ProductId &&
                   descriptor.UsagePage == 0xFF02 &&
                   descriptor.Usage == 0x0002 &&
                   descriptor.InputReportLength == ReportLength &&
                   descriptor.OutputReportLength == ReportLength;
        }

        /// <summary>
        /// 构建 0x05 状态查询帧（与 KZZI K75 历史抓包一致）：
        /// `13 05 01 00 02 00 ... <前19字节和&0xFF>`，实测 TX 尾部校验为 0x1B。
        /// </summary>
        public static byte[] BuildStatusQuery()
        {
            byte[] frame = new byte[ReportLength];
            frame[0] = ReportId;
            frame[1] = StatusCommand;
            frame[2] = 0x01;
            frame[4] = 0x02;
            frame[ReportLength - 1] = CalcChecksum(frame);
            return frame;
        }

        public static byte CalcChecksum(byte[] frame)
        {
            if (frame == null || frame.Length < ReportLength) return 0;
            int sum = 0;
            for (int i = 0; i < ReportLength - 1; i++) sum += frame[i];
            return (byte)(sum & 0xFF);
        }

        /// <summary>
        /// 解析 0x05 状态回包，取出子型号码。
        /// 结构断言：`[0]=0x13`、`[1]=0x05`、`[2]=0x01`、`[4]=0x0A`、前 19 字节和 = `[19]`。
        /// 实测样本：`13 05 01 00 0A 03 00 00 00 01 21 01 ... 49` → 子型号 0x03（LEOBOG Hi98 Pro）。
        /// </summary>
        public static bool TryParseStatusSubtype(byte[] report, int length, out byte subtype)
        {
            subtype = 0;
            if (report == null || length < ReportLength || report.Length < ReportLength) return false;
            if (report[0] != ReportId || report[1] != StatusCommand) return false;
            if (report[2] != StatusReplyMagic2 || report[4] != StatusReplyMagic4) return false;

            int sum = 0;
            for (int i = 0; i < ReportLength - 1; i++) sum += report[i];
            if ((byte)(sum & 0xFF) != report[ReportLength - 1]) return false;

            subtype = report[StatusSubtypeOffset];
            return true;
        }

        /// <summary>
        /// 现场读取子型号码。接收器在线但键盘休眠时该帧可能无应答，返回 false。
        /// </summary>
        public static bool TryReadSubtype(HidDeviceDescriptor descriptor, out byte subtype)
        {
            subtype = 0;
            if (!IsVendorEndpoint(descriptor)) return false;

            IntPtr handle = HidTransport.Open(descriptor.DevicePath);
            if (!HidTransport.IsValidHandle(handle)) return false;
            try
            {
                // 该私有端点上不存在需要预排的陈旧帧：0x05 只在收到查询后应答，
                // 预排只会把刚到达的应答吃掉（历史 6 帧排空是本机型间歇性丢帧的成因之一）。
                byte[] tx = BuildStatusQuery();
                if (!HidTransport.WriteReport(handle, tx, ReportLength, ReadTimeoutMs)) return false;

                byte[] rx;
                if (!HidTransport.ReadReport(handle, ReportLength, ReadTimeoutMs, out rx)) return false;
                return TryParseStatusSubtype(rx, rx.Length, out subtype);
            }
            catch
            {
                return false;
            }
            finally
            {
                HidTransport.Close(handle);
            }
        }

        /// <summary>
        /// 跨驱动共享的端点锁：0xFA09 私有输入端点是单队列，任何驱动对它的读写都必须持有本锁，
        /// 否则两方并发发送会互吃应答（实机日志：Mchose 978~993ms 与 Kzzi 361~429ms 同时扑空）。
        /// </summary>
        internal static object SharedEndpointLock { get { return hidLock; } }

        /// <summary>
        /// 跨驱动共享的子型号读取：KzziDeviceHelper 与 CompxFa09KeyboardHelper 指向同一个端点，
        /// Kzzi 不再自行下发 0x05，统一走这里。命中间实例级缓存则零发射，未命中才发一帧，
        /// 并在同一把锁内完成，彻底消除同轮双发导致的抢帧。
        /// </summary>
        internal static bool TryReadSharedSubtype(HidDeviceDescriptor descriptor, out byte subtype, out bool known)
        {
            subtype = 0;
            known = false;
            if (descriptor == null || !IsVendorEndpoint(descriptor)) return false;

            lock (hidLock)
            {
                bool sameInstance = !string.IsNullOrEmpty(cachedInstanceId) &&
                                    string.Equals(cachedInstanceId, descriptor.InstanceId, StringComparison.OrdinalIgnoreCase);
                if (sameInstance && cachedSubtype >= 0)
                {
                    subtype = (byte)cachedSubtype;
                    known = true;
                    return true;
                }

                if (!TryReadSubtype(descriptor, out subtype)) return false;
                known = true;
                cachedSubtype = subtype;
                if (!string.IsNullOrEmpty(descriptor.InstanceId)) cachedInstanceId = descriptor.InstanceId;
                return true;
            }
        }

        public static CompxFa09Model ClassifySubtype(byte subtype, bool subtypeKnown)
        {
            if (!subtypeKnown) return CompxFa09Model.Unknown;
            if (subtype == SubtypeKzziK75) return CompxFa09Model.KzziK75;
            // 0x03 在实测中被 LEOBOG Hi98 Pro 与同代工系狼蛛 (AULA) 键盘共用，严禁单一硬编码，统一归入中性名
            return CompxFa09Model.Unknown;
        }

        public static string GetBrand(CompxFa09Model model)
        {
            if (model == CompxFa09Model.KzziK75) return KzziBrand;
            if (model == CompxFa09Model.LeobogHi98Pro) return LeobogBrand;
            return NeutralBrand;
        }

        public static string GetModelName(CompxFa09Model model)
        {
            if (model == CompxFa09Model.KzziK75) return KzziModelName;
            if (model == CompxFa09Model.LeobogHi98Pro) return LeobogModelName;
            return NeutralModelName;
        }

        /// <summary>
        /// 构建 0x4A 电量查询帧：Report ID 0x13 + 命令 0x4A，校验和为前 19 字节无符号和的低 8 位。
        /// 实测 TX：`13 4A 00 ... 5D`。
        /// </summary>
        public static byte[] BuildBatteryQueryFrame()
        {
            byte[] frame = new byte[ReportLength];
            frame[0] = ReportId;
            frame[1] = BatteryCommand;
            int sum = 0;
            for (int i = 0; i < ReportLength - 1; i++) sum += frame[i];
            frame[ReportLength - 1] = (byte)(sum & 0xFF);
            return frame;
        }

        /// <summary>
        /// 解析 0x4A 电量回包：`[5]=电量(0..100)`、`[6]=状态(0x00/0x01 电池 / 0x10 USB 供电充电中)`。
        /// 实测样本（LEOBOG Hi98 Pro 实机）：
        ///   电池供电 `13 4A 01 00 02 5E 01 ... BF` → 94%；
        ///   插线充电 `13 4A 01 00 02 58 10 ... C8` → 88% 且 `[6]=0x10`（2026-12-02 连发三轮一致）。
        /// </summary>
        public static bool TryParseBatteryResponse(byte[] report, int length, out int batteryPercent, out bool isCharging)
        {
            batteryPercent = -1;
            isCharging = false;
            if (report == null || length < ReportLength || report.Length < ReportLength) return false;
            if (report[0] != ReportId || (report[1] & 0x7F) != BatteryCommand) return false;

            int sum = 0;
            for (int i = 0; i < ReportLength - 1; i++) sum += report[i];
            if ((byte)(sum & 0xFF) != report[ReportLength - 1]) return false;

            int battery = report[5];
            byte state = report[6];
            if (battery < 0 || battery > 100) return false;
            // 实测：公版固件在「电池供电且无附加状态」时回 0x00，历史实现只认 0x01/0x10，
            // 会把这一类合法回包判成解析失败并倒推成「休眠」。0x00 与 0x01 语义等价（电池供电），
            // 只有 0x10 才代表 USB 供电 / 充电位。
            if (state != 0x00 && state != 0x01 && state != 0x10) return false;

            batteryPercent = battery;
            isCharging = state == 0x10;
            return true;
        }

        private static bool TryQueryBattery(HidDeviceDescriptor descriptor, out int batteryPercent, out bool isCharging)
        {
            batteryPercent = -1;
            isCharging = false;
            if (!IsVendorEndpoint(descriptor)) return false;

            IntPtr handle = HidTransport.Open(descriptor.DevicePath);
            if (!HidTransport.IsValidHandle(handle)) return false;
            try
            {
                // 唤醒瞬间固件会静默丢弃首帧命令（实测：键盘刚唤醒时第一次写完全无应答，
                // 第二次写才有回包），因此按「写一次 + 多读」为一轮，写失败在本轮内补发一次。
                // 禁预排：DrainReports 会把本轮应答帧当作陈旧帧吃掉。
                byte[] query = BuildBatteryQueryFrame();
                // 整轮重试（真机复验见 CHANGELOG）：该公版固件对 0x4A 有稳定丢帧率，旧实现读空即
                // 放弃，一次丢帧就让界面钉在旧电量上。这里只增加重发轮次，报文字节、校验与
                // ReadTimeoutMs / WriteTimeoutMs 全部沿用实测值，协议参数未改动。
                for (int round = 0; round < QueryMaxRounds; round++)
                {
                    if (round > 0) System.Threading.Thread.Sleep(QueryRetryGapMs);

                    if (!HidTransport.WriteReport(handle, query, query.Length, WriteTimeoutMs))
                    {
                        // 首帧写失败（唤醒瞬间常见）补发一次；写成功后绝不再重复下发——重复写会
                        // 打断尚未到达的应答（实机：二次写后连续 1300ms 全空）。
                        if (!HidTransport.WriteReport(handle, query, query.Length, WriteTimeoutMs)) continue;
                    }

                    // 单写多读：该固件应答延迟可达数百毫秒，分段读窗口比反复重写更稳。
                    for (int attempt = 0; attempt < QueryReadAttempts; attempt++)
                    {
                        byte[] response;
                        if (!HidTransport.ReadReport(handle, ReportLength, ReadTimeoutMs, out response)) continue;
                        int battery;
                        bool charging;
                        if (!TryParseBatteryResponse(response, response.Length, out battery, out charging)) continue;
                        batteryPercent = battery;
                        isCharging = charging;
                        return true;
                    }
                }
            }
            catch
            {
            }
            finally
            {
                HidTransport.Close(handle);
            }
            return false;
        }

        /// <summary>
        /// 查询当前接入的 CompX 公版 0xFA09 键盘接收器。
        /// 返回 null 的情形：接收器未接入，或子型号为 KZZI K75（该机型由 KzziDeviceHelper 独立接管，
        /// 保持历史卡片标题与「2.4G 公版不提供可信电量」的既有口径不变）。
        /// </summary>
        public static MouseBatteryInfo QueryDevice()
        {
            return QueryDeviceCore(true);
        }

        /// <summary>
        /// 带持久化开关的查询入口。控制面板可见期的 5 秒轻探测传 false：
        /// 每 5 秒写一次 HKCU 缓存既无收益又徒增 IO，内存缓存照常更新即可。
        /// 除注册表落盘外，两条路径行为完全一致（同一把锁、同一套节流、同一份实例缓存）。
        /// </summary>
        internal static MouseBatteryInfo QueryDeviceCore(bool persistCache)
        {
            lock (hidLock)
            {
                DateTime nowUtc = DateTime.UtcNow;
                if (cachedInfo != null)
                {
                    double sinceMs = (nowUtc - lastLiveQueryUtc).TotalMilliseconds;
                    bool lastHealthy = cachedInfo.IsConnected && !cachedInfo.IsSleeping && cachedInfo.BatteryPercent >= 0;
                    if (sinceMs < RepeatGuardMs || (lastHealthy && sinceMs < HealthyThrottleMs))
                    {
                        return cachedInfo;
                    }
                }

                List<HidDeviceDescriptor> descriptors = HidTransport.Enumerate(VendorId, ProductId);
                HidDeviceDescriptor selected = null;
                for (int i = 0; i < descriptors.Count; i++)
                {
                    if (IsVendorEndpoint(descriptors[i]) &&
                        !HardwareDriverRegistry.IsExternallyOwnedPath(descriptors[i].DevicePath))
                    {
                        selected = descriptors[i];
                        break;
                    }
                }
                if (selected == null)
                {
                    cachedInfo = null;
                    lastLiveQueryUtc = nowUtc;
                    return null;
                }

                bool sameDevice = !string.IsNullOrEmpty(cachedInstanceId) &&
                                  string.Equals(cachedInstanceId, selected.InstanceId, StringComparison.OrdinalIgnoreCase);

                // 子型号是静态固件事实：同一接收器实例取证过一次后直接复用，
                // 不再每轮多发一帧 0x05（多一帧就多一次被固件丢帧的机会）。
                byte subtype = 0;
                bool subtypeKnown = false;
                if (sameDevice && cachedSubtype >= 0)
                {
                    subtype = (byte)cachedSubtype;
                    subtypeKnown = true;
                }
                else
                {
                    subtypeKnown = TryReadSubtype(selected, out subtype);
                }
                CompxFa09Model model = ClassifySubtype(subtype, subtypeKnown);
                CompxFa09Model effectiveModel = model;

                // KZZI K75：交给 KzziDeviceHelper，避免出现两张同物理设备的卡片。
                if (model == CompxFa09Model.KzziK75)
                {
                    cachedInfo = null;
                    lastLiveQueryUtc = nowUtc;
                    return null;
                }

                int battery;
                bool charging;
                bool ok = TryQueryBattery(selected, out battery, out charging);

                MouseBatteryInfo info = cachedInfo;
                if (info == null) info = new MouseBatteryInfo();
                info.DeviceId = string.Format(CultureInfo.InvariantCulture, "{0}:{1:X4}:{2:X4}",
                    GetBrand(effectiveModel), VendorId, ProductId);
                info.HardwareFingerprint = string.Format(CultureInfo.InvariantCulture, "HID:{0:X4}:{1:X4}", VendorId, ProductId);
                info.HardwareId = selected.InstanceId;
                info.DriverId = DriverIdValue;
                info.DeviceName = GetModelName(effectiveModel);
                info.Brand = GetBrand(effectiveModel);
                info.Category = DeviceCategory.Keyboard;
                info.Transport = TransportName;
                info.IsCustom = false;
                info.IsDonglePresent = true;
                // 0x10 语义已实测确证（见文件头）：默认按「未知」起步，
                // 仅在成功解析到合法 0x4A 帧（或命中同实例缓存）时按实测结论改写。
                info.IsChargingUnknown = true;
                info.Capabilities.SupportsBattery = true;
                info.Capabilities.SupportsDpi = false;
                info.Capabilities.SupportsDpiStages = false;
                info.Capabilities.SupportsPollingRate = false;
                info.Capabilities.SupportsXyIndependence = false;
                info.Capabilities.SupportsHardwareDpiMonitor = false;
                // 0x10 已实测为 USB 供电充电位，不再按「只表示 USB 已插上」降级呈现。
                info.Capabilities.ChargingFlagMeansUsbPoweredOnly = false;
                info.Capabilities.ThemeColorHex = (effectiveModel == CompxFa09Model.LeobogHi98Pro) ? "#FF6D00" : "#00BCD4";
                info.Capabilities.PerformanceCardTitle = info.DeviceName;

                if (ok)
                {
                    consecutiveMisses = 0;
                    lastLinkSuccessUtc = DateTime.UtcNow;
                    info.IsConnected = true;
                    info.IsSleeping = false;
                    // 实测：插 USB 线充电时 [6]=0x10，拔线回落 0x00/0x01。
                    info.IsCharging = charging;
                    info.IsChargingUnknown = false;
                    info.BatteryStale = false;
                    info.BatteryPercent = battery;
                    info.ExactBatteryPercent = battery;
                    info.LastUpdated = DateTime.Now;
                    info.CustomTooltip = BuildTooltip(effectiveModel, subtypeKnown, subtype);
                    SaveCache(subtypeKnown, subtype, battery, charging, info.DeviceName, selected.InstanceId, persistCache);
                }
                else
                {
                    consecutiveMisses++;
                    bool hasMemory = sameDevice && cachedBattery >= 0;
                    double silentSeconds = (DateTime.UtcNow - lastLinkSuccessUtc).TotalSeconds;
                    bool connected;
                    bool sleeping;
                    ResolvePresence(false, consecutiveMisses, silentSeconds, offlineAfterSeconds, out connected, out sleeping);

                    // 物理事实优先：最近 5 分钟内有键盘按键送达 Windows，说明设备正在使用中，
                    // 查询失败只意味着「电量没刷新」，绝不得据此把设备标成休眠或离线。
                    if (KeyboardActivity.SecondsSinceActivity < 300)
                    {
                        connected = true;
                        sleeping = false;
                    }

                    info.IsConnected = connected;
                    info.IsSleeping = sleeping;
                    // 单次丢帧不翻充电态：沿用缓存结论，避免充电动画闪烁。
                    info.IsCharging = hasMemory && cachedCharging;
                    info.IsChargingUnknown = !hasMemory;
                    // 陈旧值失效：缓存电量超过 StaleBatteryMaxAgeSeconds 仍未刷新即作废，绝不
                    // 让数天前的读数继续冒充当前电量；DeviceManager 的缓存回填同样跳过 BatteryStale。
                    bool staleExpired = hasMemory &&
                                        (DateTime.Now - cachedLastUpdated).TotalSeconds > StaleBatteryMaxAgeSeconds;
                    info.BatteryPercent = (hasMemory && !staleExpired) ? cachedBattery : -1;
                    info.ExactBatteryPercent = (hasMemory && !staleExpired) ? cachedBattery : 0;
                    info.BatteryStale = staleExpired;
                    info.LastUpdated = hasMemory ? cachedLastUpdated : DateTime.Now;
                    if (!connected)
                    {
                        // 静默超过阈值：休眠的键盘按任意键会立即恢复应答，断电的不会，
                        // 软件侧只能靠持续时间推断，故此处明确判为「离线」。
                        int silentMinutes = (int)Math.Round(silentSeconds / 60.0);
                        info.CustomTooltip = hasMemory
                            ? string.Format(CultureInfo.InvariantCulture,
                                "{0} 接收器在线；已连续 {1} 分钟无 0x4A 应答，键盘无响应（可能已关机或已完成配对重连），保留上次电量",
                                info.DeviceName, silentMinutes)
                            : string.Format(CultureInfo.InvariantCulture,
                                "{0} 接收器在线；已连续 {1} 分钟无 0x4A 应答，键盘无响应（可能已关机或已完成配对重连）",
                                info.DeviceName, silentMinutes);
                    }
                    else if (!info.IsSleeping)
                    {
                        // 单次丢帧：不翻状态、不显示休眠，只如实标注本轮没读到。
                        info.CustomTooltip = hasMemory
                            ? (info.DeviceName + " 接收器在线；本轮 0x4A 无应答（单次丢帧已忽略），保留上次电量")
                            : (info.DeviceName + " 接收器在线，但 0x4A 电量帧本轮无应答，等待下一次查询");
                    }
                    else
                    {
                        info.CustomTooltip = hasMemory
                            ? (info.DeviceName + " 接收器在线；连续两轮无 0x4A 应答，键盘可能处于休眠，正在保留上次电量")
                            : BuildTooltip(effectiveModel, subtypeKnown, subtype);
                    }
                }

                cachedInfo = info;
                lastLiveQueryUtc = nowUtc;
                return info;
            }
        }

        private static string BuildTooltip(CompxFa09Model model, bool subtypeKnown, byte subtype)
        {
            if (model == CompxFa09Model.LeobogHi98Pro)
            {
                return "LEOBOG Hi98 Pro 2.4G 接收器（CompX 公版 0x3554:0xFA09，固件子型号 0x03）。电量取自 0x4A 状态帧 [5]，充电位取 [6]（0x10 = 插线充电中）。";
            }
            if (!subtypeKnown)
            {
                return "该 2.4G 接收器为 CompX 公版方案（0x3554:0xFA09），固件本轮未返回 0x05 子型号（键盘可能休眠），故按中性型号显示。电量取自 0x4A 状态帧 [5]。";
            }
            return string.Format(CultureInfo.InvariantCulture,
                "该 2.4G 接收器为 CompX 公版方案（0x3554:0xFA09），固件子型号 0x{0:X2} 可能为多品牌共用或尚未独立区分，故按中性型号显示，不猜测品牌。电量取自 0x4A 状态帧 [5]，可在设置中自定义真实名称。",
                subtype);
        }

        /// <summary>当前生效的离线判定时长（秒）。</summary>
        public static int OfflineAfterSeconds { get { return offlineAfterSeconds; } }

        /// <summary>由 UI 下发离线判定时长；非法值回落到默认 120 秒。</summary>
        public static void SetOfflineAfterSeconds(int seconds)
        {
            if (seconds != OfflineAfterShort && seconds != DefaultOfflineAfterSeconds &&
                seconds != OfflineAfterMedium && seconds != OfflineAfterLong)
            {
                seconds = DefaultOfflineAfterSeconds;
            }
            offlineAfterSeconds = seconds;
        }

        /// <summary>
        /// 在线 / 休眠 / 离线三态判定（纯函数，便于离线回放测试）。
        /// 该公版固件在「键盘休眠」与「键盘断电」两种状态下表现完全一致：
        /// 0x05 与 0x4A 双通道都无应答、接收器 PnP 节点一个不少、写操作仍然成功。
        /// 因此软件侧只能靠「静默持续多久」推断：短于阈值 = 休眠待机（可被按键唤醒），
        /// 超过阈值 = 离线（键盘电源已关闭）。判定规则集中在此，便于单点维护。
        /// </summary>
        internal static void ResolvePresence(bool ok, int misses, double silentSeconds, int thresholdSeconds, out bool connected, out bool sleeping)
        {
            if (ok)
            {
                connected = true;
                sleeping = false;
                return;
            }
            if (silentSeconds >= thresholdSeconds)
            {
                connected = false;
                sleeping = false;
                return;
            }
            connected = true;
            sleeping = misses >= SleepMissThreshold;
        }

        private static void LoadOfflineAfterSeconds()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\FerrisPulse", false))
                {
                    if (key == null) return;
                    object raw = key.GetValue(OfflineAfterValueName);
                    if (raw == null) return;
                    SetOfflineAfterSeconds(Convert.ToInt32(raw, CultureInfo.InvariantCulture));
                }
            }
            catch { }
        }

        private static void LoadCache()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(CacheRegistryKey, false))
                {
                    if (key == null) return;
                    object subtype = key.GetValue("Subtype");
                    if (subtype != null) cachedSubtype = Convert.ToInt32(subtype, CultureInfo.InvariantCulture);
                    object batt = key.GetValue("BatteryPercent");
                    if (batt != null) cachedBattery = Convert.ToInt32(batt, CultureInfo.InvariantCulture);
                    object chg = key.GetValue("IsCharging");
                    if (chg != null) cachedCharging = Convert.ToInt32(chg, CultureInfo.InvariantCulture) == 1;
                    string name = key.GetValue("DeviceName") as string;
                    if (!string.IsNullOrEmpty(name)) cachedDeviceName = name;
                    string instance = key.GetValue("InstanceId") as string;
                    if (!string.IsNullOrEmpty(instance)) cachedInstanceId = instance;
                    string updated = key.GetValue("LastUpdated") as string;
                    if (!string.IsNullOrEmpty(updated))
                    {
                        DateTime dt;
                        if (DateTime.TryParse(updated, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt)) cachedLastUpdated = dt;
                    }
                }
            }
            catch { }
        }

        private static void SaveCache(bool subtypeKnown, byte subtype, int battery, bool charging, string deviceName, string instanceId, bool persistCache)
        {
            if (subtypeKnown) cachedSubtype = subtype;
            cachedBattery = battery;
            cachedCharging = charging;
            cachedDeviceName = deviceName;
            cachedInstanceId = instanceId;
            cachedLastUpdated = DateTime.Now;
            // 内存缓存已更新；轻探测路径到此为止，绝不触碰注册表。
            if (!persistCache) return;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(CacheRegistryKey))
                {
                    if (key == null) return;
                    if (subtypeKnown) key.SetValue("Subtype", (int)subtype, RegistryValueKind.DWord);
                    key.SetValue("BatteryPercent", battery, RegistryValueKind.DWord);
                    key.SetValue("IsCharging", charging ? 1 : 0, RegistryValueKind.DWord);
                    if (!string.IsNullOrEmpty(deviceName)) key.SetValue("DeviceName", deviceName, RegistryValueKind.String);
                    if (!string.IsNullOrEmpty(instanceId)) key.SetValue("InstanceId", instanceId, RegistryValueKind.String);
                    key.SetValue("LastUpdated", DateTime.Now.ToString("o", CultureInfo.InvariantCulture), RegistryValueKind.String);
                }
            }
            catch { }
        }
    }

    public sealed class CompxFa09KeyboardDriver : HardwareDriverBase
    {
        public override string DriverId { get { return CompxFa09KeyboardHelper.DriverIdValue; } }
        public override string Brand { get { return CompxFa09KeyboardHelper.NeutralBrand; } }

        /// <summary>
        /// 只接管 `0x3554:0xFA09` 的键盘卡片，且必须是本助手产出的中性名或 LEOBOG 身份。
        /// 严禁凭品牌名 "CompX" 泛化：`CompX:05AC:024F` 是另一套公版键盘（CompxWirelessKeyboardHelper），
        /// 两者协议与报告长度都不同。
        /// </summary>
        public override bool CanHandle(MouseBatteryInfo dev)
        {
            if (dev == null || dev.Category != DeviceCategory.Keyboard) return false;
            if (!string.IsNullOrEmpty(dev.DriverId) &&
                string.Equals(dev.DriverId, DriverId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            int vid;
            int pid;
            if (!HardwareDriverBase.TryExtractDeviceVidPid(dev, out vid, out pid)) return false;
            if (vid != CompxFa09KeyboardHelper.VendorId || pid != CompxFa09KeyboardHelper.ProductId) return false;

            return string.Equals(dev.Brand, CompxFa09KeyboardHelper.LeobogBrand, StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(dev.Brand, CompxFa09KeyboardHelper.NeutralBrand, StringComparison.OrdinalIgnoreCase);
        }

        public override void PopulateCapabilities(MouseBatteryInfo dev)
        {
            if (dev == null) return;
            if (dev.Capabilities == null) dev.Capabilities = new DeviceCapabilities();
            if (string.IsNullOrEmpty(dev.DriverId)) dev.DriverId = DriverId;

            dev.Capabilities.SupportsBattery = true;
            dev.Capabilities.SupportsDpi = false;
            dev.Capabilities.SupportsDpiStages = false;
            dev.Capabilities.SupportsPollingRate = false;
            dev.Capabilities.SupportsXyIndependence = false;
            dev.Capabilities.SupportsHardwareDpiMonitor = false;
            // 0x4A [6]=0x10 已实测为插线充电位，允许上抛 UI 呈现「充电中」。
            dev.Capabilities.ChargingFlagMeansUsbPoweredOnly = false;
            if (string.IsNullOrEmpty(dev.CustomTooltip))
            {
                dev.CustomTooltip = "CompX 公版 2.4G 键盘接收器（0x3554:0xFA09）：仅提供电量，不提供 DPI/回报率/灯效能力。";
            }
        }

        public override List<MouseBatteryInfo> QueryDevices()
        {
            List<MouseBatteryInfo> list = new List<MouseBatteryInfo>();
            MouseBatteryInfo info = CompxFa09KeyboardHelper.QueryDevice();
            if (info != null)
            {
                PopulateCapabilities(info);
                list.Add(info);
            }
            return list;
        }
    }
}

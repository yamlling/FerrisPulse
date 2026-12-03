// ============================================================================
// 模块名称: AddDeviceWizardForm.cs
// 所属区域: UI/Forms (业务对话框层)
// 核心职责:
//   新外设即插即用添加向导窗口，包含全系统 HID 原始设备嗅探探测、未适配大厂外设兜底展示、
//   一键硬件诊断快照导出、实时读写报文连通性校验、自定义设备别名与品类归类（DPI 自适应）。
//   扫描与后台轮询共享端点归属锁；脚本先查询一次，再由内置扫描跳过已接管端点。
// 依赖关系: Controls.*, Hardware.DeviceManager, Core.ConfigManager, Models.CustomDeviceConfig
//
// ⚠️ AI 维护准则 (AI MAINTENANCE DIRECTIVE - DO NOT REMOVE) ⚠️:
// 1. [契约同步更新]: 任何 AI Agent 在修改本文件逻辑、属性或绘图逻辑时，【必须】同步更新上方说明。
// 2. [C# 5 兼容铁律]: 严禁使用 C# 6+ 语法（❌ 严禁 $"..." 插值，必须使用 string.Format 或 + 拼接）。
// 3. [编码格式锁定]: 本文件必须严格保存为【UTF-8 with BOM】编码。
// ============================================================================

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Threading;
using System.Text;
using System.Windows.Forms;

namespace RazerBatteryTray
{
    public class AddDeviceWizardForm : DpiAwareForm
    {
        public string AddedDeviceId { get; private set; }

        private ListBox lstDevices;
        private ModernInputBox txtCustomName;
        private ModernDarkDropdown cmbCategory;
        private Label lblTestStatus;
        private ModernButton btnScan;
        private ModernButton btnDiagnostic;
        private ModernButton btnSave;
        private ModernButton btnCancel;

        private WizardRadarBadge radarBadge;
        private ScanningBeamControl beamControl;
        private System.Windows.Forms.Timer autoScanDebounceTimer;

        private bool isScanning = false;
        private const int WM_DEVICECHANGE = 0x0219;
        private List<CustomDeviceConfig> scannedList = new List<CustomDeviceConfig>();
        private HashSet<string> existingIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_DEVICECHANGE)
            {
                if (autoScanDebounceTimer == null)
                {
                    autoScanDebounceTimer = new System.Windows.Forms.Timer();
                    autoScanDebounceTimer.Interval = 600;
                    autoScanDebounceTimer.Tick += (s, ev) => {
                        autoScanDebounceTimer.Stop();
                        PerformScanAsync();
                    };
                }
                autoScanDebounceTimer.Stop();
                autoScanDebounceTimer.Start();
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            if (autoScanDebounceTimer != null)
            {
                autoScanDebounceTimer.Stop();
                autoScanDebounceTimer.Dispose();
                autoScanDebounceTimer = null;
            }

        }

        public AddDeviceWizardForm() : this(null, 1.0f) { }

        public AddDeviceWizardForm(List<MouseBatteryInfo> existing) : this(existing, 1.0f) { }

        public AddDeviceWizardForm(float scale) : this(null, scale) { }

        public AddDeviceWizardForm(List<MouseBatteryInfo> existing, float scale) : base(scale)
        {
            if (existing != null)
            {
                foreach (var d in existing)
                {
                    if (DeviceManager.IsDeviceHidden(d.DeviceId)) continue;
                    if (!string.IsNullOrEmpty(d.HardwareFingerprint) && DeviceManager.IsDeviceHidden(d.HardwareFingerprint)) continue;

                    existingIds.Add(d.DeviceId);
                    var v1 = DeviceManager.GetDeviceIdVariants(d.DeviceId);
                    for (int i = 0; i < v1.Count; i++) existingIds.Add(v1[i]);

                    if (!string.IsNullOrEmpty(d.HardwareFingerprint))
                    {
                        existingIds.Add(d.HardwareFingerprint);
                        var v2 = DeviceManager.GetDeviceIdVariants(d.HardwareFingerprint);
                        for (int i = 0; i < v2.Count; i++) existingIds.Add(v2[i]);
                    }
                }
            }

            this.Text = "添加与配置外设向导";
            this.ClientSize = new Size((int)(430 * dpiScale), (int)(600 * dpiScale));
            this.BackColor = Color.FromArgb(18, 19, 23);
            this.ForeColor = Color.White;
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;

            int pad = (int)(16 * dpiScale);

            // Row 1 (promoted to Integrated Hero Header by AttachModernChrome):
            var lblTitle = new Label();
            lblTitle.Text = "添加与配置外设向导";
            lblTitle.Font = new Font("Microsoft YaHei UI", 11.2F, FontStyle.Bold);
            lblTitle.ForeColor = Color.FromArgb(240, 245, 255);
            lblTitle.Location = new Point(pad, (int)(12 * dpiScale));
            lblTitle.AutoSize = true;
            this.Controls.Add(lblTitle);
            this.Tag = lblTitle;

            // Row 2 (becomes y = 54 after +42 shift): Full-width clear subtitle (zero truncation)
            var lblSub = new Label();
            lblSub.Text = "主流外设即插即用（无需手动添加），用于冷门适配或修改别名：";
            lblSub.Font = new Font("Microsoft YaHei UI", 8.5F);
            lblSub.ForeColor = Color.FromArgb(145, 155, 175);
            lblSub.Location = new Point(pad, (int)(12 * dpiScale));
            lblSub.Size = new Size(this.ClientSize.Width - (pad * 2), (int)(20 * dpiScale));
            this.Controls.Add(lblSub);

            // Row 3 (becomes y = 76..104 after +42 shift): Radar Badge + Section Title on left, Scan button on right
            radarBadge = new WizardRadarBadge();
            radarBadge.DpiScale = dpiScale;
            radarBadge.Size = new Size((int)(22 * dpiScale), (int)(22 * dpiScale));
            radarBadge.Location = new Point(pad, (int)(37 * dpiScale));
            this.Controls.Add(radarBadge);

            var lblScanSection = new Label();
            lblScanSection.Text = "周边外设扫描列表";
            lblScanSection.Font = new Font("Microsoft YaHei UI", 8.8F, FontStyle.Bold);
            lblScanSection.ForeColor = Color.FromArgb(156, 168, 192);
            lblScanSection.Location = new Point(pad + (int)(26 * dpiScale), (int)(40 * dpiScale));
            lblScanSection.AutoSize = true;
            this.Controls.Add(lblScanSection);

            btnScan = new ModernButton();
            btnScan.Text = "🔄 重新扫描";
            btnScan.Font = new Font("Microsoft YaHei UI", 8.8F, FontStyle.Bold);
            btnScan.NormalColor = Color.FromArgb(32, 36, 48);
            btnScan.HoverColor = Color.FromArgb(46, 52, 68);
            btnScan.PressedColor = Color.FromArgb(24, 28, 38);
            btnScan.BorderColor = Color.FromArgb(60, 68, 88);
            btnScan.TextColor = Color.FromArgb(220, 230, 250);
            int scanW = (int)(100 * dpiScale);
            btnScan.Location = new Point(this.ClientSize.Width - pad - scanW, (int)(34 * dpiScale));
            btnScan.Size = new Size(scanW, (int)(28 * dpiScale));
            btnScan.Click += (s, e) => PerformScanAsync();
            this.Controls.Add(btnScan);

            // Scanning Laser Beam Animation Bar
            beamControl = new ScanningBeamControl();
            beamControl.Location = new Point(pad, (int)(68 * dpiScale));
            beamControl.Size = new Size(this.ClientSize.Width - (pad * 2), (int)(3 * dpiScale));
            beamControl.Visible = false;
            this.Controls.Add(beamControl);

            // Row 3: Scanned Devices List (Owner Drawn Dark Cards)
            lstDevices = new ListBox();
            lstDevices.BackColor = Color.FromArgb(18, 19, 23);
            lstDevices.ForeColor = Color.FromArgb(235, 240, 250);
            lstDevices.BorderStyle = BorderStyle.None;
            lstDevices.Font = new Font("Microsoft YaHei UI", 9.2F);
            lstDevices.DrawMode = DrawMode.OwnerDrawFixed;
            lstDevices.ItemHeight = (int)(52 * dpiScale);
            lstDevices.Location = new Point(pad, (int)(73 * dpiScale));
            lstDevices.Size = new Size(this.ClientSize.Width - (pad * 2), (int)(212 * dpiScale));
            lstDevices.DrawItem += LstDevices_DrawItem;
            lstDevices.SelectedIndexChanged += (s, e) => OnDeviceSelected();
            lstDevices.HandleCreated += (s, e) => {
                try { ModernThemeHelper.SetWindowTheme(lstDevices.Handle, "DarkMode_Explorer", null); } catch { }
            };
            this.Controls.Add(lstDevices);

            // Row 4: Custom Nickname (整体下移，为上方列表腾出展示 4 个设备的完整空间)
            int formY = (int)(295 * dpiScale);
            var lblName = new Label();
            lblName.Text = "自定义昵称:";
            lblName.Font = new Font("Microsoft YaHei UI", 8.8F);
            lblName.ForeColor = Color.FromArgb(170, 180, 200);
            lblName.Location = new Point(pad, formY + 5);
            lblName.AutoSize = true;
            this.Controls.Add(lblName);

            txtCustomName = new ModernInputBox();
            txtCustomName.DpiScale = dpiScale;
            txtCustomName.Location = new Point(pad + (int)(95 * dpiScale), formY);
            txtCustomName.Size = new Size(this.ClientSize.Width - pad * 2 - (int)(95 * dpiScale), (int)(30 * dpiScale));
            this.Controls.Add(txtCustomName);

            // Row 5: Category Dropdown (ModernDarkDropdown)
            formY += (int)(35 * dpiScale);
            var lblCat = new Label();
            lblCat.Text = "外设类别:";
            lblCat.Font = new Font("Microsoft YaHei UI", 8.8F);
            lblCat.ForeColor = Color.FromArgb(170, 180, 200);
            lblCat.Location = new Point(pad, formY + 5);
            lblCat.AutoSize = true;
            this.Controls.Add(lblCat);

            cmbCategory = new ModernDarkDropdown();
            cmbCategory.DpiScale = dpiScale;
            cmbCategory.Items.Add("🖱️ 鼠标 (Mouse)");
            cmbCategory.Items.Add("⌨️ 键盘 (Keyboard)");
            cmbCategory.Items.Add("🎧 头戴式耳机 (Headset)");
            cmbCategory.Items.Add("🦻 入耳式耳机 (Earbuds)");
            cmbCategory.Items.Add("🎮 游戏手柄 (Gamepad)");
            cmbCategory.Items.Add("📡 接收器 / 拓展坞 (Dongle)");
            cmbCategory.Items.Add("🔌 通用外设 (Generic)");
            cmbCategory.SelectedIndex = 0;
            cmbCategory.Location = new Point(pad + (int)(95 * dpiScale), formY);
            cmbCategory.Size = new Size(this.ClientSize.Width - pad * 2 - (int)(95 * dpiScale), (int)(30 * dpiScale));
            this.Controls.Add(cmbCategory);

            // Row 6: Live Status Box
            formY += (int)(37 * dpiScale);
            lblTestStatus = new Label();
            lblTestStatus.Text = "请从上方列表选择一个设备";
            lblTestStatus.Font = new Font("Microsoft YaHei UI", 8.8F, FontStyle.Bold);
            lblTestStatus.ForeColor = Color.FromArgb(0, 230, 118);
            lblTestStatus.Location = new Point(pad, formY);
            lblTestStatus.Size = new Size(this.ClientSize.Width - (pad * 2), (int)(36 * dpiScale));
            this.Controls.Add(lblTestStatus);


            // Row 8: Buttons
            int btnH = (int)(36 * dpiScale);
            int btnY = (int)(548 * dpiScale);
            int diagW = (int)(118 * dpiScale);
            int cancelW = (int)(110 * dpiScale);
            int saveW = (int)(150 * dpiScale);

            btnDiagnostic = new ModernButton();
            btnDiagnostic.Text = "🩺 诊断快照";
            btnDiagnostic.Font = new Font("Microsoft YaHei UI", 8.8F);
            btnDiagnostic.NormalColor = Color.FromArgb(28, 36, 52);
            btnDiagnostic.HoverColor = Color.FromArgb(40, 52, 74);
            btnDiagnostic.PressedColor = Color.FromArgb(20, 26, 38);
            btnDiagnostic.BorderColor = Color.FromArgb(58, 76, 108);
            btnDiagnostic.TextColor = Color.FromArgb(145, 200, 255);
            btnDiagnostic.Location = new Point(pad, btnY);
            btnDiagnostic.Size = new Size(diagW, btnH);
            btnDiagnostic.Click += (s, e) =>
            {
                using (DiagnosticReportDialog dlg = new DiagnosticReportDialog(null, dpiScale))
                {
                    dlg.ShowDialog(this);
                }
            };
            this.Controls.Add(btnDiagnostic);

            btnCancel = new ModernButton();
            btnCancel.Text = "取消";
            btnCancel.Font = new Font("Microsoft YaHei UI", 9F);
            btnCancel.NormalColor = Color.FromArgb(32, 36, 48);
            btnCancel.HoverColor = Color.FromArgb(46, 52, 68);
            btnCancel.PressedColor = Color.FromArgb(24, 28, 38);
            btnCancel.BorderColor = Color.FromArgb(60, 68, 88);
            btnCancel.TextColor = Color.FromArgb(220, 230, 250);
            btnCancel.Location = new Point(this.ClientSize.Width - pad - cancelW - saveW - (int)(10 * dpiScale), btnY);
            btnCancel.Size = new Size(cancelW, btnH);
            btnCancel.Click += (s, e) => { this.DialogResult = DialogResult.Cancel; this.Close(); };
            this.Controls.Add(btnCancel);

            btnSave = new ModernButton();
            btnSave.Text = "➕ 加入监控";
            btnSave.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold);
            btnSave.NormalColor = Color.FromArgb(0, 200, 83);
            btnSave.HoverColor = Color.FromArgb(0, 230, 118);
            btnSave.PressedColor = Color.FromArgb(0, 170, 70);
            btnSave.BorderColor = Color.FromArgb(0, 230, 118);
            btnSave.TextColor = Color.Black;
            btnSave.Location = new Point(this.ClientSize.Width - pad - saveW, btnY);
            btnSave.Size = new Size(saveW, btnH);
            btnSave.Enabled = false;
            btnSave.Click += (s, e) => SaveSelectedDevice();
            this.Controls.Add(btnSave);

            this.ClientSize = new Size((int)(430 * dpiScale), (int)(600 * dpiScale));
            Control redundantTitle = this.Tag as Control;
            this.Tag = null;
            AttachModernChrome("添加与配置外设向导", redundantTitle, 42, true, true);

            PerformScanAsync();
        }

        private void LstDevices_DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= scannedList.Count) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            var item = scannedList[e.Index];
            bool isSel = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            bool isHidden = DeviceManager.IsDeviceHidden(item.DeviceId) || 
                            (!string.IsNullOrEmpty(item.HardwareFingerprint) && DeviceManager.IsDeviceHidden(item.HardwareFingerprint));
            bool already = false;
            if (!isHidden)
            {
                var vList = DeviceManager.GetDeviceIdVariants(item.DeviceId);
                if (!string.IsNullOrEmpty(item.HardwareFingerprint))
                {
                    vList.AddRange(DeviceManager.GetDeviceIdVariants(item.HardwareFingerprint));
                }
                for (int vi = 0; vi < vList.Count; vi++)
                {
                    if (existingIds.Contains(vList[vi]))
                    {
                        already = true;
                        break;
                    }
                }
            }

            // Background fill
            using (var bgBrush = new SolidBrush(Color.FromArgb(18, 19, 23)))
            {
                g.FillRectangle(bgBrush, e.Bounds);
            }

            // Card rectangle
            Rectangle cardRect = new Rectangle(e.Bounds.X + 2, e.Bounds.Y + 2, e.Bounds.Width - 4, e.Bounds.Height - 4);
            Color cardBg = isSel ? Color.FromArgb(32, 42, 58) : Color.FromArgb(25, 29, 40);
            Color cardBorder = isSel ? Color.FromArgb(0, 230, 118) : Color.FromArgb(42, 48, 65);

            using (var path = RoundedCard.GetRoundedRectangle(cardRect, (int)(7 * dpiScale)))
            {
                using (var cb = new SolidBrush(cardBg)) g.FillPath(cb, path);
                using (var cp = new Pen(cardBorder, isSel ? 1.6f : 1.0f)) g.DrawPath(cp, path);
            }

            // Left circle badge for icon
            int iconBoxSize = (int)(32 * dpiScale);
            int iconX = cardRect.X + (int)(10 * dpiScale);
            int iconY = cardRect.Y + (cardRect.Height - iconBoxSize) / 2;
            Rectangle iconRect = new Rectangle(iconX, iconY, iconBoxSize, iconBoxSize);

            Color brandCol = item.Category == DeviceCategory.Keyboard ? Color.FromArgb(255, 170, 0) : Color.FromArgb(0, 230, 118);
            using (var iconCircle = RoundedCard.GetRoundedRectangle(iconRect, iconBoxSize / 2))
            {
                using (var ib = new SolidBrush(Color.FromArgb(35, brandCol.R, brandCol.G, brandCol.B))) g.FillPath(ib, iconCircle);
                using (var ip = new Pen(Color.FromArgb(90, brandCol.R, brandCol.G, brandCol.B), 1f)) g.DrawPath(ip, iconCircle);
            }

            ModernThemeHelper.DrawModernDeviceIcon(g, iconRect, item.Category, brandCol);

            // Text info
            int textX = iconX + iconBoxSize + (int)(10 * dpiScale);
            string dispName = !string.IsNullOrEmpty(item.CustomName) ? item.CustomName : item.OriginalName;
            using (var nameFont = DpiScaleHelper.CreateScaledFont("Microsoft YaHei UI", 9.2F, FontStyle.Bold, dpiScale))
            using (var nameBrush = new SolidBrush(Color.FromArgb(242, 246, 255)))
            {
                g.DrawString(dispName, nameFont, nameBrush, textX, cardRect.Y + (int)(7 * dpiScale));
            }

            string sub = item.Transport ?? "2.4G/USB";
            using (var subFont = DpiScaleHelper.CreateScaledFont("Microsoft YaHei UI", 8F, FontStyle.Regular, dpiScale))
            using (var subBrush = new SolidBrush(Color.FromArgb(135, 145, 165)))
            {
                g.DrawString(sub, subFont, subBrush, textX, cardRect.Y + (int)(27 * dpiScale));
            }

            // Right tags: [实时监控中] / [已隐藏] or [电量: X%]
            int rightX = cardRect.Right - (int)(10 * dpiScale);
            if (already)
            {
                string tag = "实时监控中";
                using (var tagFont = DpiScaleHelper.CreateScaledFont("Microsoft YaHei UI", 8F, FontStyle.Bold, dpiScale))
                {
                    var tSz = TextRenderer.MeasureText(tag, tagFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
                    int tW = tSz.Width + (int)(12 * dpiScale);
                    int tH = Math.Max((int)(20 * dpiScale), tSz.Height + (int)(4 * dpiScale));
                    int tX = rightX - tW;
                    int tY = cardRect.Y + (cardRect.Height - tH) / 2;
                    Rectangle tagRect = new Rectangle(tX, tY, tW, tH);

                    using (var tp = RoundedCard.GetRoundedRectangle(tagRect, (int)(4 * dpiScale)))
                    {
                        using (var tb = new SolidBrush(Color.FromArgb(40, 0, 230, 118))) g.FillPath(tb, tp);
                        using (var tpen = new Pen(Color.FromArgb(160, 0, 230, 118), 1f)) g.DrawPath(tpen, tp);
                    }
                    TextRenderer.DrawText(g, tag, tagFont, tagRect, Color.FromArgb(0, 230, 118),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    rightX = tX - (int)(8 * dpiScale);
                }
            }
            else if (isHidden)
            {
                string tag = "已隐藏";
                using (var tagFont = DpiScaleHelper.CreateScaledFont("Microsoft YaHei UI", 8F, FontStyle.Bold, dpiScale))
                {
                    var tSz = TextRenderer.MeasureText(tag, tagFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
                    int tW = tSz.Width + (int)(12 * dpiScale);
                    int tH = Math.Max((int)(20 * dpiScale), tSz.Height + (int)(4 * dpiScale));
                    int tX = rightX - tW;
                    int tY = cardRect.Y + (cardRect.Height - tH) / 2;
                    Rectangle tagRect = new Rectangle(tX, tY, tW, tH);

                    using (var tp = RoundedCard.GetRoundedRectangle(tagRect, (int)(4 * dpiScale)))
                    {
                        using (var tb = new SolidBrush(Color.FromArgb(40, 255, 183, 77))) g.FillPath(tb, tp);
                        using (var tpen = new Pen(Color.FromArgb(180, 255, 183, 77), 1f)) g.DrawPath(tpen, tp);
                    }
                    TextRenderer.DrawText(g, tag, tagFont, tagRect, Color.FromArgb(255, 195, 100),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                    rightX = tX - (int)(8 * dpiScale);
                }
            }

            if (item.CachedBattery > 0)
            {
                string bStr = item.CachedBattery + "%";
                using (var bFont = DpiScaleHelper.CreateScaledFont("Microsoft YaHei UI", 8.5F, FontStyle.Bold, dpiScale))
                {
                    var bSz = TextRenderer.MeasureText(bStr, bFont, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
                    int bW = bSz.Width + (int)(12 * dpiScale);
                    int bH = Math.Max((int)(20 * dpiScale), bSz.Height + (int)(4 * dpiScale));
                    int bX = rightX - bW;
                    int bY = cardRect.Y + (cardRect.Height - bH) / 2;
                    Rectangle bRect = new Rectangle(bX, bY, bW, bH);

                    using (var bp = RoundedCard.GetRoundedRectangle(bRect, (int)(4 * dpiScale)))
                    {
                        using (var bb = new SolidBrush(Color.FromArgb(30, 0, 230, 118))) g.FillPath(bb, bp);
                        using (var bpen = new Pen(Color.FromArgb(80, 0, 230, 118), 1f)) g.DrawPath(bpen, bp);
                    }
                    TextRenderer.DrawText(g, bStr, bFont, bRect, Color.FromArgb(0, 230, 118),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                }
            }
        }

        private static CustomDeviceConfig FindMatchingCustomConfig(List<CustomDeviceConfig> existingConfigs, string devId)
        {
            if (existingConfigs == null || string.IsNullOrEmpty(devId)) return null;
            for (int i = 0; i < existingConfigs.Count; i++)
            {
                var c = existingConfigs[i];
                if (c == null) continue;
                if (string.Equals(c.DeviceId, devId, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrEmpty(c.HardwareFingerprint) && string.Equals(c.HardwareFingerprint, devId, StringComparison.OrdinalIgnoreCase)))
                {
                    return c;
                }
            }
            List<string> vars = DeviceManager.GetDeviceIdVariants(devId);
            for (int vi = 0; vi < vars.Count; vi++)
            {
                string v = vars[vi];
                for (int i = 0; i < existingConfigs.Count; i++)
                {
                    var c = existingConfigs[i];
                    if (c == null) continue;
                    if (string.Equals(c.DeviceId, v, StringComparison.OrdinalIgnoreCase) ||
                        (!string.IsNullOrEmpty(c.HardwareFingerprint) && string.Equals(c.HardwareFingerprint, v, StringComparison.OrdinalIgnoreCase)))
                    {
                        return c;
                    }
                }
            }
            return null;
        }

        private static void CollectIdentityKeys(HashSet<string> keys, string idOrFingerprint)
        {
            if (keys == null || string.IsNullOrEmpty(idOrFingerprint)) return;
            keys.Add(idOrFingerprint);
            List<string> vars = DeviceManager.GetDeviceIdVariants(idOrFingerprint);
            for (int i = 0; i < vars.Count; i++)
            {
                if (!string.IsNullOrEmpty(vars[i])) keys.Add(vars[i]);
            }
        }

        public static bool IsSameScannedDevice(CustomDeviceConfig a, CustomDeviceConfig b)
        {
            if (a == null || b == null) return false;
            HashSet<string> keysA = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            CollectIdentityKeys(keysA, a.DeviceId);
            CollectIdentityKeys(keysA, a.HardwareFingerprint);
            if (keysA.Count == 0) return false;

            HashSet<string> keysB = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            CollectIdentityKeys(keysB, b.DeviceId);
            CollectIdentityKeys(keysB, b.HardwareFingerprint);
            foreach (string k in keysB)
            {
                if (keysA.Contains(k)) return true;
            }
            return false;
        }

        public static void MergeScannedConfig(List<CustomDeviceConfig> list, CustomDeviceConfig candidate, bool preferCandidate)
        {
            if (list == null || candidate == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                if (IsSameScannedDevice(list[i], candidate))
                {
                    if (preferCandidate)
                    {
                        if (string.IsNullOrEmpty(candidate.CustomName) && !string.IsNullOrEmpty(list[i].CustomName))
                        {
                            candidate.CustomName = list[i].CustomName;
                        }
                        list[i] = candidate;
                    }
                    return;
                }
            }
            list.Add(candidate);
        }

        private void PerformScanAsync()
        {
            if (isScanning) return;
            isScanning = true;

            btnScan.Enabled = false;
            btnScan.Text = "⏳ 扫描中...";
            beamControl.Start();
            lblTestStatus.ForeColor = Color.FromArgb(0, 230, 118);
            lblTestStatus.Text = "正在检索在线 2.4G 接收器、HID 外设与蓝牙设备...";

            ThreadPool.QueueUserWorkItem((state) => {
                lock (HardwareDriverRegistry.ScanSyncRoot)
                {
                List<MouseBatteryInfo> scriptDevices = new List<MouseBatteryInfo>();
                var tempConfigs = new List<CustomDeviceConfig>();
                var existingConfigs = DeviceManager.LoadCustomDevices();

                Func<string, string, string, string> resolveCustomName = delegate(string devId, string fallbackDisp, string origName) {
                    var match = FindMatchingCustomConfig(existingConfigs, devId);
                    if (match != null && !string.IsNullOrEmpty(match.CustomName))
                        return match.CustomName;
                    return !string.IsNullOrEmpty(fallbackDisp) ? fallbackDisp : origName;
                };

                Func<string, DeviceCategory, DeviceCategory> resolveCategory = delegate(string devId, DeviceCategory defCat) {
                    // 硬件事实优先：VID/PID 能唯一确定品类时，绝不让注册表里的
                    // 历史错值把它盖掉。复合外设（如 3837:1018 同时暴露键盘与
                    // 鼠标接口）一旦被记成 Keyboard 并固化，鼠标驱动会拒绝接管，
                    // DPI/回报率控件整块消失，用户无法自行恢复。
                    DeviceCategory truthCat;
                    if (MchoseDeviceHelper.TryGetAuthoritativeCategory(devId, devId, out truthCat) &&
                        truthCat != DeviceCategory.Generic)
                    {
                        return truthCat;
                    }
                    var match = FindMatchingCustomConfig(existingConfigs, devId);
                    if (match != null)
                    {
                        DeviceCategory matchTruthCat;
                        if (MchoseDeviceHelper.TryGetAuthoritativeCategory(match.DeviceId, match.HardwareFingerprint, out matchTruthCat) &&
                            matchTruthCat != DeviceCategory.Generic)
                        {
                            return matchTruthCat;
                        }
                        return match.Category;
                    }
                    return defCat;
                };

                // 1. Scan Razer Devices (2.4G Hyperspeed / USB)
                try
                {
                    var rzList = RazerDeviceHelper.QueryAllRazerDevices();
                    if (rzList != null)
                    {
                        foreach (var rz in rzList)
                        {
                            if (rz != null && (rz.IsConnected || rz.IsDonglePresent))
                            {
                                string normId = RazerDeviceHelper.NormalizeRazerDeviceId(rz.DeviceId);
                                var cfg = new CustomDeviceConfig
                                {
                                    DeviceId = normId,
                                    OriginalName = rz.DeviceName,
                                    CustomName = resolveCustomName(normId, rz.DisplayName, rz.DeviceName),
                                    Category = resolveCategory(normId, rz.Category),
                                    Transport = "2.4G 无线",
                                    CachedBattery = rz.BatteryPercent,
                                    HardwareFingerprint = rz.DeviceId
                                };
                                MergeScannedConfig(tempConfigs, cfg, false);
                            }
                        }
                    }
                }
                catch { }

                // 2. Scan Rapoo Devices (2.4G / USB)
                try
                {
                    var rp = RapooDeviceHelper.QueryRapooDeviceInfo();
                    if (rp != null && (rp.IsConnected || rp.IsDonglePresent))
                    {
                        var cfg = new CustomDeviceConfig
                        {
                            DeviceId = rp.DeviceId,
                            OriginalName = rp.DeviceName,
                            CustomName = resolveCustomName(rp.DeviceId, rp.DisplayName, rp.DeviceName),
                            Category = resolveCategory(rp.DeviceId, DeviceCategory.Mouse),
                            Transport = "2.4G 无线",
                            CachedBattery = rp.BatteryPercent,
                            HardwareFingerprint = rp.DeviceId
                        };
                        MergeScannedConfig(tempConfigs, cfg, false);
                    }
                }
                catch { }

                // 2.1 Scan Rapoo MT760 office series (24AE:1870, FF00:000E 32-byte vendor collection)
                try
                {
                    var rpOffice = RapooDeviceHelper.QueryRapooOfficeDeviceInfo();
                    if (rpOffice != null && (rpOffice.IsConnected || rpOffice.IsDonglePresent))
                    {
                        var cfg = new CustomDeviceConfig
                        {
                            DeviceId = rpOffice.DeviceId,
                            OriginalName = rpOffice.DeviceName,
                            CustomName = resolveCustomName(rpOffice.DeviceId, rpOffice.DisplayName, rpOffice.DeviceName),
                            Category = resolveCategory(rpOffice.DeviceId, DeviceCategory.Mouse),
                            Transport = "2.4G 无线",
                            CachedBattery = rpOffice.BatteryPercent,
                            HardwareFingerprint = rpOffice.HardwareFingerprint
                        };
                        MergeScannedConfig(tempConfigs, cfg, false);
                    }
                }
                catch { }

                // 2.5 Scan VGN Devices (2.4G / USB)
                try
                {
                    var vgn = VgnDeviceHelper.QueryVgnDeviceInfo();
                    if (vgn != null && (vgn.IsConnected || vgn.IsDonglePresent))
                    {
                        var cfg = new CustomDeviceConfig
                        {
                            DeviceId = vgn.DeviceId,
                            OriginalName = vgn.DeviceName,
                            CustomName = resolveCustomName(vgn.DeviceId, vgn.DisplayName, vgn.DeviceName),
                            Category = resolveCategory(vgn.DeviceId, DeviceCategory.Mouse),
                            Transport = "2.4G 无线",
                            CachedBattery = vgn.BatteryPercent,
                            HardwareFingerprint = vgn.DeviceId
                        };
                        MergeScannedConfig(tempConfigs, cfg, false);
                    }
                }
                catch { }

                // 2.52 Scan MCHOSE Keyboards (G87 V2 / G75 PRO 2.4G)
                try
                {
                    var mchoseList = MchoseDeviceHelper.QueryAllMchoseDevices();
                    if (mchoseList != null)
                    {
                        foreach (var dev in mchoseList)
                        {
                            if (dev != null && (dev.IsConnected || dev.IsDonglePresent))
                            {
                                var cfg = new CustomDeviceConfig
                                {
                                    DeviceId = dev.DeviceId,
                                    OriginalName = dev.DeviceName,
                                    CustomName = resolveCustomName(dev.DeviceId, dev.DisplayName, dev.DeviceName),
                                    Category = resolveCategory(dev.DeviceId, DeviceCategory.Keyboard),
                                    Transport = dev.Transport ?? "2.4G 无线",
                                    CachedBattery = dev.BatteryPercent,
                                    HardwareFingerprint = dev.HardwareFingerprint ?? dev.DeviceId
                                };
                                MergeScannedConfig(tempConfigs, cfg, false);
                            }
                        }
                    }
                }
                catch { }

                // 2.53 Scan Acer OMR Series Mice (2.4G / USB)
                try
                {
                    var acerList = AcerDeviceHelper.QueryAllAcerDevices();
                    if (acerList != null)
                    {
                        foreach (var dev in acerList)
                        {
                            if (dev != null && (dev.IsConnected || dev.IsDonglePresent))
                            {
                                var cfg = new CustomDeviceConfig
                                {
                                    DeviceId = dev.DeviceId,
                                    OriginalName = dev.DeviceName,
                                    CustomName = resolveCustomName(dev.DeviceId, dev.DisplayName, dev.DeviceName),
                                    Category = resolveCategory(dev.DeviceId, DeviceCategory.Mouse),
                                    Transport = dev.Transport ?? "2.4G 无线",
                                    CachedBattery = dev.BatteryPercent,
                                    HardwareFingerprint = dev.HardwareFingerprint ?? dev.DeviceId
                                };
                                MergeScannedConfig(tempConfigs, cfg, false);
                            }
                        }
                    }
                }
                catch { }

                // 2.55 Scan Logitech Devices (MR0097 first so exclusive endpoints are skipped, then Lightspeed / Unifying / Nano / Wired)
                List<MouseBatteryInfo> mr0097List = null;
                try
                {
                    mr0097List = LogitechMr0097Helper.QueryDevices();
                    if (mr0097List != null)
                    {
                        foreach (var dev in mr0097List)
                        {
                            if (dev != null && (dev.IsConnected || dev.IsDonglePresent))
                            {
                                var cfg = new CustomDeviceConfig
                                {
                                    DeviceId = dev.DeviceId,
                                    OriginalName = dev.DeviceName,
                                    CustomName = resolveCustomName(dev.DeviceId, dev.DisplayName, dev.DeviceName),
                                    Category = resolveCategory(dev.DeviceId, dev.Category),
                                    Transport = dev.Transport ?? "Lightspeed 无线",
                                    CachedBattery = dev.BatteryPercent,
                                    HardwareFingerprint = dev.HardwareFingerprint ?? dev.DeviceId
                                };
                                MergeScannedConfig(tempConfigs, cfg, false);
                            }
                        }
                    }
                    var logiList = LogitechDeviceHelper.QueryAllLogitechDevices();
                    if (logiList != null)
                    {
                        foreach (var dev in logiList)
                        {
                            if (dev != null && (dev.IsConnected || dev.IsDonglePresent))
                            {
                                var cfg = new CustomDeviceConfig
                                {
                                    DeviceId = dev.DeviceId,
                                    OriginalName = dev.DeviceName,
                                    CustomName = resolveCustomName(dev.DeviceId, dev.DisplayName, dev.DeviceName),
                                    Category = resolveCategory(dev.DeviceId, dev.Category),
                                    Transport = dev.Transport ?? "Lightspeed 无线",
                                    CachedBattery = dev.BatteryPercent,
                                    HardwareFingerprint = dev.DeviceId
                                };
                                MergeScannedConfig(tempConfigs, cfg, false);
                            }
                        }
                    }
                }
                catch { }

                // 2.56 Scan Valkyrie Devices (2.4G / USB)
                try
                {
                    var vkList = ValkyrieDeviceHelper.QueryAllValkyrieDevices();
                    if (vkList != null)
                    {
                        foreach (var vk in vkList)
                        {
                            if (vk != null && (vk.IsConnected || vk.IsDonglePresent))
                            {
                                var cfg = new CustomDeviceConfig
                                {
                                    DeviceId = vk.DeviceId,
                                    OriginalName = vk.DeviceName,
                                    CustomName = resolveCustomName(vk.DeviceId, vk.DisplayName, vk.DeviceName),
                                    Category = resolveCategory(vk.DeviceId, vk.Category),
                                    Transport = vk.Transport ?? "2.4G 无线",
                                    CachedBattery = vk.BatteryPercent,
                                    HardwareFingerprint = vk.HardwareFingerprint ?? vk.DeviceId
                                };
                                MergeScannedConfig(tempConfigs, cfg, false);
                            }
                        }
                    }
                }
                catch { }

                // 2.57 Scan Universal Gaming Devices (OpenMouse / All-in-One: Lamzu, Pulsar, ATK, Attack Shark, etc.)
                try
                {
                    var gamingList = UniversalGamingDeviceHelper.QueryAllGamingDevices();
                    if (gamingList != null)
                    {
                        foreach (var dev in gamingList)
                        {
                            if (dev != null && (dev.IsConnected || dev.IsDonglePresent))
                            {
                                var cfg = new CustomDeviceConfig
                                {
                                    DeviceId = dev.DeviceId,
                                    OriginalName = dev.DeviceName,
                                    CustomName = resolveCustomName(dev.DeviceId, dev.DisplayName, dev.DeviceName),
                                    Category = resolveCategory(dev.DeviceId, dev.Category),
                                    Transport = dev.Transport ?? "2.4G 无线",
                                    CachedBattery = dev.BatteryPercent,
                                    HardwareFingerprint = dev.HardwareFingerprint ?? dev.DeviceId
                                };
                                MergeScannedConfig(tempConfigs, cfg, false);
                            }
                        }
                    }
                }
                catch { }

                // 2.58 Scan Apple & Beats Devices
                try
                {
                    var appleList = AppleDeviceHelper.QueryAllAppleDevices();
                    if (appleList != null)
                    {
                        foreach (var dev in appleList)
                        {
                            if (dev != null && (dev.IsConnected || dev.IsDonglePresent))
                            {
                                var cfg = new CustomDeviceConfig
                                {
                                    DeviceId = dev.DeviceId,
                                    OriginalName = dev.DeviceName,
                                    CustomName = resolveCustomName(dev.DeviceId, dev.DisplayName, dev.DeviceName),
                                    Category = resolveCategory(dev.DeviceId, dev.Category),
                                    Transport = dev.Transport ?? "蓝牙",
                                    CachedBattery = dev.BatteryPercent,
                                    HardwareFingerprint = dev.HardwareFingerprint ?? dev.DeviceId
                                };
                                MergeScannedConfig(tempConfigs, cfg, false);
                            }
                        }
                    }
                }
                catch { }


                try
                {

                    var drivers = HardwareDriverRegistry.GetAllDriversOrdered();
                    if (drivers != null)
                    {
                        for (int di = 0; di < drivers.Count; di++)
                        {
                            var drv = drivers[di];
                            if (drv == null) continue;
                            var dList = (string.Equals(drv.DriverId, LogitechMr0097Helper.DriverKey, StringComparison.OrdinalIgnoreCase) && mr0097List != null)
                                ? mr0097List
                                : drv.QueryDevices();
                            if (dList == null) continue;
                            bool preferDrv = false;
                            for (int k = 0; k < dList.Count; k++)
                            {
                                var dev = dList[k];
                                if (dev != null && (dev.IsConnected || dev.IsDonglePresent))
                                {
                                    var cfg = new CustomDeviceConfig
                                    {
                                        DeviceId = dev.DeviceId,
                                        OriginalName = dev.DeviceName,
                                        CustomName = resolveCustomName(dev.DeviceId, dev.DisplayName, dev.DeviceName),
                                        Category = resolveCategory(dev.DeviceId, dev.Category),
                                        Transport = dev.Transport ?? "2.4G/USB",
                                        CachedBattery = dev.BatteryPercent,
                                        HardwareFingerprint = dev.HardwareFingerprint ?? dev.DeviceId
                                    };
                                    MergeScannedConfig(tempConfigs, cfg, preferDrv);
                                }
                            }
                        }
                    }
                }
                catch { }

                // 2.6 构建本轮已被专属驱动接管的精确标识集，避免通用 HID 扫描与专属设备重复，同时放行同厂未适配型号
                try
                {
                    HashSet<string> alreadyDetectedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (string exId in existingIds)
                    {
                        if (string.IsNullOrEmpty(exId)) continue;
                        alreadyDetectedKeys.Add(exId);
                        HardwareDiagnosticService.AddVidPidKeysToSet(alreadyDetectedKeys, exId);
                        var exVars = DeviceManager.GetDeviceIdVariants(exId);
                        for (int vi = 0; vi < exVars.Count; vi++) alreadyDetectedKeys.Add(exVars[vi]);
                    }
                    for (int ti = 0; ti < tempConfigs.Count; ti++)
                    {
                        CustomDeviceConfig tc = tempConfigs[ti];
                        if (tc == null) continue;
                        if (!string.IsNullOrEmpty(tc.DeviceId))
                        {
                            alreadyDetectedKeys.Add(tc.DeviceId);
                            HardwareDiagnosticService.AddVidPidKeysToSet(alreadyDetectedKeys, tc.DeviceId);
                            var tVars = DeviceManager.GetDeviceIdVariants(tc.DeviceId);
                            for (int vi = 0; vi < tVars.Count; vi++) alreadyDetectedKeys.Add(tVars[vi]);
                        }
                        if (!string.IsNullOrEmpty(tc.HardwareFingerprint))
                        {
                            alreadyDetectedKeys.Add(tc.HardwareFingerprint);
                            HardwareDiagnosticService.AddVidPidKeysToSet(alreadyDetectedKeys, tc.HardwareFingerprint);
                            var fVars = DeviceManager.GetDeviceIdVariants(tc.HardwareFingerprint);
                            for (int vi = 0; vi < fVars.Count; vi++) alreadyDetectedKeys.Add(fVars[vi]);
                        }
                    }

                    var genMice = GenericHidHelper.ScanGenericHidMice(alreadyDetectedKeys);
                    foreach (var gm in genMice)
                    {
                        if (gm != null)
                        {
                            MergeScannedConfig(tempConfigs, gm, false);
                            alreadyDetectedKeys.Add(gm.DeviceId);
                            HardwareDiagnosticService.AddVidPidKeysToSet(alreadyDetectedKeys, gm.DeviceId);
                        }
                    }

                    // 2.6b 暴露未命中任何专属驱动的大厂 HID 外设（如老款 1532:0528 黑鲨等），方便定位或导出诊断
                    var unmatchedMajor = GenericHidHelper.ScanUnmatchedMajorBrandHidDevices(alreadyDetectedKeys);
                    for (int ui = 0; ui < unmatchedMajor.Count; ui++)
                    {
                        CustomDeviceConfig um = unmatchedMajor[ui];
                        if (um != null)
                        {
                            MergeScannedConfig(tempConfigs, um, false);
                        }
                    }
                }
                catch { }

                // 3. Scan Bluetooth Devices (BLE & Classic)
                try
                {
                    var btList = BluetoothDeviceHelper.ScanAllBluetoothDevices();
                    foreach (var b in btList)
                    {
                        b.Transport = "蓝牙";
                        b.CustomName = resolveCustomName(b.DeviceId, b.CustomName, b.OriginalName);
                        b.Category = resolveCategory(b.DeviceId, b.Category);
                        MergeScannedConfig(tempConfigs, b, false);
                    }
                }
                catch { }

                // Safely update UI atomically
                try
                {
                    if (this.IsDisposed) return;
                    this.BeginInvoke((Action)(() => {
                        if (this.IsDisposed) return;
                        isScanning = false;
                        beamControl.Stop();
                        btnScan.Enabled = true;
                        btnScan.Text = "🔄 重新扫描";

                        lstDevices.BeginUpdate();
                        try
                        {
                            lstDevices.Items.Clear();
                            scannedList.Clear();
                            scannedList.AddRange(tempConfigs);
                            for (int i = 0; i < scannedList.Count; i++)
                            {
                                string label = (!string.IsNullOrEmpty(scannedList[i].CustomName) && !string.Equals(scannedList[i].CustomName, scannedList[i].OriginalName, StringComparison.OrdinalIgnoreCase))
                                    ? scannedList[i].CustomName + " (" + scannedList[i].OriginalName + ")"
                                    : (!string.IsNullOrEmpty(scannedList[i].CustomName) ? scannedList[i].CustomName : scannedList[i].OriginalName);
                                lstDevices.Items.Add(label);
                            }
                        }
                        finally
                        {
                            lstDevices.EndUpdate();
                        }

                        if (lstDevices.Items.Count > 0)
                        {
                            lstDevices.SelectedIndex = 0;
                        }
                        else
                        {
                            lblTestStatus.ForeColor = Color.FromArgb(255, 183, 77);
                            lblTestStatus.Text = "● 未发现新的在线外设，请检查外设电源与配对状态。";
                        }
                    }));
                }
                catch { }
                }
            });
        }

        private void OnDeviceSelected()
        {
            int idx = lstDevices.SelectedIndex;
            if (idx >= 0 && idx < scannedList.Count)
            {
                var item = scannedList[idx];
                bool isHidden = DeviceManager.IsDeviceHidden(item.DeviceId) || 
                                (!string.IsNullOrEmpty(item.HardwareFingerprint) && DeviceManager.IsDeviceHidden(item.HardwareFingerprint));
                bool already = false;
                if (!isHidden)
                {
                    var vList = DeviceManager.GetDeviceIdVariants(item.DeviceId);
                    if (!string.IsNullOrEmpty(item.HardwareFingerprint))
                    {
                        vList.AddRange(DeviceManager.GetDeviceIdVariants(item.HardwareFingerprint));
                    }
                    for (int vi = 0; vi < vList.Count; vi++)
                    {
                        if (existingIds.Contains(vList[vi]))
                        {
                            already = true;
                            break;
                        }
                    }
                }

                txtCustomName.Text = !string.IsNullOrEmpty(item.CustomName) ? item.CustomName : item.OriginalName;
                if (item.Category == DeviceCategory.Mouse) cmbCategory.SelectedIndex = 0;
                else if (item.Category == DeviceCategory.Keyboard) cmbCategory.SelectedIndex = 1;
                else cmbCategory.SelectedIndex = 6;

                if (already)
                {
                    lblTestStatus.ForeColor = Color.FromArgb(0, 230, 118);
                    lblTestStatus.Text = "● 该设备已由驱动原生支持并实时监控中（即插即用，无需手动添加）。\n若需个性化展示，可在此修改自定义别名或设备分类。";
                    btnSave.Text = "💾 保存个性化设置";
                    btnSave.NormalColor = Color.FromArgb(0, 180, 90);
                    btnSave.HoverColor = Color.FromArgb(0, 210, 110);
                    btnSave.Enabled = true;
                }
                else if (isHidden)
                {
                    lblTestStatus.ForeColor = Color.FromArgb(255, 195, 100);
                    lblTestStatus.Text = "● 该设备此前已被从监控列表中移除（处于隐藏黑名单）。\n点击下方按钮可解除隐藏并恢复实时监控。";
                    btnSave.Text = "➕ 恢复监控";
                    btnSave.NormalColor = Color.FromArgb(0, 200, 83);
                    btnSave.HoverColor = Color.FromArgb(0, 230, 118);
                    btnSave.Enabled = true;
                }
                else
                {
                    lblTestStatus.ForeColor = Color.FromArgb(0, 230, 118);
                    string battStr = item.CachedBattery > 0 ? string.Format("实时电量: {0}%", item.CachedBattery) : "供电: USB/免驱";
                    lblTestStatus.Text = string.Format("● 新设备在线就绪！{0}\n连接通道: {1} | 标识: {2}", 
                        battStr, item.Transport ?? "2.4G/USB", item.HardwareFingerprint ?? item.DeviceId);
                    btnSave.Text = "➕ 加入监控";
                    btnSave.NormalColor = Color.FromArgb(0, 200, 83);
                    btnSave.HoverColor = Color.FromArgb(0, 230, 118);
                    btnSave.Enabled = true;
                }
            }
            else
            {
                btnSave.Enabled = false;
            }
        }

        private void SaveSelectedDevice()
        {
            int idx = lstDevices.SelectedIndex;
            if (idx >= 0 && idx < scannedList.Count)
            {
                var item = scannedList[idx];
                string name = txtCustomName.Text.Trim();
                if (string.IsNullOrEmpty(name)) name = !string.IsNullOrEmpty(item.CustomName) ? item.CustomName : item.OriginalName;
                item.CustomName = name;

                switch (cmbCategory.SelectedIndex)
                {
                    case 0: item.Category = DeviceCategory.Mouse; break;
                    case 1: item.Category = DeviceCategory.Keyboard; break;
                    case 2: case 3: case 4: case 5: item.Category = DeviceCategory.Generic; break;                    default: item.Category = DeviceCategory.Generic; break;
                }

                // Ensure canonical ID for Razer devices
                if (item.DeviceId.StartsWith("Razer:1532:", StringComparison.OrdinalIgnoreCase))
                {
                    item.DeviceId = RazerDeviceHelper.NormalizeRazerDeviceId(item.DeviceId);
                }

                DeviceManager.SaveCustomDevice(item);
                DeviceManager.UnhideDevice(item.DeviceId);
                if (!string.IsNullOrEmpty(item.HardwareFingerprint)) DeviceManager.UnhideDevice(item.HardwareFingerprint);
                if (item.DeviceId.StartsWith("Razer:1532:", StringComparison.OrdinalIgnoreCase))
                {
                    string norm = RazerDeviceHelper.NormalizeRazerDeviceId(item.DeviceId);
                    DeviceManager.UnhideDevice(norm);
                }

                // Also append to priority list if not in it
                var prio = DeviceManager.GetPriorityList();
                if (!prio.Contains(item.DeviceId))
                {
                    prio.Add(item.DeviceId);
                    DeviceManager.SavePriorityList(prio);
                }

                this.AddedDeviceId = item.DeviceId;
                this.DialogResult = DialogResult.OK;
                this.Close();
            }
        }

        public static bool TryExtractVidPid(string identifier, out int vid, out int pid)
        {
            vid = 0;
            pid = 0;
            if (string.IsNullOrEmpty(identifier)) return false;
            string s = identifier.ToLowerInvariant();

            int vidIdx = s.IndexOf("vid_");
            int pidIdx = s.IndexOf("pid_");
            if (vidIdx >= 0 && pidIdx >= 0)
            {
                try
                {
                    string vidStr = s.Substring(vidIdx + 4, 4);
                    string pidStr = s.Substring(pidIdx + 4, 4);
                    vid = Convert.ToInt32(vidStr, 16);
                    pid = Convert.ToInt32(pidStr, 16);
                    return true;
                }
                catch { }
            }

            string[] parts = s.Split(':');
            for (int i = 0; i < parts.Length - 1; i++)
            {
                if (parts[i].Length == 4 && parts[i + 1].Length == 4)
                {
                    try
                    {
                        vid = Convert.ToInt32(parts[i], 16);
                        pid = Convert.ToInt32(parts[i + 1], 16);
                        return true;
                    }
                    catch { }
                }
            }

            return false;
        }

        private static string LookupVendorBrand(int vid, string prodStr, string mfgStr)
        {
            switch (vid)
            {
                case 0x1532: return "雷蛇 (Razer)";
                case 0x046D: return "罗技 (Logitech)";
                case 0x3837: return "迈从 (MCHOSE)";
                case 0x5253: return "迈从 (MCHOSE)";
                case 0x3419: return "VGN / VXE / ATK (倍思 / 拓步 OEM)";
                case 0x373B: return "ATK / VXE (Beken / Compx 方案)";
                case 0x37D7: return "飞智 (Flydigi)";
                case 0x320F: return "蓝图 (LAMZU)";
                case 0x361D: return "狼蛛 (AULA)";
                case 0x0C45: return "松翰 / 黑爵 (AJAZZ)";
                case 0x258A: return "赛诺伟思 / 达摩鲨 (Darmoshark) / 多彩 (Delux)";
                case 0x24AE: return "雷柏 (Rapoo)";
                case 0x25A7:
                {
                    string ironcatCombined = ((prodStr ?? "") + " " + (mfgStr ?? "")).ToLowerInvariant();
                    if (ironcatCombined.Contains("ironcat")) return "因科特 (Ironcat)";
                    return "Attack Shark / 康普讯公版 (Compx OEM)";
                }
                case 0x3554:
                    if (!string.IsNullOrEmpty(prodStr) || !string.IsNullOrEmpty(mfgStr))
                    {
                        string combined = ((prodStr ?? "") + " " + (mfgStr ?? "")).ToLowerInvariant();
                        if (combined.Contains("vgn") || combined.Contains("dragonfly") || combined.Contains("f1") || combined.Contains("f2") || combined.Contains("atk") || combined.Contains("vxe"))
                            return "VGN / VXE / ATK (康普讯 Compx 方案)";
                        if (combined.Contains("vk") || combined.Contains("valkyrie") || combined.Contains("m5") || combined.Contains("m7"))
                            return "瓦尔基里 (Valkyrie / 康普讯 Compx 方案)";
                        if (combined.Contains("zaopin"))
                            return "造品 (Zaopin / 康普讯 Compx 方案)";
                        if (combined.Contains("scyrox"))
                            return "Scyrox (康普讯 Compx 方案)";
                        if (combined.Contains("incott"))
                            return "英菲克 (Incott / 康普讯 Compx 方案)";
                        if (combined.Contains("darmoshark"))
                            return "达摩鲨 (Darmoshark / 康普讯 Compx 方案)";
                        if (combined.Contains("waizowl"))
                            return "枭鲨 (Waizowl / 康普讯 Compx 方案)";
                        if (combined.Contains("wlmouse"))
                            return "盈石 (WLMOUSE / 康普讯 Compx 方案)";
                    }
                    return "康普讯公版方案 (Compx OEM - 广泛代工国产 2.4G/8K 电竞外设)";
                case 0x2D99: return "漫步者 (Edifier)";
                case 0x054C: return "索尼 (Sony)";
                case 0x1038: return "赛睿 (SteelSeries)";
                case 0x1B1C: return "美商海盗船 (Corsair)";
                case 0x0B05: return "华硕 ROG (ASUS ROG)";
                case 0x045E: return "微软 (Microsoft / Xbox)";
                case 0x03EB: return "怒喵 (Angry Miao)";
                case 0x0951: return "极度未知 (HyperX)";
                case 0x03F0: return "惠普 (HP / HyperX)";
                case 0x17EF: return "联想拯救者 (Lenovo Legion)";
                case 0x2E8A: return "NuPhy (矩阵科技)";
                case 0x3434: return "Keychron (渴创)";
                default: return "未登记厂商 (通用公版芯片方案)";
            }
        }

        private static string ProbeDeviceDetails(CustomDeviceConfig item, out int vid, out int pid, out string romProd, out string romMfg)
        {
            vid = 0;
            pid = 0;
            romProd = "未知";
            romMfg = "未知";
            if (item == null) return "  * （未选中任何特定设备）";

            string idToProbe = !string.IsNullOrEmpty(item.HardwareFingerprint) ? item.HardwareFingerprint : item.DeviceId;
            TryExtractVidPid(idToProbe, out vid, out pid);
            if (vid == 0 && pid == 0)
            {
                TryExtractVidPid(item.DeviceId, out vid, out pid);
            }

            if (vid == 0 && pid == 0)
            {
                return "  * （无法从设备标识中提取有效 VID:PID）";
            }

            StringBuilder sb = new StringBuilder();
            try
            {
                List<HidDeviceDescriptor> descriptors = HidTransport.Enumerate(vid, pid);
                if (descriptors != null && descriptors.Count > 0)
                {
                    for (int i = 0; i < descriptors.Count; i++)
                    {
                        var d = descriptors[i];
                        if (!string.IsNullOrEmpty(d.ProductString) && romProd == "未知") romProd = d.ProductString;
                        if (!string.IsNullOrEmpty(d.ManufacturerString) && romMfg == "未知") romMfg = d.ManufacturerString;

                        string note = (d.UsagePage >= 0xFF00) ? " [推荐私有控制通道]" : "";
                        sb.Append(string.Format("  * 端点 {0}: UsagePage=0x{1:X4}, Usage=0x{2:X4}, InLen={3}, OutLen={4}, FeatureLen={5}{6}\r\n",
                            i + 1, d.UsagePage, d.Usage, d.InputReportLength, d.OutputReportLength, d.FeatureReportLength, note));
                    }
                }
                else
                {
                    sb.Append("  * （未探测到活跃的 HID 端点描述符，可能当前处于休眠或仅作为免驱外设枚举）\r\n");
                }
            }
            catch (Exception ex)
            {
                sb.Append(string.Format("  * 探测发生异常: {0}\r\n", ex.Message));
            }

            return sb.ToString().TrimEnd();
        }

        private static string GetDeviceTracesForVidPid(int vid, int pid)
        {
            if (vid == 0 && pid == 0)
            {
                return "    - （无有效 VID:PID，暂无匹配的驱动探测轨迹）";
            }

            List<string> allTraces = HardwareDiagnosticService.GetRecentDriverTraces();
            if (allTraces == null || allTraces.Count == 0)
            {
                return "    - （当前会话暂无与该 VID:PID 匹配的驱动探测轨迹）";
            }

            string vpKey = string.Format("{0:X4}:{1:X4}", vid, pid);
            string vpBracket = "[" + vpKey + "]";
            List<string> matched = new List<string>();
            for (int i = 0; i < allTraces.Count; i++)
            {
                string line = allTraces[i];
                if (string.IsNullOrEmpty(line)) continue;
                string upper = line.ToUpperInvariant();
                if (upper.Contains(vpBracket) || upper.Contains(vpKey))
                {
                    if (!matched.Contains(line))
                    {
                        matched.Add(line);
                    }
                }
            }

            if (matched.Count == 0)
            {
                return "    - （当前会话暂无与 " + vpKey + " 匹配的驱动探测轨迹）";
            }

            int start = matched.Count > 12 ? matched.Count - 12 : 0;
            StringBuilder traceSb = new StringBuilder();
            for (int i = start; i < matched.Count; i++)
            {
                traceSb.AppendLine("    - " + matched[i]);
            }
            return traceSb.ToString().TrimEnd('\r', '\n');
        }


    }
}

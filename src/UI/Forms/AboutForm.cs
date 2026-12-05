// ============================================================================
// 模块名称: AboutForm.cs
// 所属区域: UI/Forms (二级窗体层)
// 核心职责:
//   3.0 离线版「关于」页：产品名、版本号、编译日期、能力边界说明、本地更新日志只读滚动区，
//   以及「清除缓存」「恢复出厂」两个维护入口、扫描遥测日志写盘开关（默认关闭）。无作者署名、无收款入口、无在线更新、
//   无彩蛋剧场与任何全屏动效（旧版 2796 行动效系统全部移除）。
// 依赖关系: DpiAwareForm, RoundedCard, ModernButton, ModernDarkScrollPanel,
//           ReleaseNotesService, CacheResetManager, ResetConfirmDialog, AppResetManager
//
// ⚠️ AI 维护准则 (AI MAINTENANCE DIRECTIVE - DO NOT REMOVE) ⚠️:
// 1. [离线铁律]: 本窗体严禁出现检查更新 / 下载 / 收款入口 / 作者署名入口。
// 2. [C# 5 兼容铁律]: 严禁使用 C# 6+ 语法。
// 3. [编码格式锁定]: 本文件必须严格保存为【UTF-8 with BOM】编码。
// ============================================================================

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace RazerBatteryTray
{
    public class AboutForm : DpiAwareForm
    {
        private const int BaseWidth = 600;
        private const int BaseHeight = 668;

        private Label lblProduct;
        private Label lblTagline;
        private Label lblVersion;
        private Label lblFooter;
        private RoundedCard cardScope;
        private RoundedCard cardChangelog;
        private Label lblScopeTitle;
        private Label lblChangelogTitle;
        private Label[] scopeLines;
        private ModernDarkScrollPanel scrollChangelog;
        private ModernButton btnClearCache;
        private ModernButton btnReset;
        private ModernButton btnClose;
        private CheckBox chkScanTrace;

        private float childDialogScale = 0f;

        /// <summary>子弹窗缩放（由主窗体注入），只影响其内部弹窗，不影响本窗体排版。</summary>
        public float ChildDialogScale
        {
            get { return childDialogScale; }
            set
            {
                if (Math.Abs(childDialogScale - value) > 0.001f)
                {
                    childDialogScale = value;
                }
            }
        }

        public AboutForm() : this(1.0f)
        {
        }

        public AboutForm(float scale) : base(scale)
        {
            InitializeAboutUI();
        }

        private float UiScale
        {
            get
            {
                float s = dpiScale;
                if (s <= 0.1f) s = 1.0f;
                return s;
            }
        }

        private int S(int value)
        {
            return Scale(value);
        }

        private void InitializeAboutUI()
        {
            this.SuspendLayout();
            this.Text = "关于 FerrisPulse · 灵脉";
            this.FormBorderStyle = FormBorderStyle.None;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.ShowInTaskbar = false;
            this.BackColor = Color.FromArgb(18, 19, 23);
            this.ForeColor = Color.White;
            this.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            this.DoubleBuffered = true;
            this.KeyPreview = true;
            this.ClientSize = new Size(S(BaseWidth), S(BaseHeight));

            AttachModernChrome("关于 FerrisPulse · 灵脉", null, 0, false, true);

            lblProduct = CreateLabel("FerrisPulse · 灵脉", 20F, FontStyle.Bold, Color.FromArgb(238, 243, 252));
            lblTagline = CreateLabel("多品牌键鼠电量管家 · 离线单文件版", 9F, FontStyle.Regular, Color.FromArgb(150, 160, 178));
            lblVersion = CreateLabel(BuildVersionLine(), 8.8F, FontStyle.Regular, Color.FromArgb(0, 200, 120));

            cardScope = CreateCard();
            lblScopeTitle = CreateLabel("3.0 能力边界", 10F, FontStyle.Bold, Color.FromArgb(232, 238, 248));
            cardScope.Controls.Add(lblScopeTitle);

            string[] scopeText = new string[]
            {
                "· 只支持鼠标与键盘（含 2.4G / 有线 / 蓝牙键鼠）",
                "· 零联网：不检查更新、不下载、不上报任何数据",
                "· 零扩展包：不加载磁盘上的外部脚本或声明包",
                "· 离线构建：改版本号 → build.bat → 手动分发 exe"
            };
            scopeLines = new Label[scopeText.Length];
            for (int i = 0; i < scopeText.Length; i++)
            {
                scopeLines[i] = CreateLabel(scopeText[i], 8.6F, FontStyle.Regular, Color.FromArgb(200, 210, 226));
                cardScope.Controls.Add(scopeLines[i]);
            }

            cardChangelog = CreateCard();
            lblChangelogTitle = CreateLabel("本地更新日志 · CHANGELOG.md", 10F, FontStyle.Bold, Color.FromArgb(232, 238, 248));
            cardChangelog.Controls.Add(lblChangelogTitle);

            scrollChangelog = new ModernDarkScrollPanel();
            scrollChangelog.BackColor = Color.FromArgb(25, 27, 34);
            cardChangelog.Controls.Add(scrollChangelog);
            LoadChangelog();

            btnClearCache = CreateButton("清除缓存 (重新识别外设)", Color.FromArgb(22, 52, 40), Color.FromArgb(0, 215, 110), Color.FromArgb(0, 235, 125));
            btnClearCache.Click += delegate { OpenCacheClearDialog(); };

            btnReset = CreateButton("恢复出厂设置", Color.FromArgb(46, 34, 24), Color.FromArgb(255, 152, 0), Color.FromArgb(255, 176, 64));
            btnReset.Click += delegate { OpenResetDialog(); };

            btnClose = CreateButton("关闭", Color.FromArgb(34, 38, 48), Color.FromArgb(56, 62, 78), Color.FromArgb(195, 202, 218));
            btnClose.Click += delegate { this.DialogResult = DialogResult.OK; this.Close(); };

            chkScanTrace = new CheckBox();
            chkScanTrace.Text = "写入扫描遥测日志 scan_trace.log（排障用，默认关闭）";
            chkScanTrace.Font = new Font("Microsoft YaHei UI", 8.8F, FontStyle.Regular);
            chkScanTrace.ForeColor = Color.FromArgb(200, 210, 226);
            chkScanTrace.BackColor = Color.Transparent;
            chkScanTrace.FlatStyle = FlatStyle.Flat;
            chkScanTrace.UseMnemonic = false;
            chkScanTrace.AutoSize = false;
            // 先落初始态再挂事件，避免构造期触发一次多余的写盘
            chkScanTrace.Checked = ScanTelemetry.Enabled;
            chkScanTrace.CheckedChanged += delegate { ApplyScanTraceToggle(); };

            lblFooter = CreateLabel("离线单文件工具 · 升级请手动替换 exe", 8.2F, FontStyle.Regular, Color.FromArgb(120, 128, 145));

            this.Controls.Add(lblProduct);
            this.Controls.Add(lblTagline);
            this.Controls.Add(lblVersion);
            this.Controls.Add(cardScope);
            this.Controls.Add(cardChangelog);
            this.Controls.Add(btnClearCache);
            this.Controls.Add(btnReset);
            this.Controls.Add(btnClose);
            this.Controls.Add(chkScanTrace);
            this.Controls.Add(lblFooter);

            ApplyAboutLayout();
            this.ResumeLayout(false);
        }

        private void LoadChangelog()
        {
            List<string> lines = null;
            try
            {
                lines = ReleaseNotesService.BuildDisplayLines(ReleaseNotesService.LoadLocalReleaseNotes());
            }
            catch
            {
                lines = null;
            }
            if (lines == null || lines.Count == 0)
            {
                lines = new List<string>();
                lines.Add(ReleaseNotesService.FormatVersionBanner("本地日志缺失", "请把 CHANGELOG.md 放在 exe 同目录", "只读"));
                lines.Add("本页只读取同目录 CHANGELOG.md，不联网获取任何历史版本。");
            }
            try
            {
                scrollChangelog.SetChangelog(lines, UiScale);
            }
            catch { }
        }

        private Label CreateLabel(string text, float size, FontStyle style, Color color)
        {
            Label lbl = new Label();
            lbl.Text = text;
            lbl.Font = new Font("Microsoft YaHei UI", size, style);
            lbl.ForeColor = color;
            lbl.BackColor = Color.Transparent;
            lbl.AutoSize = false;
            lbl.UseMnemonic = false;
            return lbl;
        }

        private RoundedCard CreateCard()
        {
            RoundedCard card = new RoundedCard();
            card.CardColor = Color.FromArgb(25, 27, 34);
            card.BorderColor = Color.FromArgb(44, 48, 62);
            card.CornerRadius = 10;
            return card;
        }

        private ModernButton CreateButton(string text, Color normal, Color border, Color textColor)
        {
            ModernButton btn = new ModernButton();
            btn.Text = text;
            btn.Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular);
            btn.NormalColor = normal;
            btn.HoverColor = Blend(normal, 18);
            btn.PressedColor = Blend(normal, -10);
            btn.BorderColor = border;
            btn.ForeColor = textColor;
            btn.TextColor = textColor;
            btn.Cursor = Cursors.Hand;
            return btn;
        }

        private static Color Blend(Color c, int delta)
        {
            int r = Math.Max(0, Math.Min(255, c.R + delta));
            int g = Math.Max(0, Math.Min(255, c.G + delta));
            int b = Math.Max(0, Math.Min(255, c.B + delta));
            return Color.FromArgb(c.A, r, g, b);
        }

        private void ApplyAboutLayout()
        {
            if (lblProduct == null) return;

            int pad = S(32);
            int contentW = S(BaseWidth) - pad * 2;
            int y = S(52);

            lblProduct.SetBounds(pad, y, contentW, S(34));
            y += S(38);
            lblTagline.SetBounds(pad + S(2), y, contentW, S(22));
            y += S(22);
            lblVersion.SetBounds(pad + S(2), y, contentW, S(20));
            y += S(30);

            int cardH = S(150);
            cardScope.SetBounds(pad, y, contentW, cardH);
            lblScopeTitle.SetBounds(S(18), S(12), contentW - S(36), S(22));
            int lineY = S(40);
            for (int i = 0; i < scopeLines.Length; i++)
            {
                scopeLines[i].SetBounds(S(18), lineY, contentW - S(36), S(22));
                lineY += S(25);
            }

            y += cardH + S(16);
            int changelogH = S(220);
            cardChangelog.SetBounds(pad, y, contentW, changelogH);
            lblChangelogTitle.SetBounds(S(18), S(12), contentW - S(36), S(22));
            scrollChangelog.SetBounds(S(12), S(40), contentW - S(24), changelogH - S(52));
            try
            {
                scrollChangelog.UpdateDpiScale(UiScale);
            }
            catch { }

            y += changelogH + S(12);
            chkScanTrace.SetBounds(pad + S(2), y, contentW, S(24));
            y += S(24) + S(8);

            int btnH = S(38);
            int btnW = S(168);
            btnClearCache.SetBounds(pad, y, btnW, btnH);
            btnReset.SetBounds(pad + btnW + S(16), y, btnW, btnH);
            btnClose.SetBounds(pad + contentW - S(150), y, S(150), btnH);

            y += btnH + S(8);
            lblFooter.SetBounds(pad + S(2), y, contentW, S(20));
        }

        protected override void OnApplyDpiScale(float scale)
        {
            base.OnApplyDpiScale(scale);
            if (lblProduct != null)
            {
                this.ClientSize = new Size(S(BaseWidth), S(BaseHeight));
                ApplyAboutLayout();
            }
        }

        /// <summary>
        /// 扫描遥测日志开关：先改运行时静态开关（下一次扫描立即生效），再落注册表。
        /// </summary>
        private void ApplyScanTraceToggle()
        {
            bool on = chkScanTrace != null && chkScanTrace.Checked;
            try { ScanTelemetry.Enabled = on; }
            catch { }
            try { ConfigManager.SetScanTraceEnabled(on); }
            catch { }
        }

        private float ResolveChildDialogScale()
        {
            float rec = 1.0f;
            try
            {
                float s = dpiScale;
                if (s > 0.1f && rec > 0.01f) return s;
            }
            catch { }
            return 1.0f;
        }

        private void OpenCacheClearDialog()
        {
            using (CacheClearConfirmDialog dlg = new CacheClearConfirmDialog(ResolveChildDialogScale()))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK || !dlg.Confirmed)
                {
                    return;
                }

                CacheResetReport report = CacheResetManager.Execute();
                if (!report.Success)
                {
                    MessageBox.Show(
                        this,
                        "以下项目未能清理（其余已处理）：\n\n" + report.BuildSummary() + "\n\n程序将重启，可稍后重试或手动删除。",
                        "清除缓存未完全成功 - FerrisPulse · 灵脉",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }

                AppResetManager.RestartApplicationAndExit();
            }
        }

        private void OpenResetDialog()
        {
            using (ResetConfirmDialog dlg = new ResetConfirmDialog(ResolveChildDialogScale()))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK || dlg.SelectedMode == ResetActionMode.None)
                {
                    return;
                }

                bool removeShortcuts = (dlg.SelectedMode == ResetActionMode.CleanAndExit);
                string errMsg;
                AppResetManager.PerformFullReset(removeShortcuts, out errMsg);

                if (dlg.SelectedMode == ResetActionMode.ResetAndRestart)
                {
                    AppResetManager.RestartApplicationAndExit();
                }
                else if (dlg.SelectedMode == ResetActionMode.CleanAndExit)
                {
                    MessageBox.Show(
                        this,
                        "已彻底清空所有历史版本的注册表配置、开机启动项、设备缓存与快捷方式。\n\n点击“确定”后程序将立即退出，您现在可以直接删除软件文件或重新开始。",
                        "清理完成 - FerrisPulse · 灵脉",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);

                    try
                    {
                        Program.ReleaseSingleInstanceMutex();
                    }
                    catch { }

                    Environment.Exit(0);
                }
            }
        }

        private static string BuildVersionLine()
        {
            string ver = "v0.0.0";
            try
            {
                Version v = Assembly.GetExecutingAssembly().GetName().Version;
                if (v != null) ver = "v" + v.Major + "." + v.Minor + "." + v.Build;
            }
            catch { }

            string buildDate = "未知";
            try
            {
                string loc = Assembly.GetExecutingAssembly().Location;
                if (!string.IsNullOrEmpty(loc) && File.Exists(loc))
                {
                    buildDate = File.GetLastWriteTime(loc).ToString("yyyy-MM-dd");
                }
            }
            catch { }

            return "版本 " + ver + "     编译日期 " + buildDate + "     许可 见 LICENSE";
        }
    }
}

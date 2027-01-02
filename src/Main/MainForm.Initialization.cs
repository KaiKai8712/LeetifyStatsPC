using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace LeetifyStatsPC
{
    internal class FlatMenuColorTable : ProfessionalColorTable
    {
        private readonly Color bg, border, hover;
        public FlatMenuColorTable(Color bg, Color border, Color hover)
        {
            this.bg = bg; this.border = border; this.hover = hover;
        }
        public override Color ToolStripDropDownBackground { get { return bg; } }
        public override Color MenuBorder { get { return border; } }
        public override Color MenuItemBorder { get { return hover; } }
        public override Color MenuItemSelected { get { return hover; } }
        public override Color ImageMarginGradientBegin { get { return bg; } }
        public override Color ImageMarginGradientMiddle { get { return bg; } }
        public override Color ImageMarginGradientEnd { get { return bg; } }
        public override Color SeparatorDark { get { return border; } }
        public override Color SeparatorLight { get { return bg; } }
    }

    internal class FlatMenuRenderer : ToolStripProfessionalRenderer
    {
        public FlatMenuRenderer(Color bg, Color border, Color hover) : base(new FlatMenuColorTable(bg, border, hover)) { }
    }

    public partial class MainForm
    {


        private void StartWakeUpListener()
        {
            if (wakeUpEvent == null) return;
            wakeListenerActive = true;
            Thread t = new Thread(delegate()
            {
                try
                {
                    while (wakeListenerActive && wakeUpEvent != null)
                    {
                        if (wakeUpEvent.WaitOne(500))
                        {
                            if (wakeListenerActive) RestoreFromTray();
                        }
                    }
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void SetupTrayIcon()
        {
            try
            {
                trayMenu = new ContextMenuStrip();
                trayOpenItem = new ToolStripMenuItem();
                trayOpenItem.Click += delegate { RestoreFromTray(); };
                traySyncItem = new ToolStripMenuItem();
                traySyncItem.Click += async delegate
                {
                    if (!string.IsNullOrEmpty(currentSteam64)) await SyncUserAsync(true);
                };
                trayExitItem = new ToolStripMenuItem();
                trayExitItem.Click += delegate
                {
                    allowRealExit = true;
                    Application.Exit();
                };
                trayMenu.Items.Add(trayOpenItem);
                trayMenu.Items.Add(traySyncItem);
                trayMenu.Items.Add(new ToolStripSeparator());
                trayMenu.Items.Add(trayExitItem);

                trayIcon = new NotifyIcon();
                trayIcon.Text = "Leetify Stats PC";
                trayIcon.ContextMenuStrip = trayMenu;
                try
                {
                    string icoPath = Path.Combine(appDir, "app.ico");
                    if (File.Exists(icoPath)) trayIcon.Icon = new Icon(icoPath);
                    else if (this.Icon != null) trayIcon.Icon = this.Icon;
                    else trayIcon.Icon = SystemIcons.Application;
                }
                catch { trayIcon.Icon = SystemIcons.Application; }
                trayIcon.DoubleClick += delegate { RestoreFromTray(); };
                trayIcon.BalloonTipClicked += delegate { RestoreFromTray(); };
                trayIcon.Visible = true;
                UpdateTrayLanguage();
            }
            catch { }
        }

        private void UpdateTrayLanguage()
        {
            bool en = currentLang == "en";
            if (trayOpenItem != null) trayOpenItem.Text = en ? "Open Leetify Stats PC" : "開啟主視窗";
            if (traySyncItem != null) traySyncItem.Text = en ? "Sync Latest Matches" : "立即同步最新對局";
            if (trayExitItem != null) trayExitItem.Text = en ? "Quit App" : "完全退出程式";
        }

        private void RestoreFromTray()
        {
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(RestoreFromTray));
                return;
            }
            try
            {
                this.Show();
                if (this.WindowState == FormWindowState.Minimized)
                    this.WindowState = FormWindowState.Normal;
                this.Activate();
            }
            catch { }
        }

        private void ShowTrayBalloon(string title, string body)
        {
            if (trayIcon == null) return;
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(delegate { ShowTrayBalloon(title, body); }));
                return;
            }
            try
            {
                trayIcon.BalloonTipTitle = string.IsNullOrEmpty(title) ? "Leetify Stats PC" : title;
                trayIcon.BalloonTipText = body ?? "";
                trayIcon.BalloonTipIcon = ToolTipIcon.Info;
                trayIcon.ShowBalloonTip(5500);
            }
            catch { }
        }

        private void MainForm_Resize(object sender, EventArgs e)
        {
            if (this.WindowState == FormWindowState.Minimized && minimizeToTray && trayIcon != null)
            {
                this.Hide();
                if (!trayHintShown)
                {
                    trayHintShown = true;
                    bool en = currentLang == "en";
                    ShowTrayBalloon("Leetify Stats PC", en
                        ? "Minimized to system tray — auto-sync & CS2 live GSI stay active in the background."
                        : "已縮小至右下角系統匣，背景自動同步與 CS2 即時監測將持續運作。");
                }
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyWindowTheme("dark", "#0b1120");
        }

        private void ApplyWindowTheme(string theme, string glassBgHex)
        {
            bool isLight = (theme == "light");
            Color captionCol;
            if (theme == "black") captionCol = Color.Black;
            else if (isLight) captionCol = Color.FromArgb(248, 249, 253);
            else if (theme == "glass" || theme == "glow-glass")
            {
                captionCol = Color.FromArgb(11, 17, 32);
                try
                {
                    if (!string.IsNullOrEmpty(glassBgHex))
                    {
                        string h = glassBgHex.Trim().TrimStart('#');
                        if (h.Length == 6)
                        {
                            int r = Convert.ToInt32(h.Substring(0, 2), 16);
                            int g = Convert.ToInt32(h.Substring(2, 2), 16);
                            int b = Convert.ToInt32(h.Substring(4, 2), 16);
                            captionCol = Color.FromArgb(r, g, b);
                        }
                    }
                }
                catch { }
            }
            else captionCol = Color.FromArgb(19, 23, 34);

            this.BackColor = captionCol;
            if (topBar != null) topBar.BackColor = captionCol;
            if (bottomBar != null) bottomBar.BackColor = captionCol;
            if (lblStatus != null) lblStatus.ForeColor = isLight ? Color.FromArgb(71, 85, 105) : Color.FromArgb(148, 163, 184);
            if (lblWebUrl != null) lblWebUrl.ForeColor = isLight ? Color.FromArgb(71, 85, 105) : Color.FromArgb(148, 163, 184);
            Color idleNavBg = isLight ? Color.FromArgb(228, 232, 240) : Color.FromArgb(36, 42, 56);
            Color idleNavFg = isLight ? Color.FromArgb(30, 41, 59) : Color.FromArgb(215, 222, 236);
            if (btnManualSync != null) { btnManualSync.BackColor = idleNavBg; btnManualSync.ForeColor = idleNavFg; }
            if (btnSyncMenu != null) { btnSyncMenu.BackColor = idleNavBg; btnSyncMenu.ForeColor = idleNavFg; }
            if (syncDropMenu != null)
            {
                Color mBg = isLight ? Color.White : Color.FromArgb(24, 28, 38);
                Color mFg = isLight ? Color.FromArgb(15, 23, 42) : Color.FromArgb(226, 232, 240);
                Color mBd = isLight ? Color.FromArgb(203, 213, 225) : Color.FromArgb(52, 58, 72);
                Color mHov = isLight ? Color.FromArgb(241, 245, 249) : Color.FromArgb(40, 47, 64);
                syncDropMenu.Renderer = new FlatMenuRenderer(mBg, mBd, mHov);
                syncDropMenu.BackColor = mBg;
                syncDropMenu.ForeColor = mFg;
                foreach (ToolStripItem it in syncDropMenu.Items)
                {
                    it.BackColor = mBg;
                    it.ForeColor = mFg;
                }
            }
            if (btnBack != null) { btnBack.BackColor = idleNavBg; btnBack.ForeColor = idleNavFg; }
            if (btnForward != null) { btnForward.BackColor = idleNavBg; btnForward.ForeColor = idleNavFg; }
            if (btnReloadWeb != null) { btnReloadWeb.BackColor = idleNavBg; btnReloadWeb.ForeColor = idleNavFg; }
            if (btnOpenMatches != null) { btnOpenMatches.BackColor = idleNavBg; btnOpenMatches.ForeColor = idleNavFg; }
            if (btnSwitchAccount != null) { btnSwitchAccount.BackColor = idleNavBg; btnSwitchAccount.ForeColor = idleNavFg; }
            Color activeNavBg = ParseHexColorOrDefault(userAccentHex, Color.FromArgb(41, 98, 255));
            Color activeNavFg = ((activeNavBg.R * 299 + activeNavBg.G * 587 + activeNavBg.B * 114) / 1000) > 160 ? Color.FromArgb(15, 23, 42) : Color.White;
            if (btnViewSplit != null) { btnViewSplit.BackColor = currentSplitMode == 0 ? activeNavBg : idleNavBg; btnViewSplit.ForeColor = currentSplitMode == 0 ? activeNavFg : idleNavFg; }
            if (btnViewTop != null) { btnViewTop.BackColor = currentSplitMode == 1 ? activeNavBg : idleNavBg; btnViewTop.ForeColor = currentSplitMode == 1 ? activeNavFg : idleNavFg; }
            if (btnViewBottom != null) { btnViewBottom.BackColor = currentSplitMode == 2 ? activeNavBg : idleNavBg; btnViewBottom.ForeColor = currentSplitMode == 2 ? activeNavFg : idleNavFg; }

            try
            {
                if (this.IsHandleCreated)
                {
                    int darkFlag = isLight ? 0 : 1;
                    DwmSetWindowAttribute(this.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkFlag, sizeof(int));
                    DwmSetWindowAttribute(this.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref darkFlag, sizeof(int));
                    int colorRef = captionCol.R | (captionCol.G << 8) | (captionCol.B << 16);
                    DwmSetWindowAttribute(this.Handle, DWMWA_CAPTION_COLOR, ref colorRef, sizeof(int));
                    int textRef = isLight ? (19 | (23 << 8) | (34 << 16)) : 0x00FFFFFF;
                    DwmSetWindowAttribute(this.Handle, DWMWA_TEXT_COLOR, ref textRef, sizeof(int));
                }
            }
            catch { }
        }

        private void BuildUI()
        {
            this.Text = string.IsNullOrEmpty(APP_DISPLAY_TAG)
                ? "Leetify Stats PC — CS2 Match & Official A/U Analyzer"
                : "Leetify Stats PC (" + APP_DISPLAY_TAG + ") — CS2 Match & Official A/U Analyzer";
            this.Size = new Size(1460, 940);
            this.MinimumSize = new Size(980, 680);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Color.Black;
            this.ForeColor = Color.White;

            string icoPath = Path.Combine(appDir, "app.ico");
            if (File.Exists(icoPath))
            {
                try { this.Icon = new Icon(icoPath); } catch { }
            }
            else
            {
                try { this.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            }

            topBar = new Panel();
            topBar.Dock = DockStyle.Top;
            topBar.Height = 40;
            topBar.BackColor = Color.FromArgb(19, 23, 34);
            topBar.Padding = new Padding(8, 6, 8, 6);
            topBar.Visible = false;

            navTip = new ToolTip();

            picAvatar = new PictureBox();
            picAvatar.Size = new Size(24, 24);
            picAvatar.SizeMode = PictureBoxSizeMode.Zoom;
            picAvatar.BackColor = Color.FromArgb(30, 34, 45);
            picAvatar.Margin = new Padding(0, 1, 6, 0);
            picAvatar.Visible = false;
            picAvatar.Cursor = Cursors.Hand;
            picAvatar.Click += delegate { EnterLoginMode(); };
            try
            {
                System.Drawing.Drawing2D.GraphicsPath gp = new System.Drawing.Drawing2D.GraphicsPath();
                gp.AddEllipse(0, 0, 23, 23);
                picAvatar.Region = new Region(gp);
            }
            catch { }

            btnLogin = MakeNavButton("登入 Leetify", Color.FromArgb(41, 98, 255), Color.White, 98);
            btnLogin.Click += delegate { EnterLoginMode(); };

            btnSwitchAccount = MakeNavButton("切換帳號", Color.FromArgb(30, 34, 45), Color.FromArgb(209, 212, 220), 74);
            btnSwitchAccount.Visible = false;
            btnSwitchAccount.Click += async delegate { await SwitchAccountAsync(); };

            btnManualSync = MakeNavButton("↻ 同步", Color.FromArgb(30, 34, 45), Color.FromArgb(220, 226, 238), 74);
            btnManualSync.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnManualSync.Margin = new Padding(4, 0, 1, 0);
            btnManualSync.Click += async delegate { await SyncUserAsync(true); };
            navTip.SetToolTip(btnManualSync, "手動同步 / Sync (Ctrl+R)");

            syncDropMenu = new ContextMenuStrip();
            syncDropMenu.ShowImageMargin = false;
            syncDropMenu.ShowCheckMargin = false;
            syncDropMenu.Padding = new Padding(0, 4, 0, 4);
            syncDropMenu.Renderer = new FlatMenuRenderer(Color.FromArgb(24, 28, 38), Color.FromArgb(52, 58, 72), Color.FromArgb(40, 47, 64));
            syncDropMenu.Closed += delegate { syncDropMenuClosedUtc = DateTime.UtcNow; };
            syncMenuFetchAU = new ToolStripMenuItem("補抓官方 A/U");
            syncMenuFetchAU.Click += async delegate { await ForceScrapeMissingMatchProfilesAsync(); };
            syncMenuSwitchAcct = new ToolStripMenuItem("切換帳號");
            syncMenuSwitchAcct.Click += async delegate { await SwitchAccountAsync(); };
            syncMenuOpenSync = new ToolStripMenuItem("同步與 GSI 設定");
            syncMenuOpenSync.Click += delegate
            {
                SetSplitMode(1);
                PostToDash(new Dictionary<string, object> { { "type", "openSettingsTab" }, { "tab", "sync" } });
            };
            syncDropMenu.Items.Add(syncMenuFetchAU);
            syncDropMenu.Items.Add(syncMenuSwitchAcct);
            syncDropMenu.Items.Add(new ToolStripSeparator());
            syncDropMenu.Items.Add(syncMenuOpenSync);

            btnSyncMenu = MakeNavButton("▾", Color.FromArgb(30, 34, 45), Color.FromArgb(220, 226, 238), 26);
            btnSyncMenu.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnSyncMenu.Margin = new Padding(0, 0, 0, 0);
            btnSyncMenu.Click += delegate
            {
                if (syncDropMenu == null) return;
                if (syncDropMenu.Visible || (DateTime.UtcNow - syncDropMenuClosedUtc).TotalMilliseconds < 250)
                {
                    syncDropMenu.Close();
                    return;
                }
                syncDropMenu.Show(btnSyncMenu, new Point(btnSyncMenu.Width, btnSyncMenu.Height + 2), ToolStripDropDownDirection.BelowLeft);
            };
            navTip.SetToolTip(btnSyncMenu, "更多同步操作 / More sync actions");

            // Kept instantiated for backward compatibility with existing UpdateFetchAUButtonColor / references
            btnScrapeAU = MakeNavButton("補抓官方 A/U", Color.FromArgb(236, 72, 153), Color.White, 96);
            btnScrapeAU.Click += async delegate { await ForceScrapeMissingMatchProfilesAsync(); };

            btnViewTop = MakeNavButton("數據", Color.FromArgb(41, 98, 255), Color.White, 68);
            btnViewTop.Margin = new Padding(0, 0, 2, 0);
            btnViewTop.Click += delegate { SetSplitMode(1); };
            navTip.SetToolTip(btnViewTop, "數據模式 / Data Mode (Alt+1)");

            btnViewSplit = MakeNavButton("分割", Color.FromArgb(34, 40, 56), Color.FromArgb(200, 212, 230), 68);
            btnViewSplit.Margin = new Padding(0, 0, 2, 0);
            btnViewSplit.Click += delegate { SetSplitMode(0); };
            navTip.SetToolTip(btnViewSplit, "分割 50/50 / Split View (Alt+2)");

            btnViewBottom = MakeNavButton("網頁", Color.FromArgb(34, 40, 56), Color.FromArgb(200, 212, 230), 68);
            btnViewBottom.Margin = new Padding(0, 0, 0, 0);
            btnViewBottom.Click += delegate { SetSplitMode(2); };
            navTip.SetToolTip(btnViewBottom, "網頁模式 / Web Mode (Alt+3)");

            lblStatus = new Label();
            lblStatus.AutoSize = false;
            lblStatus.Width = 148;
            lblStatus.Height = 20;
            lblStatus.Margin = new Padding(0, 4, 4, 0);
            lblStatus.UseMnemonic = false;
            lblStatus.AutoEllipsis = true;
            lblStatus.TextAlign = ContentAlignment.MiddleRight;
            lblStatus.ForeColor = Color.FromArgb(148, 163, 184);
            lblStatus.Font = new Font("Segoe UI", 8.2f);
            lblStatus.Padding = new Padding(0, 0, 6, 0);
            lblStatus.Cursor = Cursors.Hand;
            lblStatus.Text = "準備初始化...";
            lblStatus.Click += delegate
            {
                if (syncDropMenu == null) return;
                if (syncDropMenu.Visible || (DateTime.UtcNow - syncDropMenuClosedUtc).TotalMilliseconds < 250)
                {
                    syncDropMenu.Close();
                    return;
                }
                syncDropMenu.Show(lblStatus, new Point(lblStatus.Width, lblStatus.Height + 2), ToolStripDropDownDirection.BelowLeft);
            };

            TableLayoutPanel topGrid = new TableLayoutPanel();
            topGrid.Dock = DockStyle.Fill;
            topGrid.ColumnCount = 3;
            topGrid.RowCount = 1;
            topGrid.Margin = new Padding(0);
            topGrid.Padding = new Padding(0);
            topGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            topGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            topGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            topGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            FlowLayoutPanel leftFlow = new FlowLayoutPanel();
            leftFlow.AutoSize = true;
            leftFlow.WrapContents = false;
            leftFlow.Anchor = AnchorStyles.Left;
            leftFlow.FlowDirection = FlowDirection.LeftToRight;
            leftFlow.Margin = new Padding(0);
            leftFlow.Controls.Add(picAvatar);
            leftFlow.Controls.Add(btnLogin);

            FlowLayoutPanel centerFlow = new FlowLayoutPanel();
            centerFlow.AutoSize = true;
            centerFlow.WrapContents = false;
            centerFlow.Anchor = AnchorStyles.None;
            centerFlow.FlowDirection = FlowDirection.LeftToRight;
            centerFlow.Margin = new Padding(0);
            centerFlow.Controls.Add(btnViewTop);
            centerFlow.Controls.Add(btnViewSplit);
            centerFlow.Controls.Add(btnViewBottom);

            FlowLayoutPanel rightFlow = new FlowLayoutPanel();
            rightFlow.AutoSize = true;
            rightFlow.WrapContents = false;
            rightFlow.Anchor = AnchorStyles.Right;
            rightFlow.FlowDirection = FlowDirection.LeftToRight;
            rightFlow.Margin = new Padding(0);
            rightFlow.Controls.Add(lblStatus);
            rightFlow.Controls.Add(btnManualSync);
            rightFlow.Controls.Add(btnSyncMenu);

            topGrid.Controls.Add(leftFlow, 0, 0);
            topGrid.Controls.Add(centerFlow, 1, 0);
            topGrid.Controls.Add(rightFlow, 2, 0);
            topBar.Controls.Add(topGrid);

            this.KeyPreview = true;
            this.KeyDown += async delegate(object s, KeyEventArgs e)
            {
                if (e.Alt && !e.Control && !e.Shift)
                {
                    if (e.KeyCode == Keys.D1) { e.SuppressKeyPress = true; SetSplitMode(1); }
                    else if (e.KeyCode == Keys.D2) { e.SuppressKeyPress = true; SetSplitMode(0); }
                    else if (e.KeyCode == Keys.D3) { e.SuppressKeyPress = true; SetSplitMode(2); }
                }
                else if (e.Control && !e.Alt && !e.Shift && e.KeyCode == Keys.R)
                {
                    if (!isSyncing && !string.IsNullOrEmpty(currentSteam64))
                    {
                        e.SuppressKeyPress = true;
                        await SyncUserAsync(true);
                    }
                }
            };
            UpdateFetchAUButtonColor(userAccentHex);
            ApplyToolbarLanguage();

            split = new SplitContainer();
            split.Dock = DockStyle.Fill;
            split.Orientation = Orientation.Vertical;
            split.SplitterWidth = 4;
            split.BackColor = Color.FromArgb(42, 46, 57);
            split.Panel1MinSize = 0;
            split.Panel2MinSize = 0;

            webDash = new WebView2();
            webDash.Dock = DockStyle.Fill;
            webDash.DefaultBackgroundColor = Color.Black;
            split.Panel1.Controls.Add(webDash);

            bottomBar = new Panel();
            bottomBar.Dock = DockStyle.Top;
            bottomBar.Height = 36;
            bottomBar.BackColor = Color.FromArgb(19, 23, 34);
            bottomBar.Padding = new Padding(8, 4, 8, 4);

            btnBack = MakeNavButton("◀", Color.FromArgb(34, 38, 52), Color.White, 34);
            btnBack.Click += delegate
            {
                if (leetifyReady && webLeetify.CoreWebView2 != null && webLeetify.CoreWebView2.CanGoBack)
                    webLeetify.CoreWebView2.GoBack();
            };

            btnForward = MakeNavButton("▶", Color.FromArgb(34, 38, 52), Color.White, 34);
            btnForward.Click += delegate
            {
                if (leetifyReady && webLeetify.CoreWebView2 != null && webLeetify.CoreWebView2.CanGoForward)
                    webLeetify.CoreWebView2.GoForward();
            };

            btnReloadWeb = MakeNavButton("↻", Color.FromArgb(42, 48, 66), Color.White, 34);
            btnReloadWeb.Font = new Font("Segoe UI Symbol", 10.5f, FontStyle.Bold);
            navTip.SetToolTip(btnReloadWeb, "重整網頁 / Reload");
            btnReloadWeb.Click += delegate
            {
                if (leetifyReady && webLeetify.CoreWebView2 != null)
                    webLeetify.CoreWebView2.Reload();
            };

            btnOpenMatches = MakeNavButton("對局列表", Color.FromArgb(34, 38, 52), Color.FromArgb(215, 225, 240), 72);
            btnOpenMatches.Click += delegate
            {
                if (leetifyReady && webLeetify.CoreWebView2 != null)
                    webLeetify.CoreWebView2.Navigate(LEETIFY_MATCHES_URL);
            };

            lblWebUrl = new Label();
            lblWebUrl.Dock = DockStyle.Fill;
            lblWebUrl.TextAlign = ContentAlignment.MiddleLeft;
            lblWebUrl.ForeColor = Color.FromArgb(145, 155, 180);
            lblWebUrl.Font = new Font("Segoe UI", 8.5f);
            lblWebUrl.Padding = new Padding(8, 0, 0, 0);
            lblWebUrl.Text = LEETIFY_APP_URL;

            FlowLayoutPanel webFlow = new FlowLayoutPanel();
            webFlow.Dock = DockStyle.Left;
            webFlow.AutoSize = true;
            webFlow.WrapContents = false;
            webFlow.Controls.Add(btnBack);
            webFlow.Controls.Add(btnForward);
            webFlow.Controls.Add(btnReloadWeb);
            webFlow.Controls.Add(btnOpenMatches);

            bottomBar.Controls.Add(lblWebUrl);
            bottomBar.Controls.Add(webFlow);

            webLeetify = new WebView2();
            webLeetify.Dock = DockStyle.Fill;

            split.Panel2.Controls.Add(webLeetify);
            split.Panel2.Controls.Add(bottomBar);

            webScraper = new WebView2();
            webScraper.Size = new Size(1, 1);
            webScraper.Location = new Point(-2000, -2000);
            webScraper.TabStop = false;
            this.Controls.Add(webScraper);

            this.Controls.Add(split);
            this.Controls.Add(topBar);

            loginPollTimer = new System.Windows.Forms.Timer();
            loginPollTimer.Interval = 3000;
            loginPollTimer.Tick += async delegate { await PollLoginStateAsync(); };
        }

        private Button MakeNavButton(string text, Color bg, Color fg, int width)
        {
            RoundedNavButton b = new RoundedNavButton();
            b.Text = text;
            b.Width = width;
            b.Height = 28;
            b.CornerRadius = 8;
            b.BackColor = bg;
            b.ForeColor = fg;
            b.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            b.Cursor = Cursors.Hand;
            b.Margin = new Padding(0, 0, 6, 0);
            return b;
        }

        private static Color ParseHexColorOrDefault(string hex, Color fallback)
        {
            try
            {
                if (!string.IsNullOrEmpty(hex))
                {
                    string h = hex.Trim().TrimStart('#');
                    if (h.Length == 6)
                    {
                        return Color.FromArgb(
                            Convert.ToInt32(h.Substring(0, 2), 16),
                            Convert.ToInt32(h.Substring(2, 2), 16),
                            Convert.ToInt32(h.Substring(4, 2), 16));
                    }
                }
            }
            catch { }
            return fallback;
        }

        private void FinishSplashAndShowMainUI()
        {
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(FinishSplashAndShowMainUI));
                return;
            }
            if (splashFinished) return;
            splashFinished = true;
            if (splashFallbackTimer != null) { splashFallbackTimer.Stop(); }
            this.BackColor = Color.FromArgb(19, 23, 34);
            topBar.Visible = true;
            if (!isLoggingInMode)
            {
                SetSplitMode(1);
            }
        }

        private void ExtendSplashFallbackTimer(int durationMs)
        {
            if (splashFinished || splashFallbackTimer == null) return;
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action<int>(ExtendSplashFallbackTimer), durationMs);
                return;
            }
            int safeMs = Math.Max(9000, Math.Min(durationMs, 180000));
            splashFallbackTimer.Stop();
            splashFallbackTimer.Interval = safeMs;
            splashFallbackTimer.Start();
        }

        private async void MainForm_Load(object sender, EventArgs e)
        {
            string initPrefsRaw = "";
            string initSplashMode = "bw";
            int initSplashDur = 3000;
            try
            {
                if (File.Exists(prefsPath))
                {
                    initPrefsRaw = File.ReadAllText(prefsPath, Encoding.UTF8);
                    Dictionary<string, object> pObj = jss.DeserializeObject(initPrefsRaw) as Dictionary<string, object>;
                    if (pObj != null && pObj.ContainsKey("splash"))
                    {
                        Dictionary<string, object> spObj = pObj["splash"] as Dictionary<string, object>;
                        if (spObj != null)
                        {
                            string sm = GetStr(spObj, "mode");
                            if (!string.IsNullOrEmpty(sm)) initSplashMode = sm.ToLowerInvariant();
                            initSplashDur = GetInt(spObj, "duration", 3000);
                        }
                    }
                }
            }
            catch { }

            if (initSplashMode == "off")
            {
                splashFinished = true;
                topBar.Visible = true;
            }
            else
            {
                topBar.Visible = false;
                splashFallbackTimer = new System.Windows.Forms.Timer();
                splashFallbackTimer.Interval = (initSplashMode == "mp4" && initSplashDur == 0) ? 30000 : 9000;
                splashFallbackTimer.Tick += delegate { FinishSplashAndShowMainUI(); };
                splashFallbackTimer.Start();
            }
            SetSplitMode(1);

            autoSyncTimer = new System.Windows.Forms.Timer();
            autoSyncTimer.Interval = autoSyncMinutes * 60 * 1000;
            autoSyncTimer.Tick += async delegate { await AutoSyncTickAsync(); };
            autoSyncTimer.Start();

            idleWatchTimer = new System.Windows.Forms.Timer();
            idleWatchTimer.Interval = 30000;
            idleWatchTimer.Tick += delegate { IdleWatchTick(); };
            idleWatchTimer.Start();

            SetStatus("初始化 WebView2 共用登入環境...");
            try
            {
                try
                {
                    string rtVer = CoreWebView2Environment.GetAvailableBrowserVersionString();
                    if (string.IsNullOrEmpty(rtVer)) throw new InvalidOperationException("WebView2 Runtime not found");
                }
                catch (Exception rtEx)
                {
                    LogError("WebView2RuntimeCheck", rtEx);
                    MessageBox.Show("尚未安裝 Microsoft Edge WebView2 Runtime，請至 Microsoft 官方網站下載安裝後重啟程式。\n\nhttps://developer.microsoft.com/microsoft-edge/webview2/", "LeetifyStatsPC", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                Directory.CreateDirectory(webDataDir);
                Directory.CreateDirectory(mediaDir);
                sharedEnv = await CoreWebView2Environment.CreateAsync(null, webDataDir);

                await webDash.EnsureCoreWebView2Async(sharedEnv);
                await webLeetify.EnsureCoreWebView2Async(sharedEnv);
                await webScraper.EnsureCoreWebView2Async(sharedEnv);

                SetupDashWebView();
                SetupLeetifyWebView();
                SetupScraperWebView();

                if (!string.IsNullOrWhiteSpace(initPrefsRaw))
                {
                    try
                    {
                        string jsSafe = jss.Serialize(initPrefsRaw);
                        await webDash.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync("window.__INITIAL_PREFS_JSON__ = " + jsSafe + ";");
                    }
                    catch { }
                }

                string dashPath = Path.Combine(ResolveWebRootDir(), "dashboard.html");
                if (File.Exists(dashPath))
                {
                    webDash.CoreWebView2.Navigate("https://app.local/dashboard.html");
                }

                webLeetify.CoreWebView2.Navigate(LEETIFY_APP_URL);
                loginPollTimer.Start();
                StartGsiListener();
                var _mInit = InitMediaAsync();

                if (!BETA_DEV_DISABLE_AUTO_UPDATE)
                {
                    var _ = Task.Run(async delegate
                    {
                        await Task.Delay(3500);
                        SafeFireAndForget(delegate { return CheckForUpdatesAsync(true); }, "StartupUpdateCheck");
                    });
                }

                if (!string.IsNullOrEmpty(currentSteam64))
                {
                    UpdateLoginButtonText();
                    // H1: Instant startup render from local cache before awaiting network sync
                    try
                    {
                        List<object> bootMatches = FindLocalSharedMatchesForPlayer(currentSteam64)
                            .OrderByDescending(x => ParseMatchSortTime(x as Dictionary<string, object>))
                            .Take(100)
                            .ToList();
                        if (bootMatches.Count > 0)
                        {
                            currentMatches = bootMatches;
                            currentMatchIndex = 0;
                            lastTopFingerprint = GetMatchId(bootMatches[0] as Dictionary<string, object>);
                            lastNotifiedTopMatchId = lastTopFingerprint;
                            PushDataToDash();
                        }
                    }
                    catch (Exception bx) { LogError("StartupCacheHydrate", bx); }
                    await SyncUserAsync(false, false);
                }
                else
                {
                    SetStatus("請點擊左上角「登入 Leetify」直接於 App 內登入並自動同步");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("WebView2 初始化失敗：" + ex.Message, "LeetifyStatsPC", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            try
            {
                if (!allowRealExit && minimizeToTray && e.CloseReason == CloseReason.UserClosing && trayIcon != null)
                {
                    e.Cancel = true;
                    this.Hide();
                    SaveSession();
                    SaveDiskCaches();
                    if (!trayHintShown)
                    {
                        trayHintShown = true;
                        bool en = currentLang == "en";
                        ShowTrayBalloon("Leetify Stats PC", en
                            ? "Still running in system tray. Right-click the tray icon to Quit."
                            : "程式已隱藏至右下角系統匣。右鍵點擊圖示可完全退出。");
                    }
                    return;
                }

                if (loginPollTimer != null) loginPollTimer.Stop();
                if (autoSyncTimer != null) autoSyncTimer.Stop();
                if (idleWatchTimer != null) idleWatchTimer.Stop();
                if (scrapeCts != null) scrapeCts.Cancel();
                if (matchDomCts != null) matchDomCts.Cancel();
                if (autoSweepCts != null) autoSweepCts.Cancel();
                if (gsiPostMatchCts != null) gsiPostMatchCts.Cancel();
                wakeListenerActive = false;
                StopGsiListener();
                if (trayIcon != null)
                {
                    trayIcon.Visible = false;
                    trayIcon.Dispose();
                    trayIcon = null;
                }
                SaveSession();
                SaveDiskCaches();
            }
            catch { }
        }
    }
}

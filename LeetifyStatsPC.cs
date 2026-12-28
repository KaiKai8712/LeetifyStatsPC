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

namespace LeetifyStatsPC
{
    public class MainForm : Form
    {
        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_CAPTION_COLOR = 35;
        private const int DWMWA_TEXT_COLOR = 36;

        private const string APP_VERSION = "V5";
        private const string GITHUB_REPO_URL = "https://github.com/KaiKai8712/LeetifyStatsPC";
        private const string PUBLIC_API = "https://api-public.cs-prod.leetify.com";
        private static readonly HashSet<string> LegacyDefaultKeySha256 = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private const string LEETIFY_APP_URL = "https://leetify.com/app";
        private const string LEETIFY_MATCHES_URL = "https://leetify.com/app/matches/list";
        private const string LEETIFY_PROFILE_BASE = "https://leetify.com/app/profile/";
        private const string LEETIFY_MATCH_BASE = "https://leetify.com/app/match-details/";

        // Rate-limit & cache settings: rely on DOM .inner/.stats + match table first to minimize profile API calls
        private const long PROFILE_CACHE_TTL_SEC = 24 * 3600;       // 24h for valid profiles
        private const long PRIVATE_PROFILE_TTL_SEC = 6 * 3600;      // 6h negative cache
        private const int API_MIN_GAP_MS = 650;                     // >= 650ms between public API calls
        private const int SCRAPE_GAP_MS = 2600;                     // >= 2.6s between manual profile scrapes

        private readonly string appDir;
        private readonly string sessionPath;
        private readonly string prefsPath;
        private readonly string profileCachePath;
        private readonly string matchCachePath;
        private readonly string matchHistoryAUCachePath;
        private readonly string errorLogPath;
        private readonly object logLock = new object();
        private readonly string webDataDir;
        private readonly string mediaDir;

        private readonly HttpClient http;
        private readonly JavaScriptSerializer jss;
        private readonly SemaphoreSlim apiGate = new SemaphoreSlim(1, 1);
        private DateTime lastApiCallUtc = DateTime.MinValue;
        private DateTime rateLimitUntilUtc = DateTime.MinValue;

        private SplitContainer split;
        private Panel topBar;
        private Panel bottomBar;
        private WebView2 webDash;
        private WebView2 webLeetify;
        private WebView2 webScraper;
        private CoreWebView2Environment sharedEnv;

        private PictureBox picAvatar;
        private string avatarLoadedUrl = "";
        private ToolTip navTip;
        private Button btnLogin;
        private Button btnSwitchAccount;
        private Button btnManualSync;
        private Button btnScrapeAU;
        private Button btnViewSplit;
        private Button btnViewTop;
        private Button btnViewBottom;
        private Label lblStatus;

        private Button btnBack;
        private Button btnForward;
        private Button btnReloadWeb;
        private Button btnOpenMatches;
        private Label lblWebUrl;

        private System.Windows.Forms.Timer loginPollTimer;
        private System.Windows.Forms.Timer splashFallbackTimer;
        private System.Windows.Forms.Timer autoSyncTimer;
        private bool autoSyncEnabled = true;
        private int autoSyncMinutes = 3;
        private string userAccentHex = "#2962ff";
        private bool autoUpdateEnabled = false;
        private string lastUpdateSha = "";
        private bool isCheckingUpdate = false;
        private bool isApplyingUpdate = false;
        private string pendingRemoteSha = "";
        private string pendingBuildId = "";
        private bool pendingIsHotfix = false;
        private string pendingDownloadUrl = "";
        private string pendingExpectedDashSha = "";
        private string pendingExpectedExeSha = "";
        private bool pendingHasUpdate = false;

        // Single-instance guard so re-opening app wakes existing window instead of spawning duplicate tray icons
        private static Mutex singleInstanceMutex = null;
        private static EventWaitHandle wakeUpEvent = null;
        private volatile bool wakeListenerActive = false;

        // System Tray & Notifications (F9)
        private NotifyIcon trayIcon;
        private ContextMenuStrip trayMenu;
        private ToolStripMenuItem trayOpenItem;
        private ToolStripMenuItem traySyncItem;
        private ToolStripMenuItem trayExitItem;
        private bool minimizeToTray = false;
        private bool matchNotifyEnabled = true;
        private bool allowRealExit = false;
        private bool trayHintShown = false;
        private string lastNotifiedTopMatchId = "";

        // External Multi-Source Auto-Sync (Self & Saved Friends only, v2 schema)
        private const int EXT_SCHEMA_VERSION = 2;
        private bool isAutoSyncingExternal = false;
        private Dictionary<string, DateTime> extSyncLastAttemptUtc = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        // CS2 Official Game State Integration (F12)
        private const int GSI_PORT = 47321;
        private TcpListener gsiListener;
        private CancellationTokenSource gsiCts;
        private bool gsiRunning = false;
        private string lastGsiMapPhase = "";
        private DateTime lastGsiPushUtc = DateTime.MinValue;
        private string lastGsiSig = "";
        private bool gsiPostMatchSyncScheduled = false;
        private int gsiCurRoundNum = -1;
        private int gsiRoundStartDeaths = 0;
        private int gsiRoundStartAssists = 0;
        private string gsiLastRoundPhase = "";
        private string gsiLastMapName = "";
        private Dictionary<string, object> gsiLastCompletedRound = null;
        private int currentSplitMode = 1;
        private bool splashFinished = false;
        private bool dashReady = false;
        private bool leetifyReady = false;
        private bool scraperReady = false;
        private bool isLoggingInMode = false;
        private bool isSyncing = false;

        private string currentSteam64 = "";
        private string currentUserName = "";
        private string currentApiKey = "";
        private string currentLang = "zh";
        private string capturedBearerToken = "";
        private bool lastPublicApiUnauthorized = false;
        private bool retriedSyncAfterToken = false;
        private readonly HashSet<string> steamAvatarAttempted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private List<object> currentMatches = new List<object>();
        private List<object> friendMatches = new List<object>();
        private string viewingFriendSid = "";
        private string viewingFriendName = "";
        private bool friendMatchesSharedOnly = false;
        private int currentMatchIndex = 0;

        // Isolated full-screen Player Inspector state (A2): never overwrites My Account state
        private string inspectorSid = "";
        private string inspectorName = "";
        private List<object> inspectorMatches = new List<object>();
        private int inspectorMatchIndex = 0;
        private bool inspectorSharedOnly = false;
        private Dictionary<string, Dictionary<string, object>> inspectorMatchAU = new Dictionary<string, Dictionary<string, object>>();
        private bool activeScraperIsInspector = false;

        private class PlayerMatchesResult
        {
            public List<object> Matches = new List<object>();
            public bool SharedLocalOnly = false;
        }

        private static readonly Regex UuidRegex = new Regex(@"^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$", RegexOptions.Compiled);

        private static bool IsValidUuid(string s)
        {
            return !string.IsNullOrEmpty(s) && UuidRegex.IsMatch(s.Trim());
        }

        private static string GetMatchId(Dictionary<string, object> m)
        {
            if (m == null) return "";
            string id = GetStr(m, "id");
            if (string.IsNullOrEmpty(id)) id = GetStr(m, "match_id");
            if (string.IsNullOrEmpty(id)) id = GetStr(m, "gameId");
            return id ?? "";
        }

        private static object[] GetMatchStatsArray(Dictionary<string, object> m)
        {
            if (m == null) return null;
            return GetArray(m, "stats") ?? GetArray(m, "player_stats") ?? GetArray(m, "playerStats");
        }

        private static bool IsFullMatchRoster(Dictionary<string, object> m)
        {
            object[] stats = GetMatchStatsArray(m);
            if (stats == null || stats.Length < 2) return false;
            HashSet<int> teams = new HashSet<int>();
            for (int i = 0; i < stats.Length; i++)
            {
                Dictionary<string, object> p = stats[i] as Dictionary<string, object>;
                if (p == null) continue;
                int t = GetInt(p, "initial_team_number", -1);
                if (t < 0) t = GetInt(p, "team_number", -1);
                if (t < 0) t = GetInt(p, "initialTeamNumber", -1);
                if (t < 0) t = GetInt(p, "teamNumber", -1);
                if (t >= 0) teams.Add(t);
            }
            return teams.Count >= 2 || stats.Length >= 6;
        }

        // Maps lowercase player name -> steam64_id for current match (so .inner DOM blocks without href still match!)
        private Dictionary<string, string> currentMatchNameToSid = new Dictionary<string, string>();
        private Dictionary<string, Dictionary<string, object>> profileCache = new Dictionary<string, Dictionary<string, object>>();
        private Dictionary<string, Dictionary<string, object>> matchCache = new Dictionary<string, Dictionary<string, object>>();
        private Dictionary<string, Dictionary<string, object>> matchOfficialAU = new Dictionary<string, Dictionary<string, object>>();
        private Dictionary<string, Dictionary<string, object>> matchHistoryAU = new Dictionary<string, Dictionary<string, object>>();
        private string lastStatusRaw = "";
        private bool isScrapingMatchListAU = false;

        private readonly object cacheLock = new object();
        private CancellationTokenSource scrapeCts = null;
        private CancellationTokenSource matchDomCts = null;
        private CancellationTokenSource autoSweepCts = null;
        private string currentMatchId = "";
        private string lastAutoSweptMatchId = "";
        private TaskCompletionSource<Dictionary<string, object>> activeScrapeApiTcs = null;
        private string activeScrapeSid = "";

        public MainForm()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)3072;
            appDir = AppDomain.CurrentDomain.BaseDirectory;
            try
            {
                string oldExe = Path.Combine(appDir, "LeetifyStatsPC.exe.old");
                if (File.Exists(oldExe)) File.Delete(oldExe);
            }
            catch { }
            sessionPath = Path.Combine(appDir, "session.json");
            prefsPath = Path.Combine(appDir, "prefs.json");
            profileCachePath = Path.Combine(appDir, "cache_profiles_v2.json");
            matchCachePath = Path.Combine(appDir, "cache_matches_v2.json");
            matchHistoryAUCachePath = Path.Combine(appDir, "cache_match_au_v1.json");
            errorLogPath = Path.Combine(appDir, "leetify_error.log");
            webDataDir = Path.Combine(appDir, "WebView2Data");
            mediaDir = Path.Combine(appDir, "media");

            EnsureDefaultPrefsFile();

            http = new HttpClient();
            http.Timeout = TimeSpan.FromSeconds(18);
            http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "LeetifyStatsPC/4.0");
            jss = new JavaScriptSerializer();
            jss.MaxJsonLength = 64 * 1024 * 1024;

            LoadSession();
            LoadDiskCaches();
            BuildUI();
            SetupTrayIcon();
            StartWakeUpListener();

            this.Load += MainForm_Load;
            this.Resize += MainForm_Resize;
            this.FormClosing += MainForm_FormClosing;
            Application.ApplicationExit += delegate
            {
                try
                {
                    wakeListenerActive = false;
                    if (trayIcon != null) { trayIcon.Visible = false; trayIcon.Dispose(); trayIcon = null; }
                }
                catch { }
            };
        }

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
            this.Text = "Leetify Stats PC — CS2 Match & Official A/U Analyzer";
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

            btnManualSync = MakeNavButton("↻", Color.FromArgb(30, 34, 45), Color.FromArgb(220, 226, 238), 32);
            btnManualSync.Font = new Font("Segoe UI Symbol", 10.5f, FontStyle.Bold);
            btnManualSync.Click += async delegate { await SyncUserAsync(true); };
            navTip.SetToolTip(btnManualSync, "手動重整 / Refresh");

            btnScrapeAU = MakeNavButton("補抓官方 A/U", Color.FromArgb(236, 72, 153), Color.White, 96);
            btnScrapeAU.Click += async delegate { await ForceScrapeMissingMatchProfilesAsync(); };

            btnViewSplit = MakeNavButton("◫", Color.FromArgb(34, 40, 56), Color.FromArgb(200, 212, 230), 34);
            btnViewSplit.Font = new Font("Segoe UI Symbol", 10f, FontStyle.Bold);
            btnViewSplit.Click += delegate { SetSplitMode(0); };
            navTip.SetToolTip(btnViewSplit, "左右 50/50 / Split 50/50");

            btnViewTop = MakeNavButton("數據模式", Color.FromArgb(6, 182, 212), Color.FromArgb(10, 14, 24), 74);
            btnViewTop.Click += delegate { SetSplitMode(1); };

            btnViewBottom = MakeNavButton("網頁模式", Color.FromArgb(34, 40, 56), Color.FromArgb(200, 212, 230), 74);
            btnViewBottom.Click += delegate { SetSplitMode(2); };

            lblStatus = new Label();
            lblStatus.AutoSize = false;
            lblStatus.Dock = DockStyle.Fill;
            lblStatus.TextAlign = ContentAlignment.MiddleRight;
            lblStatus.ForeColor = Color.FromArgb(120, 123, 134);
            lblStatus.Font = new Font("Segoe UI", 8.5f);
            lblStatus.Padding = new Padding(0, 0, 8, 0);
            lblStatus.Text = "準備初始化...";

            FlowLayoutPanel leftFlow = new FlowLayoutPanel();
            leftFlow.Dock = DockStyle.Left;
            leftFlow.AutoSize = true;
            leftFlow.WrapContents = false;
            leftFlow.FlowDirection = FlowDirection.LeftToRight;
            leftFlow.Controls.Add(btnLogin);
            leftFlow.Controls.Add(btnManualSync);
            leftFlow.Controls.Add(btnScrapeAU);

            FlowLayoutPanel rightFlow = new FlowLayoutPanel();
            rightFlow.Dock = DockStyle.Right;
            rightFlow.AutoSize = true;
            rightFlow.WrapContents = false;
            rightFlow.FlowDirection = FlowDirection.LeftToRight;
            rightFlow.Controls.Add(btnViewSplit);
            rightFlow.Controls.Add(btnViewTop);
            rightFlow.Controls.Add(btnViewBottom);

            topBar.Controls.Add(lblStatus);
            topBar.Controls.Add(leftFlow);
            topBar.Controls.Add(rightFlow);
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
            loginPollTimer.Interval = 1800;
            loginPollTimer.Tick += async delegate { await PollLoginStateAsync(); };
        }

        private class RoundedNavButton : Button
        {
            public int CornerRadius = 8;
            private bool isHovered = false;
            public RoundedNavButton()
            {
                this.FlatStyle = FlatStyle.Flat;
                this.FlatAppearance.BorderSize = 0;
                this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            }
            protected override void OnMouseEnter(EventArgs e) { isHovered = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { isHovered = false; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); UpdateClip(); }
            private void UpdateClip()
            {
                try
                {
                    if (this.Width < 4 || this.Height < 4) return;
                    using (System.Drawing.Drawing2D.GraphicsPath p = MakeRoundRect(new RectangleF(0, 0, this.Width, this.Height), CornerRadius))
                    {
                        Region old = this.Region;
                        this.Region = new Region(p);
                        if (old != null) old.Dispose();
                    }
                }
                catch { }
            }
            private static System.Drawing.Drawing2D.GraphicsPath MakeRoundRect(RectangleF r, float rad)
            {
                System.Drawing.Drawing2D.GraphicsPath p = new System.Drawing.Drawing2D.GraphicsPath();
                float d = Math.Min(rad * 2f, Math.Min(r.Width, r.Height));
                if (d < 1f) d = 1f;
                p.AddArc(r.X, r.Y, d, d, 180, 90);
                p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                p.CloseFigure();
                return p;
            }
            protected override void OnPaint(PaintEventArgs pe)
            {
                Graphics g = pe.Graphics;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                Color parentBg = this.Parent != null ? this.Parent.BackColor : Color.FromArgb(19, 23, 34);
                using (SolidBrush pbr = new SolidBrush(parentBg)) { g.FillRectangle(pbr, this.ClientRectangle); }
                Color fill = this.BackColor;
                if (isHovered && this.Enabled)
                {
                    int delta = (fill.R + fill.G + fill.B) > 380 ? -16 : 18;
                    fill = Color.FromArgb(fill.A, Math.Max(0, Math.Min(255, fill.R + delta)), Math.Max(0, Math.Min(255, fill.G + delta)), Math.Max(0, Math.Min(255, fill.B + delta)));
                }
                RectangleF rect = new RectangleF(0.5f, 0.5f, this.Width - 1.5f, this.Height - 1.5f);
                using (System.Drawing.Drawing2D.GraphicsPath path = MakeRoundRect(rect, CornerRadius))
                {
                    using (SolidBrush br = new SolidBrush(fill)) { g.FillPath(br, path); }
                    int brA = (fill.R + fill.G + fill.B) > 380 ? 36 : 44;
                    Color bc = (fill.R + fill.G + fill.B) > 380 ? Color.FromArgb(brA, 0, 0, 0) : Color.FromArgb(brA, 255, 255, 255);
                    using (Pen pen = new Pen(bc, 1f)) { g.DrawPath(pen, path); }
                }
                TextRenderer.DrawText(g, this.Text, this.Font, new Rectangle(0, 0, this.Width, this.Height), this.ForeColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            }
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

        private void SetSplitMode(int mode)
        {
            int prevMode = currentSplitMode;
            currentSplitMode = mode;
            if (split.Width >= 200)
            {
                if (mode == 0)
                {
                    split.Panel1Collapsed = false;
                    split.Panel2Collapsed = false;
                    split.SplitterDistance = Math.Max(360, split.Width / 2);
                }
                else if (mode == 1)
                {
                    split.Panel1Collapsed = false;
                    split.Panel2Collapsed = true;
                }
                else
                {
                    split.Panel1Collapsed = true;
                    split.Panel2Collapsed = false;
                }
            }
            Color activeBg = ParseHexColorOrDefault(userAccentHex, Color.FromArgb(41, 98, 255));
            Color activeFg = ((activeBg.R * 299 + activeBg.G * 587 + activeBg.B * 114) / 1000) > 160 ? Color.FromArgb(15, 23, 42) : Color.White;
            bool lightMode = topBar != null && ((topBar.BackColor.R * 299 + topBar.BackColor.G * 587 + topBar.BackColor.B * 114) / 1000) > 165;
            Color idleBg = lightMode ? Color.FromArgb(228, 232, 240) : Color.FromArgb(36, 42, 56);
            Color idleFg = lightMode ? Color.FromArgb(30, 41, 59) : Color.FromArgb(215, 222, 236);
            if (btnViewSplit != null) { btnViewSplit.BackColor = mode == 0 ? activeBg : idleBg; btnViewSplit.ForeColor = mode == 0 ? activeFg : idleFg; }
            if (btnViewTop != null) { btnViewTop.BackColor = mode == 1 ? activeBg : idleBg; btnViewTop.ForeColor = mode == 1 ? activeFg : idleFg; }
            if (btnViewBottom != null) { btnViewBottom.BackColor = mode == 2 ? activeBg : idleBg; btnViewBottom.ForeColor = mode == 2 ? activeFg : idleFg; }

            // Auto-sync policy: 50/50 & Web modes stop 3m timer; returning to Data mode (or Web->50/50) refreshes once then resumes 3m in Data mode.
            if (autoSyncTimer != null)
            {
                if (mode == 1 && autoSyncEnabled)
                {
                    autoSyncTimer.Stop();
                    autoSyncTimer.Start();
                }
                else
                {
                    autoSyncTimer.Stop();
                }
            }
            if (dashReady)
            {
                PostToDash(new Dictionary<string, object>
                {
                    { "type", "modeChanged" },
                    { "mode", mode },
                    { "autoSyncRunning", autoSyncEnabled && mode == 1 }
                });
            }
            if (splashFinished && !isLoggingInMode && !string.IsNullOrEmpty(currentSteam64))
            {
                if ((mode == 1 && prevMode != 1) || (mode == 0 && prevMode == 2))
                {
                    var _ = RefreshOnModeReturnAsync();
                }
            }
        }

        private async Task RefreshOnModeReturnAsync()
        {
            if (isSyncing || isLoggingInMode || string.IsNullOrEmpty(currentSteam64)) return;
            if (!string.IsNullOrEmpty(viewingFriendSid)) return;
            int rem;
            if (IsRateLimited(out rem)) return;
            try
            {
                SetStatus("切回模式，立即同步最新對局...");
                await SyncUserAsync(true);
            }
            catch (Exception ex) { LogError("RefreshOnModeReturnAsync", ex); }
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

        private async Task AutoSyncTickAsync()
        {
            if (!autoSyncEnabled || currentSplitMode != 1 || isSyncing || isLoggingInMode) return;
            if (string.IsNullOrEmpty(currentSteam64) || !string.IsNullOrEmpty(viewingFriendSid)) return;
            int rem;
            if (IsRateLimited(out rem)) return;
            try
            {
                SetStatus("自動同步最新對局紀錄中...");
                await SyncUserAsync(true);
            }
            catch (Exception ex) { LogError("AutoSyncTickAsync", ex); }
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
            autoSyncTimer.Interval = 180000; // 3 minutes
            autoSyncTimer.Tick += async delegate { await AutoSyncTickAsync(); };
            autoSyncTimer.Start();

            SetStatus("初始化 WebView2 共用登入環境...");
            try
            {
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

                string dashPath = Path.Combine(appDir, "dashboard.html");
                if (File.Exists(dashPath))
                {
                    webDash.CoreWebView2.NavigateToString(File.ReadAllText(dashPath, Encoding.UTF8));
                }

                webLeetify.CoreWebView2.Navigate(LEETIFY_APP_URL);
                loginPollTimer.Start();
                StartGsiListener();

                var _ = Task.Run(async delegate
                {
                    await Task.Delay(3500);
                    try { this.BeginInvoke(new Action(async delegate { await CheckForUpdatesAsync(true); })); } catch { }
                });

                if (!string.IsNullOrEmpty(currentSteam64))
                {
                    UpdateLoginButtonText();
                    await SyncUserAsync(false);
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
                if (scrapeCts != null) scrapeCts.Cancel();
                if (matchDomCts != null) matchDomCts.Cancel();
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

        private bool IsRateLimited(out int remainSec)
        {
            TimeSpan rem = rateLimitUntilUtc - DateTime.UtcNow;
            if (rem.TotalSeconds > 0)
            {
                remainSec = (int)Math.Ceiling(rem.TotalSeconds);
                return true;
            }
            remainSec = 0;
            return false;
        }

        private void TriggerRateLimit(int seconds)
        {
            int sec = Math.Max(20, Math.Min(180, seconds));
            DateTime until = DateTime.UtcNow.AddSeconds(sec);
            if (until > rateLimitUntilUtc) rateLimitUntilUtc = until;
            string msg = "⚠️ Leetify 限流冷卻中（約 " + sec + " 秒），已暫停 API 請求並優先使用頁面擷取與快取";
            SetStatus(msg);
            PostToDash(new Dictionary<string, object> { { "type", "scrapeStatus" }, { "text", msg } });
        }

        private void SetupDashWebView()
        {
            dashReady = true;
            webDash.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
            try
            {
                Directory.CreateDirectory(mediaDir);
                webDash.CoreWebView2.SetVirtualHostNameToFolderMapping("appassets.local", mediaDir, CoreWebView2HostResourceAccessKind.Allow);
            }
            catch { }
            webDash.CoreWebView2.WebMessageReceived += async delegate(object s, CoreWebView2WebMessageReceivedEventArgs args)
            {
                try
                {
                    string raw = args.TryGetWebMessageAsString();
                    if (string.IsNullOrEmpty(raw)) return;
                    Dictionary<string, object> msg = jss.DeserializeObject(raw) as Dictionary<string, object>;
                    if (msg == null) return;
                    await HandleDashMessageAsync(msg);
                }
                catch { }
            };
        }

        private void SetupLeetifyWebView()
        {
            leetifyReady = true;
            webLeetify.CoreWebView2.NewWindowRequested += delegate(object s, CoreWebView2NewWindowRequestedEventArgs args)
            {
                if (!string.IsNullOrEmpty(args.Uri))
                {
                    args.Handled = true;
                    webLeetify.CoreWebView2.Navigate(args.Uri);
                }
            };

            // Receive live .inner/.stats player card extractions from the official Leetify page (ZERO extra API requests!)
            webLeetify.CoreWebView2.WebMessageReceived += delegate(object s, CoreWebView2WebMessageReceivedEventArgs args)
            {
                try
                {
                    string raw = args.TryGetWebMessageAsString();
                    if (string.IsNullOrEmpty(raw)) return;
                    Dictionary<string, object> msg = jss.DeserializeObject(raw) as Dictionary<string, object>;
                    if (msg == null) return;
                    string msgType = GetStr(msg, "type");
                    if (msgType == "innerStatsCaptured")
                    {
                        HandleCapturedInnerStats(msg);
                    }
                    else if (msgType == "overviewAUCaptured")
                    {
                        HandleCapturedOverviewAU(msg);
                    }
                }
                catch { }
            };

            webLeetify.CoreWebView2.SourceChanged += delegate
            {
                try
                {
                    string u = webLeetify.CoreWebView2.Source ?? "";
                    lblWebUrl.Text = u;
                    TryExtractSteamFromUrl(u);
                    if (u.IndexOf("match-details/", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        StartMatchTableDomScraper();
                    }
                }
                catch { }
            };

            webLeetify.CoreWebView2.NavigationCompleted += async delegate
            {
                try
                {
                    await InstallInnerStatsObserverAsync();
                    string u = webLeetify.CoreWebView2.Source ?? "";
                    if (u.IndexOf("match-details/", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        StartMatchTableDomScraper();
                    }
                    else if (u.IndexOf("csst.at/profile/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             u.IndexOf("cstracker.gg/players/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             u.IndexOf("app.scope.gg/profile/", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        Task ignoredExt = TryIngestVisibleExternalProfileAsync(u);
                    }
                }
                catch { }
            };

            webLeetify.CoreWebView2.WebResourceResponseReceived += async delegate(object s, CoreWebView2WebResourceResponseReceivedEventArgs args)
            {
                try
                {
                    string reqUrl = args.Request.Uri ?? "";
                    if (reqUrl.IndexOf("api.cs-prod.leetify.com", StringComparison.OrdinalIgnoreCase) < 0) return;

                    if (args.Response != null && args.Response.StatusCode == 429)
                    {
                        TriggerRateLimit(60);
                        return;
                    }

                    try
                    {
                        foreach (var hdr in args.Request.Headers)
                        {
                            if (string.Equals(hdr.Key, "Authorization", StringComparison.OrdinalIgnoreCase) &&
                                !string.IsNullOrEmpty(hdr.Value) && hdr.Value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                            {
                                bool wasEmpty = string.IsNullOrEmpty(capturedBearerToken);
                                capturedBearerToken = hdr.Value.Trim();
                                TryExtractSteamFromJwt(capturedBearerToken);
                                if (wasEmpty && !string.IsNullOrEmpty(currentSteam64) && currentMatches.Count == 0 && !isSyncing && !retriedSyncAfterToken)
                                {
                                    retriedSyncAfterToken = true;
                                    this.BeginInvoke(new Action(async delegate { await SyncUserAsync(true); }));
                                }
                            }
                        }
                    }
                    catch { }

                    if (args.Response == null || args.Response.StatusCode < 200 || args.Response.StatusCode >= 300) return;

                    Stream contentStream = null;
                    try { contentStream = await args.Response.GetContentAsync(); } catch { return; }
                    if (contentStream == null) return;

                    string body = "";
                    using (StreamReader sr = new StreamReader(contentStream, Encoding.UTF8))
                    {
                        body = await sr.ReadToEndAsync();
                    }
                    if (string.IsNullOrEmpty(body) || body.Length < 10) return;

                    if (reqUrl.IndexOf("/myself", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        reqUrl.IndexOf("/user", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        TryHandleLoginJson(body);
                    }

                    if (reqUrl.IndexOf("/api/profile", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        reqUrl.IndexOf("mini-profile", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        TryIngestOfficialProfileJson(reqUrl, body);
                    }

                    if (reqUrl.IndexOf("/api/games/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        reqUrl.IndexOf("/matches/", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        TryIngestOfficialMatchJson(body);
                    }
                }
                catch { }
            };
        }

        // Injects a live observer into webLeetify to extract:
        // 1) Overview scoreboard Aim/Utility for all players (ZERO extra HTTP requests!)
        // 2) Every <div class="inner"><div class="stats">...</div></div> player card rendered in Overview or Profile
        private async Task InstallInnerStatsObserverAsync()
        {
            if (!leetifyReady || webLeetify.CoreWebView2 == null) return;
            try
            {
                string js = @"
(function(){
  if (window.__leetifyInnerObsInstalled) return;
  window.__leetifyInnerObsInstalled = true;
  var lastHoverSid = '';
  var lastHoverName = '';
  var lastSentHash = {};
  var lastOverviewSig = '';

  function captureInteractionTarget(ev) {
    try {
      var el = ev.target;
      for (var d = 0; d < 8 && el; d++, el = el.parentElement) {
        if (el.tagName === 'A' && el.href && el.href.indexOf('/profile/') >= 0) {
          var sm = el.href.match(/7656119\d{10}/);
          if (sm) lastHoverSid = sm[0];
          var txt = (el.innerText || '').trim().split('\n')[0].trim();
          if (txt) lastHoverName = txt;
          return;
        }
        var role = el.getAttribute ? (el.getAttribute('role') || '') : '';
        if (el.tagName === 'TR' || role === 'row') {
          var a = el.querySelector('a[href*=""/profile/""]');
          if (a) {
            var sm2 = a.href.match(/7656119\d{10}/);
            if (sm2) lastHoverSid = sm2[0];
            var t2 = (a.innerText || '').trim().split('\n')[0].trim();
            if (t2) lastHoverName = t2;
          } else {
            var td0 = el.querySelector('td, [role=""cell""]');
            if (td0) {
              var t3 = (td0.innerText || '').trim().split('\n')[0].trim();
              if (t3) lastHoverName = t3;
            }
          }
          return;
        }
      }
    } catch(e){}
  }
  document.addEventListener('mouseover', captureInteractionTarget, true);
  document.addEventListener('pointerover', captureInteractionTarget, true);
  document.addEventListener('click', captureInteractionTarget, true);

  function getUniqueProfileInEl(root) {
    if (!root || !root.querySelectorAll) return null;
    var links = root.querySelectorAll('a[href*=""/profile/""], a[href*=""steamcommunity.com/profiles/""]');
    var foundSid = '', foundName = '';
    for (var i = 0; i < links.length; i++) {
      var sm = (links[i].href || '').match(/7656119\d{10}/);
      if (!sm) continue;
      if (!foundSid) {
        foundSid = sm[0];
        var txt = (links[i].innerText || '').trim().split('\n')[0].trim();
        if (txt && txt.toLowerCase() !== 'profile') foundName = txt;
      } else if (foundSid !== sm[0]) {
        return null;
      }
    }
    return foundSid ? { sid: foundSid, name: foundName } : null;
  }

  function parseStatsFromRoot(root) {
    var statsBox = root.querySelector('.stats');
    if (!statsBox) return null;
    var items = statsBox.querySelectorAll('.stat');
    if (!items || !items.length) return null;
    var rec = { aim: 0, utility: 0, positioning: 0, clutch: 0, opening: 0, leetifyRating: null, wins: 0, totalRecent: 0, premier: 0, faceit: 0 };
    for (var i = 0; i < items.length; i++) {
      var h3 = items[i].querySelector('h3');
      var valEl = items[i].querySelector('.value');
      if (!h3 || !valEl) continue;
      var k = (h3.textContent || '').trim().toLowerCase();
      var v = parseFloat((valEl.textContent || '').trim().replace('+', ''));
      if (isNaN(v)) continue;
      if (k === 'aim') rec.aim = v;
      else if (k === 'utility' || k === 'util') rec.utility = v;
      else if (k === 'positioning') rec.positioning = v;
      else if (k.indexOf('clutch') >= 0) rec.clutch = v;
      else if (k.indexOf('opening') >= 0) rec.opening = v;
    }
    if (rec.aim <= 0 && rec.utility <= 0 && rec.positioning <= 0) return null;

    var lrEl = root.querySelector('.leetify-rating .content');
    if (lrEl) {
      var lv = parseFloat((lrEl.textContent || '').trim().replace('+', ''));
      if (!isNaN(lv)) rec.leetifyRating = lv;
    }
    var resEls = root.querySelectorAll('.recent-results .result');
    if (resEls && resEls.length) {
      rec.totalRecent = resEls.length;
      for (var r = 0; r < resEls.length; r++) {
        var rt = (resEls[r].textContent || '').trim().toUpperCase();
        if (rt === 'W') rec.wins++;
      }
    }
    var premEl = root.querySelector('.rank-overlay .premier .label-wrapper, .rank-overlay .premier .cs-rating');
    if (premEl) {
      var pm = (premEl.innerText || premEl.textContent || '').replace(/,/g, '').match(/\b(\d{4,5})\b/);
      if (pm) { var pv = parseInt(pm[1], 10); if (pv >= 1000 && pv <= 45000) rec.premier = pv; }
    }
    var fcEl = root.querySelector('.rank-overlay .faceit img[alt], .rank-overlay .faceit');
    if (fcEl) {
      var ftxt = (fcEl.getAttribute && fcEl.getAttribute('alt')) || fcEl.innerText || '';
      var fm = ftxt.match(/(?:level|lvl|faceit)\s*(\d{1,2})/i);
      if (fm) { var fv = parseInt(fm[1], 10); if (fv >= 1 && fv <= 10) rec.faceit = fv; }
    }
    return rec;
  }

  function extractFromMiniProfile(mpEl) {
    var rec = parseStatsFromRoot(mpEl);
    if (!rec) return null;

    var sid = '', name = '';
    var profLink = mpEl.querySelector('.actions a[href*=""/profile/""], header .profiles a[href*=""steamcommunity.com/profiles/""], a[href*=""/profile/""]');
    if (profLink && profLink.href) {
      var sm = profLink.href.match(/7656119\d{10}/);
      if (sm) sid = sm[0];
    }
    var h2 = mpEl.querySelector('header .rank-name h2, header h2');
    if (h2) {
      name = (h2.getAttribute('title') || h2.innerText || h2.textContent || '').trim().split('\n')[0].trim();
    }
    if (!sid && lastHoverSid) sid = lastHoverSid;
    if (!name && lastHoverName) name = lastHoverName;
    if (!sid && !name) return null;

    rec.sid = sid;
    rec.name = name;
    return rec;
  }

  function extractFromInner(innerEl) {
    if (innerEl.closest && innerEl.closest('leetify-cs-mini-profile, section.mini-profile')) return null;
    var rec = parseStatsFromRoot(innerEl);
    if (!rec) return null;

    var sid = '', name = '';
    var cur = innerEl;
    for (var up = 0; up < 6 && cur; up++, cur = cur.parentElement) {
      var uniq = getUniqueProfileInEl(cur);
      if (uniq) { sid = uniq.sid; if (uniq.name) name = uniq.name; break; }
      if (cur.tagName === 'TR' && cur.previousElementSibling) {
        var prevUniq = getUniqueProfileInEl(cur.previousElementSibling);
        if (prevUniq) { sid = prevUniq.sid; if (prevUniq.name) name = prevUniq.name; break; }
        var ptd0 = cur.previousElementSibling.querySelector('td');
        if (ptd0 && !name) name = (ptd0.innerText || '').trim().split('\n')[0].trim();
      }
    }
    if (!sid) {
      var uMatch = (location.href || '').match(/\/profile\/(7656119\d{10})/);
      if (uMatch) {
        sid = uMatch[1];
        var h1 = document.querySelector('h1');
        if (h1) name = (h1.innerText || '').trim().split('\n')[0].trim();
      }
    }
    if (!sid && lastHoverSid) sid = lastHoverSid;
    if (!name && lastHoverName) name = lastHoverName;
    if (!sid && !name) return null;

    rec.sid = sid;
    rec.name = name;
    return rec;
  }

  function extractOverviewAU() {
    var out = {};
    function headerLabel(el) {
      if (!el) return '';
      var parts = [
        el.innerText || '',
        el.textContent || '',
        el.getAttribute ? (el.getAttribute('aria-label') || '') : '',
        el.getAttribute ? (el.getAttribute('title') || '') : '',
        el.getAttribute ? (el.getAttribute('mattooltip') || '') : '',
        el.className && typeof el.className === 'string' ? el.className : ''
      ];
      return parts.join(' ').trim().toLowerCase();
    }
    function parseNum(el) {
      if (!el) return 0;
      var m = (el.innerText || el.textContent || '').trim().match(/\d+(?:\.\d+)?/);
      return m ? parseFloat(m[0]) : 0;
    }
    function processRows(headers, rows) {
      var aimIdx = -1, utilIdx = -1;
      for (var hi = 0; hi < headers.length; hi++) {
        var ht = headerLabel(headers[hi]);
        if (aimIdx < 0 && (ht === 'aim' || /\baim\b/.test(ht) || ht.indexOf('aim-rating') >= 0 || ht.indexOf('aim_rating') >= 0)) aimIdx = hi;
        if (utilIdx < 0 && (/\butil(ity)?\b/.test(ht) || ht.indexOf('utility') >= 0 || ht.indexOf('util-rating') >= 0)) utilIdx = hi;
      }
      for (var ri = 0; ri < rows.length; ri++) {
        var row = rows[ri];
        var cells = row.querySelectorAll('td, [role=""cell""]');
        if (!cells || !cells.length) continue;
        var aTag = row.querySelector('a[href*=""/profile/""]');
        var sid = '';
        if (aTag && aTag.href) {
          var sm = aTag.href.match(/7656119\d{10}/);
          if (sm) sid = sm[0];
        }
        var rawName = '';
        if (aTag && aTag.innerText) rawName = aTag.innerText.trim().split('\n')[0].trim();
        else if (cells[0]) rawName = (cells[0].innerText || '').trim().split('\n')[0].trim();
        var aimCell = (aimIdx >= 0 && cells.length > aimIdx) ? cells[aimIdx] : row.querySelector('td[class*=""aim""], [role=""cell""][class*=""aim""]');
        var utilCell = (utilIdx >= 0 && cells.length > utilIdx) ? cells[utilIdx] : row.querySelector('td[class*=""util""], [role=""cell""][class*=""util""]');
        var aimVal = parseNum(aimCell);
        var utilVal = parseNum(utilCell);
        if (aimVal > 0 || utilVal > 0) {
          var rec = { aim: aimVal, utility: utilVal };
          if (sid) out[sid] = rec;
          if (rawName) out['name:' + rawName.toLowerCase()] = rec;
        }
      }
    }
    var tables = document.querySelectorAll('table');
    for (var ti = 0; ti < tables.length; ti++) {
      var ths = tables[ti].querySelectorAll('thead th, tr:first-child th');
      var trs = tables[ti].querySelectorAll('tbody tr');
      if (trs.length) processRows(ths, trs);
    }
    var ariaTables = document.querySelectorAll('[role=""table""], mat-table, cdk-table');
    for (var ai = 0; ai < ariaTables.length; ai++) {
      var aths = ariaTables[ai].querySelectorAll('[role=""columnheader""]');
      var atrs = ariaTables[ai].querySelectorAll('[role=""row""]');
      if (atrs.length) processRows(aths, atrs);
    }
    return out;
  }

  function scanAll() {
    try {
      var batch = [];
      function pushIfChanged(rec) {
        if (!rec) return;
        var key = (rec.sid || ('name:' + rec.name.toLowerCase()));
        var sig = rec.aim + '|' + rec.utility + '|' + rec.positioning + '|' + rec.clutch + '|' + rec.opening + '|' + (rec.premier || 0) + '|' + (rec.faceit || 0);
        if (lastSentHash[key] !== sig) {
          lastSentHash[key] = sig;
          batch.push(rec);
        }
      }
      var miniProfiles = document.querySelectorAll('leetify-cs-mini-profile, section.mini-profile');
      for (var mi = 0; mi < miniProfiles.length; mi++) {
        pushIfChanged(extractFromMiniProfile(miniProfiles[mi]));
      }
      var inners = document.querySelectorAll('.inner');
      for (var i = 0; i < inners.length; i++) {
        pushIfChanged(extractFromInner(inners[i]));
      }
      if (batch.length > 0 && window.chrome && window.chrome.webview) {
        window.chrome.webview.postMessage(JSON.stringify({ type: 'innerStatsCaptured', items: batch }));
      }
      if ((location.href || '').indexOf('match-details/') >= 0) {
        var ov = extractOverviewAU();
        var keys = Object.keys(ov);
        if (keys.length >= 2) {
          var ovSig = JSON.stringify(ov);
          if (ovSig !== lastOverviewSig && window.chrome && window.chrome.webview) {
            lastOverviewSig = ovSig;
            window.chrome.webview.postMessage(JSON.stringify({ type: 'overviewAUCaptured', matchAU: ov }));
          }
        }
      }
    } catch(e){}
  }

  var scanTimer = null;
  function scheduleScan() {
    if (scanTimer) return;
    scanTimer = setTimeout(function() { scanTimer = null; scanAll(); }, 150);
  }
  window.__leetifyScanOverviewNow = scanAll;
  var obs = new MutationObserver(function() { scheduleScan(); });
  if (document.body) obs.observe(document.body, { childList: true, subtree: true, characterData: true, attributes: true, attributeFilter: ['href', 'style', 'class'] });
  setInterval(scanAll, 1200);
  setTimeout(scanAll, 400);
  setTimeout(scanAll, 1400);
  setTimeout(scanAll, 2800);
})();";
                await webLeetify.CoreWebView2.ExecuteScriptAsync(js);
            }
            catch { }
        }

        private void HandleCapturedInnerStats(Dictionary<string, object> msg)
        {
            object[] items = GetArray(msg, "items");
            if (items == null || items.Length == 0) return;

            int updated = 0;
            foreach (object o in items)
            {
                Dictionary<string, object> rec = o as Dictionary<string, object>;
                if (rec == null) continue;

                string sid = GetStr(rec, "sid");
                string nm = GetStr(rec, "name");
                if (string.IsNullOrEmpty(sid) && !string.IsNullOrEmpty(nm))
                {
                    string nk = nm.Trim().ToLowerInvariant();
                    if (currentMatchNameToSid.ContainsKey(nk))
                        sid = currentMatchNameToSid[nk];
                }
                if (string.IsNullOrEmpty(sid)) continue;

                double aim = GetDouble(rec, "aim", 0);
                double util = GetDouble(rec, "utility", 0);
                double pos = GetDouble(rec, "positioning", 0);
                double clutch = GetDouble(rec, "clutch", 0);
                double opening = GetDouble(rec, "opening", 0);
                if (aim <= 0 && util <= 0 && pos <= 0) continue;

                Dictionary<string, object> ratings = new Dictionary<string, object>
                {
                    { "aim", aim },
                    { "utility", util },
                    { "positioning", pos },
                    { "clutch", clutch },
                    { "opening", opening }
                };
                Dictionary<string, object> profPatch = new Dictionary<string, object>
                {
                    { "rating", ratings },
                    { "scrapedRatings", ratings },
                    { "_fromWebProfile", true },
                    { "_scraped", true }
                };
                if (!string.IsNullOrEmpty(nm)) profPatch["name"] = nm;

                int wins = GetInt(rec, "wins", 0);
                int tot = GetInt(rec, "totalRecent", 0);
                if (tot >= 3)
                    profPatch["winrate"] = Math.Round((double)wins / tot, 3);

                int prem = GetInt(rec, "premier", 0);
                int fc = GetInt(rec, "faceit", 0);
                if (prem >= 1000 || (fc >= 1 && fc <= 10))
                {
                    Dictionary<string, object> ranks = new Dictionary<string, object>();
                    if (prem >= 1000) ranks["premier"] = prem;
                    if (fc >= 1 && fc <= 10) ranks["faceit"] = fc;
                    profPatch["ranks"] = ranks;
                }

                MergeIntoProfileCache(sid, profPatch, true);
                Dictionary<string, object> merged = GetCachedProfile(sid);
                if (merged != null)
                {
                    updated++;
                    PostToDash(new Dictionary<string, object>
                    {
                        { "type", "profileUpdated" },
                        { "steam64", sid },
                        { "profile", merged }
                    });
                }
            }

            if (updated > 0)
            {
                SaveDiskCaches();
                SetStatus("✅ 已從 Overview mini-profile 擷取 " + updated + " 位玩家官方 stats");
            }
        }

        private void HandleCapturedOverviewAU(Dictionary<string, object> msg)
        {
            Dictionary<string, object> parsed = msg.ContainsKey("matchAU") ? msg["matchAU"] as Dictionary<string, object> : null;
            if (parsed == null || parsed.Count == 0) return;

            int sidCount = 0;
            Dictionary<string, Dictionary<string, object>> targetAU = activeScraperIsInspector ? inspectorMatchAU : matchOfficialAU;
            foreach (var kv in parsed)
            {
                Dictionary<string, object> rec = kv.Value as Dictionary<string, object>;
                if (rec != null)
                {
                    targetAU[kv.Key] = rec;
                    if (!kv.Key.StartsWith("name:", StringComparison.OrdinalIgnoreCase)) sidCount++;
                }
            }
            RecordCurrentPlayerMatchHistoryAU(parsed);
            PostToDash(new Dictionary<string, object>
            {
                { "type", "matchAUUpdated" },
                { "forInspector", activeScraperIsInspector },
                { "matchAU", parsed }
            });
            int playerCount = sidCount > 0 ? sidCount : parsed.Count;
            SetStatus("✅ 已從 Overview 頁面同步 " + playerCount + " 位玩家當場 A/U，正在背景自動同步官方 stats...");
            TriggerAutoOverviewMiniProfileSweepIfNeeded();
        }

        private void StartMatchTableDomScraper()
        {
            if (matchDomCts != null)
            {
                try { matchDomCts.Cancel(); } catch { }
            }
            matchDomCts = new CancellationTokenSource();
            CancellationToken ct = matchDomCts.Token;
            Task ignoredDomTask = ScrapeMatchTableFromBottomWebAsync(ct);
        }

        private async Task ScrapeMatchTableFromBottomWebAsync(CancellationToken ct)
        {
            if (!leetifyReady || webLeetify.CoreWebView2 == null) return;
            await InstallInnerStatsObserverAsync();

            int bestCount = 0;
            for (int attempt = 0; attempt < 20; attempt++)
            {
                if (ct.IsCancellationRequested) return;
                try { await Task.Delay(750, ct); } catch { return; }
                if (ct.IsCancellationRequested) return;

                try
                {
                    await webLeetify.CoreWebView2.ExecuteScriptAsync("if (window.__leetifyScanOverviewNow) window.__leetifyScanOverviewNow();");
                    string js = @"
(function(){
  try {
    var out = {};
    function headerLabel(el) {
      if (!el) return '';
      var parts = [
        el.innerText || '',
        el.textContent || '',
        el.getAttribute ? (el.getAttribute('aria-label') || '') : '',
        el.getAttribute ? (el.getAttribute('title') || '') : '',
        el.getAttribute ? (el.getAttribute('mattooltip') || '') : '',
        el.className && typeof el.className === 'string' ? el.className : ''
      ];
      return parts.join(' ').trim().toLowerCase();
    }
    function parseNum(el) {
      if (!el) return null;
      var m = (el.innerText || el.textContent || '').trim().match(/\d+(?:\.\d+)?/);
      return m ? parseFloat(m[0]) : null;
    }
    function processRows(headers, rows) {
      var aimIdx = -1, utilIdx = -1;
      for (var hi = 0; hi < headers.length; hi++) {
        var ht = headerLabel(headers[hi]);
        if (aimIdx < 0 && (ht === 'aim' || /\baim\b/.test(ht) || ht.indexOf('aim-rating') >= 0 || ht.indexOf('aim_rating') >= 0)) aimIdx = hi;
        if (utilIdx < 0 && (/\butil(ity)?\b/.test(ht) || ht.indexOf('utility') >= 0 || ht.indexOf('util-rating') >= 0)) utilIdx = hi;
      }
      for (var ri = 0; ri < rows.length; ri++) {
        var row = rows[ri];
        var cells = row.querySelectorAll('td, [role=""cell""]');
        if (!cells || !cells.length) continue;
        var aTag = row.querySelector('a[href*=""/profile/""]');
        var sid = '';
        if (aTag && aTag.href) {
          var sm = aTag.href.match(/7656119\d{10}/);
          if (sm) sid = sm[0];
        }
        var rawName = '';
        if (aTag && aTag.innerText) rawName = aTag.innerText.trim().split('\n')[0].trim();
        else if (cells[0]) rawName = (cells[0].innerText || '').trim().split('\n')[0].trim();
        var aimCell = (aimIdx >= 0 && cells.length > aimIdx) ? cells[aimIdx] : row.querySelector('td[class*=""aim""], [role=""cell""][class*=""aim""]');
        var utilCell = (utilIdx >= 0 && cells.length > utilIdx) ? cells[utilIdx] : row.querySelector('td[class*=""util""], [role=""cell""][class*=""util""]');
        var aimVal = parseNum(aimCell);
        var utilVal = parseNum(utilCell);
        if (aimVal !== null || utilVal !== null) {
          var rec = {};
          if (aimVal !== null) rec.aim = aimVal;
          if (utilVal !== null) rec.utility = utilVal;
          if (sid) out[sid] = rec;
          if (rawName) out['name:' + rawName.toLowerCase()] = rec;
        }
      }
    }
    var tables = document.querySelectorAll('table');
    for (var ti = 0; ti < tables.length; ti++) {
      var ths = tables[ti].querySelectorAll('thead th, tr:first-child th');
      var trs = tables[ti].querySelectorAll('tbody tr');
      if (trs.length) processRows(ths, trs);
    }
    var ariaTables = document.querySelectorAll('[role=""table""], mat-table, cdk-table');
    for (var ai = 0; ai < ariaTables.length; ai++) {
      var aths = ariaTables[ai].querySelectorAll('[role=""columnheader""]');
      var atrs = ariaTables[ai].querySelectorAll('[role=""row""]');
      if (atrs.length) processRows(aths, atrs);
    }
    return JSON.stringify(out);
  } catch(e) { return '{}'; }
})();";
                    string raw = await webLeetify.CoreWebView2.ExecuteScriptAsync(js);
                    string unescaped = UnescapeWebViewString(raw);
                    if (string.IsNullOrEmpty(unescaped) || unescaped == "{}") continue;

                    Dictionary<string, object> parsed = jss.DeserializeObject(unescaped) as Dictionary<string, object>;
                    if (parsed != null && parsed.Count >= 2 && parsed.Count > bestCount)
                    {
                        bestCount = parsed.Count;
                        int sidCount = 0;
                        Dictionary<string, Dictionary<string, object>> targetAU = activeScraperIsInspector ? inspectorMatchAU : matchOfficialAU;
                        foreach (var kv in parsed)
                        {
                            Dictionary<string, object> rec = kv.Value as Dictionary<string, object>;
                            if (rec != null)
                            {
                                targetAU[kv.Key] = rec;
                                if (!kv.Key.StartsWith("name:", StringComparison.OrdinalIgnoreCase)) sidCount++;
                            }
                        }
                        RecordCurrentPlayerMatchHistoryAU(parsed);
                        PostToDash(new Dictionary<string, object>
                        {
                            { "type", "matchAUUpdated" },
                            { "forInspector", activeScraperIsInspector },
                            { "matchAU", parsed }
                        });
                        int playerCount = sidCount > 0 ? sidCount : parsed.Count;
                        SetStatus("✅ 已從 Overview 頁面同步 " + playerCount + " 位玩家當場 A/U，正在自動補抓官方 A/U...");
                        TriggerAutoOverviewMiniProfileSweepIfNeeded();
                        if (playerCount >= 10) return;
                    }
                }
                catch { }
            }
        }

        private void SetupScraperWebView()
        {
            scraperReady = true;
            webScraper.CoreWebView2.Settings.AreDefaultScriptDialogsEnabled = false;
            webScraper.CoreWebView2.Settings.IsStatusBarEnabled = false;
            webScraper.CoreWebView2.NewWindowRequested += delegate(object s, CoreWebView2NewWindowRequestedEventArgs args)
            {
                args.Handled = true;
            };

            webScraper.CoreWebView2.WebResourceResponseReceived += async delegate(object s, CoreWebView2WebResourceResponseReceivedEventArgs args)
            {
                try
                {
                    string reqUrl = args.Request.Uri ?? "";
                    if (reqUrl.IndexOf("api.cs-prod.leetify.com", StringComparison.OrdinalIgnoreCase) < 0) return;
                    if (args.Response != null && args.Response.StatusCode == 429)
                    {
                        TriggerRateLimit(60);
                        return;
                    }
                    if (args.Response == null || args.Response.StatusCode < 200 || args.Response.StatusCode >= 300) return;
                    if (reqUrl.IndexOf("profile", StringComparison.OrdinalIgnoreCase) < 0 &&
                        reqUrl.IndexOf("player", StringComparison.OrdinalIgnoreCase) < 0) return;

                    Stream contentStream = null;
                    try { contentStream = await args.Response.GetContentAsync(); } catch { return; }
                    if (contentStream == null) return;

                    string body = "";
                    using (StreamReader sr = new StreamReader(contentStream, Encoding.UTF8))
                    {
                        body = await sr.ReadToEndAsync();
                    }
                    if (string.IsNullOrEmpty(body) || body.Length < 20) return;

                    Dictionary<string, object> parsed = TryParseOfficialProfilePayload(body);
                    if (parsed != null && ProfileHasAU(parsed))
                    {
                        string sid = activeScrapeSid;
                        if (string.IsNullOrEmpty(sid)) sid = ExtractSteam64FromText(reqUrl) ?? ExtractSteam64FromText(body) ?? "";
                        if (!string.IsNullOrEmpty(sid))
                        {
                            MergeIntoProfileCache(sid, parsed, true);
                            var tcs = activeScrapeApiTcs;
                            if (tcs != null && sid == activeScrapeSid)
                                tcs.TrySetResult(parsed);
                        }
                    }
                }
                catch { }
            };
        }

        private void EnterLoginMode()
        {
            isLoggingInMode = true;
            SetSplitMode(2);
            SetStatus("請在下方 Leetify 官方頁面完成登入，完成後將自動同步數據");
            if (leetifyReady && webLeetify.CoreWebView2 != null)
            {
                webLeetify.CoreWebView2.Navigate(LEETIFY_APP_URL);
            }
            if (!loginPollTimer.Enabled) loginPollTimer.Start();
        }

        private async Task SwitchAccountAsync()
        {
            currentSteam64 = "";
            currentUserName = "";
            capturedBearerToken = "";
            viewingFriendSid = "";
            viewingFriendName = "";
            SaveSession();
            UpdateLoginButtonText();

            try
            {
                if (leetifyReady && webLeetify.CoreWebView2 != null)
                {
                    await webLeetify.CoreWebView2.Profile.ClearBrowsingDataAsync(
                        CoreWebView2BrowsingDataKinds.Cookies |
                        CoreWebView2BrowsingDataKinds.LocalStorage |
                        CoreWebView2BrowsingDataKinds.AllSite);
                }
            }
            catch { }

            EnterLoginMode();
        }

        private async Task PollLoginStateAsync()
        {
            if (!leetifyReady || webLeetify.CoreWebView2 == null) return;
            if (!string.IsNullOrEmpty(currentSteam64) && !isLoggingInMode)
            {
                loginPollTimer.Stop();
                return;
            }

            try
            {
                string js = @"
(async function(){
  try {
    var out = { sid: '', name: '', token: '' };
    var mUrl = (location.href || '').match(/7656119\d{10}/);
    if (mUrl) out.sid = mUrl[0];
    try {
      for (var i = 0; i < localStorage.length; i++) {
        var k = localStorage.key(i), v = localStorage.getItem(k) || '';
        if (!out.token && v.split('.').length === 3 && v.length > 60) out.token = v.replace(/^""|""$/g,'');
        var m = v.match(/7656119\d{10}/);
        if (!out.sid && m) out.sid = m[0];
      }
    } catch(e){}
    if (out.token || (location.hostname && location.hostname.indexOf('leetify.com') >= 0 && location.pathname.indexOf('/app') === 0)) {
      try {
        var hdrs = {};
        if (out.token) hdrs['Authorization'] = 'Bearer ' + out.token;
        var mr = await fetch('https://api.cs-prod.leetify.com/api/myself', { credentials: 'include', headers: hdrs });
        if (mr && mr.ok) {
          var mj = await mr.json();
          if (mj) {
            var msid = String(mj.steam64Id || mj.steam64_id || (mj.steam && mj.steam.id) || '');
            if (/^7656119\d{10}$/.test(msid)) out.sid = msid;
            out.name = String(mj.nickname || mj.name || mj.steamNickname || out.name || '');
          }
        }
      } catch(e){}
    }
    if (!out.sid && out.token) {
      var a = document.querySelector('a[href*=""/app/profile/7656119""]');
      if (a) { var ma = a.href.match(/7656119\d{10}/); if (ma) out.sid = ma[0]; }
    }
    return JSON.stringify(out);
  } catch(e){ return '{}'; }
})();";
                string resRaw = await webLeetify.CoreWebView2.ExecuteScriptAsync(js);
                string unescaped = UnescapeWebViewString(resRaw);
                if (string.IsNullOrEmpty(unescaped)) return;

                Dictionary<string, object> obj = jss.DeserializeObject(unescaped) as Dictionary<string, object>;
                if (obj == null) return;

                string tok = GetStr(obj, "token");
                if (!string.IsNullOrEmpty(tok) && string.IsNullOrEmpty(capturedBearerToken))
                    capturedBearerToken = tok.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? tok : ("Bearer " + tok);

                string sid = GetStr(obj, "sid");
                string name = GetStr(obj, "name");
                if (!string.IsNullOrEmpty(sid) && Regex.IsMatch(sid, @"^7656119\d{10}$"))
                {
                    await OnLoggedInDetectedAsync(sid, name);
                }
            }
            catch (Exception ex) { LogError("PollLoginStateAsync", ex); }
        }

        private async Task OnLoggedInDetectedAsync(string sid, string name)
        {
            bool changed = (sid != currentSteam64) || isLoggingInMode;
            currentSteam64 = sid;
            if (!string.IsNullOrEmpty(name)) currentUserName = name;
            isLoggingInMode = false;
            loginPollTimer.Stop();
            SaveSession();
            UpdateLoginButtonText();

            if (changed)
            {
                retriedSyncAfterToken = false;
                if (string.IsNullOrEmpty(capturedBearerToken))
                {
                    await Task.Delay(600);
                }
                SetSplitMode(1);
                await SyncUserAsync(true);
            }
        }

        private void UpdateLoginButtonText()
        {
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(UpdateLoginButtonText));
                return;
            }
            if (!string.IsNullOrEmpty(currentSteam64))
            {
                string label = string.IsNullOrEmpty(currentUserName) ? currentSteam64.Substring(Math.Max(0, currentSteam64.Length - 6)) : currentUserName;
                if (label.Length > 12) label = label.Substring(0, 12) + "…";
                btnLogin.Text = label;
                btnLogin.BackColor = Color.FromArgb(32, 46, 40);
                btnLogin.ForeColor = Color.FromArgb(120, 240, 180);
                if (picAvatar != null) picAvatar.Visible = false;
            }
            else
            {
                btnLogin.Text = currentLang == "en" ? "Login Leetify" : "登入 Leetify";
                btnLogin.BackColor = Color.FromArgb(248, 73, 130);
                btnLogin.ForeColor = Color.White;
                if (picAvatar != null) picAvatar.Visible = false;
            }
        }

        private static string NormalizeAvatarUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return "";
            string u = url.Trim();
            if (u.StartsWith("//")) u = "https:" + u;
            else if (u.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) u = "https://" + u.Substring(7);
            u = u.Replace("steamcdn-a.akamaihd.net/steamcommunity/public/images/avatars/", "avatars.fastly.steamstatic.com/");
            return u;
        }

        private async Task LoadUserAvatarAsync(string url)
        {
            try
            {
                string norm = NormalizeAvatarUrl(url);
                if (string.IsNullOrEmpty(norm)) return;
                avatarLoadedUrl = norm;
                byte[] data = await http.GetByteArrayAsync(norm);
                if (data == null || data.Length < 64) return;
                MemoryStream ms = new MemoryStream(data);
                Image img = Image.FromStream(ms);
                this.BeginInvoke(new Action(delegate
                {
                    if (picAvatar != null)
                    {
                        picAvatar.Image = img;
                        picAvatar.Visible = true;
                    }
                }));
            }
            catch (Exception ex) { LogError("LoadUserAvatarAsync", ex); }
        }

        private async Task FetchSteamAvatarFallbackAsync(string sid)
        {
            if (string.IsNullOrEmpty(sid) || !Regex.IsMatch(sid, @"^7656119\d{10}$")) return;
            lock (steamAvatarAttempted)
            {
                if (steamAvatarAttempted.Contains(sid)) return;
                steamAvatarAttempted.Add(sid);
            }
            Dictionary<string, object> existing = GetCachedProfile(sid);
            if (existing != null)
            {
                string exAv = NormalizeAvatarUrl(GetStr(existing, "steamAvatarUrl"));
                if (string.IsNullOrEmpty(exAv)) exAv = NormalizeAvatarUrl(GetStr(existing, "avatar"));
                if (!string.IsNullOrEmpty(exAv)) return;
            }
            try
            {
                string xml = await http.GetStringAsync("https://steamcommunity.com/profiles/" + Uri.EscapeDataString(sid) + "/?xml=1");
                if (string.IsNullOrEmpty(xml)) return;
                Match mAv = Regex.Match(xml, @"<avatarFull><!\[CDATA\[([^\]]+)\]\]></avatarFull>", RegexOptions.IgnoreCase);
                if (!mAv.Success) mAv = Regex.Match(xml, @"<avatarMedium><!\[CDATA\[([^\]]+)\]\]></avatarMedium>", RegexOptions.IgnoreCase);
                if (!mAv.Success) return;
                string av = NormalizeAvatarUrl(mAv.Groups[1].Value);
                if (string.IsNullOrEmpty(av)) return;

                string steamName = "";
                Match mNm = Regex.Match(xml, @"<steamID><!\[CDATA\[([^\]]+)\]\]></steamID>", RegexOptions.IgnoreCase);
                if (mNm.Success) steamName = mNm.Groups[1].Value.Trim();

                Dictionary<string, object> updated;
                lock (cacheLock)
                {
                    if (!profileCache.ContainsKey(sid) || profileCache[sid] == null)
                        profileCache[sid] = new Dictionary<string, object>();
                    updated = profileCache[sid];
                    updated["steamAvatarUrl"] = av;
                    updated["avatar"] = av;
                    if (string.IsNullOrEmpty(GetStr(updated, "name")) && !string.IsNullOrEmpty(steamName))
                        updated["name"] = steamName;
                }
                SaveDiskCaches();
                if (string.Equals(sid, currentSteam64, StringComparison.OrdinalIgnoreCase))
                {
                    UpdateLoginButtonText();
                }
                PostToDash(new Dictionary<string, object>
                {
                    { "type", "profileUpdated" },
                    { "steam64", sid },
                    { "profile", updated }
                });
            }
            catch (Exception ex) { LogError("FetchSteamAvatarFallbackAsync", ex); }
        }

        private void HydrateMissingAvatarsAsync(IEnumerable<string> sids)
        {
            if (sids == null) return;
            List<string> list = new List<string>();
            foreach (string raw in sids)
            {
                if (string.IsNullOrEmpty(raw) || !Regex.IsMatch(raw, @"^7656119\d{10}$")) continue;
                Dictionary<string, object> cp = GetCachedProfile(raw);
                string exAv = cp != null ? NormalizeAvatarUrl(GetStr(cp, "steamAvatarUrl")) : "";
                if (string.IsNullOrEmpty(exAv) && cp != null) exAv = NormalizeAvatarUrl(GetStr(cp, "avatar"));
                if (!string.IsNullOrEmpty(exAv)) continue;
                lock (steamAvatarAttempted)
                {
                    if (steamAvatarAttempted.Contains(raw)) continue;
                }
                if (!list.Contains(raw)) list.Add(raw);
            }
            if (list.Count == 0) return;
            var _bgAv = Task.Run(async delegate
            {
                foreach (string sid in list)
                {
                    await FetchSteamAvatarFallbackAsync(sid);
                    await Task.Delay(250);
                }
            });
        }

        private void UpdateFetchAUButtonColor(string accentHex)
        {
            if (btnScrapeAU == null) return;
            userAccentHex = string.IsNullOrEmpty(accentHex) ? "#2962ff" : accentHex.Trim();
            Color pink = Color.FromArgb(236, 72, 153);
            Color target = pink;
            Color fg = Color.White;
            try
            {
                string h = userAccentHex.TrimStart('#');
                if (h.Length == 6)
                {
                    int r = Convert.ToInt32(h.Substring(0, 2), 16);
                    int g = Convert.ToInt32(h.Substring(2, 2), 16);
                    int b = Convert.ToInt32(h.Substring(4, 2), 16);
                    double dist = Math.Sqrt((r - pink.R) * (r - pink.R) + (g - pink.G) * (g - pink.G) + (b - pink.B) * (b - pink.B));
                    if (dist < 105.0)
                    {
                        target = Color.FromArgb(245, 158, 11);
                        fg = Color.FromArgb(15, 18, 28);
                    }
                }
            }
            catch { }
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(delegate { btnScrapeAU.BackColor = target; btnScrapeAU.ForeColor = fg; }));
            }
            else
            {
                btnScrapeAU.BackColor = target;
                btnScrapeAU.ForeColor = fg;
            }
        }

        private async Task HandleDashMessageAsync(Dictionary<string, object> msg)
        {
            string action = GetStr(msg, "action");
            if (action == "ready")
            {
                if (!string.IsNullOrEmpty(currentSteam64))
                {
                    if (currentMatches.Count > 0) PushDataToDash();
                    else await SyncUserAsync(false);
                }
                else
                {
                    PostToDash(new Dictionary<string, object> { { "type", "needLogin" } });
                }
            }
            else if (action == "splashDone")
            {
                FinishSplashAndShowMainUI();
            }
            else if (action == "forceSync")
            {
                await SyncUserAsync(true);
            }
            else if (action == "openLogin")
            {
                FinishSplashAndShowMainUI();
                EnterLoginMode();
            }
            else if (action == "setManualSteam64")
            {
                string raw = GetStr(msg, "steam64");
                string sid = ExtractSteam64FromText(raw);
                if (!string.IsNullOrEmpty(sid))
                {
                    await OnLoggedInDetectedAsync(sid, "");
                }
                else
                {
                    PostToDash(new Dictionary<string, object> { { "type", "error" }, { "text", "請輸入正確的 17 碼 Steam64 ID 或 Leetify 個人檔案網址" } });
                }
            }
            else if (action == "setApiKey")
            {
                string k = GetStr(msg, "apiKey").Trim();
                if (!string.IsNullOrEmpty(k))
                {
                    currentApiKey = k;
                    SaveSession();
                    await SyncUserAsync(true);
                }
            }
            else if (action == "openWeb")
            {
                string url = GetStr(msg, "url");
                bool split5050 = GetBool(msg, "split5050", false);
                if (split5050)
                {
                    SetSplitMode(0);
                }
                if (!string.IsNullOrEmpty(url) && leetifyReady && webLeetify.CoreWebView2 != null)
                {
                    webLeetify.CoreWebView2.Navigate(url);
                }
            }
            else if (action == "loadMatchDetails")
            {
                int idx = GetInt(msg, "matchIndex", 0);
                bool isFriend = GetBool(msg, "isFriend", false);
                currentMatchIndex = idx;
                await LoadAndDisplayMatchAsync(isFriend ? friendMatches : currentMatches, idx, false);
            }
            else if (action == "inspectPlayer" || action == "loadFriendMatches")
            {
                string fSid = ExtractSteam64FromText(GetStr(msg, "steam64"));
                string fName = GetStr(msg, "name");
                bool force = GetBool(msg, "force", false);
                bool silent = GetBool(msg, "silent", false);
                if (!string.IsNullOrEmpty(fSid))
                {
                    await InspectPlayerAsync(fSid, fName, force, silent);
                }
            }
            else if (action == "loadInspectorMatchDetails")
            {
                int idx = GetInt(msg, "matchIndex", 0);
                if (inspectorMatches != null && inspectorMatches.Count > 0)
                {
                    inspectorMatchIndex = idx;
                    await LoadInspectorMatchAsync(idx, false);
                }
            }
            else if (action == "closeInspector")
            {
                inspectorSid = "";
                inspectorName = "";
                inspectorSharedOnly = false;
                activeScraperIsInspector = false;
                viewingFriendSid = "";
                viewingFriendName = "";
                friendMatchesSharedOnly = false;
            }
            else if (action == "exitFriendView")
            {
                inspectorSid = "";
                inspectorName = "";
                inspectorSharedOnly = false;
                activeScraperIsInspector = false;
                viewingFriendSid = "";
                viewingFriendName = "";
                friendMatchesSharedOnly = false;
                currentMatchIndex = 0;
                PushDataToDash();
            }
            else if (action == "loadFriendsSummary")
            {
                object rawArr;
                List<string> sids = new List<string>();
                if (msg.TryGetValue("steam64s", out rawArr) && rawArr is object[])
                {
                    foreach (object o in (object[])rawArr)
                    {
                        string s = ExtractSteam64FromText(o == null ? "" : o.ToString());
                        if (!string.IsNullOrEmpty(s) && !sids.Contains(s)) sids.Add(s);
                    }
                }
                Dictionary<string, object> cachedMap = new Dictionary<string, object>();
                List<string> missing = new List<string>();
                foreach (string s in sids)
                {
                    Dictionary<string, object> cp = GetCachedProfile(s);
                    if (cp != null) cachedMap[s] = cp;
                    if (cp == null || !ProfileHasAU(cp)) missing.Add(s);
                }
                PostToDash(new Dictionary<string, object>
                {
                    { "type", "friendsSummaryLoaded" },
                    { "profiles", cachedMap }
                });
                HydrateMissingAvatarsAsync(sids);
                if (missing.Count > 0)
                {
                    int limit = missing.Count > 12 ? 12 : missing.Count;
                    List<string> toFetch = missing.GetRange(0, limit);
                    var _bgFriends = Task.Run(async delegate
                    {
                        foreach (string targetSid in toFetch)
                        {
                            try
                            {
                                int rem;
                                if (IsRateLimited(out rem)) break;
                                Dictionary<string, object> p = await FetchProfilePacedAsync(targetSid, false);
                                if (p != null)
                                {
                                    PostToDash(new Dictionary<string, object>
                                    {
                                        { "type", "profileUpdated" },
                                        { "steam64", targetSid },
                                        { "profile", p }
                                    });
                                }
                            }
                            catch { }
                        }
                    });
                }
            }
            else if (action == "loadOverallProfile")
            {
                string sid = GetStr(msg, "steam64");
                if (string.IsNullOrEmpty(sid)) sid = currentSteam64;
                bool force = GetBool(msg, "force", false);
                if (!string.IsNullOrEmpty(sid))
                {
                    Dictionary<string, object> cached = GetCachedProfile(sid);
                    if (!force && cached != null)
                    {
                        PostToDash(new Dictionary<string, object>
                        {
                            { "type", "overallProfileLoaded" },
                            { "steam64", sid },
                            { "profile", cached }
                        });
                    }

                    bool needsFetch = force || cached == null || !ProfileHasAU(cached) || !ProfileHasRichWebStats(cached);
                    if (needsFetch)
                    {
                        string targetSid = sid;
                        bool forceFetch = force;
                        var _bgProf = Task.Run(async delegate
                        {
                            try
                            {
                                Dictionary<string, object> prof = await FetchProfilePacedAsync(targetSid, forceFetch);
                                if (forceFetch || !ProfileHasAU(prof) || !ProfileHasRichWebStats(prof))
                                {
                                    int rem;
                                    if (!IsRateLimited(out rem))
                                    {
                                        Dictionary<string, object> scraped = await ScrapeSingleOfficialProfileAsync(targetSid, CancellationToken.None);
                                        if (scraped != null) prof = GetCachedProfile(targetSid) ?? scraped;
                                    }
                                }
                                if (prof != null)
                                {
                                    PostToDash(new Dictionary<string, object>
                                    {
                                        { "type", "overallProfileLoaded" },
                                        { "steam64", targetSid },
                                        { "profile", prof }
                                    });
                                }
                            }
                            catch { }
                        });
                    }
                }
            }
            else if (action == "setLang" || action == "setLanguage")
            {
                currentLang = GetStr(msg, "lang") == "en" ? "en" : "zh";
                ApplyToolbarLanguage();
                SaveSession();
            }
            else if (action == "setTrayPrefs")
            {
                minimizeToTray = GetBool(msg, "minimizeToTray", minimizeToTray);
                matchNotifyEnabled = GetBool(msg, "matchNotifyEnabled", matchNotifyEnabled);
                SaveSession();
            }
            else if (action == "copySharePng")
            {
                HandleCopySharePng(GetStr(msg, "dataUrl"));
            }
            else if (action == "getGsiStatus")
            {
                PushGsiStatusToDash("");
            }
            else if (action == "installGsiCfg")
            {
                bool pickFolder = GetBool(msg, "pickFolder", false);
                InstallCs2GsiConfig(pickFolder);
            }
            else if (action == "autoSyncExternalProfile")
            {
                string sid = ExtractSteam64FromText(GetStr(msg, "steam64"));
                bool force = GetBool(msg, "force", false);
                if (!string.IsNullOrEmpty(sid))
                {
                    Task ignoredExtAuto = AutoSyncExternalProfileAsync(sid, force);
                }
            }
            else if (action == "openGithubRepo")
            {
                if (leetifyReady && webLeetify.CoreWebView2 != null)
                {
                    SetSplitMode(2);
                    webLeetify.CoreWebView2.Navigate(GITHUB_REPO_URL);
                }
            }
            else if (action == "openGithubReleases")
            {
                if (leetifyReady && webLeetify.CoreWebView2 != null)
                {
                    SetSplitMode(2);
                    webLeetify.CoreWebView2.Navigate(GITHUB_REPO_URL + "/releases/latest");
                }
            }
            else if (action == "switchAccount")
            {
                await SwitchAccountAsync();
            }
            else if (action == "accentColorChanged")
            {
                UpdateFetchAUButtonColor(GetStr(msg, "hex"));
                bool lightMode = topBar != null && ((topBar.BackColor.R * 299 + topBar.BackColor.G * 587 + topBar.BackColor.B * 114) / 1000) > 165;
                Color idleNavBg = lightMode ? Color.FromArgb(228, 232, 240) : Color.FromArgb(36, 42, 56);
                Color idleNavFg = lightMode ? Color.FromArgb(30, 41, 59) : Color.FromArgb(215, 222, 236);
                Color activeNavBg = ParseHexColorOrDefault(userAccentHex, Color.FromArgb(41, 98, 255));
                Color activeNavFg = ((activeNavBg.R * 299 + activeNavBg.G * 587 + activeNavBg.B * 114) / 1000) > 160 ? Color.FromArgb(15, 23, 42) : Color.White;
                if (btnViewSplit != null) { btnViewSplit.BackColor = currentSplitMode == 0 ? activeNavBg : idleNavBg; btnViewSplit.ForeColor = currentSplitMode == 0 ? activeNavFg : idleNavFg; }
                if (btnViewTop != null) { btnViewTop.BackColor = currentSplitMode == 1 ? activeNavBg : idleNavBg; btnViewTop.ForeColor = currentSplitMode == 1 ? activeNavFg : idleNavFg; }
                if (btnViewBottom != null) { btnViewBottom.BackColor = currentSplitMode == 2 ? activeNavBg : idleNavBg; btnViewBottom.ForeColor = currentSplitMode == 2 ? activeNavFg : idleNavFg; }
            }
            else if (action == "setSyncInterval")
            {
                int mins = (int)Math.Round(GetDouble(msg, "minutes", 3));
                if (mins < 1) mins = 1;
                if (mins > 30) mins = 30;
                autoSyncMinutes = mins;
                if (autoSyncTimer != null)
                {
                    autoSyncTimer.Interval = autoSyncMinutes * 60 * 1000;
                    if (autoSyncEnabled && currentSplitMode == 1) { autoSyncTimer.Stop(); autoSyncTimer.Start(); }
                }
                SetStatus("自動同步間隔已更新為每 " + autoSyncMinutes + " 分鐘");
            }
            else if (action == "setAutoSync")
            {
                autoSyncEnabled = GetBool(msg, "enabled", true);
                if (autoSyncTimer != null)
                {
                    autoSyncTimer.Interval = autoSyncMinutes * 60 * 1000;
                    if (autoSyncEnabled && currentSplitMode == 1) { autoSyncTimer.Stop(); autoSyncTimer.Start(); }
                    else autoSyncTimer.Stop();
                }
                PostToDash(new Dictionary<string, object>
                {
                    { "type", "modeChanged" },
                    { "mode", currentSplitMode },
                    { "autoSyncRunning", autoSyncEnabled && currentSplitMode == 1 }
                });
                SetStatus(autoSyncEnabled ? (currentSplitMode == 1 ? ("已開啟每 " + autoSyncMinutes + " 分鐘自動同步最新對局") : "已開啟自動同步（目前模式暫停，切回數據模式自動恢復）") : "已關閉自動同步");
            }
            else if (action == "setTheme")
            {
                string t = GetStr(msg, "theme");
                string gbg = GetStr(msg, "glassBg");
                ApplyWindowTheme(t, gbg);
            }
            else if (action == "previewSplashStart")
            {
                topBar.Visible = false;
                split.Panel1Collapsed = false;
                split.Panel2Collapsed = true;
            }
            else if (action == "previewSplashEnd")
            {
                topBar.Visible = true;
                SetSplitMode(currentSplitMode);
            }
            else if (action == "pickSplashMedia")
            {
                string kind = GetStr(msg, "kind");
                PickSplashMediaFile(kind);
            }
            else if (action == "searchGifs")
            {
                string q = GetStr(msg, "query");
                await SearchTenorGifsAsync(q);
            }
            else if (action == "resolveTenorUrl")
            {
                string u = GetStr(msg, "url");
                string kind = GetStr(msg, "kind");
                await ResolveTenorUrlAsync(u, kind);
            }
            else if (action == "splashMediaMeta")
            {
                int durMs = 0;
                if (msg.ContainsKey("durationMs")) int.TryParse(Convert.ToString(msg["durationMs"]), out durMs);
                ExtendSplashFallbackTimer(durMs);
            }
            else if (action == "savePrefs")
            {
                try
                {
                    string json = GetStr(msg, "json");
                    if (!string.IsNullOrWhiteSpace(json))
                    {
                        WriteAllTextAtomic(prefsPath, json, new UTF8Encoding(false));
                    }
                }
                catch (Exception ex) { LogError("savePrefs", ex); }
            }
            else if (action == "loadPrefs")
            {
                try
                {
                    string json = File.Exists(prefsPath) ? File.ReadAllText(prefsPath, Encoding.UTF8) : "";
                    PostToDash(new Dictionary<string, object>
                    {
                        { "type", "prefsLoaded" },
                        { "json", json ?? "" }
                    });
                }
                catch (Exception ex) { LogError("loadPrefs", ex); }
            }
            else if (action == "setAutoUpdate")
            {
                autoUpdateEnabled = GetBool(msg, "enabled", false);
                SaveSession();
                PushUpdateStateToDash(autoUpdateEnabled ? "已開啟啟動時自動更新" : "已切換為僅手動更新模式");
                SetStatus(autoUpdateEnabled ? "已開啟啟動時自動更新" : "已關閉自動更新（可隨時手動更新）");
            }
            else if (action == "getUpdateState")
            {
                PushUpdateStateToDash("");
            }
            else if (action == "checkUpdates")
            {
                await CheckForUpdatesAsync(false);
            }
            else if (action == "applyUpdate")
            {
                await ApplyGitUpdateAsync();
            }
        }

        private static bool ProfileHasRichWebStats(Dictionary<string, object> p)
        {
            if (p == null) return false;
            return p.ContainsKey("kdRatio") || p.ContainsKey("flashbangThrown") || p.ContainsKey("leetifyRatingCategories");
        }

        private void ApplyToolbarLanguage()
        {
            bool en = currentLang == "en";
            if (btnLogin != null && string.IsNullOrEmpty(currentSteam64)) btnLogin.Text = en ? "Login Leetify" : "登入 Leetify";
            if (btnSwitchAccount != null) btnSwitchAccount.Text = en ? "Switch Account" : "切換帳號";
            if (btnManualSync != null) btnManualSync.Text = "↻";
            if (btnScrapeAU != null) btnScrapeAU.Text = en ? "Fetch A/U" : "補抓官方 A/U";
            if (btnViewSplit != null) btnViewSplit.Text = "◫";
            if (btnViewTop != null) btnViewTop.Text = en ? "Stats" : "數據模式";
            if (btnViewBottom != null) btnViewBottom.Text = en ? "Web" : "網頁模式";
            if (btnOpenMatches != null) btnOpenMatches.Text = en ? "Matches" : "對局列表";
            if (navTip != null)
            {
                if (btnManualSync != null) navTip.SetToolTip(btnManualSync, en ? "Refresh" : "手動重整");
                if (btnViewSplit != null) navTip.SetToolTip(btnViewSplit, en ? "Split 50/50" : "左右 50/50");
                if (btnReloadWeb != null) navTip.SetToolTip(btnReloadWeb, en ? "Reload" : "重整網頁");
            }
            if (lblStatus != null && !string.IsNullOrEmpty(lastStatusRaw))
            {
                lblStatus.Text = en ? TranslateStatusToEn(lastStatusRaw) : lastStatusRaw;
            }
            UpdateTrayLanguage();
        }

        private void HandleCopySharePng(string dataUrl)
        {
            try
            {
                if (string.IsNullOrEmpty(dataUrl))
                {
                    PostToDash(new Dictionary<string, object> { { "type", "sharePngResult" }, { "ok", false }, { "text", "圖片資料為空" } });
                    return;
                }
                int idx = dataUrl.IndexOf("base64,", StringComparison.OrdinalIgnoreCase);
                string b64 = idx >= 0 ? dataUrl.Substring(idx + 7) : dataUrl;
                byte[] bytes = Convert.FromBase64String(b64);
                Action copyAct = delegate
                {
                    using (MemoryStream ms = new MemoryStream(bytes))
                    using (Image img = Image.FromStream(ms))
                    using (Bitmap bmp = new Bitmap(img))
                    {
                        Clipboard.SetImage(bmp);
                    }
                };
                if (this.InvokeRequired) this.Invoke(copyAct);
                else copyAct();

                PostToDash(new Dictionary<string, object> { { "type", "sharePngResult" }, { "ok", true } });
                SetStatus("已複製戰績分享圖卡 PNG 至剪貼簿");
            }
            catch (Exception ex)
            {
                PostToDash(new Dictionary<string, object> { { "type", "sharePngResult" }, { "ok", false }, { "text", "複製圖卡失敗：" + ex.Message } });
            }
        }

        private static string ComputeFileSha256Hex(string filePath)
        {
            try
            {
                if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return "";
                using (SHA256 sha = SHA256.Create())
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    byte[] hash = sha.ComputeHash(fs);
                    StringBuilder sb = new StringBuilder(hash.Length * 2);
                    for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                    return sb.ToString();
                }
            }
            catch { return ""; }
        }

        private string DetectCs2CfgDirectory()
        {
            List<string> roots = new List<string>();
            try
            {
                object r1 = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null);
                if (r1 != null) roots.Add(r1.ToString().Replace('/', '\\'));
            }
            catch { }
            try
            {
                object r2 = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null);
                if (r2 != null) roots.Add(r2.ToString().Replace('/', '\\'));
            }
            catch { }
            try
            {
                object r3 = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam", "InstallPath", null);
                if (r3 != null) roots.Add(r3.ToString().Replace('/', '\\'));
            }
            catch { }

            string[] commonDrives = new string[] { "C:", "D:", "E:", "F:", "G:" };
            for (int d = 0; d < commonDrives.Length; d++)
            {
                roots.Add(commonDrives[d] + @"\Program Files (x86)\Steam");
                roots.Add(commonDrives[d] + @"\Steam");
                roots.Add(commonDrives[d] + @"\SteamLibrary");
            }

            HashSet<string> libraries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < roots.Count; i++)
            {
                string st = (roots[i] ?? "").Trim().TrimEnd('\\');
                if (string.IsNullOrEmpty(st)) continue;
                libraries.Add(st);
                try
                {
                    string vdf = Path.Combine(st, @"steamapps\libraryfolders.vdf");
                    if (File.Exists(vdf))
                    {
                        string content = File.ReadAllText(vdf, Encoding.UTF8);
                        MatchCollection ms = Regex.Matches(content, "\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase);
                        foreach (Match m in ms)
                        {
                            string lp = m.Groups[1].Value.Replace("\\\\", "\\").Trim().TrimEnd('\\');
                            if (!string.IsNullOrEmpty(lp)) libraries.Add(lp);
                        }
                    }
                }
                catch { }
            }

            foreach (string lib in libraries)
            {
                string cfgDir = Path.Combine(lib, @"steamapps\common\Counter-Strike Global Offensive\game\csgo\cfg");
                if (Directory.Exists(cfgDir)) return cfgDir;
            }
            return "";
        }

        private void PushGsiStatusToDash(string message)
        {
            string cfgDir = DetectCs2CfgDirectory();
            string cfgFile = string.IsNullOrEmpty(cfgDir) ? "" : Path.Combine(cfgDir, "gamestate_integration_leetifystats.cfg");
            bool installed = !string.IsNullOrEmpty(cfgFile) && File.Exists(cfgFile);
            PostToDash(new Dictionary<string, object>
            {
                { "type", "gsiStatus" },
                { "listening", gsiRunning },
                { "port", GSI_PORT },
                { "cfgInstalled", installed },
                { "cfgPath", installed ? cfgFile : cfgDir },
                { "text", currentLang == "en" ? TranslateStatusToEn(message ?? "") : (message ?? "") }
            });
        }

        private void InstallCs2GsiConfig(bool forcePickFolder)
        {
            try
            {
                string cfgDir = forcePickFolder ? "" : DetectCs2CfgDirectory();
                if (string.IsNullOrEmpty(cfgDir))
                {
                    using (FolderBrowserDialog fbd = new FolderBrowserDialog())
                    {
                        fbd.Description = currentLang == "en"
                            ? "Select CS2 cfg folder (...\\Counter-Strike Global Offensive\\game\\csgo\\cfg)"
                            : "請選擇 CS2 的 cfg 資料夾（...\\Counter-Strike Global Offensive\\game\\csgo\\cfg）";
                        if (fbd.ShowDialog(this) != DialogResult.OK || string.IsNullOrEmpty(fbd.SelectedPath))
                        {
                            PushGsiStatusToDash("已取消選擇 CS2 cfg 資料夾");
                            return;
                        }
                        cfgDir = fbd.SelectedPath;
                    }
                }

                string cfgPath = Path.Combine(cfgDir, "gamestate_integration_leetifystats.cfg");
                string cfgContent =
                    "\"LeetifyStatsPC Official GSI\"\r\n" +
                    "{\r\n" +
                    "  \"uri\" \"http://127.0.0.1:" + GSI_PORT.ToString() + "/\"\r\n" +
                    "  \"timeout\" \"5.0\"\r\n" +
                    "  \"buffer\" \"0.1\"\r\n" +
                    "  \"throttle\" \"0.5\"\r\n" +
                    "  \"heartbeat\" \"30.0\"\r\n" +
                    "  \"data\"\r\n" +
                    "  {\r\n" +
                    "    \"provider\" \"1\"\r\n" +
                    "    \"map\" \"1\"\r\n" +
                    "    \"round\" \"1\"\r\n" +
                    "    \"player_id\" \"1\"\r\n" +
                    "    \"player_state\" \"1\"\r\n" +
                    "    \"player_match_stats\" \"1\"\r\n" +
                    "  }\r\n" +
                    "}\r\n";

                File.WriteAllText(cfgPath, cfgContent, new UTF8Encoding(false));
                PushGsiStatusToDash("已成功安裝 CS2 GSI 設定檔！重開 CS2 後即自動啟用即時比分與完賽同步。");
                SetStatus("已安裝 CS2 GSI 設定檔：" + cfgPath);
            }
            catch (Exception ex)
            {
                PushGsiStatusToDash("安裝 CS2 GSI 設定檔失敗：" + ex.Message);
            }
        }

        private void StartGsiListener()
        {
            if (gsiRunning) return;
            try
            {
                gsiCts = new CancellationTokenSource();
                gsiListener = new TcpListener(IPAddress.Loopback, GSI_PORT);
                gsiListener.Start();
                gsiRunning = true;
                CancellationToken ct = gsiCts.Token;
                Task.Run(async delegate { await GsiAcceptLoopAsync(ct); });
            }
            catch
            {
                gsiRunning = false;
            }
        }

        private void StopGsiListener()
        {
            gsiRunning = false;
            try { if (gsiCts != null) gsiCts.Cancel(); } catch { }
            try { if (gsiListener != null) gsiListener.Stop(); } catch { }
        }

        private async Task GsiAcceptLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested && gsiRunning)
            {
                bool failed = false;
                try
                {
                    TcpClient client = await gsiListener.AcceptTcpClientAsync();
                    var _ = Task.Run(async delegate { await HandleGsiClientAsync(client); });
                }
                catch
                {
                    if (ct.IsCancellationRequested || !gsiRunning) break;
                    failed = true;
                }
                if (failed)
                {
                    try { await Task.Delay(300, ct); } catch { break; }
                }
            }
        }

        private static string ReadAsciiLine(NetworkStream stream)
        {
            MemoryStream ms = new MemoryStream();
            while (true)
            {
                int b = stream.ReadByte();
                if (b < 0) break;
                if (b == '\n') break;
                if (b != '\r') ms.WriteByte((byte)b);
                if (ms.Length > 8192) break;
            }
            return Encoding.ASCII.GetString(ms.ToArray());
        }

        private async Task HandleGsiClientAsync(TcpClient client)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = 4000;
                    client.SendTimeout = 4000;
                    using (NetworkStream ns = client.GetStream())
                    {
                        string reqLine = ReadAsciiLine(ns);
                        if (string.IsNullOrEmpty(reqLine)) return;

                        int contentLength = 0;
                        bool expectContinue = false;
                        while (true)
                        {
                            string hdr = ReadAsciiLine(ns);
                            if (string.IsNullOrEmpty(hdr)) break;
                            int colon = hdr.IndexOf(':');
                            if (colon > 0)
                            {
                                string k = hdr.Substring(0, colon).Trim();
                                string v = hdr.Substring(colon + 1).Trim();
                                if (string.Equals(k, "Content-Length", StringComparison.OrdinalIgnoreCase))
                                {
                                    int.TryParse(v, out contentLength);
                                }
                                else if (string.Equals(k, "Expect", StringComparison.OrdinalIgnoreCase) &&
                                         v.IndexOf("100-continue", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    expectContinue = true;
                                }
                            }
                        }

                        if (expectContinue)
                        {
                            byte[] cont = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
                            await ns.WriteAsync(cont, 0, cont.Length);
                            await ns.FlushAsync();
                        }

                        string body = "";
                        if (contentLength > 0 && contentLength < 1024 * 1024)
                        {
                            byte[] buf = new byte[contentLength];
                            int got = 0;
                            while (got < contentLength)
                            {
                                int n = await ns.ReadAsync(buf, got, contentLength - got);
                                if (n <= 0) break;
                                got += n;
                            }
                            body = Encoding.UTF8.GetString(buf, 0, got);
                        }

                        byte[] respBytes = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\nContent-Length: 2\r\nConnection: close\r\n\r\nOK");
                        await ns.WriteAsync(respBytes, 0, respBytes.Length);
                        await ns.FlushAsync();

                        if (!string.IsNullOrEmpty(body))
                        {
                            ProcessGsiPayload(body);
                        }
                    }
                }
                catch (Exception ex) { LogError("HandleGsiClientAsync", ex); }
            }
        }

        private void ProcessGsiPayload(string json)
        {
            try
            {
                Dictionary<string, object> root = jss.DeserializeObject(json) as Dictionary<string, object>;
                if (root == null) return;

                Dictionary<string, object> map = root.ContainsKey("map") ? root["map"] as Dictionary<string, object> : null;
                Dictionary<string, object> round = root.ContainsKey("round") ? root["round"] as Dictionary<string, object> : null;
                Dictionary<string, object> player = root.ContainsKey("player") ? root["player"] as Dictionary<string, object> : null;

                if (map == null)
                {
                    gsiCurRoundNum = -1;
                    gsiRoundStartDeaths = 0;
                    gsiRoundStartAssists = 0;
                    gsiLastRoundPhase = "";
                    gsiLastMapName = "";
                    gsiLastCompletedRound = null;
                    if (!string.IsNullOrEmpty(lastGsiSig))
                    {
                        lastGsiSig = "";
                        lastGsiMapPhase = "";
                        PostToDash(new Dictionary<string, object> { { "type", "gsiState" }, { "active", false } });
                    }
                    return;
                }

                string mapName = GetStr(map, "name");
                string mapMode = GetStr(map, "mode");
                string mapPhase = GetStr(map, "phase").ToLowerInvariant();
                int roundNum = GetInt(map, "round", 0);
                Dictionary<string, object> ctObj = map.ContainsKey("team_ct") ? map["team_ct"] as Dictionary<string, object> : null;
                Dictionary<string, object> tObj = map.ContainsKey("team_t") ? map["team_t"] as Dictionary<string, object> : null;
                int ctScore = GetInt(ctObj, "score", 0);
                int tScore = GetInt(tObj, "score", 0);
                string roundPhase = GetStr(round, "phase").ToLowerInvariant();
                string roundWinTeam = GetStr(round, "win_team").ToUpperInvariant();

                string pName = GetStr(player, "name");
                string pTeam = GetStr(player, "team").ToUpperInvariant();
                Dictionary<string, object> pStats = player != null && player.ContainsKey("match_stats") ? player["match_stats"] as Dictionary<string, object> : null;
                Dictionary<string, object> pState = player != null && player.ContainsKey("state") ? player["state"] as Dictionary<string, object> : null;
                int kills = GetInt(pStats, "kills", 0);
                int deaths = GetInt(pStats, "deaths", 0);
                int assists = GetInt(pStats, "assists", 0);
                int mvps = GetInt(pStats, "mvps", 0);
                int hp = GetInt(pState, "health", 0);
                int equip = GetInt(pState, "equip_value", 0);
                int roundKills = GetInt(pState, "round_kills", 0);
                int roundKillHs = GetInt(pState, "round_killhs", 0);
                int roundTotalDmg = GetInt(pState, "round_totaldmg", -1);

                // Reset round tracking on map change or warmup; retain gsiLastCompletedRound across active rounds
                if (!string.Equals(mapName, gsiLastMapName, StringComparison.OrdinalIgnoreCase) || mapPhase == "warmup")
                {
                    gsiCurRoundNum = -1;
                    gsiRoundStartDeaths = deaths;
                    gsiRoundStartAssists = assists;
                    gsiLastRoundPhase = "";
                    gsiLastCompletedRound = null;
                }
                else
                {
                    if ((roundPhase == "freezetime" || roundNum != gsiCurRoundNum) && roundPhase != "over")
                    {
                        gsiRoundStartDeaths = deaths;
                        gsiRoundStartAssists = assists;
                        gsiCurRoundNum = roundNum;
                    }
                    else if (roundPhase == "over" && gsiLastRoundPhase != "over")
                    {
                        int completedRoundNum = Math.Max(1, roundNum > 0 ? roundNum : (ctScore + tScore));
                        string roundRes = (!string.IsNullOrEmpty(roundWinTeam) && !string.IsNullOrEmpty(pTeam))
                            ? (roundWinTeam == pTeam ? "WIN" : "LOSS")
                            : "N/A";
                        int rDeaths = Math.Max(0, deaths - gsiRoundStartDeaths);
                        int rAssists = Math.Max(0, assists - gsiRoundStartAssists);
                        gsiLastCompletedRound = new Dictionary<string, object>
                        {
                            { "round", completedRoundNum },
                            { "result", roundRes },
                            { "winTeam", roundWinTeam },
                            { "ctScore", ctScore },
                            { "tScore", tScore },
                            { "kills", roundKills },
                            { "deaths", rDeaths },
                            { "assists", rAssists },
                            { "damage", roundTotalDmg >= 0 ? (object)roundTotalDmg : null },
                            { "headshots", roundKillHs },
                            { "utilityDamage", null }
                        };
                    }
                }
                gsiLastRoundPhase = roundPhase;
                gsiLastMapName = mapName;

                // Schedule automatic post-match Leetify sync when CS2 match finishes
                if (mapPhase == "gameover" && lastGsiMapPhase != "gameover" && !gsiPostMatchSyncScheduled)
                {
                    gsiPostMatchSyncScheduled = true;
                    Task.Run(async delegate
                    {
                        try
                        {
                            await Task.Delay(25000);
                            if (!string.IsNullOrEmpty(currentSteam64))
                            {
                                this.BeginInvoke(new Action(async delegate { await SyncUserAsync(true); }));
                            }
                            await Task.Delay(50000);
                            if (!string.IsNullOrEmpty(currentSteam64))
                            {
                                this.BeginInvoke(new Action(async delegate { await SyncUserAsync(true); }));
                            }
                        }
                        catch { }
                    });
                }
                else if (mapPhase == "live" || mapPhase == "warmup")
                {
                    gsiPostMatchSyncScheduled = false;
                }
                lastGsiMapPhase = mapPhase;

                string sig = mapName + "|" + mapPhase + "|" + roundPhase + "|" + roundWinTeam + "|" + roundNum.ToString() + "|" + ctScore.ToString() + ":" + tScore.ToString() + "|" + kills.ToString() + "/" + deaths.ToString() + "/" + assists.ToString() + "|" + hp.ToString();
                if (sig == lastGsiSig && (DateTime.UtcNow - lastGsiPushUtc).TotalMilliseconds < 1200) return;
                lastGsiSig = sig;
                lastGsiPushUtc = DateTime.UtcNow;

                PostToDash(new Dictionary<string, object>
                {
                    { "type", "gsiState" },
                    { "active", true },
                    { "map", mapName },
                    { "mode", mapMode },
                    { "phase", mapPhase },
                    { "roundPhase", roundPhase },
                    { "roundWinTeam", roundWinTeam },
                    { "round", roundNum },
                    { "ctScore", ctScore },
                    { "tScore", tScore },
                    { "playerName", pName },
                    { "playerTeam", pTeam },
                    { "kills", kills },
                    { "deaths", deaths },
                    { "assists", assists },
                    { "mvps", mvps },
                    { "health", hp },
                    { "equipValue", equip },
                    { "roundKills", roundKills },
                    { "roundKillHs", roundKillHs },
                    { "roundTotalDmg", roundTotalDmg >= 0 ? (object)roundTotalDmg : null },
                    { "prevRound", gsiLastCompletedRound }
                });
            }
            catch { }
        }

        private void EnsureDefaultPrefsFile()
        {
            try
            {
                if (!File.Exists(prefsPath))
                {
                    string defJson = "{\"themeMode\":\"dark\",\"accent1\":\"#2962ff\",\"glassBg\":\"#0b1120\",\"lang\":\"zh\",\"autoSync\":true,\"syncIntervalMin\":3,\"autoUpdate\":false,\"splash\":{\"mode\":\"bw\",\"duration\":3000,\"url\":\"\",\"fileName\":\"\"}}";
                    WriteAllTextAtomic(prefsPath, defJson, new UTF8Encoding(false));
                }
            }
            catch (Exception ex) { LogError("EnsureDefaultPrefsFile", ex); }
        }

        private static string ComputeTextSha256Hex(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2"));
                return sb.ToString();
            }
        }

        private static void WriteAllTextAtomic(string path, string content, Encoding encoding)
        {
            string tmpPath = path + ".tmp." + Process.GetCurrentProcess().Id + "." + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(tmpPath, content, encoding);
                if (File.Exists(path))
                {
                    try
                    {
                        File.Replace(tmpPath, path, null, true);
                    }
                    catch
                    {
                        File.Delete(path);
                        File.Move(tmpPath, path);
                    }
                }
                else
                {
                    File.Move(tmpPath, path);
                }
            }
            catch
            {
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { }
                throw;
            }
        }

        private static string SanitizeLogText(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return "";
            string s = Regex.Replace(msg, @"Bearer\s+[A-Za-z0-9\-_\.=]+", "Bearer [REDACTED]", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"eyJ[A-Za-z0-9\-_]{12,}\.[A-Za-z0-9\-_]{12,}\.[A-Za-z0-9\-_]{6,}", "[JWT_REDACTED]");
            s = Regex.Replace(s, @"(_leetify_key|apiKey|api_key)\s*[:=]\s*[^\s,;""']+", "$1=[REDACTED]", RegexOptions.IgnoreCase);
            return s.Replace("\r", " ").Replace("\n", " ");
        }

        private void LogError(string tag, Exception ex)
        {
            if (string.IsNullOrEmpty(errorLogPath)) return;
            try
            {
                lock (logLock)
                {
                    if (File.Exists(errorLogPath) && new FileInfo(errorLogPath).Length > 1024 * 1024)
                    {
                        string oldLog = errorLogPath + ".old";
                        try
                        {
                            if (File.Exists(oldLog)) File.Delete(oldLog);
                            File.Move(errorLogPath, oldLog);
                        }
                        catch { }
                    }
                    string detail = ex != null ? (ex.GetType().Name + ": " + SanitizeLogText(ex.Message)) : "Unknown error";
                    string line = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] [" + tag + "] " + detail + Environment.NewLine;
                    File.AppendAllText(errorLogPath, line, new UTF8Encoding(false));
                }
            }
            catch { }
        }

        private static bool IsDirectoryWritable(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return false;
            string testPath = Path.Combine(dir, ".update_perm_test_" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (FileStream fs = new FileStream(testPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    fs.WriteByte(0);
                }
                File.Delete(testPath);
                return true;
            }
            catch
            {
                try { if (File.Exists(testPath)) File.Delete(testPath); } catch { }
                return false;
            }
        }

        private void PushUpdateStateToDash(string statusText)
        {
            bool writable = IsDirectoryWritable(appDir);
            string relUrl = string.IsNullOrEmpty(pendingRemoteSha)
                ? (GITHUB_REPO_URL + "/releases/latest")
                : (GITHUB_REPO_URL + "/releases/tag/" + pendingRemoteSha);
            PostToDash(new Dictionary<string, object>
            {
                { "type", "updateStatus" },
                { "currentVersion", APP_VERSION },
                { "autoUpdateEnabled", autoUpdateEnabled },
                { "hasUpdate", pendingHasUpdate },
                { "latestTag", pendingRemoteSha ?? "" },
                { "latestBuildId", pendingBuildId ?? "" },
                { "isHotfix", pendingIsHotfix },
                { "checking", isCheckingUpdate },
                { "applying", isApplyingUpdate },
                { "needsElevation", !writable },
                { "releaseUrl", relUrl },
                { "statusText", currentLang == "en" ? TranslateStatusToEn(statusText) : (statusText ?? "") },
                { "repoUrl", GITHUB_REPO_URL }
            });
        }

        private static string GetLatestReleaseApiUrl()
        {
            return GITHUB_REPO_URL.Replace("github.com/", "api.github.com/repos/") + "/releases/latest";
        }

        private static string GetLatestReleaseZipFallbackUrl()
        {
            return GITHUB_REPO_URL + "/releases/latest/download/aa_Download_This_LeetifyStatsPC.zip";
        }

        private async Task CheckForUpdatesAsync(bool isAuto)
        {
            if (isCheckingUpdate || isApplyingUpdate) return;
            isCheckingUpdate = true;
            PushUpdateStateToDash("正在檢查 GitHub 最新 Release...");
            if (!isAuto) SetStatus("正在檢查 GitHub 更新...");

            try
            {
                string remoteTag = "";
                string zipUrl = GetLatestReleaseZipFallbackUrl();
                string remoteDashSha = "";
                string remoteExeSha = "";
                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, GetLatestReleaseApiUrl()))
                {
                    req.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
                    using (HttpResponseMessage resp = await http.SendAsync(req))
                    {
                        if (resp.IsSuccessStatusCode)
                        {
                            string body = await resp.Content.ReadAsStringAsync();
                            Dictionary<string, object> obj = jss.DeserializeObject(body) as Dictionary<string, object>;
                            if (obj != null)
                            {
                                remoteTag = GetStr(obj, "tag_name").Trim();
                                object assetsObj;
                                if (obj.TryGetValue("assets", out assetsObj) && assetsObj is object[])
                                {
                                    foreach (object a in (object[])assetsObj)
                                    {
                                        Dictionary<string, object> am = a as Dictionary<string, object>;
                                        if (am == null) continue;
                                        string aname = GetStr(am, "name");
                                        string aurl = GetStr(am, "browser_download_url");
                                        string adigest = GetStr(am, "digest").Trim();
                                        if (adigest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                                            adigest = adigest.Substring(7).Trim();

                                        if (string.Equals(aname, "dashboard.html", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(adigest))
                                            remoteDashSha = adigest;
                                        else if (string.Equals(aname, "LeetifyStatsPC.exe", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(adigest))
                                            remoteExeSha = adigest;

                                        if (!string.IsNullOrEmpty(aurl) && aname.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                                        {
                                            if (aname.IndexOf("Download_This", StringComparison.OrdinalIgnoreCase) >= 0 || zipUrl == GetLatestReleaseZipFallbackUrl())
                                                zipUrl = aurl;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }

                isCheckingUpdate = false;
                if (string.IsNullOrEmpty(remoteTag))
                {
                    PushUpdateStateToDash("無法連線至 GitHub 檢查更新（請確認網路狀態）");
                    if (!isAuto) SetStatus("檢查更新失敗");
                    return;
                }

                string localDashSha = ComputeFileSha256Hex(Path.Combine(appDir, "dashboard.html"));
                string localExeSha = ComputeFileSha256Hex(Application.ExecutablePath);
                bool tagDiff = !string.Equals(remoteTag, APP_VERSION, StringComparison.OrdinalIgnoreCase);
                bool dashDiff = !string.IsNullOrEmpty(remoteDashSha) && !string.IsNullOrEmpty(localDashSha) && !string.Equals(remoteDashSha, localDashSha, StringComparison.OrdinalIgnoreCase);
                bool exeDiff = !string.IsNullOrEmpty(remoteExeSha) && !string.IsNullOrEmpty(localExeSha) && !string.Equals(remoteExeSha, localExeSha, StringComparison.OrdinalIgnoreCase);
                bool foundNew = tagDiff || dashDiff || exeDiff;

                string shortHash = !string.IsNullOrEmpty(remoteDashSha) && remoteDashSha.Length >= 7
                    ? remoteDashSha.Substring(0, 7)
                    : (!string.IsNullOrEmpty(remoteExeSha) && remoteExeSha.Length >= 7 ? remoteExeSha.Substring(0, 7) : "");

                pendingRemoteSha = remoteTag;
                pendingBuildId = string.IsNullOrEmpty(shortHash) ? remoteTag : (remoteTag + "-" + shortHash);
                pendingIsHotfix = !tagDiff && foundNew;
                pendingDownloadUrl = zipUrl;
                pendingExpectedDashSha = remoteDashSha;
                pendingExpectedExeSha = remoteExeSha;
                pendingHasUpdate = foundNew;

                if (foundNew)
                {
                    string lbl = pendingIsHotfix ? (remoteTag + " 熱修更新") : remoteTag;
                    PushUpdateStateToDash("發現 GitHub 新版本（" + lbl + "），點擊即可保留本機資料一鍵升級");
                    SetStatus("發現 GitHub 新版本 " + lbl);
                    if (isAuto && autoUpdateEnabled)
                    {
                        await ApplyGitUpdateAsync();
                    }
                }
                else
                {
                    PushUpdateStateToDash("目前已是最新版本（" + remoteTag + "），仍可手動重新同步程式檔");
                    if (!isAuto) SetStatus("檢查完成：目前已是最新版本（" + remoteTag + "）");
                }
            }
            catch (Exception ex)
            {
                isCheckingUpdate = false;
                PushUpdateStateToDash("檢查更新失敗：" + ex.Message);
                if (!isAuto) SetStatus("檢查更新失敗");
            }
        }

        private async Task ApplyGitUpdateAsync()
        {
            if (isApplyingUpdate) return;
            isApplyingUpdate = true;
            PushUpdateStateToDash("正在從 GitHub Release 解析並下載最新套件（無需系統管理員或 Git）...");
            SetStatus("正在從 GitHub 下載更新套件...");

            try
            {
                string dlUrl = pendingDownloadUrl;
                if (string.IsNullOrEmpty(dlUrl) || string.IsNullOrEmpty(pendingExpectedDashSha) || string.IsNullOrEmpty(pendingExpectedExeSha))
                {
                    try
                    {
                        using (HttpRequestMessage metaReq = new HttpRequestMessage(HttpMethod.Get, GetLatestReleaseApiUrl()))
                        {
                            metaReq.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
                            using (HttpResponseMessage metaResp = await http.SendAsync(metaReq))
                            {
                                if (metaResp.IsSuccessStatusCode)
                                {
                                    string metaBody = await metaResp.Content.ReadAsStringAsync();
                                    Dictionary<string, object> metaObj = jss.DeserializeObject(metaBody) as Dictionary<string, object>;
                                    if (metaObj != null)
                                    {
                                        string tag = GetStr(metaObj, "tag_name").Trim();
                                        if (!string.IsNullOrEmpty(tag)) pendingRemoteSha = tag;
                                        object assetsObj;
                                        if (metaObj.TryGetValue("assets", out assetsObj) && assetsObj is object[])
                                        {
                                            foreach (object a in (object[])assetsObj)
                                            {
                                                Dictionary<string, object> am = a as Dictionary<string, object>;
                                                if (am == null) continue;
                                                string aname = GetStr(am, "name");
                                                string aurl = GetStr(am, "browser_download_url");
                                                string adigest = GetStr(am, "digest").Trim();
                                                if (adigest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                                                    adigest = adigest.Substring(7).Trim();

                                                if (string.Equals(aname, "dashboard.html", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(adigest))
                                                    pendingExpectedDashSha = adigest;
                                                else if (string.Equals(aname, "LeetifyStatsPC.exe", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(adigest))
                                                    pendingExpectedExeSha = adigest;

                                                if (string.IsNullOrEmpty(dlUrl) && !string.IsNullOrEmpty(aurl) && aname.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                                                {
                                                    dlUrl = aurl;
                                                    if (aname.IndexOf("Download_This", StringComparison.OrdinalIgnoreCase) >= 0) { }
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                    catch (Exception metaEx) { LogError("ApplyGitUpdateAsync.Meta", metaEx); }
                }
                if (string.IsNullOrEmpty(dlUrl)) dlUrl = GetLatestReleaseZipFallbackUrl();
                pendingDownloadUrl = dlUrl;

                string zipPath = Path.Combine(Path.GetTempPath(), "LeetifyStatsPC_Update_" + DateTime.UtcNow.Ticks.ToString() + ".zip");
                string stageDir = Path.Combine(Path.GetTempPath(), "LeetifyStatsPC_Stage_" + DateTime.UtcNow.Ticks.ToString());
                string verifyDir = Path.Combine(Path.GetTempPath(), "LeetifyStatsPC_Verify_" + DateTime.UtcNow.Ticks.ToString());

                using (HttpClient dlHttp = new HttpClient())
                {
                    dlHttp.Timeout = TimeSpan.FromSeconds(90);
                    dlHttp.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "LeetifyStatsPC/4.0");
                    using (HttpResponseMessage resp = await dlHttp.GetAsync(dlUrl))
                    {
                        resp.EnsureSuccessStatusCode();
                        byte[] bytes = await resp.Content.ReadAsByteArrayAsync();
                        if (bytes == null || bytes.Length < 10000 || bytes[0] != 0x50 || bytes[1] != 0x4B)
                        {
                            throw new Exception("Downloaded update package is invalid or incomplete.");
                        }
                        File.WriteAllBytes(zipPath, bytes);
                    }
                }

                // Verify SHA-256 digests of LeetifyStatsPC.exe and dashboard.html before touching any existing file
                bool verifyOk = false;
                string verifyErrZh = "更新檔 SHA-256 驗證失敗，已中止更新並清除暫存檔（未覆蓋任何程式檔案）。";
                string verifyErrEn = "Update SHA-256 verification failed. Update aborted and temp files removed (no files were overwritten).";
                try
                {
                    if (string.IsNullOrEmpty(pendingExpectedDashSha) || string.IsNullOrEmpty(pendingExpectedExeSha))
                    {
                        verifyErrZh = "缺少預期的 SHA-256 雜湊值（GitHub Release digest），已中止更新並清除暫存檔。";
                        verifyErrEn = "Missing expected SHA-256 digest from GitHub Release. Update aborted and temp files removed.";
                        LogError("ApplyGitUpdateAsync.Verify", new InvalidOperationException("Missing expected release asset SHA-256 digest."));
                    }
                    else
                    {
                        ZipFile.ExtractToDirectory(zipPath, verifyDir);
                        string[] exeMatches = Directory.GetFiles(verifyDir, "LeetifyStatsPC.exe", SearchOption.AllDirectories);
                        string[] dashMatches = Directory.GetFiles(verifyDir, "dashboard.html", SearchOption.AllDirectories);
                        if (exeMatches.Length == 0 || dashMatches.Length == 0)
                        {
                            LogError("ApplyGitUpdateAsync.Verify", new FileNotFoundException("Missing LeetifyStatsPC.exe or dashboard.html inside downloaded ZIP."));
                        }
                        else
                        {
                            string actualExeSha = ComputeFileSha256Hex(exeMatches[0]);
                            string actualDashSha = ComputeFileSha256Hex(dashMatches[0]);
                            bool exeOk = string.Equals(actualExeSha, pendingExpectedExeSha, StringComparison.OrdinalIgnoreCase);
                            bool dashOk = string.Equals(actualDashSha, pendingExpectedDashSha, StringComparison.OrdinalIgnoreCase);
                            if (exeOk && dashOk)
                            {
                                verifyOk = true;
                            }
                            else
                            {
                                LogError("ApplyGitUpdateAsync.Verify", new InvalidDataException("SHA-256 mismatch (exeOk=" + exeOk + ", dashOk=" + dashOk + ")."));
                            }
                        }
                    }
                }
                catch (Exception vex)
                {
                    LogError("ApplyGitUpdateAsync.Verify", vex);
                }
                finally
                {
                    try { if (Directory.Exists(verifyDir)) Directory.Delete(verifyDir, true); } catch { }
                }

                if (!verifyOk)
                {
                    try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { }
                    isApplyingUpdate = false;
                    string msgTxt = currentLang == "en" ? verifyErrEn : verifyErrZh;
                    PushUpdateStateToDash(msgTxt);
                    SetStatus(currentLang == "en" ? "Update aborted (SHA-256 verification failed)" : "更新已中止（SHA-256 驗證失敗）");
                    return;
                }

                if (!string.IsNullOrEmpty(pendingRemoteSha)) lastUpdateSha = pendingRemoteSha;
                SaveSession();
                SaveDiskCaches();

                bool needsElevation = !IsDirectoryWritable(appDir);
                string psPath = Path.Combine(Path.GetTempPath(), "LeetifyStatsPC_ApplyUpdate_" + DateTime.UtcNow.Ticks.ToString() + ".ps1");
                string errLogPath = Path.Combine(Path.GetTempPath(), "LeetifyStatsPC_update_error.log");
                int myPid = Process.GetCurrentProcess().Id;
                string safeAppDir = appDir.TrimEnd('\\').Replace("'", "''");
                string safeZip = zipPath.Replace("'", "''");
                string safeStage = stageDir.Replace("'", "''");
                string safeLog = errLogPath.Replace("'", "''");
                string exePath = Path.Combine(appDir, "LeetifyStatsPC.exe").Replace("'", "''");

                StringBuilder sb = new StringBuilder();
                sb.AppendLine("$ErrorActionPreference = 'Stop'");
                sb.AppendLine("$ProgressPreference = 'SilentlyContinue'");
                sb.AppendLine("$pidToWait = " + myPid.ToString());
                sb.AppendLine("$appDir = '" + safeAppDir + "'");
                sb.AppendLine("$zipPath = '" + safeZip + "'");
                sb.AppendLine("$stage = '" + safeStage + "'");
                sb.AppendLine("$errLog = '" + safeLog + "'");
                sb.AppendLine("$exePath = '" + exePath + "'");
                sb.AppendLine("function Copy-SafeFile([string]$src, [string]$dst, [bool]$isDll, [bool]$isExe) {");
                sb.AppendLine("  if ($isDll -and (Test-Path -LiteralPath $dst)) {");
                sb.AppendLine("    try {");
                sb.AppendLine("      $sItem = Get-Item -LiteralPath $src");
                sb.AppendLine("      $dItem = Get-Item -LiteralPath $dst");
                sb.AppendLine("      if ($sItem.Length -eq $dItem.Length) {");
                sb.AppendLine("        $h1 = (Get-FileHash -LiteralPath $src -Algorithm SHA256).Hash");
                sb.AppendLine("        $h2 = (Get-FileHash -LiteralPath $dst -Algorithm SHA256).Hash");
                sb.AppendLine("        if ($h1 -eq $h2) { return }");
                sb.AppendLine("      }");
                sb.AppendLine("    } catch {}");
                sb.AppendLine("  }");
                sb.AppendLine("  for ($i = 1; $i -le 12; $i++) {");
                sb.AppendLine("    try {");
                sb.AppendLine("      Copy-Item -LiteralPath $src -Destination $dst -Force");
                sb.AppendLine("      return");
                sb.AppendLine("    } catch {");
                sb.AppendLine("      if ($isExe -and $i -ge 5 -and (Test-Path -LiteralPath $dst)) {");
                sb.AppendLine("        try {");
                sb.AppendLine("          $old = $dst + '.old'");
                sb.AppendLine("          if (Test-Path -LiteralPath $old) { Remove-Item -LiteralPath $old -Force -ErrorAction SilentlyContinue }");
                sb.AppendLine("          Move-Item -LiteralPath $dst -Destination $old -Force");
                sb.AppendLine("          Copy-Item -LiteralPath $src -Destination $dst -Force");
                sb.AppendLine("          return");
                sb.AppendLine("        } catch {}");
                sb.AppendLine("      }");
                sb.AppendLine("      Start-Sleep -Milliseconds 400");
                sb.AppendLine("    }");
                sb.AppendLine("  }");
                sb.AppendLine("  throw ('Failed to replace file: ' + $dst)");
                sb.AppendLine("}");
                sb.AppendLine("try {");
                sb.AppendLine("  Wait-Process -Id $pidToWait -Timeout 20 -ErrorAction SilentlyContinue");
                sb.AppendLine("  Start-Sleep -Milliseconds 800");
                sb.AppendLine("  if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue }");
                sb.AppendLine("  Add-Type -AssemblyName System.IO.Compression.FileSystem");
                sb.AppendLine("  [System.IO.Compression.ZipFile]::ExtractToDirectory($zipPath, $stage)");
                sb.AppendLine("  $allowed = @('LeetifyStatsPC.exe','dashboard.html','app.ico','Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll')");
                sb.AppendLine("  foreach ($f in $allowed) {");
                sb.AppendLine("    $found = Get-ChildItem -LiteralPath $stage -Filter $f -Recurse -File | Select-Object -First 1");
                sb.AppendLine("    if ($found) {");
                sb.AppendLine("      $isDll = $f.EndsWith('.dll', [System.StringComparison]::OrdinalIgnoreCase)");
                sb.AppendLine("      $isExe = $f.Equals('LeetifyStatsPC.exe', [System.StringComparison]::OrdinalIgnoreCase)");
                sb.AppendLine("      Copy-SafeFile $found.FullName (Join-Path $appDir $f) $isDll $isExe");
                sb.AppendLine("    }");
                sb.AppendLine("  }");
                sb.AppendLine("  $srcStage = Join-Path $stage 'src'");
                sb.AppendLine("  if (Test-Path -LiteralPath $srcStage) {");
                sb.AppendLine("    $srcDst = Join-Path $appDir 'src'");
                sb.AppendLine("    New-Item -ItemType Directory -Force -Path $srcDst | Out-Null");
                sb.AppendLine("    Copy-Item -Path (Join-Path $srcStage '*') -Destination $srcDst -Recurse -Force");
                sb.AppendLine("  }");
                sb.AppendLine("  Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue");
                sb.AppendLine("  Remove-Item -LiteralPath $zipPath -Force -ErrorAction SilentlyContinue");
                sb.AppendLine("  Start-Process -FilePath $exePath -WorkingDirectory $appDir");
                sb.AppendLine("  Remove-Item -LiteralPath $MyInvocation.MyCommand.Path -Force -ErrorAction SilentlyContinue");
                sb.AppendLine("} catch {");
                sb.AppendLine("  $msg = $_.Exception.Message");
                sb.AppendLine("  try { Set-Content -LiteralPath $errLog -Value ('[' + (Get-Date -Format 's') + '] ' + $msg) -Encoding UTF8 } catch {}");
                sb.AppendLine("  try {");
                sb.AppendLine("    Add-Type -AssemblyName System.Windows.Forms");
                sb.AppendLine("    [System.Windows.Forms.MessageBox]::Show('Update failed: ' + $msg + \"`r`nLog: \" + $errLog, 'LeetifyStatsPC Update', 'OK', 'Error') | Out-Null");
                sb.AppendLine("  } catch {}");
                sb.AppendLine("  if (Test-Path -LiteralPath $exePath) { Start-Process -FilePath $exePath -WorkingDirectory $appDir }");
                sb.AppendLine("}");
                File.WriteAllText(psPath, sb.ToString(), new UTF8Encoding(false));

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "powershell.exe";
                psi.Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + psPath + "\"";
                if (needsElevation)
                {
                    PushUpdateStateToDash("此資料夾受系統保護，請在授權視窗點擊「是」完成更新...");
                    SetStatus("等待系統管理員授權以套用更新...");
                    psi.UseShellExecute = true;
                    psi.Verb = "runas";
                    psi.WindowStyle = ProcessWindowStyle.Hidden;
                }
                else
                {
                    PushUpdateStateToDash("更新套件下載完成，正在保留本機資料並重新啟動...");
                    SetStatus("正在套用更新並重新啟動...");
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                }

                try
                {
                    Process.Start(psi);
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    try { if (File.Exists(psPath)) File.Delete(psPath); } catch { }
                    try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { }
                    isApplyingUpdate = false;
                    PushUpdateStateToDash("已取消系統管理員授權，未套用更新");
                    SetStatus("已取消系統管理員授權");
                    return;
                }

                allowRealExit = true;
                Application.Exit();
            }
            catch (Exception ex)
            {
                isApplyingUpdate = false;
                PushUpdateStateToDash("更新失敗：" + ex.Message);
                SetStatus("更新失敗：" + ex.Message);
            }
        }

        private void PickSplashMediaFile(string kind)
        {
            try
            {
                using (OpenFileDialog ofd = new OpenFileDialog())
                {
                    ofd.Title = kind == "mp4" ? "選擇開啟動畫影片 (MP4 / WebM / MOV / MKV)" : "選擇開啟動畫 GIF";
                    ofd.Filter = kind == "mp4"
                        ? "影片檔案 (*.mp4;*.webm;*.mov;*.mkv;*.m4v)|*.mp4;*.webm;*.mov;*.mkv;*.m4v|所有檔案 (*.*)|*.*"
                        : "GIF 動畫 (*.gif)|*.gif|所有檔案 (*.*)|*.*";
                    if (ofd.ShowDialog(this) == DialogResult.OK && File.Exists(ofd.FileName))
                    {
                        Directory.CreateDirectory(mediaDir);
                        string ext = Path.GetExtension(ofd.FileName).ToLowerInvariant();
                        if (string.IsNullOrEmpty(ext)) ext = kind == "mp4" ? ".mp4" : ".gif";
                        string destName = "splash_" + DateTime.UtcNow.Ticks.ToString() + ext;
                        string destPath = Path.Combine(mediaDir, destName);
                        File.Copy(ofd.FileName, destPath, true);
                        PostToDash(new Dictionary<string, object>
                        {
                            { "type", "splashMediaPicked" },
                            { "kind", kind },
                            { "url", "https://appassets.local/" + destName },
                            { "fileName", Path.GetFileName(ofd.FileName) }
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                PostToDash(new Dictionary<string, object> { { "type", "error" }, { "text", "讀取媒體檔案失敗：" + ex.Message } });
            }
        }

        private static string UnescapeTenorHtml(string html)
        {
            if (string.IsNullOrEmpty(html)) return "";
            return html
                .Replace("\\/", "/")
                .Replace("\\u002F", "/")
                .Replace("\\u002f", "/")
                .Replace("&amp;", "&");
        }

        private async Task SearchTenorGifsAsync(string query)
        {
            string q = string.IsNullOrWhiteSpace(query) ? "counter strike 2" : query.Trim();
            List<Dictionary<string, object>> items = new List<Dictionary<string, object>>();

            // Layer 1: Tenor public search API
            try
            {
                string url = "https://g.tenor.com/v1/search?q=" + Uri.EscapeDataString(q) + "&key=LIVDSRZULELA&limit=16&media_filter=minimal";
                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    req.Headers.TryAddWithoutValidation("Accept", "application/json");
                    req.Headers.UserAgent.Clear();
                    req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/126.0.0.0 Safari/537.36");
                    using (HttpResponseMessage resp = await http.SendAsync(req))
                    {
                        if (resp.IsSuccessStatusCode)
                        {
                            string body = await resp.Content.ReadAsStringAsync();
                            Dictionary<string, object> root = jss.DeserializeObject(body) as Dictionary<string, object>;
                            object[] results = root != null && root.ContainsKey("results") ? root["results"] as object[] : null;
                            if (results != null)
                            {
                                foreach (object obj in results)
                                {
                                    Dictionary<string, object> r = obj as Dictionary<string, object>;
                                    if (r == null) continue;
                                    object[] mediaArr = r.ContainsKey("media") ? r["media"] as object[] : null;
                                    if (mediaArr == null || mediaArr.Length == 0) continue;
                                    Dictionary<string, object> m0 = mediaArr[0] as Dictionary<string, object>;
                                    if (m0 == null) continue;
                                    Dictionary<string, object> gifObj = m0.ContainsKey("gif") ? m0["gif"] as Dictionary<string, object> : (m0.ContainsKey("mediumgif") ? m0["mediumgif"] as Dictionary<string, object> : null);
                                    Dictionary<string, object> tinyObj = m0.ContainsKey("tinygif") ? m0["tinygif"] as Dictionary<string, object> : (m0.ContainsKey("nanogif") ? m0["nanogif"] as Dictionary<string, object> : gifObj);
                                    string fullUrl = gifObj != null ? GetStr(gifObj, "url") : "";
                                    string prevUrl = tinyObj != null ? GetStr(tinyObj, "url") : fullUrl;
                                    if (!string.IsNullOrEmpty(fullUrl))
                                    {
                                        items.Add(new Dictionary<string, object>
                                        {
                                            { "title", GetStr(r, "content_description") },
                                            { "preview", prevUrl },
                                            { "url", fullUrl }
                                        });
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch { }

            // Layer 2: HTML fallback (supports redirects, escaped slashes, media/media1/c.tenor.com)
            if (items.Count == 0)
            {
                try
                {
                    string slug = Regex.Replace(q.ToLowerInvariant(), "[^a-z0-9\u4e00-\u9fff]+", "-").Trim('-');
                    if (string.IsNullOrEmpty(slug)) slug = "counter-strike";
                    string webUrl = "https://tenor.com/search/" + Uri.EscapeDataString(slug) + "-gifs";
                    using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, webUrl))
                    {
                        req.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml");
                        req.Headers.TryAddWithoutValidation("Accept-Language", "zh-TW,zh;q=0.9,en;q=0.8");
                        req.Headers.UserAgent.Clear();
                        req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/126.0.0.0 Safari/537.36");
                        using (HttpResponseMessage resp = await http.SendAsync(req))
                        {
                            if (resp.IsSuccessStatusCode)
                            {
                                string html = UnescapeTenorHtml(await resp.Content.ReadAsStringAsync());
                                HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                MatchCollection ms = Regex.Matches(
                                    html,
                                    @"https://(?:media1?|c)\.tenor\.com/[A-Za-z0-9_\-/]+\.gif",
                                    RegexOptions.IgnoreCase
                                );
                                foreach (Match m in ms)
                                {
                                    string u = m.Value;
                                    if (u.IndexOf("tenor-logo", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                                    if (seen.Add(u))
                                    {
                                        items.Add(new Dictionary<string, object>
                                        {
                                            { "title", q + " (Tenor)" },
                                            { "preview", u },
                                            { "url", u }
                                        });
                                        if (items.Count >= 16) break;
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
            }

            PostToDash(new Dictionary<string, object>
            {
                { "type", "gifSearchResults" },
                { "query", q },
                { "items", items }
            });
        }

        private async Task ResolveTenorUrlAsync(string rawUrl, string preferredKind)
        {
            string target = (rawUrl ?? "").Trim();
            if (string.IsNullOrEmpty(target))
            {
                PostToDash(new Dictionary<string, object> { { "type", "tenorUrlError" }, { "text", "網址不可為空" } });
                return;
            }

            try
            {
                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, target))
                {
                    req.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml");
                    req.Headers.UserAgent.Clear();
                    req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/126.0.0.0 Safari/537.36");
                    using (HttpResponseMessage resp = await http.SendAsync(req))
                    {
                        if (!resp.IsSuccessStatusCode)
                        {
                            PostToDash(new Dictionary<string, object> { { "type", "tenorUrlError" }, { "text", "無法讀取 Tenor 頁面 (HTTP " + ((int)resp.StatusCode).ToString() + ")" } });
                            return;
                        }

                        string html = UnescapeTenorHtml(await resp.Content.ReadAsStringAsync());
                        string gifUrl = "";
                        string mp4Url = "";

                        Match mGif = Regex.Match(html, @"https://(?:media1?|c)\.tenor\.com/[A-Za-z0-9_\-/]+\.gif", RegexOptions.IgnoreCase);
                        if (mGif.Success) gifUrl = mGif.Value;

                        Match mMp4 = Regex.Match(html, @"https://(?:media1?|c)\.tenor\.com/[A-Za-z0-9_\-/]+\.mp4", RegexOptions.IgnoreCase);
                        if (mMp4.Success) mp4Url = mMp4.Value;

                        string chosenKind = preferredKind == "mp4" ? "mp4" : "gif";
                        string chosenUrl = "";

                        if (chosenKind == "mp4")
                        {
                            if (!string.IsNullOrEmpty(mp4Url)) chosenUrl = mp4Url;
                            else if (!string.IsNullOrEmpty(gifUrl)) { chosenUrl = gifUrl; chosenKind = "gif"; }
                        }
                        else
                        {
                            if (!string.IsNullOrEmpty(gifUrl)) chosenUrl = gifUrl;
                            else if (!string.IsNullOrEmpty(mp4Url)) { chosenUrl = mp4Url; chosenKind = "mp4"; }
                        }

                        if (string.IsNullOrEmpty(chosenUrl))
                        {
                            PostToDash(new Dictionary<string, object> { { "type", "tenorUrlError" }, { "text", "在此 Tenor 連結中找不到可播放的 GIF 或 MP4 直連網址" } });
                            return;
                        }

                        string title = "Tenor Media";
                        Match mTitle = Regex.Match(html, @"<meta[^>]+property=[""']og:title[""'][^>]+content=[""']([^""']+)[""']", RegexOptions.IgnoreCase);
                        if (mTitle.Success) title = WebUtility.HtmlDecode(mTitle.Groups[1].Value).Trim();

                        PostToDash(new Dictionary<string, object>
                        {
                            { "type", "tenorUrlResolved" },
                            { "kind", chosenKind },
                            { "url", chosenUrl },
                            { "fileName", title.Length > 40 ? title.Substring(0, 40) : title }
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                PostToDash(new Dictionary<string, object> { { "type", "tenorUrlError" }, { "text", "解析 Tenor 連結失敗：" + ex.Message } });
            }
        }

        private async Task SyncUserAsync(bool force)
        {
            if (isSyncing) return;
            if (string.IsNullOrEmpty(currentSteam64))
            {
                PostToDash(new Dictionary<string, object> { { "type", "needLogin" } });
                return;
            }

            isSyncing = true;
            viewingFriendSid = "";
            viewingFriendName = "";
            friendMatchesSharedOnly = false;
            PostToDash(new Dictionary<string, object> { { "type", "loading" }, { "text", "正在同步最新對局（零爆量防限流模式）..." } });
            SetStatus("正在同步 " + currentSteam64 + " 的最新對局...");

            try
            {
                PlayerMatchesResult mRes = await FetchPlayerMatchesExAsync(currentSteam64, true);
                List<object> matches = mRes != null ? mRes.Matches : new List<object>();
                if (matches == null || matches.Count == 0)
                {
                    int rem;
                    string errTxt = IsRateLimited(out rem)
                        ? ("Leetify API 請求頻率受限（429），請等待約 " + rem + " 秒後再點手動重整。")
                        : ((lastPublicApiUnauthorized && string.IsNullOrEmpty(currentApiKey))
                            ? "Leetify Public API 需要授權（401）：請貼上免費 Leetify API Key，或點左上角重新登入 Leetify。"
                            : "目前查無公開對局紀錄，請確認帳號有近期對局或在下方登入 Leetify。");
                    PostToDash(new Dictionary<string, object> { { "type", "error" }, { "text", errTxt } });
                    SetStatus(errTxt);
                    return;
                }

                string newTopId = GetMatchId(matches[0] as Dictionary<string, object>);
                bool isBrandNewMatch = !string.IsNullOrEmpty(lastNotifiedTopMatchId) &&
                                       !string.IsNullOrEmpty(newTopId) &&
                                       !string.Equals(newTopId, lastNotifiedTopMatchId, StringComparison.OrdinalIgnoreCase);
                if (!string.IsNullOrEmpty(newTopId)) lastNotifiedTopMatchId = newTopId;

                currentMatches = matches;
                currentMatchIndex = 0;

                Dictionary<string, object> myProf = await FetchProfilePacedAsync(currentSteam64, false);
                string profName = GetStr(myProf, "name");
                if (!string.IsNullOrEmpty(profName))
                {
                    currentUserName = profName;
                    SaveSession();
                    UpdateLoginButtonText();
                }

                await LoadAndDisplayMatchAsync(currentMatches, 0, false);
                if (isBrandNewMatch && matchNotifyEnabled && currentMatches.Count > 0)
                {
                    NotifyNewMatch(currentMatches[0] as Dictionary<string, object>);
                }
            }
            catch (Exception ex)
            {
                PostToDash(new Dictionary<string, object> { { "type", "error" }, { "text", "同步失敗：" + ex.Message } });
                SetStatus("同步失敗：" + ex.Message);
            }
            finally
            {
                isSyncing = false;
            }
        }

        private async Task SyncFriendAsync(string friendSid, string friendName, bool force, bool silent)
        {
            string prevSid = viewingFriendSid;
            string prevName = viewingFriendName;
            if (!silent)
            {
                PostToDash(new Dictionary<string, object> { { "type", "loading" }, { "text", "正在讀取好友最近對局..." } });
            }
            try
            {
                PlayerMatchesResult res = await FetchPlayerMatchesExAsync(friendSid, true);
                if (res == null || res.Matches == null || res.Matches.Count == 0)
                {
                    if (!silent)
                    {
                        PostToDash(new Dictionary<string, object>
                        {
                            { "type", "error" },
                            { "text", "查無此玩家的公開對局紀錄（該玩家未註冊 Leetify 或設為私人，且本機無共同對局快取）。" },
                            { "revertFriend", true },
                            { "prevFriendSteam64", prevSid },
                            { "prevFriendName", prevName }
                        });
                    }
                    return;
                }

                string resolvedName = friendName;
                if (string.IsNullOrEmpty(resolvedName))
                {
                    Dictionary<string, object> cachedProf = GetCachedProfile(friendSid);
                    resolvedName = GetStr(cachedProf, "name");
                }
                if (string.IsNullOrEmpty(resolvedName))
                {
                    Dictionary<string, object> firstM = res.Matches[0] as Dictionary<string, object>;
                    object[] stArr = GetMatchStatsArray(firstM);
                    if (stArr != null)
                    {
                        foreach (object item in stArr)
                        {
                            Dictionary<string, object> p = item as Dictionary<string, object>;
                            if (p == null) continue;
                            string psid = GetStr(p, "steam64_id");
                            if (string.IsNullOrEmpty(psid)) psid = GetStr(p, "steam64Id");
                            if (string.IsNullOrEmpty(psid)) psid = GetStr(p, "steam_id");
                            if (string.Equals(psid, friendSid, StringComparison.OrdinalIgnoreCase))
                            {
                                resolvedName = GetStr(p, "name");
                                if (string.IsNullOrEmpty(resolvedName)) resolvedName = GetStr(p, "username");
                                break;
                            }
                        }
                    }
                }
                if (string.IsNullOrEmpty(resolvedName))
                {
                    Dictionary<string, object> fProf = await FetchProfilePacedAsync(friendSid, false);
                    resolvedName = GetStr(fProf, "name");
                }

                viewingFriendSid = friendSid;
                viewingFriendName = resolvedName ?? "";
                friendMatches = res.Matches;
                friendMatchesSharedOnly = res.SharedLocalOnly;
                currentMatchIndex = 0;
                await LoadAndDisplayMatchAsync(friendMatches, 0, false);
            }
            catch (Exception ex)
            {
                if (!silent)
                {
                    PostToDash(new Dictionary<string, object>
                    {
                        { "type", "error" },
                        { "text", "讀取好友對局失敗：" + ex.Message },
                        { "revertFriend", true },
                        { "prevFriendSteam64", prevSid },
                        { "prevFriendName", prevName }
                    });
                }
            }
        }

        private async Task InspectPlayerAsync(string sid, string name, bool force, bool silent)
        {
            if (string.IsNullOrEmpty(sid)) return;
            inspectorSid = sid;
            inspectorName = name ?? "";
            inspectorMatchIndex = 0;
            inspectorSharedOnly = false;
            inspectorMatchAU = new Dictionary<string, Dictionary<string, object>>();

            // Immediately push cached profile so the Inspector Profile tab renders instantaneously
            Dictionary<string, object> cachedProf = GetCachedProfile(sid);
            if (!force && cachedProf != null)
            {
                if (string.IsNullOrEmpty(inspectorName)) inspectorName = GetStr(cachedProf, "name");
                PostToDash(new Dictionary<string, object>
                {
                    { "type", "overallProfileLoaded" },
                    { "steam64", sid },
                    { "profile", cachedProf }
                });
            }

            // Refresh profile in background if missing A/U or rich stats
            if (force || cachedProf == null || !ProfileHasAU(cachedProf) || !ProfileHasRichWebStats(cachedProf))
            {
                string targetSid = sid;
                bool forceFetch = force;
                var _bgProf = Task.Run(async delegate
                {
                    try
                    {
                        Dictionary<string, object> prof = await FetchProfilePacedAsync(targetSid, forceFetch);
                        if (prof != null)
                        {
                            PostToDash(new Dictionary<string, object>
                            {
                                { "type", "overallProfileLoaded" },
                                { "steam64", targetSid },
                                { "profile", prof }
                            });
                        }
                    }
                    catch { }
                });
            }

            if (!silent)
            {
                PostToDash(new Dictionary<string, object> { { "type", "loading" }, { "text", "正在載入玩家子頁面資料..." } });
            }

            try
            {
                PlayerMatchesResult res = await FetchPlayerMatchesExAsync(sid, true);
                if (!string.Equals(inspectorSid, sid, StringComparison.OrdinalIgnoreCase)) return;

                List<object> matches = (res != null && res.Matches != null) ? res.Matches : new List<object>();
                bool sharedOnly = (res != null && res.SharedLocalOnly);

                string resolvedName = name;
                if (string.IsNullOrEmpty(resolvedName))
                {
                    Dictionary<string, object> cp = GetCachedProfile(sid);
                    resolvedName = GetStr(cp, "name");
                }
                if (string.IsNullOrEmpty(resolvedName) && matches.Count > 0)
                {
                    Dictionary<string, object> firstM = matches[0] as Dictionary<string, object>;
                    object[] stArr = GetMatchStatsArray(firstM);
                    if (stArr != null)
                    {
                        foreach (object item in stArr)
                        {
                            Dictionary<string, object> p = item as Dictionary<string, object>;
                            if (p == null) continue;
                            string psid = GetStr(p, "steam64_id");
                            if (string.IsNullOrEmpty(psid)) psid = GetStr(p, "steam64Id");
                            if (string.IsNullOrEmpty(psid)) psid = GetStr(p, "steam_id");
                            if (string.Equals(psid, sid, StringComparison.OrdinalIgnoreCase))
                            {
                                resolvedName = GetStr(p, "name");
                                if (string.IsNullOrEmpty(resolvedName)) resolvedName = GetStr(p, "username");
                                break;
                            }
                        }
                    }
                }
                if (string.IsNullOrEmpty(resolvedName))
                {
                    Dictionary<string, object> fProf = await FetchProfilePacedAsync(sid, false);
                    resolvedName = GetStr(fProf, "name");
                }

                if (!string.Equals(inspectorSid, sid, StringComparison.OrdinalIgnoreCase)) return;
                inspectorName = resolvedName ?? "";
                inspectorMatches = matches;
                inspectorSharedOnly = sharedOnly;
                inspectorMatchIndex = 0;

                if (inspectorMatches.Count > 0)
                {
                    await LoadInspectorMatchAsync(0, force);
                }
                else
                {
                    PushInspectorDataToDash(true, "查無此玩家的公開對局紀錄（該玩家未註冊 Leetify 或設為私人，且本機無共同對局快取）。");
                }
            }
            catch (Exception ex)
            {
                if (!string.Equals(inspectorSid, sid, StringComparison.OrdinalIgnoreCase)) return;
                PushInspectorDataToDash(true, "讀取玩家對局失敗：" + ex.Message);
            }
        }

        private async Task LoadInspectorMatchAsync(int idx, bool forceMatchReload)
        {
            if (inspectorMatches == null || inspectorMatches.Count == 0) return;
            if (idx < 0 || idx >= inspectorMatches.Count) idx = 0;
            inspectorMatchIndex = idx;

            Dictionary<string, object> m = inspectorMatches[idx] as Dictionary<string, object>;
            if (m == null) return;

            string mid = GetMatchId(m);
            currentMatchId = mid;
            activeScraperIsInspector = true;
            if (autoSweepCts != null) { try { autoSweepCts.Cancel(); } catch { } }

            bool hasFullStats = IsFullMatchRoster(m);
            bool isUuid = IsValidUuid(mid);

            if (isUuid && (!hasFullStats || forceMatchReload))
            {
                Dictionary<string, object> details = await FetchMatchDetailsAsync(mid, forceMatchReload);
                if (details != null)
                {
                    inspectorMatches[idx] = details;
                    m = details;
                }
            }

            if (isUuid && leetifyReady && webLeetify.CoreWebView2 != null && !isLoggingInMode)
            {
                string targetUrl = LEETIFY_MATCH_BASE + mid + "/overview";
                webLeetify.CoreWebView2.Navigate(targetUrl);
                StartMatchTableDomScraper();
            }

            RebuildNameToSidMap(m);
            inspectorMatchAU = new Dictionary<string, Dictionary<string, object>>();

            PushInspectorDataToDash(false, "");
            SaveDiskCaches();
            SetStatus("✅ 已載入玩家子頁面：" + (string.IsNullOrEmpty(inspectorName) ? inspectorSid : inspectorName));
        }

        private void PushInspectorDataToDash(bool noMatches, string noticeText)
        {
            Dictionary<string, object> profsCopy = new Dictionary<string, object>();
            HashSet<string> neededSids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(currentSteam64)) neededSids.Add(currentSteam64);
            if (!string.IsNullOrEmpty(inspectorSid)) neededSids.Add(inspectorSid);
            if (inspectorMatches != null)
            {
                for (int i = 0; i < inspectorMatches.Count && i < 20; i++)
                {
                    Dictionary<string, object> mm = inspectorMatches[i] as Dictionary<string, object>;
                    if (mm == null) continue;
                    foreach (string ps in ExtractMatchPlayerSteam64s(mm))
                    {
                        if (!string.IsNullOrEmpty(ps)) neededSids.Add(ps);
                    }
                }
            }
            lock (cacheLock)
            {
                foreach (string s in neededSids)
                {
                    if (profileCache.ContainsKey(s)) profsCopy[s] = profileCache[s];
                }
            }
            Dictionary<string, object> auCopy = new Dictionary<string, object>();
            foreach (var kv in inspectorMatchAU) auCopy[kv.Key] = kv.Value;
            Dictionary<string, object> histAuCopy = new Dictionary<string, object>();
            lock (cacheLock)
            {
                foreach (var kv in matchHistoryAU) histAuCopy[kv.Key] = kv.Value;
            }
            PostToDash(new Dictionary<string, object>
            {
                { "type", "inspectorLoaded" },
                { "steam64", inspectorSid },
                { "userName", inspectorName },
                { "matches", inspectorMatches },
                { "profiles", profsCopy },
                { "matchAU", auCopy },
                { "matchHistoryAU", histAuCopy },
                { "sharedOnly", inspectorSharedOnly },
                { "noMatches", noMatches },
                { "noticeText", noticeText ?? "" },
                { "currentMatchIndex", inspectorMatchIndex }
            });
        }

        private async Task LoadAndDisplayMatchAsync(List<object> list, int idx, bool forceMatchReload)
        {
            if (list == null || list.Count == 0) return;
            if (idx < 0 || idx >= list.Count) idx = 0;
            activeScraperIsInspector = false;

            Dictionary<string, object> m = list[idx] as Dictionary<string, object>;
            if (m == null) return;

            string mid = GetMatchId(m);
            currentMatchId = mid;
            if (autoSweepCts != null) { try { autoSweepCts.Cancel(); } catch { } }

            bool hasFullStats = IsFullMatchRoster(m);
            bool isUuid = IsValidUuid(mid);

            if (isUuid && (!hasFullStats || forceMatchReload))
            {
                Dictionary<string, object> details = await FetchMatchDetailsAsync(mid, forceMatchReload);
                if (details != null)
                {
                    list[idx] = details;
                    m = details;
                }
            }

            if (isUuid && leetifyReady && webLeetify.CoreWebView2 != null && !isLoggingInMode)
            {
                string targetUrl = LEETIFY_MATCH_BASE + mid + "/overview";
                webLeetify.CoreWebView2.Navigate(targetUrl);
                StartMatchTableDomScraper();
            }

            RebuildNameToSidMap(m);
            matchOfficialAU = new Dictionary<string, Dictionary<string, object>>();

            PushDataToDash();
            SaveDiskCaches();
            List<string> rosterSids = new List<string>();
            object[] stArrAv = GetMatchStatsArray(m);
            if (stArrAv != null)
            {
                foreach (object item in stArrAv)
                {
                    Dictionary<string, object> p = item as Dictionary<string, object>;
                    if (p == null) continue;
                    string psid = GetStr(p, "steam64_id");
                    if (string.IsNullOrEmpty(psid)) psid = GetStr(p, "steam64Id");
                    if (string.IsNullOrEmpty(psid)) psid = GetStr(p, "steam_id");
                    if (!string.IsNullOrEmpty(psid)) rosterSids.Add(psid);
                }
            }
            if (!string.IsNullOrEmpty(currentSteam64)) rosterSids.Add(currentSteam64);
            HydrateMissingAvatarsAsync(rosterSids);
            SetStatus("✅ 對局已同步（零 Profile API 爆量；將自動從下方頁面 .inner 卡片與表格擷取 A/U）");
            if (string.IsNullOrEmpty(viewingFriendSid) && !string.IsNullOrEmpty(currentSteam64))
            {
                Task ignoredListTask = ScrapeMatchListAUAsync();
            }
        }

        private void RecordCurrentPlayerMatchHistoryAU(Dictionary<string, object> parsed)
        {
            if (activeScraperIsInspector || parsed == null || !string.IsNullOrEmpty(viewingFriendSid) || string.IsNullOrEmpty(currentMatchId) || string.IsNullOrEmpty(currentSteam64)) return;
            Dictionary<string, object> mine = null;
            if (parsed.ContainsKey(currentSteam64)) mine = parsed[currentSteam64] as Dictionary<string, object>;
            if (mine == null && !string.IsNullOrEmpty(currentUserName))
            {
                string nk = "name:" + currentUserName.Trim().ToLowerInvariant();
                if (parsed.ContainsKey(nk)) mine = parsed[nk] as Dictionary<string, object>;
            }
            if (mine != null)
            {
                lock (cacheLock)
                {
                    matchHistoryAU[currentMatchId] = mine;
                }
                SaveDiskCaches();
                PostToDash(new Dictionary<string, object>
                {
                    { "type", "matchHistoryAUUpdated" },
                    { "matchHistoryAU", new Dictionary<string, object> { { currentMatchId, mine } } }
                });
            }
        }

        private async Task ScrapeMatchListAUAsync()
        {
            if (isScrapingMatchListAU || !scraperReady || webScraper.CoreWebView2 == null) return;
            int rem;
            if (IsRateLimited(out rem)) return;
            isScrapingMatchListAU = true;
            try
            {
                webScraper.CoreWebView2.Navigate(LEETIFY_MATCHES_URL);
                string js = @"
(function(){
  try {
    var out = {};
    var uuids = [];
    var seenU = {};
    function addUuid(u) { if (u && !seenU[u]) { seenU[u] = 1; uuids.push(u); } }
    var allLinks = document.querySelectorAll('a[href*=""/match-details/""]');
    for (var li = 0; li < allLinks.length; li++) {
      var hm = (allLinks[li].href || '').match(/match-details\/([0-9a-f\-]{30,})/i);
      if (hm) addUuid(hm[1]);
    }
    function hTxt(el) { return (el ? (el.innerText || el.textContent || '') : '').trim().toLowerCase(); }
    function pNum(el) { if (!el) return null; var m = (el.innerText || el.textContent || '').trim().match(/\d+(?:\.\d+)?/); return m ? parseFloat(m[0]) : null; }
    var tables = document.querySelectorAll('table');
    for (var t = 0; t < tables.length; t++) {
      var ths = tables[t].querySelectorAll('thead th, tr:first-child th');
      var trs = tables[t].querySelectorAll('tbody tr');
      if (!trs.length) continue;
      var iDate=-1, iMap=-1, iRat=-1, iK=-1, iD=-1, iAim=-1, iUtil=-1;
      for (var hi = 0; hi < ths.length; hi++) {
        var h = hTxt(ths[hi]);
        if (iDate < 0 && (h.indexOf('date') >= 0 || h.indexOf('time') >= 0)) iDate = hi;
        if (iMap < 0 && h.indexOf('map') >= 0) iMap = hi;
        if (iRat < 0 && h.indexOf('rating') >= 0) iRat = hi;
        if (iK < 0 && (h === 'k' || h === 'kills')) iK = hi;
        if (iD < 0 && (h === 'd' || h === 'deaths')) iD = hi;
        if (iAim < 0 && h === 'aim') iAim = hi;
        if (iUtil < 0 && (h === 'utility' || h === 'util')) iUtil = hi;
      }
      if (iAim < 0 && iUtil < 0) continue;
      for (var ri = 0; ri < trs.length; ri++) {
        var row = trs[ri];
        var tds = row.querySelectorAll('td');
        if (!tds.length) continue;
        var aimV = iAim >= 0 && tds.length > iAim ? pNum(tds[iAim]) : null;
        var utilV = iUtil >= 0 && tds.length > iUtil ? pNum(tds[iUtil]) : null;
        if (aimV === null && utilV === null) continue;
        var rec = {};
        if (aimV !== null) rec.aim = Math.round(aimV);
        if (utilV !== null) rec.utility = Math.round(utilV);
        var a = row.querySelector('a[href*=""/match-details/""]') || (row.closest ? row.closest('a[href*=""/match-details/""]') : null);
        if (a && a.href) {
          var mm = a.href.match(/match-details\/([0-9a-f\-]{30,})/i);
          if (mm) { out[mm[1]] = rec; addUuid(mm[1]); }
        }
        var mapStr = (iMap >= 0 && tds.length > iMap ? (tds[iMap].innerText || '') : '').replace(/^de_/i,'').replace(/\s+/g,'').toUpperCase();
        var kV = iK >= 0 && tds.length > iK ? pNum(tds[iK]) : null;
        var dV = iD >= 0 && tds.length > iD ? pNum(tds[iD]) : null;
        var ratTxt = iRat >= 0 && tds.length > iRat ? (tds[iRat].innerText || '').trim() : '';
        var rm = ratTxt.match(/([+-]?\d+(?:\.\d+)?)/);
        if (mapStr && kV !== null && dV !== null && rm) {
          var rNum = parseFloat(rm[1]);
          if (!isNaN(rNum)) out[mapStr + '|' + Math.round(kV) + '|' + Math.round(dV) + '|' + rNum.toFixed(2)] = rec;
        }
        var dtTxt = iDate >= 0 && tds.length > iDate ? (tds[iDate].innerText || '') : (row.innerText || '');
        var dm = dtTxt.match(/(20\d\d)[\-\/](\d{1,2})[\-\/](\d{1,2})/) || dtTxt.match(/(\d{1,2})[\-\/](\d{1,2})[\-\/](20\d\d)/);
        if (mapStr && kV !== null && dV !== null && dm) {
          var yy = dm[1].length === 4 ? dm[1] : dm[3];
          var mo = ('0' + (dm[1].length === 4 ? dm[2] : dm[1])).slice(-2);
          var da = ('0' + (dm[1].length === 4 ? dm[3] : dm[2])).slice(-2);
          out[yy + '-' + mo + '-' + da + '|' + mapStr + '|' + Math.round(kV) + '|' + Math.round(dV)] = rec;
          out[mo + '/' + da + '|' + mapStr + '|' + Math.round(kV) + '|' + Math.round(dV)] = rec;
        }
      }
    }
    if (uuids.length) out['__uuids'] = uuids;
    return JSON.stringify(out);
  } catch(e) { return '{}'; }
})();";
                for (int attempt = 0; attempt < 10; attempt++)
                {
                    await Task.Delay(900);
                    if (IsRateLimited(out rem)) return;
                    string raw = await webScraper.CoreWebView2.ExecuteScriptAsync(js);
                    string unescaped = UnescapeWebViewString(raw);
                    if (string.IsNullOrEmpty(unescaped) || unescaped == "{}") continue;
                    Dictionary<string, object> parsed = jss.DeserializeObject(unescaped) as Dictionary<string, object>;
                    if (parsed != null && parsed.Count > 0)
                    {
                        List<string> discoveredUuids = new List<string>();
                        if (parsed.ContainsKey("__uuids"))
                        {
                            object[] uArr = parsed["__uuids"] as object[];
                            if (uArr != null)
                            {
                                foreach (object uo in uArr)
                                {
                                    string us = uo != null ? uo.ToString().Trim() : "";
                                    if (IsValidUuid(us) && !discoveredUuids.Contains(us))
                                        discoveredUuids.Add(us);
                                }
                            }
                            parsed.Remove("__uuids");
                        }

                        Dictionary<string, object> copy = new Dictionary<string, object>();
                        lock (cacheLock)
                        {
                            foreach (var kv in parsed)
                            {
                                if (IsValidUuid(kv.Key) && !discoveredUuids.Contains(kv.Key))
                                    discoveredUuids.Add(kv.Key);
                                Dictionary<string, object> rec = kv.Value as Dictionary<string, object>;
                                if (rec != null) matchHistoryAU[kv.Key] = rec;
                            }
                            foreach (var kv in matchHistoryAU) copy[kv.Key] = kv.Value;
                        }
                        SaveDiskCaches();
                        if (parsed.Count > 0)
                        {
                            PostToDash(new Dictionary<string, object>
                            {
                                { "type", "matchHistoryAUUpdated" },
                                { "matchHistoryAU", copy }
                            });
                        }

                        // Expand zero-key match history from /app/matches/list UUIDs (up to 100 total matches, progressive UI push)
                        if (string.IsNullOrEmpty(viewingFriendSid) && !string.IsNullOrEmpty(currentSteam64) && discoveredUuids.Count > 0)
                        {
                            HashSet<string> existingIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            if (currentMatches != null)
                            {
                                foreach (object em in currentMatches)
                                {
                                    string eid = GetMatchId(em as Dictionary<string, object>);
                                    if (!string.IsNullOrEmpty(eid)) existingIds.Add(eid);
                                }
                            }
                            List<string> toHydrate = new List<string>();
                            foreach (string uid in discoveredUuids)
                            {
                                if (existingIds.Count + toHydrate.Count >= 100) break;
                                if (!existingIds.Contains(uid)) toHydrate.Add(uid);
                            }
                            if (toHydrate.Count > 0)
                            {
                                var _bgHydrate = Task.Run(async delegate
                                {
                                    try
                                    {
                                        List<Dictionary<string, object>> pendingBatch = new List<Dictionary<string, object>>();
                                        bool isFirstBatch = true;
                                        Action<List<Dictionary<string, object>>> flushBatch = delegate(List<Dictionary<string, object>> batch)
                                        {
                                            if (batch == null || batch.Count == 0 || this.IsDisposed) return;
                                            try
                                            {
                                                this.BeginInvoke(new Action(delegate
                                                {
                                                    if (this.IsDisposed || !string.IsNullOrEmpty(viewingFriendSid)) return;
                                                    if (currentMatches == null) currentMatches = new List<object>();
                                                    HashSet<string> curIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                                    foreach (object cm in currentMatches)
                                                    {
                                                        string cid = GetMatchId(cm as Dictionary<string, object>);
                                                        if (!string.IsNullOrEmpty(cid)) curIds.Add(cid);
                                                    }
                                                    bool changed = false;
                                                    foreach (Dictionary<string, object> item in batch)
                                                    {
                                                        string iid = GetMatchId(item);
                                                        if (!string.IsNullOrEmpty(iid) && curIds.Add(iid))
                                                        {
                                                            currentMatches.Add(item);
                                                            changed = true;
                                                        }
                                                    }
                                                    if (changed)
                                                    {
                                                        currentMatches = currentMatches
                                                            .OrderByDescending(x => ParseMatchSortTime(x as Dictionary<string, object>))
                                                            .Take(100)
                                                            .ToList();
                                                        SaveDiskCaches();
                                                        PushDataToDash();
                                                    }
                                                }));
                                            }
                                            catch (Exception invEx) { LogError("ScrapeMatchListAUAsync.Flush", invEx); }
                                        };

                                        foreach (string uid in toHydrate)
                                        {
                                            int hRem;
                                            if (IsRateLimited(out hRem)) break;
                                            if (!string.IsNullOrEmpty(viewingFriendSid) || this.IsDisposed) break;
                                            Dictionary<string, object> details = await FetchMatchDetailsAsync(uid, false);
                                            if (details != null)
                                            {
                                                pendingBatch.Add(details);
                                                if ((isFirstBatch && pendingBatch.Count >= 3) || pendingBatch.Count >= 5)
                                                {
                                                    flushBatch(new List<Dictionary<string, object>>(pendingBatch));
                                                    pendingBatch.Clear();
                                                    isFirstBatch = false;
                                                }
                                            }
                                        }
                                        if (pendingBatch.Count > 0 && string.IsNullOrEmpty(viewingFriendSid) && !this.IsDisposed)
                                        {
                                            flushBatch(pendingBatch);
                                        }
                                    }
                                    catch (Exception hyEx) { LogError("ScrapeMatchListAUAsync.Hydrate", hyEx); }
                                });
                            }
                        }
                        break;
                    }
                }
            }
            catch (Exception ex) { LogError("ScrapeMatchListAUAsync", ex); }
            finally { isScrapingMatchListAU = false; }
        }

        private static DateTime ParseMatchSortTime(Dictionary<string, object> m)
        {
            if (m == null) return DateTime.MinValue;
            string s = GetStr(m, "finished_at");
            if (string.IsNullOrEmpty(s)) s = GetStr(m, "finishedAt");
            if (string.IsNullOrEmpty(s)) s = GetStr(m, "created_at");
            DateTime dt;
            if (!string.IsNullOrEmpty(s) && DateTime.TryParse(s, out dt)) return dt.ToUniversalTime();
            return DateTime.MinValue;
        }

        private void RebuildNameToSidMap(Dictionary<string, object> m)
        {
            currentMatchNameToSid.Clear();
            if (m == null) return;
            object[] stats = GetArray(m, "stats") ?? GetArray(m, "playerStats") ?? GetArray(m, "players");
            if (stats == null) return;
            foreach (object item in stats)
            {
                Dictionary<string, object> p = item as Dictionary<string, object>;
                if (p == null) continue;
                string sid = GetStr(p, "steam64_id");
                if (string.IsNullOrEmpty(sid)) sid = GetStr(p, "steam64Id");
                string nm = GetStr(p, "name");
                if (string.IsNullOrEmpty(nm)) nm = GetStr(p, "username");
                if (!string.IsNullOrEmpty(sid) && !string.IsNullOrEmpty(nm))
                    currentMatchNameToSid[nm.Trim().ToLowerInvariant()] = sid;
            }
        }

        private async Task ForceScrapeMissingMatchProfilesAsync()
        {
            StartMatchTableDomScraper();
            int rem;
            if (IsRateLimited(out rem))
            {
                SetStatus("⚠️ 目前在 Leetify 限流冷卻中（剩 " + rem + " 秒），請稍候再試");
                return;
            }

            List<object> list = activeScraperIsInspector ? inspectorMatches : (string.IsNullOrEmpty(viewingFriendSid) ? currentMatches : friendMatches);
            int mIdx = activeScraperIsInspector ? inspectorMatchIndex : currentMatchIndex;
            if (list == null || mIdx < 0 || mIdx >= list.Count) return;
            Dictionary<string, object> m = list[mIdx] as Dictionary<string, object>;
            if (m == null) return;

            List<string> sids = new List<string>();
            foreach (string psid in ExtractMatchPlayerSteam64s(m))
            {
                if (!ProfileHasAU(GetCachedProfile(psid)))
                    sids.Add(psid);
            }

            if (sids.Count == 0)
            {
                SetStatus("✅ 本場所有玩家都已有官方 Profile A/U，無需額外抓取");
                return;
            }

            // First try triggering <leetify-cs-mini-profile> right inside Overview (zero profile page navigations!)
            if (leetifyReady && webLeetify.CoreWebView2 != null)
            {
                string curUrl = webLeetify.CoreWebView2.Source ?? "";
                if (curUrl.IndexOf("match-details/", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (autoSweepCts != null) { try { autoSweepCts.Cancel(); } catch { } }
                    autoSweepCts = new CancellationTokenSource();
                    await SweepOverviewMiniProfilesAsync(sids, autoSweepCts.Token);
                    List<string> stillMissing = new List<string>();
                    foreach (string psid in sids)
                    {
                        if (!ProfileHasAU(GetCachedProfile(psid)))
                            stillMissing.Add(psid);
                    }
                    sids = stillMissing;
                    if (sids.Count == 0)
                    {
                        SetStatus("✅ 已從 Overview mini-profile 補齊全部玩家官方 A/U");
                        return;
                    }
                }
            }

            await ScrapeMissingProfilesSequentiallyAsync(sids);
        }

        private void TriggerAutoOverviewMiniProfileSweepIfNeeded()
        {
            if (isLoggingInMode || !leetifyReady || webLeetify.CoreWebView2 == null) return;
            if (string.IsNullOrEmpty(currentMatchId) || lastAutoSweptMatchId == currentMatchId) return;
            int rem;
            if (IsRateLimited(out rem)) return;

            List<object> list = activeScraperIsInspector ? inspectorMatches : (string.IsNullOrEmpty(viewingFriendSid) ? currentMatches : friendMatches);
            int mIdx = activeScraperIsInspector ? inspectorMatchIndex : currentMatchIndex;
            if (list == null || mIdx < 0 || mIdx >= list.Count) return;
            Dictionary<string, object> m = list[mIdx] as Dictionary<string, object>;
            if (m == null) return;

            List<string> missing = new List<string>();
            foreach (string psid in ExtractMatchPlayerSteam64s(m))
            {
                if (!ProfileHasAU(GetCachedProfile(psid)))
                    missing.Add(psid);
            }

            lastAutoSweptMatchId = currentMatchId;
            if (missing.Count == 0) return;

            if (autoSweepCts != null)
            {
                try { autoSweepCts.Cancel(); } catch { }
            }
            autoSweepCts = new CancellationTokenSource();
            CancellationToken ct = autoSweepCts.Token;
            Task ignoredAuto = RunAutoOverviewSweepAsync(missing, ct);
        }

        private async Task RunAutoOverviewSweepAsync(List<string> missing, CancellationToken ct)
        {
            try
            {
                await Task.Delay(600, ct);
                if (ct.IsCancellationRequested) return;
                await SweepOverviewMiniProfilesAsync(missing, ct);
                if (ct.IsCancellationRequested) return;

                List<string> stillMissing = new List<string>();
                int filled = 0;
                foreach (string psid in missing)
                {
                    if (ProfileHasAU(GetCachedProfile(psid))) filled++;
                    else stillMissing.Add(psid);
                }

                if (stillMissing.Count == 0)
                {
                    SetStatus("✅ 已自動補齊全部玩家官方 A/U");
                    return;
                }

                int rem;
                if (!ct.IsCancellationRequested && !IsRateLimited(out rem))
                {
                    SetStatus("🔍 Overview 已補 " + filled + " 位，自動低速補抓剩餘 " + stillMissing.Count + " 位官方 A/U...");
                    await ScrapeMissingProfilesSequentiallyAsync(stillMissing);
                }
            }
            catch { }
        }

        private async Task SweepOverviewMiniProfilesAsync(List<string> sids, CancellationToken ct)
        {
            if (!leetifyReady || webLeetify.CoreWebView2 == null || sids == null || sids.Count == 0) return;
            await InstallInnerStatsObserverAsync();

            for (int pass = 1; pass <= 2; pass++)
            {
                if (ct.IsCancellationRequested) break;
                List<string> pending = new List<string>();
                foreach (string psid in sids)
                {
                    if (!ProfileHasAU(GetCachedProfile(psid)))
                        pending.Add(psid);
                }
                if (pending.Count == 0) break;

                int done = 0;
                foreach (string sid in pending)
                {
                    if (ct.IsCancellationRequested) return;
                    int rem;
                    if (IsRateLimited(out rem)) return;
                    if (ProfileHasAU(GetCachedProfile(sid))) continue;
                    done++;
                    string passTag = pass > 1 ? "（重試）" : "";
                    SetStatus("🔄 正在自動同步 Overview 玩家官方 stats" + passTag + " (" + done + "/" + pending.Count + ")...");
                    try
                    {
                        string jsScroll = "(function(sid){ try {" +
                            "var links = document.querySelectorAll('a[href*=\"/profile/' + sid + '\"]');" +
                            "for (var i = 0; i < links.length; i++) {" +
                            "  if (!links[i].closest('leetify-cs-mini-profile')) {" +
                            "    links[i].scrollIntoView({ behavior: 'instant', block: 'center' });" +
                            "    return true;" +
                            "  }" +
                            "}" +
                            "return false;" +
                            "} catch(e){ return false; } })('" + sid + "');";
                        await webLeetify.CoreWebView2.ExecuteScriptAsync(jsScroll);
                        await Task.Delay(140, ct);

                        string jsHover = "(function(sid){ try {" +
                            "var links = document.querySelectorAll('a[href*=\"/profile/' + sid + '\"]');" +
                            "var a = null;" +
                            "for (var i = 0; i < links.length; i++) { if (!links[i].closest('leetify-cs-mini-profile')) { a = links[i]; break; } }" +
                            "if (!a) return false;" +
                            "var rect = a.getBoundingClientRect();" +
                            "var cx = Math.round(rect.left + Math.max(4, rect.width / 2));" +
                            "var cy = Math.round(rect.top + Math.max(4, rect.height / 2));" +
                            "var targets = [a];" +
                            "if (a.parentElement) targets.push(a.parentElement);" +
                            "var row = a.closest('tr, [role=\"row\"]');" +
                            "var av = row ? row.querySelector('leetify-common-avatar, img') : null;" +
                            "if (av) targets.push(av);" +
                            "for (var t = 0; t < targets.length; t++) {" +
                            "  targets[t].dispatchEvent(new PointerEvent('pointerenter', { bubbles: false, cancelable: true, clientX: cx, clientY: cy, view: window }));" +
                            "  targets[t].dispatchEvent(new MouseEvent('mouseenter', { bubbles: false, cancelable: true, clientX: cx, clientY: cy, view: window }));" +
                            "  targets[t].dispatchEvent(new MouseEvent('mouseover', { bubbles: true, cancelable: true, clientX: cx, clientY: cy, view: window }));" +
                            "}" +
                            "return true;" +
                            "} catch(e){ return false; } })('" + sid + "');";
                        await webLeetify.CoreWebView2.ExecuteScriptAsync(jsHover);

                        for (int tick = 0; tick < 13; tick++)
                        {
                            if (ct.IsCancellationRequested) break;
                            await Task.Delay(200, ct);
                            if (IsRateLimited(out rem)) break;
                            await webLeetify.CoreWebView2.ExecuteScriptAsync("if (window.__leetifyScanOverviewNow) window.__leetifyScanOverviewNow();");
                            if (ProfileHasAU(GetCachedProfile(sid))) break;
                        }

                        string jsLeave = "(function(sid){ try {" +
                            "var links = document.querySelectorAll('a[href*=\"/profile/' + sid + '\"]');" +
                            "for (var i = 0; i < links.length; i++) {" +
                            "  if (links[i].closest('leetify-cs-mini-profile')) continue;" +
                            "  links[i].dispatchEvent(new MouseEvent('mouseout', { bubbles: true, cancelable: true, view: window }));" +
                            "  links[i].dispatchEvent(new MouseEvent('mouseleave', { bubbles: false, cancelable: true, view: window }));" +
                            "  if (links[i].parentElement) links[i].parentElement.dispatchEvent(new MouseEvent('mouseleave', { bubbles: false, cancelable: true, view: window }));" +
                            "}" +
                            "} catch(e){} })('" + sid + "');";
                        await webLeetify.CoreWebView2.ExecuteScriptAsync(jsLeave);
                        await Task.Delay(450, ct);
                    }
                    catch { }
                }

                if (pass == 1 && !ct.IsCancellationRequested)
                {
                    try { await Task.Delay(600, ct); } catch { break; }
                }
            }

            try
            {
                if (leetifyReady && webLeetify.CoreWebView2 != null)
                    await webLeetify.CoreWebView2.ExecuteScriptAsync("window.scrollTo(0, 0);");
            }
            catch { }
        }

        private async Task ScrapeMissingProfilesSequentiallyAsync(List<string> sids)
        {
            if (scrapeCts != null)
            {
                try { scrapeCts.Cancel(); } catch { }
            }
            scrapeCts = new CancellationTokenSource();
            CancellationToken ct = scrapeCts.Token;

            int done = 0;
            int foundCount = 0;
            int total = sids.Count;

            foreach (string sid in sids)
            {
                if (ct.IsCancellationRequested) break;
                int rem;
                if (IsRateLimited(out rem))
                {
                    SetStatus("⚠️ Leetify 限流冷卻中（剩 " + rem + " 秒），已自動停止補抓");
                    break;
                }

                done++;
                string statusMsg = "🔍 低速補抓官方 Profile .inner 數值 (" + done + "/" + total + ")...";
                SetStatus(statusMsg);
                PostToDash(new Dictionary<string, object> { { "type", "scrapeStatus" }, { "text", statusMsg } });

                try
                {
                    Dictionary<string, object> scraped = await ScrapeSingleOfficialProfileAsync(sid, ct);
                    Dictionary<string, object> merged = GetCachedProfile(sid) ?? scraped ?? new Dictionary<string, object>();
                    merged["_scraping"] = false;
                    merged["_scraped"] = true;
                    merged["_cachedAt"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    if (ProfileHasAU(merged)) foundCount++;

                    PostToDash(new Dictionary<string, object>
                    {
                        { "type", "profileUpdated" },
                        { "steam64", sid },
                        { "profile", merged }
                    });
                }
                catch { }

                if (done < total && !ct.IsCancellationRequested)
                {
                    try { await Task.Delay(SCRAPE_GAP_MS, ct); } catch { break; }
                }
            }

            SaveDiskCaches();
            int remEnd;
            if (!ct.IsCancellationRequested && !IsRateLimited(out remEnd))
            {
                string finalMsg = "✅ 官方 Profile 補抓完成（新增 " + foundCount + "/" + total + " 位）";
                SetStatus(finalMsg);
                PostToDash(new Dictionary<string, object> { { "type", "scrapeStatus" }, { "text", finalMsg } });
            }
        }

        private async Task<Dictionary<string, object>> ScrapeSingleOfficialProfileAsync(string sid, CancellationToken ct)
        {
            if (!scraperReady || webScraper.CoreWebView2 == null) return null;
            int rem;
            if (IsRateLimited(out rem)) return null;

            activeScrapeSid = sid;
            activeScrapeApiTcs = new TaskCompletionSource<Dictionary<string, object>>();

            try
            {
                webScraper.CoreWebView2.Navigate(LEETIFY_PROFILE_BASE + sid);
            }
            catch
            {
                return null;
            }

            for (int step = 0; step < 14; step++)
            {
                if (ct.IsCancellationRequested || IsRateLimited(out rem)) return null;
                if (activeScrapeApiTcs.Task.IsCompleted && activeScrapeApiTcs.Task.Result != null)
                    return GetCachedProfile(sid);

                try { await Task.Delay(450, ct); } catch { return null; }

                if (activeScrapeApiTcs.Task.IsCompleted && activeScrapeApiTcs.Task.Result != null)
                    return GetCachedProfile(sid);

                if (step >= 2)
                {
                    Dictionary<string, object> domData = await ExtractProfileFromScraperDomAsync();
                    if (domData != null && ProfileHasAU(domData))
                    {
                        MergeIntoProfileCache(sid, domData, true);
                        return GetCachedProfile(sid);
                    }
                }
            }

            return GetCachedProfile(sid);
        }

        // Exact parser for Leetify's <div class="inner"><div class="stats"><div class="stat"><h3>Aim</h3><div class="value">8</div>...
        private async Task<Dictionary<string, object>> ExtractProfileFromScraperDomAsync()
        {
            try
            {
                string js = @"
(function(){
  try {
    var res = { aim: 0, utility: 0, positioning: 0, clutch: 0, opening: 0, premier: 0, wins: 0, totalRecent: 0, name: '' };
    var statEls = document.querySelectorAll('.inner .stats .stat, .stats .stat');
    for (var i = 0; i < statEls.length; i++) {
      var h3 = statEls[i].querySelector('h3');
      var valEl = statEls[i].querySelector('.value');
      if (!h3 || !valEl) continue;
      var k = (h3.textContent || '').trim().toLowerCase();
      var v = parseFloat((valEl.textContent || '').trim().replace('+', ''));
      if (isNaN(v)) continue;
      if (k === 'aim') res.aim = v;
      else if (k === 'utility') res.utility = v;
      else if (k === 'positioning') res.positioning = v;
      else if (k.indexOf('clutch') >= 0) res.clutch = v;
      else if (k.indexOf('opening') >= 0) res.opening = v;
    }
    var resEls = document.querySelectorAll('.inner .recent-results .result');
    if (resEls && resEls.length) {
      res.totalRecent = resEls.length;
      for (var r = 0; r < resEls.length; r++) {
        if ((resEls[r].textContent || '').trim().toUpperCase() === 'W') res.wins++;
      }
    }
    var h1 = document.querySelector('h1');
    if (h1 && h1.innerText) res.name = h1.innerText.trim().split('\n')[0];
    var text = (document.body && document.body.innerText) ? document.body.innerText : '';
    var premM = text.match(/(\d{1,2},\d{3})/);
    if (premM) { var pv = parseInt(premM[1].replace(/,/g, ''), 10); if (pv >= 1000 && pv <= 45000) res.premier = pv; }
    return JSON.stringify(res);
  } catch(e) { return '{}'; }
})();";
                string raw = await webScraper.CoreWebView2.ExecuteScriptAsync(js);
                string unescaped = UnescapeWebViewString(raw);
                if (string.IsNullOrEmpty(unescaped)) return null;

                Dictionary<string, object> d = jss.DeserializeObject(unescaped) as Dictionary<string, object>;
                if (d == null) return null;

                double aim = GetDouble(d, "aim", 0);
                double util = GetDouble(d, "utility", 0);
                double pos = GetDouble(d, "positioning", 0);
                double clutch = GetDouble(d, "clutch", 0);
                double opening = GetDouble(d, "opening", 0);
                if (aim <= 0 && util <= 0 && pos <= 0) return null;

                Dictionary<string, object> ratings = new Dictionary<string, object>
                {
                    { "aim", aim },
                    { "utility", util },
                    { "positioning", pos },
                    { "clutch", clutch },
                    { "opening", opening }
                };
                Dictionary<string, object> prof = new Dictionary<string, object>
                {
                    { "rating", ratings },
                    { "scrapedRatings", ratings },
                    { "_fromWebProfile", true },
                    { "_scraped", true }
                };
                string nm = GetStr(d, "name");
                if (!string.IsNullOrEmpty(nm)) prof["name"] = nm;
                int prem = GetInt(d, "premier", 0);
                if (prem >= 1000) prof["ranks"] = new Dictionary<string, object> { { "premier", prem } };
                int tot = GetInt(d, "totalRecent", 0);
                if (tot >= 3) prof["winrate"] = Math.Round((double)GetInt(d, "wins", 0) / tot, 3);
                return prof;
            }
            catch { return null; }
        }

        private bool IsProfileCacheFresh(string sid)
        {
            Dictionary<string, object> cached = GetCachedProfile(sid);
            if (cached == null) return false;
            long ts = GetLong(cached, "_cachedAt", 0);
            if (ts <= 0) return false;
            long age = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - ts;
            if (ProfileHasAU(cached)) return age < PROFILE_CACHE_TTL_SEC;
            return age < PRIVATE_PROFILE_TTL_SEC;
        }

        private async Task<Dictionary<string, object>> FetchProfilePacedAsync(string sid, bool force)
        {
            if (string.IsNullOrEmpty(sid)) return new Dictionary<string, object> { { "_private", true } };

            if (!force && IsProfileCacheFresh(sid))
                return GetCachedProfile(sid);

            int rem;
            if (IsRateLimited(out rem))
                return GetCachedProfile(sid) ?? new Dictionary<string, object> { { "_private", true } };

            Dictionary<string, object> merged = GetCachedProfile(sid) ?? new Dictionary<string, object>();

            string pubBody = await HttpGetPublicPacedAsync(PUBLIC_API + "/v3/profile?steam64_id=" + Uri.EscapeDataString(sid));
            if (!string.IsNullOrEmpty(pubBody))
            {
                try
                {
                    Dictionary<string, object> pubObj = jss.DeserializeObject(pubBody) as Dictionary<string, object>;
                    if (pubObj != null)
                    {
                        MergeDictionaries(merged, pubObj);
                        merged.Remove("_private");
                    }
                }
                catch { }
            }
            else if (!IsRateLimited(out rem))
            {
                string miniBody = await HttpGetLeetifyWebPacedAsync("https://api.cs-prod.leetify.com/api/mini-profiles/" + Uri.EscapeDataString(sid));
                if (!string.IsNullOrEmpty(miniBody))
                {
                    Dictionary<string, object> miniProf = NormalizeMiniProfilePayload(miniBody);
                    if (miniProf != null)
                    {
                        MergeDictionaries(merged, miniProf);
                        merged.Remove("_private");
                    }
                }
            }
            if (merged.Count == 0 && !IsRateLimited(out rem))
            {
                merged["_private"] = true;
            }

            if (!IsRateLimited(out rem))
            {
                merged["_cachedAt"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                lock (cacheLock) { profileCache[sid] = merged; }
            }
            if (string.IsNullOrEmpty(NormalizeAvatarUrl(GetStr(merged, "steamAvatarUrl"))) &&
                string.IsNullOrEmpty(NormalizeAvatarUrl(GetStr(merged, "avatar"))))
            {
                HydrateMissingAvatarsAsync(new[] { sid });
            }
            return merged;
        }

        private List<object> FindLocalSharedMatchesForPlayer(string sid)
        {
            List<object> foundFull = new List<object>();
            List<object> foundPartial = new List<object>();
            if (string.IsNullOrEmpty(sid)) return foundFull;

            List<Dictionary<string, object>> pool = new List<Dictionary<string, object>>();
            Dictionary<string, int> idToIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            Action<Dictionary<string, object>> addCandidate = delegate(Dictionary<string, object> m)
            {
                if (m == null) return;
                object[] stNew = GetMatchStatsArray(m);
                int newLen = stNew != null ? stNew.Length : 0;
                string mid = GetMatchId(m);
                if (!string.IsNullOrEmpty(mid))
                {
                    if (idToIndex.ContainsKey(mid))
                    {
                        int existingIdx = idToIndex[mid];
                        object[] stOld = GetMatchStatsArray(pool[existingIdx]);
                        int oldLen = stOld != null ? stOld.Length : 0;
                        if (newLen > oldLen)
                        {
                            pool[existingIdx] = m;
                        }
                        return;
                    }
                    idToIndex[mid] = pool.Count;
                }
                pool.Add(m);
            };

            lock (cacheLock)
            {
                foreach (Dictionary<string, object> cm in matchCache.Values)
                {
                    addCandidate(cm);
                }
            }
            if (currentMatches != null)
            {
                for (int i = 0; i < currentMatches.Count; i++)
                {
                    addCandidate(currentMatches[i] as Dictionary<string, object>);
                }
            }

            for (int i = 0; i < pool.Count; i++)
            {
                Dictionary<string, object> m = pool[i];
                object[] stats = GetMatchStatsArray(m);
                if (stats == null || stats.Length == 0) continue;
                bool matched = false;
                for (int j = 0; j < stats.Length; j++)
                {
                    Dictionary<string, object> p = stats[j] as Dictionary<string, object>;
                    if (p == null) continue;
                    string psid = GetStr(p, "steam64_id");
                    if (string.IsNullOrEmpty(psid)) psid = GetStr(p, "steam64Id");
                    if (string.IsNullOrEmpty(psid)) psid = GetStr(p, "steam_id");
                    if (string.Equals(psid, sid, StringComparison.OrdinalIgnoreCase))
                    {
                        matched = true;
                        break;
                    }
                }
                if (matched)
                {
                    if (IsFullMatchRoster(m)) foundFull.Add(m);
                    else foundPartial.Add(m);
                }
            }

            Comparison<object> sortByDateDesc = delegate(object a, object b)
            {
                Dictionary<string, object> da = a as Dictionary<string, object>;
                Dictionary<string, object> db = b as Dictionary<string, object>;
                string fa = GetStr(da, "finished_at");
                if (string.IsNullOrEmpty(fa)) fa = GetStr(da, "finishedAt");
                if (string.IsNullOrEmpty(fa)) fa = GetStr(da, "game_finished_at");
                string fb = GetStr(db, "finished_at");
                if (string.IsNullOrEmpty(fb)) fb = GetStr(db, "finishedAt");
                if (string.IsNullOrEmpty(fb)) fb = GetStr(db, "game_finished_at");
                if (string.IsNullOrEmpty(fa) && string.IsNullOrEmpty(fb)) return 0;
                if (string.IsNullOrEmpty(fa)) return 1;
                if (string.IsNullOrEmpty(fb)) return -1;
                return string.Compare(fb, fa, StringComparison.Ordinal);
            };

            if (foundFull.Count > 0)
            {
                foundFull.Sort(sortByDateDesc);
                return foundFull;
            }
            foundPartial.Sort(sortByDateDesc);
            return foundPartial;
        }

        private async Task<List<object>> ResolveMatchIdsAsync(object[] gameIds, int maxCount)
        {
            List<object> resolved = new List<object>();
            if (gameIds == null || gameIds.Length == 0) return resolved;

            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < gameIds.Length && resolved.Count < maxCount; i++)
            {
                string gid = gameIds[i] != null ? gameIds[i].ToString().Trim() : "";
                if (!IsValidUuid(gid) || !seen.Add(gid)) continue;

                Dictionary<string, object> cachedMatch = null;
                lock (cacheLock)
                {
                    if (matchCache.ContainsKey(gid)) cachedMatch = matchCache[gid];
                }
                if (cachedMatch != null)
                {
                    resolved.Add(cachedMatch);
                    continue;
                }

                Dictionary<string, object> fetched = await FetchMatchDetailsAsync(gid, false);
                if (fetched != null)
                {
                    resolved.Add(fetched);
                }
            }
            return resolved;
        }

        private List<object> FilterUsableMatches(object[] arr)
        {
            List<object> usable = new List<object>();
            if (arr == null || arr.Length == 0) return usable;
            for (int i = 0; i < arr.Length; i++)
            {
                Dictionary<string, object> m = arr[i] as Dictionary<string, object>;
                if (m == null) continue;
                if (IsFullMatchRoster(m) || IsValidUuid(GetMatchId(m)))
                {
                    usable.Add(m);
                }
            }
            return usable;
        }

        private async Task<List<object>> FetchPlayerMatchesAsync(string sid)
        {
            PlayerMatchesResult res = await FetchPlayerMatchesExAsync(sid, true);
            return res != null ? res.Matches : new List<object>();
        }

        private async Task<PlayerMatchesResult> FetchPlayerMatchesExAsync(string sid, bool allowLocalSharedFallback)
        {
            PlayerMatchesResult result = new PlayerMatchesResult();
            if (string.IsNullOrEmpty(sid)) return result;

            // 1. Public API (/v3/profile/matches)
            string body = await HttpGetPublicPacedAsync(PUBLIC_API + "/v3/profile/matches?steam64_id=" + Uri.EscapeDataString(sid));
            if (!string.IsNullOrEmpty(body))
            {
                try
                {
                    object parsed = jss.DeserializeObject(body);
                    object[] arr = parsed as object[];
                    if (arr != null && arr.Length > 0)
                    {
                        result.Matches = arr.ToList();
                        result.SharedLocalOnly = false;
                        return result;
                    }
                    Dictionary<string, object> dict = parsed as Dictionary<string, object>;
                    if (dict != null)
                    {
                        object[] mArr = GetArray(dict, "matches") ?? GetArray(dict, "games");
                        if (mArr != null && mArr.Length > 0)
                        {
                            result.Matches = mArr.ToList();
                            result.SharedLocalOnly = false;
                            return result;
                        }
                    }
                }
                catch { }
            }

            // 2. Zero-key Leetify web mini-profiles + /api/games/{uuid} (works with NO API key and NO login!)
            string miniMatchBody = await HttpGetLeetifyWebPacedAsync("https://api.cs-prod.leetify.com/api/mini-profiles/" + Uri.EscapeDataString(sid));
            if (!string.IsNullOrEmpty(miniMatchBody))
            {
                try
                {
                    Dictionary<string, object> miniProf = NormalizeMiniProfilePayload(miniMatchBody);
                    if (miniProf != null)
                    {
                        MergeIntoProfileCache(sid, miniProf, false);
                        object[] rmArr = GetArray(miniProf, "recentMatches") ?? GetArray(miniProf, "recent_matches");
                        if (rmArr != null && rmArr.Length > 0)
                        {
                            List<object> miniUuids = new List<object>();
                            for (int i = 0; i < rmArr.Length; i++)
                            {
                                Dictionary<string, object> rObj = rmArr[i] as Dictionary<string, object>;
                                if (rObj == null) continue;
                                string rMid = GetStr(rObj, "id");
                                if (IsValidUuid(rMid) && !miniUuids.Contains(rMid))
                                    miniUuids.Add(rMid);
                            }
                            if (miniUuids.Count > 0)
                            {
                                List<object> resolvedMini = await ResolveMatchIdsAsync(miniUuids.ToArray(), 5);
                                HashSet<string> seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                                foreach (object em in resolvedMini)
                                {
                                    string eid = GetMatchId(em as Dictionary<string, object>);
                                    if (!string.IsNullOrEmpty(eid)) seenIds.Add(eid);
                                }

                                if (string.Equals(sid, currentSteam64, StringComparison.OrdinalIgnoreCase))
                                {
                                    List<string> uncachedAu = new List<string>();
                                    lock (cacheLock)
                                    {
                                        foreach (string k in matchHistoryAU.Keys)
                                        {
                                            if (resolvedMini.Count >= 100) break;
                                            if (!IsValidUuid(k) || seenIds.Contains(k)) continue;
                                            if (matchCache.ContainsKey(k) && matchCache[k] != null)
                                            {
                                                resolvedMini.Add(matchCache[k]);
                                                seenIds.Add(k);
                                            }
                                            else
                                            {
                                                uncachedAu.Add(k);
                                            }
                                        }
                                    }
                                    if (resolvedMini.Count < 10 && uncachedAu.Count > 0)
                                    {
                                        int syncLimit = Math.Min(5, uncachedAu.Count);
                                        for (int ui = 0; ui < syncLimit && resolvedMini.Count < 10; ui++)
                                        {
                                            int sRem;
                                            if (IsRateLimited(out sRem)) break;
                                            Dictionary<string, object> fetched = await FetchMatchDetailsAsync(uncachedAu[ui], false);
                                            if (fetched != null)
                                            {
                                                string fid = GetMatchId(fetched);
                                                if (!string.IsNullOrEmpty(fid) && seenIds.Add(fid))
                                                    resolvedMini.Add(fetched);
                                            }
                                        }
                                    }
                                }

                                if (allowLocalSharedFallback)
                                {
                                    List<object> cachedExtras = FindLocalSharedMatchesForPlayer(sid);
                                    foreach (object cm in cachedExtras)
                                    {
                                        if (resolvedMini.Count >= 100) break;
                                        string cid = GetMatchId(cm as Dictionary<string, object>);
                                        if (!string.IsNullOrEmpty(cid) && seenIds.Add(cid))
                                            resolvedMini.Add(cm);
                                    }
                                }
                                if (resolvedMini.Count > 0)
                                {
                                    resolvedMini = resolvedMini
                                        .OrderByDescending(x => ParseMatchSortTime(x as Dictionary<string, object>))
                                        .Take(100)
                                        .ToList();
                                    lastPublicApiUnauthorized = false;
                                    result.Matches = resolvedMini;
                                    result.SharedLocalOnly = false;
                                    return result;
                                }
                            }
                        }
                    }
                }
                catch { }
            }

            // 3. Cached profile (hydrate stubs from matchCache + merge local full matches, never return raw stubs when full matches exist)
            Dictionary<string, object> prof = GetCachedProfile(sid);
            if (prof != null)
            {
                object[] rm = GetArray(prof, "recent_matches") ?? GetArray(prof, "games");
                List<object> usableCached = FilterUsableMatches(rm);
                List<object> merged = new List<object>();
                Dictionary<string, int> mergedIdx = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

                Action<Dictionary<string, object>> addMerged = delegate(Dictionary<string, object> cand)
                {
                    if (cand == null) return;
                    string cid = GetMatchId(cand);
                    if (!string.IsNullOrEmpty(cid) && mergedIdx.ContainsKey(cid))
                    {
                        int idx = mergedIdx[cid];
                        Dictionary<string, object> oldM = merged[idx] as Dictionary<string, object>;
                        if (IsFullMatchRoster(cand) && !IsFullMatchRoster(oldM))
                            merged[idx] = cand;
                        return;
                    }
                    if (!string.IsNullOrEmpty(cid)) mergedIdx[cid] = merged.Count;
                    merged.Add(cand);
                };

                for (int i = 0; i < usableCached.Count; i++)
                {
                    Dictionary<string, object> entry = usableCached[i] as Dictionary<string, object>;
                    if (entry == null) continue;
                    string eid = GetMatchId(entry);
                    Dictionary<string, object> fullFromCache = null;
                    if (!string.IsNullOrEmpty(eid))
                    {
                        lock (cacheLock)
                        {
                            if (matchCache.ContainsKey(eid) && IsFullMatchRoster(matchCache[eid]))
                                fullFromCache = matchCache[eid];
                        }
                    }
                    addMerged(fullFromCache != null ? fullFromCache : entry);
                }

                if (allowLocalSharedFallback)
                {
                    List<object> localFull = FindLocalSharedMatchesForPlayer(sid);
                    for (int i = 0; i < localFull.Count; i++)
                    {
                        addMerged(localFull[i] as Dictionary<string, object>);
                    }
                }

                List<object> fullOnly = merged.Where(x => IsFullMatchRoster(x as Dictionary<string, object>)).ToList();
                if (fullOnly.Count > 0)
                {
                    fullOnly = fullOnly
                        .OrderByDescending(x => ParseMatchSortTime(x as Dictionary<string, object>))
                        .Take(100)
                        .ToList();
                    result.Matches = fullOnly;
                    result.SharedLocalOnly = false;
                    return result;
                }

                if (merged.Count > 0)
                {
                    result.Matches = merged
                        .OrderByDescending(x => ParseMatchSortTime(x as Dictionary<string, object>))
                        .Take(100)
                        .ToList();
                    result.SharedLocalOnly = false;
                    return result;
                }

                object[] cachedGids = GetArray(prof, "gameIds");
                if (cachedGids != null && cachedGids.Length > 0)
                {
                    List<object> resolvedCached = await ResolveMatchIdsAsync(cachedGids, 8);
                    if (resolvedCached.Count > 0)
                    {
                        result.Matches = resolvedCached;
                        result.SharedLocalOnly = false;
                        return result;
                    }
                }
            }

            // 4. Local shared matches fallback (currentMatches + matchCache)
            if (allowLocalSharedFallback)
            {
                List<object> shared = FindLocalSharedMatchesForPlayer(sid);
                if (shared.Count > 0)
                {
                    result.Matches = shared;
                    result.SharedLocalOnly = true;
                    return result;
                }
            }

            return result;
        }

        private async Task<Dictionary<string, object>> FetchMatchDetailsAsync(string mid, bool force)
        {
            if (!force)
            {
                lock (cacheLock)
                {
                    if (matchCache.ContainsKey(mid) && IsFullMatchRoster(matchCache[mid]))
                        return matchCache[mid];
                }
            }

            string body = "";
            bool tryPublic = !string.IsNullOrEmpty(currentApiKey) || !lastPublicApiUnauthorized;
            if (tryPublic)
                body = await HttpGetPublicPacedAsync(PUBLIC_API + "/v2/matches/" + Uri.EscapeDataString(mid));
            bool fromInternalGame = false;
            if (string.IsNullOrEmpty(body) && IsValidUuid(mid))
            {
                body = await HttpGetLeetifyWebPacedAsync("https://api.cs-prod.leetify.com/api/games/" + Uri.EscapeDataString(mid));
                fromInternalGame = !string.IsNullOrEmpty(body);
            }
            if (!string.IsNullOrEmpty(body))
            {
                try
                {
                    Dictionary<string, object> obj = jss.DeserializeObject(body) as Dictionary<string, object>;
                    if (obj != null)
                    {
                        if (fromInternalGame) obj = NormalizeInternalGamePayload(obj);
                        lock (cacheLock)
                        {
                            if (!matchCache.ContainsKey(mid) || IsFullMatchRoster(obj) || !IsFullMatchRoster(matchCache[mid]))
                                matchCache[mid] = obj;
                        }
                        return obj;
                    }
                }
                catch { }
            }
            return null;
        }

        private async Task<string> HttpGetLeetifyWebPacedAsync(string url)
        {
            int rem;
            if (IsRateLimited(out rem)) return "";

            await apiGate.WaitAsync();
            try
            {
                if (IsRateLimited(out rem)) return "";

                double sinceMs = (DateTime.UtcNow - lastApiCallUtc).TotalMilliseconds;
                if (sinceMs < API_MIN_GAP_MS)
                {
                    await Task.Delay((int)(API_MIN_GAP_MS - sinceMs));
                }
                lastApiCallUtc = DateTime.UtcNow;

                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    req.Headers.TryAddWithoutValidation("Origin", "https://leetify.com");
                    req.Headers.TryAddWithoutValidation("Referer", "https://leetify.com/");
                    if (!string.IsNullOrEmpty(capturedBearerToken))
                    {
                        string tok = capturedBearerToken.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                            ? capturedBearerToken
                            : ("Bearer " + capturedBearerToken);
                        req.Headers.TryAddWithoutValidation("Authorization", tok);
                    }
                    using (HttpResponseMessage resp = await http.SendAsync(req))
                    {
                        if ((int)resp.StatusCode == 429)
                        {
                            TriggerRateLimit(60);
                            return "";
                        }
                        if (!resp.IsSuccessStatusCode) return "";
                        return await resp.Content.ReadAsStringAsync();
                    }
                }
            }
            catch (Exception ex) { LogError("HttpGetLeetifyWebPacedAsync", ex); return ""; }
            finally { apiGate.Release(); }
        }

        private Dictionary<string, object> NormalizeMiniProfilePayload(string body)
        {
            try
            {
                Dictionary<string, object> d = jss.DeserializeObject(body) as Dictionary<string, object>;
                if (d == null) return null;

                string av = NormalizeAvatarUrl(GetStr(d, "steamAvatarUrl"));
                if (!string.IsNullOrEmpty(av))
                {
                    d["steamAvatarUrl"] = av;
                    d["avatar"] = av;
                }

                Dictionary<string, object> rObj = d.ContainsKey("ratings") ? d["ratings"] as Dictionary<string, object> : null;
                if (rObj != null)
                {
                    Dictionary<string, object> rat = new Dictionary<string, object>();
                    rat["aim"] = GetDouble(rObj, "aim", 0);
                    rat["utility"] = GetDouble(rObj, "utility", 0);
                    rat["positioning"] = GetDouble(rObj, "positioning", 0);
                    rat["clutch"] = GetDouble(rObj, "clutch", 0);
                    rat["opening"] = GetDouble(rObj, "opening", 0);
                    rat["ct_leetify"] = GetDouble(rObj, "ctLeetify", 0);
                    rat["t_leetify"] = GetDouble(rObj, "tLeetify", 0);
                    rat["leetify"] = GetDouble(rObj, "leetify", 0);
                    d["rating"] = rat;
                }

                object[] rm = GetArray(d, "recentMatches");
                if (rm != null && rm.Length > 0)
                {
                    d["recent_matches"] = rm;
                    int w = 0, dec = 0;
                    foreach (object item in rm)
                    {
                        Dictionary<string, object> m = item as Dictionary<string, object>;
                        if (m == null) continue;
                        string res = GetStr(m, "result").ToLowerInvariant();
                        if (res == "win" || res == "w") { w++; dec++; }
                        else if (res == "loss" || res == "lose" || res == "l") { dec++; }
                    }
                    if (dec > 0 && !d.ContainsKey("winrate"))
                        d["winrate"] = Math.Round((double)w / dec, 3);
                }

                return d;
            }
            catch { return null; }
        }

        private Dictionary<string, object> NormalizeInternalGamePayload(Dictionary<string, object> obj)
        {
            if (obj == null) return null;
            try
            {
                string id = GetStr(obj, "id");
                if (!string.IsNullOrEmpty(id)) obj["id"] = id;
                string mapName = GetStr(obj, "mapName");
                if (!string.IsNullOrEmpty(mapName) && !obj.ContainsKey("map_name")) obj["map_name"] = mapName;
                string fin = GetStr(obj, "finishedAt");
                if (!string.IsNullOrEmpty(fin) && !obj.ContainsKey("finished_at")) obj["finished_at"] = fin;
                string ds = GetStr(obj, "dataSource");
                if (!string.IsNullOrEmpty(ds) && !obj.ContainsKey("data_source")) obj["data_source"] = ds;

                object[] ps = GetArray(obj, "playerStats");
                int t2Score = -1, t3Score = -1;
                if (ps != null && ps.Length > 0)
                {
                    List<object> normStats = new List<object>();
                    foreach (object item in ps)
                    {
                        Dictionary<string, object> p = item as Dictionary<string, object>;
                        if (p == null) continue;
                        int initTeam = GetInt(p, "initialTeamNumber", 2);
                        int kills = GetInt(p, "totalKills", 0);
                        double hsp = GetDouble(p, "hsp", 0);
                        int hsKills = (int)Math.Round(kills * (hsp > 1.0 ? hsp / 100.0 : hsp));
                        if (t2Score < 0 && initTeam == 2)
                        {
                            int w = GetInt(p, "ctRoundsWon", 0) + GetInt(p, "tRoundsWon", 0);
                            int l = GetInt(p, "ctRoundsLost", 0) + GetInt(p, "tRoundsLost", 0);
                            if (w + l > 0) { t2Score = w; t3Score = l; }
                        }
                        Dictionary<string, object> np = new Dictionary<string, object>
                        {
                            { "steam64_id", GetStr(p, "steam64Id") },
                            { "name", GetStr(p, "name") },
                            { "initial_team_number", initTeam },
                            { "total_kills", kills },
                            { "total_deaths", GetInt(p, "totalDeaths", 0) },
                            { "total_assists", GetInt(p, "totalAssists", 0) },
                            { "total_hs_kills", hsKills },
                            { "dpr", GetDouble(p, "dpr", 0) },
                            { "leetify_rating", GetDouble(p, "leetifyRating", 0) },
                            { "t_leetify_rating", GetDouble(p, "tLeetifyRating", 0) },
                            { "ct_leetify_rating", GetDouble(p, "ctLeetifyRating", 0) },
                            { "aim_rating", GetDouble(p, "aimRating", 0) },
                            { "preaim", GetDouble(p, "preaim", 0) },
                            { "reaction_time", GetDouble(p, "reactionTime", 0) },
                            { "accuracy", GetDouble(p, "accuracy", 0) },
                            { "accuracy_enemy_spotted", GetDouble(p, "accuracyEnemySpotted", 0) },
                            { "accuracy_head", GetDouble(p, "accuracyHead", 0) },
                            { "spray_accuracy", GetDouble(p, "sprayAccuracy", 0) },
                            { "counter_strafing_shots_good_ratio", GetDouble(p, "counterStrafingShotsGoodRatio", 0) },
                            { "flashbang_thrown", GetInt(p, "flashbangThrown", 0) },
                            { "flashbang_hit_foe", GetInt(p, "flashbangHitFoe", 0) },
                            { "flashbang_hit_foe_avg_duration", GetDouble(p, "flashbangHitFoeAvgDuration", 0) },
                            { "flashbang_leading_to_kill", GetInt(p, "flashbangLeadingToKill", 0) },
                            { "flash_assist", GetInt(p, "flashAssist", 0) },
                            { "he_foes_damage_avg", GetDouble(p, "heFoesDamageAvg", 0) },
                            { "utility_on_death_avg", GetDouble(p, "utilityOnDeathAvg", 0) },
                            { "molotov_thrown", GetInt(p, "molotovThrown", 0) },
                            { "smoke_thrown", GetInt(p, "smokeThrown", 0) },
                            { "he_thrown", GetInt(p, "heThrown", 0) },
                            { "trade_kills_succeed", GetInt(p, "tradeKillsSucceeded", 0) },
                            { "trade_kill_attempts", GetInt(p, "tradeKillAttempts", 0) },
                            { "trade_kill_opportunities", GetInt(p, "tradeKillOpportunities", 0) },
                            { "rounds_survived_percentage", GetDouble(p, "roundsSurvivedPercentage", 0) },
                            { "multi2k", GetInt(p, "multi2k", 0) },
                            { "multi3k", GetInt(p, "multi3k", 0) },
                            { "multi4k", GetInt(p, "multi4k", 0) },
                            { "multi5k", GetInt(p, "multi5k", 0) }
                        };
                        normStats.Add(np);
                    }
                    obj["stats"] = normStats.ToArray();
                }

                if (t2Score < 0)
                {
                    object[] tsRaw = GetArray(obj, "teamScores");
                    if (tsRaw != null && tsRaw.Length >= 2)
                    {
                        try { t2Score = Convert.ToInt32(tsRaw[0]); t3Score = Convert.ToInt32(tsRaw[1]); } catch { }
                    }
                }
                if (t2Score >= 0 && t3Score >= 0)
                {
                    obj["team_scores"] = new object[]
                    {
                        new Dictionary<string, object> { { "team_number", 2 }, { "score", t2Score } },
                        new Dictionary<string, object> { { "team_number", 3 }, { "score", t3Score } }
                    };
                }
            }
            catch { }
            return obj;
        }

        private async Task<string> HttpGetPublicPacedAsync(string url)
        {
            int rem;
            if (IsRateLimited(out rem)) return "";

            await apiGate.WaitAsync();
            try
            {
                if (IsRateLimited(out rem)) return "";

                double sinceMs = (DateTime.UtcNow - lastApiCallUtc).TotalMilliseconds;
                if (sinceMs < API_MIN_GAP_MS)
                {
                    await Task.Delay((int)(API_MIN_GAP_MS - sinceMs));
                }
                lastApiCallUtc = DateTime.UtcNow;

                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    if (!string.IsNullOrEmpty(currentApiKey))
                        req.Headers.TryAddWithoutValidation("_leetify_key", currentApiKey);
                    using (HttpResponseMessage resp = await http.SendAsync(req))
                    {
                        if ((int)resp.StatusCode == 429)
                        {
                            int retrySec = 60;
                            try
                            {
                                IEnumerable<string> vals;
                                if (resp.Headers.TryGetValues("Retry-After", out vals))
                                {
                                    int parsed;
                                    if (int.TryParse(vals.FirstOrDefault(), out parsed)) retrySec = parsed;
                                }
                            }
                            catch { }
                            TriggerRateLimit(retrySec);
                            return "";
                        }
                        if ((int)resp.StatusCode == 401)
                        {
                            lastPublicApiUnauthorized = true;
                            return "";
                        }
                        if (!resp.IsSuccessStatusCode) return "";
                        lastPublicApiUnauthorized = false;
                        return await resp.Content.ReadAsStringAsync();
                    }
                }
            }
            catch (Exception ex)
            {
                LogError("HttpGetPublicPacedAsync", ex);
                return "";
            }
            finally
            {
                apiGate.Release();
            }
        }

        private async Task<string> HttpGetInternalAuthedAsync(string url)
        {
            if (string.IsNullOrEmpty(capturedBearerToken)) return "";
            int rem;
            if (IsRateLimited(out rem)) return "";

            await apiGate.WaitAsync();
            try
            {
                if (IsRateLimited(out rem)) return "";

                double sinceMs = (DateTime.UtcNow - lastApiCallUtc).TotalMilliseconds;
                if (sinceMs < API_MIN_GAP_MS)
                {
                    await Task.Delay((int)(API_MIN_GAP_MS - sinceMs));
                }
                lastApiCallUtc = DateTime.UtcNow;

                using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url))
                {
                    string tok = capturedBearerToken.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                        ? capturedBearerToken
                        : ("Bearer " + capturedBearerToken);
                    req.Headers.TryAddWithoutValidation("Authorization", tok);
                    using (HttpResponseMessage resp = await http.SendAsync(req))
                    {
                        if ((int)resp.StatusCode == 429)
                        {
                            int retrySec = 60;
                            try
                            {
                                IEnumerable<string> vals;
                                if (resp.Headers.TryGetValues("Retry-After", out vals))
                                {
                                    int parsed;
                                    if (int.TryParse(vals.FirstOrDefault(), out parsed)) retrySec = parsed;
                                }
                            }
                            catch { }
                            TriggerRateLimit(retrySec);
                            return "";
                        }
                        if ((int)resp.StatusCode == 401)
                        {
                            lastPublicApiUnauthorized = true;
                            return "";
                        }
                        if (!resp.IsSuccessStatusCode) return "";
                        lastPublicApiUnauthorized = false;
                        return await resp.Content.ReadAsStringAsync();
                    }
                }
            }
            catch (Exception ex)
            {
                LogError("HttpGetPublicPacedAsync", ex);
                return "";
            }
            finally
            {
                apiGate.Release();
            }
        }

        private void TryIngestOfficialProfileJson(string reqUrl, string body)
        {
            Dictionary<string, object> parsed = TryParseOfficialProfilePayload(body);
            if (parsed == null) return;

            string sid = ExtractSteam64FromText(reqUrl);
            if (string.IsNullOrEmpty(sid)) sid = ExtractSteam64FromText(body);
            if (string.IsNullOrEmpty(sid)) return;

            MergeIntoProfileCache(sid, parsed, true);
            Dictionary<string, object> merged = GetCachedProfile(sid);
            if (merged != null)
            {
                PostToDash(new Dictionary<string, object>
                {
                    { "type", "profileUpdated" },
                    { "steam64", sid },
                    { "profile", merged }
                });
            }
        }

        private void TryIngestOfficialMatchJson(string body)
        {
            try
            {
                Dictionary<string, object> obj = jss.DeserializeObject(body) as Dictionary<string, object>;
                if (obj == null) return;
                object[] ps = GetArray(obj, "playerStats") ?? GetArray(obj, "stats") ?? GetArray(obj, "players");
                if (ps == null || ps.Length == 0) return;

                Dictionary<string, object> found = new Dictionary<string, object>();
                foreach (object item in ps)
                {
                    Dictionary<string, object> p = item as Dictionary<string, object>;
                    if (p == null) continue;
                    string sid = GetStr(p, "steam64Id");
                    if (string.IsNullOrEmpty(sid)) sid = GetStr(p, "steam64_id");
                    string nm = GetStr(p, "name");
                    if (string.IsNullOrEmpty(nm)) nm = GetStr(p, "username");

                    Dictionary<string, object> r = (p.ContainsKey("ratings") ? p["ratings"] as Dictionary<string, object> : null) ??
                                                   (p.ContainsKey("rating") ? p["rating"] as Dictionary<string, object> : null);
                    double aim = GetDouble(r, "aim", GetDouble(p, "aim", GetDouble(p, "aimRating", GetDouble(p, "aim_rating", 0))));
                    double util = GetDouble(r, "utility", GetDouble(p, "utility", GetDouble(p, "utilityRating", GetDouble(p, "utility_rating", 0))));
                    if (aim > 0 || util > 0)
                    {
                        Dictionary<string, object> au = new Dictionary<string, object> { { "aim", aim }, { "utility", util } };
                        Dictionary<string, Dictionary<string, object>> targetAU = activeScraperIsInspector ? inspectorMatchAU : matchOfficialAU;
                        if (!string.IsNullOrEmpty(sid)) { targetAU[sid] = au; found[sid] = au; }
                        if (!string.IsNullOrEmpty(nm)) { string nk = "name:" + nm.Trim().ToLowerInvariant(); targetAU[nk] = au; found[nk] = au; }
                    }
                }

                if (found.Count > 0)
                {
                    PostToDash(new Dictionary<string, object>
                    {
                        { "type", "matchAUUpdated" },
                        { "forInspector", activeScraperIsInspector },
                        { "matchAU", found }
                    });
                }
            }
            catch { }
        }

        private Dictionary<string, object> TryParseOfficialProfilePayload(string body)
        {
            try
            {
                Dictionary<string, object> obj = jss.DeserializeObject(body) as Dictionary<string, object>;
                if (obj == null) return null;

                Dictionary<string, object> rgr = obj.ContainsKey("recentGameRatings") ? obj["recentGameRatings"] as Dictionary<string, object> : null;
                Dictionary<string, object> rat = obj.ContainsKey("rating") ? obj["rating"] as Dictionary<string, object> : null;

                if (rgr != null && rat == null)
                {
                    obj["rating"] = new Dictionary<string, object>
                    {
                        { "aim", GetDouble(rgr, "aim", 0) },
                        { "utility", GetDouble(rgr, "utility", 0) },
                        { "positioning", GetDouble(rgr, "positioning", 0) },
                        { "clutch", GetDouble(rgr, "clutch", 0) },
                        { "opening", GetDouble(rgr, "opening", 0) }
                    };
                }

                Dictionary<string, object> meta = obj.ContainsKey("meta") ? obj["meta"] as Dictionary<string, object> : null;
                if (meta != null)
                {
                    string nm = GetStr(meta, "name");
                    if (!string.IsNullOrEmpty(nm) && string.IsNullOrEmpty(GetStr(obj, "name")))
                        obj["name"] = nm;
                    string s64 = GetStr(meta, "steam64Id");
                    if (!string.IsNullOrEmpty(s64) && string.IsNullOrEmpty(GetStr(obj, "steam64_id")))
                        obj["steam64_id"] = s64;
                }

                return obj;
            }
            catch { return null; }
        }

        private bool ProfileHasAU(Dictionary<string, object> prof)
        {
            if (prof == null) return false;
            string[] buckets = new string[] { "scrapedRatings", "recentGameRatings", "rating", "ratings", "stats" };
            foreach (string b in buckets)
            {
                if (prof.ContainsKey(b))
                {
                    Dictionary<string, object> d = prof[b] as Dictionary<string, object>;
                    if (d != null)
                    {
                        double a = GetDouble(d, "aim", GetDouble(d, "aim_rating", GetDouble(d, "aimRating", 0)));
                        double u = GetDouble(d, "utility", GetDouble(d, "utility_rating", GetDouble(d, "utilityRating", 0)));
                        if (a > 0 || u > 0) return true;
                    }
                }
            }
            return GetDouble(prof, "aim", 0) > 0 || GetDouble(prof, "utility", 0) > 0;
        }

        private void MergeIntoProfileCache(string sid, Dictionary<string, object> incoming, bool markScraped)
        {
            lock (cacheLock)
            {
                Dictionary<string, object> cur = profileCache.ContainsKey(sid) ? profileCache[sid] : new Dictionary<string, object>();
                MergeDictionaries(cur, incoming);
                cur.Remove("_private");
                if (markScraped) cur["_scraped"] = true;
                cur["_cachedAt"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                profileCache[sid] = cur;
            }
        }

        private void MergeDictionaries(Dictionary<string, object> target, Dictionary<string, object> src)
        {
            if (target == null || src == null) return;
            foreach (var kv in src)
            {
                if (kv.Value == null) continue;
                Dictionary<string, object> srcSub = kv.Value as Dictionary<string, object>;
                Dictionary<string, object> tgtSub = target.ContainsKey(kv.Key) ? target[kv.Key] as Dictionary<string, object> : null;
                if (srcSub != null && tgtSub != null)
                    MergeDictionaries(tgtSub, srcSub);
                else
                    target[kv.Key] = kv.Value;
            }
        }

        private Dictionary<string, object> GetCachedProfile(string sid)
        {
            lock (cacheLock)
            {
                return profileCache.ContainsKey(sid) ? profileCache[sid] : null;
            }
        }

        private List<string> ExtractMatchPlayerSteam64s(Dictionary<string, object> m)
        {
            HashSet<string> set = new HashSet<string>();
            if (m == null) return set.ToList();
            object[] stats = GetArray(m, "stats") ?? GetArray(m, "playerStats") ?? GetArray(m, "players");
            if (stats != null)
            {
                foreach (object item in stats)
                {
                    Dictionary<string, object> p = item as Dictionary<string, object>;
                    if (p == null) continue;
                    string sid = GetStr(p, "steam64_id");
                    if (string.IsNullOrEmpty(sid)) sid = GetStr(p, "steam64Id");
                    if (!string.IsNullOrEmpty(sid)) set.Add(sid);
                }
            }
            if (!string.IsNullOrEmpty(currentSteam64)) set.Add(currentSteam64);
            return set.ToList();
        }

        private void NotifyNewMatch(Dictionary<string, object> m)
        {
            if (m == null) return;
            try
            {
                string map = GetStr(m, "map_name");
                if (string.IsNullOrEmpty(map)) map = GetStr(m, "mapName");
                map = Regex.Replace(map, "^de_|^cs_", "", RegexOptions.IgnoreCase).ToUpperInvariant();
                if (string.IsNullOrEmpty(map)) map = "CS2";

                object[] stats = GetMatchStatsArray(m);
                int myTeam = -1;
                int kills = 0, deaths = 0, assists = 0;
                double rating = 0;
                if (stats != null)
                {
                    for (int i = 0; i < stats.Length; i++)
                    {
                        Dictionary<string, object> p = stats[i] as Dictionary<string, object>;
                        if (p == null) continue;
                        string psid = GetStr(p, "steam64_id");
                        if (string.IsNullOrEmpty(psid)) psid = GetStr(p, "steam64Id");
                        if (string.Equals(psid, currentSteam64, StringComparison.OrdinalIgnoreCase))
                        {
                            myTeam = GetInt(p, "initial_team_number", GetInt(p, "team_number", -1));
                            kills = GetInt(p, "total_kills", GetInt(p, "kills", 0));
                            deaths = GetInt(p, "total_deaths", GetInt(p, "deaths", 0));
                            assists = GetInt(p, "total_assists", GetInt(p, "assists", 0));
                            rating = GetDouble(p, "leetify_rating", GetDouble(p, "leetifyRating", 0));
                            if (rating != 0 && Math.Abs(rating) <= 1.2) rating *= 100.0;
                            break;
                        }
                    }
                }

                int mySc = 0, enSc = 0;
                object[] ts = GetArray(m, "team_scores") ?? GetArray(m, "teamScores");
                if (ts != null)
                {
                    for (int i = 0; i < ts.Length; i++)
                    {
                        Dictionary<string, object> t = ts[i] as Dictionary<string, object>;
                        if (t == null) continue;
                        int tn = GetInt(t, "team_number", GetInt(t, "teamNumber", -1));
                        int sc = GetInt(t, "score", 0);
                        if (tn == myTeam) mySc = sc;
                        else if (tn >= 0) enSc = sc;
                    }
                }

                string res = mySc > enSc ? "WIN" : (mySc < enSc ? "LOSS" : "DRAW");
                string ratStr = (rating >= 0 ? "+" : "") + rating.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
                bool en = currentLang == "en";
                string title = en ? ("New Match Synced · " + map) : ("新對局已同步 · " + map);
                string body = map + " " + mySc.ToString() + ":" + enSc.ToString() + " " + res +
                              " · Rating " + ratStr + " · K/D/A " + kills.ToString() + "/" + deaths.ToString() + "/" + assists.ToString();

                ShowTrayBalloon(title, body);
                PostToDash(new Dictionary<string, object> { { "type", "newMatchToast" }, { "title", title }, { "text", body } });
            }
            catch { }
        }

        private Dictionary<string, object> BuildEncounterStatsMap()
        {
            Dictionary<string, object> result = new Dictionary<string, object>();
            string focusSid = string.IsNullOrEmpty(viewingFriendSid) ? currentSteam64 : viewingFriendSid;
            if (string.IsNullOrEmpty(focusSid)) return result;

            List<Dictionary<string, object>> cachedList = new List<Dictionary<string, object>>();
            lock (cacheLock)
            {
                foreach (Dictionary<string, object> cm in matchCache.Values)
                {
                    cachedList.Add(cm);
                }
            }

            Dictionary<string, int[]> counts = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> lastMaps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < cachedList.Count; i++)
            {
                Dictionary<string, object> m = cachedList[i];
                if (!IsFullMatchRoster(m)) continue;
                string mid = GetMatchId(m);
                if (!string.IsNullOrEmpty(currentMatchId) && string.Equals(mid, currentMatchId, StringComparison.OrdinalIgnoreCase)) continue;

                object[] stats = GetMatchStatsArray(m);
                if (stats == null) continue;

                int focusTeam = -1;
                for (int j = 0; j < stats.Length; j++)
                {
                    Dictionary<string, object> p = stats[j] as Dictionary<string, object>;
                    if (p == null) continue;
                    string psid = GetStr(p, "steam64_id");
                    if (string.IsNullOrEmpty(psid)) psid = GetStr(p, "steam64Id");
                    if (string.Equals(psid, focusSid, StringComparison.OrdinalIgnoreCase))
                    {
                        focusTeam = GetInt(p, "initial_team_number", GetInt(p, "team_number", -1));
                        break;
                    }
                }
                if (focusTeam < 0) continue;

                int mySc = 0, enSc = 0;
                object[] ts = GetArray(m, "team_scores") ?? GetArray(m, "teamScores");
                if (ts != null)
                {
                    for (int k = 0; k < ts.Length; k++)
                    {
                        Dictionary<string, object> t = ts[k] as Dictionary<string, object>;
                        if (t == null) continue;
                        int tn = GetInt(t, "team_number", GetInt(t, "teamNumber", -1));
                        int sc = GetInt(t, "score", 0);
                        if (tn == focusTeam) mySc = sc;
                        else if (tn >= 0) enSc = sc;
                    }
                }
                bool focusWon = mySc > enSc;
                string mp = GetStr(m, "map_name");
                if (string.IsNullOrEmpty(mp)) mp = GetStr(m, "mapName");
                mp = Regex.Replace(mp, "^de_|^cs_", "", RegexOptions.IgnoreCase).ToUpperInvariant();

                for (int j = 0; j < stats.Length; j++)
                {
                    Dictionary<string, object> p = stats[j] as Dictionary<string, object>;
                    if (p == null) continue;
                    string psid = GetStr(p, "steam64_id");
                    if (string.IsNullOrEmpty(psid)) psid = GetStr(p, "steam64Id");
                    if (string.IsNullOrEmpty(psid) || string.Equals(psid, focusSid, StringComparison.OrdinalIgnoreCase)) continue;
                    int pt = GetInt(p, "initial_team_number", GetInt(p, "team_number", -1));
                    if (pt < 0) continue;

                    if (!counts.ContainsKey(psid)) counts[psid] = new int[4]; // [allyM, allyW, enemyM, enemyW]
                    int[] arr = counts[psid];
                    if (pt == focusTeam)
                    {
                        arr[0]++;
                        if (focusWon) arr[1]++;
                    }
                    else
                    {
                        arr[2]++;
                        if (focusWon) arr[3]++;
                    }
                    if (!string.IsNullOrEmpty(mp)) lastMaps[psid] = mp;
                }
            }

            foreach (var kv in counts)
            {
                int[] arr = kv.Value;
                result[kv.Key] = new Dictionary<string, object>
                {
                    { "allyM", arr[0] },
                    { "allyW", arr[1] },
                    { "enemyM", arr[2] },
                    { "enemyW", arr[3] },
                    { "lastMap", lastMaps.ContainsKey(kv.Key) ? lastMaps[kv.Key] : "" }
                };
            }
            return result;
        }

        private void PushDataToDash()
        {
            if (this.InvokeRequired)
            {
                if (!this.IsDisposed)
                {
                    try { this.BeginInvoke(new Action(PushDataToDash)); } catch { }
                }
                return;
            }
            Dictionary<string, object> profsCopy = new Dictionary<string, object>();
            lock (cacheLock)
            {
                foreach (var kv in profileCache) profsCopy[kv.Key] = kv.Value;
            }

            Dictionary<string, object> auCopy = new Dictionary<string, object>();
            foreach (var kv in matchOfficialAU) auCopy[kv.Key] = kv.Value;
            Dictionary<string, object> histAuCopy = new Dictionary<string, object>();
            lock (cacheLock)
            {
                foreach (var kv in matchHistoryAU) histAuCopy[kv.Key] = kv.Value;
            }

            List<object> srcList = string.IsNullOrEmpty(viewingFriendSid) ? currentMatches : friendMatches;
            List<object> activeMatches = srcList != null ? new List<object>(srcList) : new List<object>();
            PostToDash(new Dictionary<string, object>
            {
                { "type", "dataLoaded" },
                { "steam64", currentSteam64 },
                { "userName", currentUserName },
                { "lang", currentLang },
                { "viewingFriendSteam64", viewingFriendSid },
                { "viewingFriendName", viewingFriendName },
                { "friendMatchesSharedOnly", !string.IsNullOrEmpty(viewingFriendSid) && friendMatchesSharedOnly },
                { "matches", activeMatches },
                { "profiles", profsCopy },
                { "matchAU", auCopy },
                { "matchHistoryAU", histAuCopy },
                { "encounters", BuildEncounterStatsMap() },
                { "currentMatchIndex", currentMatchIndex }
            });
        }

        private void PostToDash(Dictionary<string, object> payload)
        {
            if (!dashReady || this.IsDisposed) return;
            if (this.InvokeRequired)
            {
                try { this.BeginInvoke(new Action(delegate { PostToDash(payload); })); } catch { }
                return;
            }
            if (webDash == null || webDash.CoreWebView2 == null) return;
            try
            {
                Dictionary<string, object> outPayload = payload;
                if (currentLang == "en" && payload != null && payload.ContainsKey("type") && payload.ContainsKey("text"))
                {
                    string tp = payload["type"] as string;
                    string tx = payload["text"] as string;
                    if (!string.IsNullOrEmpty(tx) &&
                        (tp == "error" || tp == "loading" || tp == "status" || tp == "scrapeStatus" || tp == "tenorUrlError"))
                    {
                        outPayload = new Dictionary<string, object>(payload);
                        outPayload["text"] = TranslateStatusToEn(tx);
                    }
                }
                string json = jss.Serialize(outPayload);
                webDash.CoreWebView2.PostWebMessageAsJson(json);
            }
            catch { }
        }

        private static string TranslateStatusToEn(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string s = text;
            string[,] map = new string[,] {
                { "正在載入玩家子頁面資料...", "Loading player inspector data..." },
                { "已載入玩家子頁面：", "Loaded player inspector: " },
                { "讀取玩家對局失敗：", "Failed to load player matches: " },
                { "已從 csst.at 匯入玩家補充資訊", "Imported extra player info from csst.at" },
                { "已從 CSTracker 匯入玩家補充資訊", "Imported extra player info from CSTracker" },
                { "已從 SCOPE.GG 匯入玩家補充資訊", "Imported extra player info from SCOPE.GG" },
                { "已成功安裝 CS2 GSI 設定檔！重開 CS2 後即自動啟用即時比分與完賽同步。", "CS2 GSI config installed! Restart CS2 to enable live scores & auto post-match sync." },
                { "安裝 CS2 GSI 設定檔失敗：", "Failed to install CS2 GSI config: " },
                { "已取消選擇 CS2 cfg 資料夾", "CS2 cfg folder selection cancelled." },
                { "已安裝 CS2 GSI 設定檔：", "CS2 GSI config installed: " },
                { "已複製戰績分享圖卡 PNG 至剪貼簿", "Copied share PNG card to clipboard" },
                { "複製圖卡失敗：", "Failed to copy share PNG: " },
                { "圖片資料為空", "Empty image data" },
                { " 熱修更新", " Hotfix" },
                { "網址不可為空", "URL cannot be empty." },
                { "無法讀取 Tenor 頁面 ", "Failed to fetch Tenor page " },
                { "在此 Tenor 連結中找不到可播放的 GIF 或 MP4 直連網址", "No playable GIF or MP4 direct URL found in this Tenor link." },
                { "解析 Tenor 連結失敗：", "Failed to resolve Tenor URL: " },
                { "查無此玩家的公開對局紀錄（該玩家未註冊 Leetify 或設為私人，且本機無共同對局快取）。", "No public matches found for this player (private/unregistered on Leetify, and no shared matches in local cache)." },
                { "此好友目前無可讀取的近期對局（或暫時受限流影響）。", "No public recent matches available for this player (private/unregistered or rate-limited)." },
                { "正在讀取好友最近對局...", "Loading player's recent matches..." },
                { "讀取好友對局失敗：", "Failed to load player matches: " },
                { "正在同步最新對局（零爆量防限流模式）...", "Syncing latest matches (rate-limit safe mode)..." },
                { "目前查無公開對局紀錄，請確認帳號有近期對局或在下方登入 Leetify。", "No public matches found. Confirm your account has recent matches or sign in to Leetify below." },
                { "Leetify API 請求頻率受限（429），請等待約 ", "Leetify API rate-limited (429). Please wait ~" },
                { " 秒後再點手動重整。", "s and click Refresh." },
                { "請輸入正確的 17 碼 Steam64 ID 或 Leetify 個人檔案網址", "Please enter a valid 17-digit Steam64 ID or Leetify profile URL." },
                { "讀取媒體檔案失敗：", "Failed to read media file: " },
                { "同步失敗：", "Sync failed: " },
                { "正在同步 ", "Syncing " },
                { " 的最新對局...", " latest matches..." },
                { "對局已同步（零 Profile API 爆量；將自動從下方頁面 .inner 卡片與表格擷取 A/U）", "Match synced (auto-extracting official A/U & stats from Leetify)" },
                { "已從 Overview 頁面同步 ", "Synced match A/U for " },
                { " 位玩家當場 A/U，正在背景自動同步官方 stats...", " players from Overview, syncing official stats..." },
                { " 位玩家當場 A/U，正在自動補抓官方 A/U...", " players from Overview, fetching official A/U..." },
                { "已從 Overview mini-profile 擷取 ", "Fetched official stats for " },
                { " 位玩家官方 stats", " players from Overview mini-profile" },
                { "目前在 Leetify 限流冷卻中（剩 ", "Leetify rate-limit cooldown (" },
                { " 秒），請稍候再試", "s remaining), please wait" },
                { "請點擊左上角「登入 Leetify」直接於 App 內登入並自動同步", "Click 'Login Leetify' at top-left to sign in and auto-sync" },
                { "請在下方 Leetify 官方頁面完成登入，完成後將自動同步數據", "Sign in on the Leetify page below to auto-sync" },
                { "初始化 WebView2 共用登入環境...", "Initializing WebView2 environment..." },
                { "準備初始化...", "Initializing..." },
                { "切回模式，立即同步最新對局...", "Switched view — syncing latest match..." },
                { "自動同步最新對局紀錄中...", "Auto-syncing latest matches..." },
                { "自動同步間隔已更新為每 ", "Auto-sync interval updated to every " },
                { " 分鐘", " min" },
                { "正在檢查 GitHub 最新 Release...", "Checking GitHub latest release..." },
                { "正在檢查 GitHub 更新...", "Checking GitHub for updates..." },
                { "無法連線至 GitHub 檢查更新（請確認網路狀態）", "Unable to reach GitHub (check internet connection)" },
                { "檢查更新失敗：", "Update check failed: " },
                { "檢查更新失敗", "Update check failed" },
                { "發現 GitHub 新版本（", "New GitHub release available (" },
                { "），點擊即可保留本機資料一鍵升級", ") — click to upgrade and keep local data" },
                { "發現 GitHub 新版本 ", "New GitHub release " },
                { "目前已是最新版本（", "Already up to date (" },
                { "），仍可手動重新同步程式檔", ") — you can still reinstall program files manually" },
                { "檢查完成：目前已是最新版本（", "Check complete: up to date (" },
                { "正在從 GitHub Release 解析並下載最新套件（無需系統管理員或 Git）...", "Downloading latest package from GitHub Releases (no Admin or Git required)..." },
                { "正在從 GitHub 下載更新套件...", "Downloading update from GitHub..." },
                { "此資料夾受系統保護，請在授權視窗點擊「是」完成更新...", "Protected folder — click Yes in the UAC prompt to update..." },
                { "等待系統管理員授權以套用更新...", "Waiting for administrator approval..." },
                { "更新套件下載完成，正在保留本機資料並重新啟動...", "Update downloaded — preserving local data and restarting..." },
                { "正在套用更新並重新啟動...", "Applying update and restarting..." },
                { "已取消系統管理員授權，未套用更新", "Administrator approval cancelled — update aborted" },
                { "已取消系統管理員授權", "Administrator approval cancelled" },
                { "更新失敗：", "Update failed: " },
                { "已開啟啟動時自動更新", "Startup auto-update enabled" },
                { "已關閉自動更新（可隨時手動更新）", "Auto-update disabled (manual updates only)" },
                { "已切換為僅手動更新模式", "Switched to manual update mode" },
                { "正在同步對局資料...", "Syncing match data..." },
                { "正在載入對局詳細數據...", "Loading match details..." },
                { "已偵測到登入帳號", "Signed-in account detected" },
                { "請登入 Leetify 帳號", "Please sign in to Leetify" },
                { "已完成官方 A/U 補抓", "Official A/U fetch complete" },
                { "正在補抓官方 A/U", "Fetching official A/U" },
                { "同步完成", "Sync complete" },
                { "讀取失敗", "Load failed" },
                { "已更新至最新版本", "Updated to latest version" },
                { "已是最新版本", "Already up to date" }
            };
            for (int i = 0; i < map.GetLength(0); i++)
            {
                if (s.IndexOf(map[i, 0], StringComparison.Ordinal) >= 0)
                    s = s.Replace(map[i, 0], map[i, 1]);
            }
            if (Regex.IsMatch(s, @"[\u4e00-\u9fff]"))
            {
                s = Regex.Replace(s, @"[\u4e00-\u9fff\u3000-\u303f\uff00-\uffef]+", " ").Trim();
                if (string.IsNullOrEmpty(s)) s = "Ready";
            }
            return s;
        }

        private void SetStatus(string text)
        {
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(delegate { SetStatus(text); }));
                return;
            }
            lastStatusRaw = text ?? "";
            lblStatus.Text = currentLang == "en" ? TranslateStatusToEn(lastStatusRaw) : lastStatusRaw;
        }

        private void TryExtractSteamFromUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            if (url.IndexOf("/app/profile/", StringComparison.OrdinalIgnoreCase) >= 0 && isLoggingInMode)
            {
                string sid = ExtractSteam64FromText(url);
                if (!string.IsNullOrEmpty(sid))
                {
                    Task ignoredLoginTask = OnLoggedInDetectedAsync(sid, "");
                }
            }
        }

        private void TryExtractSteamFromJwt(string bearer)
        {
            try
            {
                string tok = bearer.Replace("Bearer ", "").Trim();
                string[] parts = tok.Split('.');
                if (parts.Length < 2) return;
                string payload = parts[1].Replace('-', '+').Replace('_', '/');
                while (payload.Length % 4 != 0) payload += "=";
                string json = Encoding.UTF8.GetString(Convert.FromBase64String(payload));
                TryHandleLoginJson(json);
            }
            catch (Exception ex) { LogError("TryExtractSteamFromJwt", ex); }
        }

        private void TryHandleLoginJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return;
            string sid = ExtractSteam64FromText(json);
            if (string.IsNullOrEmpty(sid)) return;

            string nm = "";
            try
            {
                Dictionary<string, object> d = jss.DeserializeObject(json) as Dictionary<string, object>;
                if (d != null)
                {
                    nm = GetStr(d, "name");
                    if (string.IsNullOrEmpty(nm)) nm = GetStr(d, "username");
                }
            }
            catch (Exception ex) { LogError("TryHandleLoginJson", ex); }

            if (string.IsNullOrEmpty(currentSteam64) || isLoggingInMode)
            {
                this.BeginInvoke(new Action(async delegate { await OnLoggedInDetectedAsync(sid, nm); }));
            }
        }

        private void LoadSession()
        {
            bool scrubbedLegacyKey = false;
            try
            {
                if (!File.Exists(sessionPath)) return;
                Dictionary<string, object> d = jss.DeserializeObject(File.ReadAllText(sessionPath, Encoding.UTF8)) as Dictionary<string, object>;
                if (d == null) return;
                currentSteam64 = GetStr(d, "steam64");
                currentUserName = GetStr(d, "userName");
                string k = GetStr(d, "apiKey");
                if (!string.IsNullOrEmpty(k))
                {
                    string kHash = ComputeTextSha256Hex(k.Trim());
                    if (LegacyDefaultKeySha256.Contains(kHash))
                    {
                        currentApiKey = "";
                        scrubbedLegacyKey = true;
                    }
                    else
                    {
                        currentApiKey = k;
                    }
                }
                string lg = GetStr(d, "lang");
                if (!string.IsNullOrEmpty(lg)) currentLang = lg;
                autoUpdateEnabled = GetBool(d, "autoUpdate", false);
                lastUpdateSha = GetStr(d, "lastUpdateSha");
                minimizeToTray = GetBool(d, "minimizeToTray", false);
                matchNotifyEnabled = GetBool(d, "matchNotifyEnabled", true);
            }
            catch (Exception ex) { LogError("LoadSession", ex); }
            if (scrubbedLegacyKey) SaveSession();
        }

        private void SaveSession()
        {
            try
            {
                Dictionary<string, object> d = new Dictionary<string, object>
                {
                    { "steam64", currentSteam64 },
                    { "userName", currentUserName },
                    { "apiKey", currentApiKey },
                    { "lang", currentLang },
                    { "autoUpdate", autoUpdateEnabled },
                    { "lastUpdateSha", lastUpdateSha },
                    { "minimizeToTray", minimizeToTray },
                    { "matchNotifyEnabled", matchNotifyEnabled }
                };
                WriteAllTextAtomic(sessionPath, jss.Serialize(d), Encoding.UTF8);
            }
            catch (Exception ex) { LogError("SaveSession", ex); }
        }

        private void LoadDiskCaches()
        {
            try
            {
                if (File.Exists(profileCachePath))
                {
                    Dictionary<string, object> d = jss.DeserializeObject(File.ReadAllText(profileCachePath, Encoding.UTF8)) as Dictionary<string, object>;
                    if (d != null)
                    {
                        foreach (var kv in d)
                        {
                            Dictionary<string, object> val = kv.Value as Dictionary<string, object>;
                            if (val != null)
                            {
                                SanitizeLegacyExternalProfilePollution(val);
                                profileCache[kv.Key] = val;
                            }
                        }
                    }
                }
                if (File.Exists(matchCachePath))
                {
                    Dictionary<string, object> d = jss.DeserializeObject(File.ReadAllText(matchCachePath, Encoding.UTF8)) as Dictionary<string, object>;
                    if (d != null)
                    {
                        foreach (var kv in d)
                        {
                            Dictionary<string, object> val = kv.Value as Dictionary<string, object>;
                            if (val != null) matchCache[kv.Key] = val;
                        }
                    }
                }
                if (File.Exists(matchHistoryAUCachePath))
                {
                    Dictionary<string, object> d = jss.DeserializeObject(File.ReadAllText(matchHistoryAUCachePath, Encoding.UTF8)) as Dictionary<string, object>;
                    if (d != null)
                    {
                        foreach (var kv in d)
                        {
                            Dictionary<string, object> val = kv.Value as Dictionary<string, object>;
                            if (val != null) matchHistoryAU[kv.Key] = val;
                        }
                    }
                }
            }
            catch (Exception ex) { LogError("LoadDiskCaches", ex); }
        }

        private void SaveDiskCaches()
        {
            try
            {
                lock (cacheLock)
                {
                    WriteAllTextAtomic(profileCachePath, jss.Serialize(profileCache), Encoding.UTF8);
                    WriteAllTextAtomic(matchCachePath, jss.Serialize(matchCache), Encoding.UTF8);
                    WriteAllTextAtomic(matchHistoryAUCachePath, jss.Serialize(matchHistoryAU), Encoding.UTF8);
                }
            }
            catch (Exception ex) { LogError("SaveDiskCaches", ex); }
        }

        private static void SanitizeLegacyExternalProfilePollution(Dictionary<string, object> prof)
        {
            if (prof == null) return;
            bool hadLegacyExt = false;
            if (prof.ContainsKey("extSources") && prof["extSources"] is Dictionary<string, object>)
            {
                Dictionary<string, object> extMap = (Dictionary<string, object>)prof["extSources"];
                List<string> staleKeys = new List<string>();
                foreach (var kv in extMap)
                {
                    Dictionary<string, object> entry = kv.Value as Dictionary<string, object>;
                    if (entry == null || GetInt(entry, "v", 0) < EXT_SCHEMA_VERSION)
                    {
                        staleKeys.Add(kv.Key);
                        hadLegacyExt = true;
                    }
                }
                foreach (string sk in staleKeys) extMap.Remove(sk);
                if (extMap.Count == 0) prof.Remove("extSources");
            }

            // Clean old poisoned FACEIT Lv10 written when faceit_elo was 0 and no recent FACEIT match confirms Lv10
            if (hadLegacyExt && prof.ContainsKey("ranks") && prof["ranks"] is Dictionary<string, object>)
            {
                Dictionary<string, object> ranks = (Dictionary<string, object>)prof["ranks"];
                double fc = GetDouble(ranks, "faceit", 0);
                double elo = GetDouble(ranks, "faceit_elo", 0);
                if (fc == 10 && elo <= 0)
                {
                    bool confirmed = false;
                    object[] rec = prof.ContainsKey("recent_matches") ? prof["recent_matches"] as object[] : null;
                    if (rec != null)
                    {
                        foreach (object rmObj in rec)
                        {
                            Dictionary<string, object> rm = rmObj as Dictionary<string, object>;
                            if (rm == null) continue;
                            string ds = GetStr(rm, "data_source").ToLowerInvariant();
                            if (ds.IndexOf("faceit", StringComparison.OrdinalIgnoreCase) >= 0 && GetDouble(rm, "skill_level", 0) == 10)
                            { confirmed = true; break; }
                        }
                    }
                    if (!confirmed) ranks.Remove("faceit");
                }
            }
        }

        private static string BuildExternalExtractorJs(string sourceKey)
        {
            string modeLit = (sourceKey ?? "").Replace("'", "");
            return @"(function(){
  try {
    var mode = '" + modeLit + @"';
    var title = (document.title || '').toString();
    if (/Just a moment|Attention Required|Cloudflare|Verify you are human/i.test(title)) return JSON.stringify({_challenge:true});
    if (document.querySelector('#challenge-running, .cf-turnstile, iframe[src*=""challenges.cloudflare""]')) return JSON.stringify({_challenge:true});

    function cleanNoise(s) {
      return String(s || '')
        .replace(/Beats\s+\d+(?:\.\d+)?\s*%/gi, ' ')
        .replace(/Top\s+\d+(?:\.\d+)?\s*%/gi, ' ')
        .replace(/Lvl\s*\d+\s*\/\s*40/gi, ' ')
        .replace(/Level\s*\d+\s*\/\s*40/gi, ' ')
        .replace(/Last\s+\d+\s+matches/gi, ' ')
        .replace(/Latest\s+\d+\s+matches/gi, ' ')
        .replace(/Next\s+sweep[^,.\n]*/gi, ' ')
        .replace(/\s+/g, ' ').trim();
    }
    function eloToFcLv(elo) {
      var e = Number(elo) || 0;
      if (e <= 0) return 0;
      if (e < 501) return 1; if (e < 751) return 2; if (e < 901) return 3; if (e < 1051) return 4;
      if (e < 1201) return 5; if (e < 1351) return 6; if (e < 1531) return 7; if (e < 1751) return 8;
      if (e < 2001) return 9; return 10;
    }
    function validPrem(v) { return v >= 1000 && v <= 45000 && !(v >= 2020 && v <= 2029); }
    function readCardMetric(reLabel, reVal, minV, maxV, isInt) {
      var nodes = document.querySelectorAll('div, section, article, li, tr');
      for (var i = 0; i < nodes.length; i++) {
        var el = nodes[i];
        var raw = (el.innerText || '').trim();
        if (!raw || raw.length > 140) continue;
        if (!reLabel.test(raw)) continue;
        if (el.children.length > 8) continue;
        var cl = cleanNoise(raw);
        var m = cl.match(reVal);
        if (m) {
          var v = parseFloat(String(m[1]).replace(/[,\s]/g, ''));
          if (!isNaN(v) && v >= minV && v <= maxV) return isInt ? Math.round(v) : v;
        }
      }
      return null;
    }

    var out = {};
    var h1 = document.querySelector('h1');
    var name = '';
    if (h1 && h1.innerText) name = h1.innerText.trim().split('\n')[0].trim();
    if (!name) {
      var og = document.querySelector('meta[property=""og:title""]');
      if (og && og.content) name = og.content.replace(/\s*[-|·•].*(csst\.at|cstracker|scope\.gg|cs2).*$/i, '').trim();
    }
    if (name && name.length >= 2 && name.length <= 48) out.name = name;
    var imgs = document.querySelectorAll('img[src*=""steamstatic""], img[src*=""steamcdn""], img[src*=""avatars""]');
    for (var i = 0; i < imgs.length; i++) {
      var src = imgs[i].getAttribute('src') || '';
      if (src && src.indexOf('http') === 0) { out.avatar = src; break; }
    }

    var bodyClean = cleanNoise(document.body ? (document.body.innerText || '') : '');

    // Card-scoped extraction (prevents matching XP Lvl 23/40, Beats 16%, or Top 10% as stats!)
    var hltv = readCardMetric(/^\s*(?:HLTV(?:\s*rating)?|Rating\s*2(?:\.0|\.1)?)\b/i, /(?:HLTV(?:\s*rating)?|Rating\s*2(?:\.0|\.1)?)\s*[:\-]?\s*(\d\.\d{2})/i, 0.30, 2.50, false);
    if (hltv !== null) out.hltvRating = hltv;

    var kd = readCardMetric(/^\s*K\s*\/\s*D(?:\s*ratio)?\b/i, /K\s*\/\s*D(?:\s*ratio)?\s*[:\-]?\s*(\d\.\d{1,2})/i, 0.15, 4.00, false);
    if (kd !== null) out.kd = kd;

    var adr = readCardMetric(/^\s*(?:ADR|Damage\s*\/\s*Round|DPR)\b/i, /(?:ADR|Damage\s*\/\s*Round|DPR)\s*[:\-]?\s*(\d{2,3}(?:\.\d)?)/i, 20, 165, true);
    if (adr !== null) out.adr = adr;

    var hs = readCardMetric(/^\s*(?:HS\s*%?|Headshot\s*(?:%|rate|ratio)?)\b/i, /(?:HS\s*%?|Headshot\s*(?:%|rate|ratio)?)\s*[:\-]?\s*(\d{1,3}(?:\.\d)?)\s*%/i, 1, 100, false);
    if (hs !== null) out.hsPct = Math.round(hs);

    // Win Rate (CSTracker puts '26.7% Lifetime win rate' before the label)
    var wrHead = bodyClean.match(/(\d{1,3}(?:\.\d)?)\s*%\s*(?:Lifetime\s*)?win\s*rate/i);
    if (wrHead) { var wvh = parseFloat(wrHead[1]); if (wvh >= 1 && wvh <= 100) out.winRate = Number(wvh.toFixed(1)); }
    if (out.winRate === undefined) {
      var wr = readCardMetric(/\b(?:Win\s*Rate|WR)\b/i, /(?:Win\s*Rate|WR)\s*[:\-]?\s*(\d{1,3}(?:\.\d)?)\s*%/i, 1, 100, false);
      if (wr !== null) out.winRate = Number(wr.toFixed(1));
    }

    // Matches count
    var mHead = bodyClean.match(/(\d{1,2}[,\s]\d{3}|\d{1,5})\s*(?:Total\s*)?Matches\b/i);
    if (mHead) { var mvh = parseInt(mHead[1].replace(/[,\s]/g, ''), 10); if (mvh >= 1 && mvh <= 25000) out.matches = mvh; }
    if (out.matches === undefined) {
      var mm = readCardMetric(/^\s*(?:Total\s*)?(?:Matches|Games)\b/i, /(?:Matches|Games)\s*[:\-]?\s*(\d{1,2}[,\s]\d{3}|\d{1,5})/i, 1, 25000, true);
      if (mm !== null) out.matches = mm;
    }

    // Premier (card-scoped only)
    var prem = readCardMetric(/\b(?:Premier|CS\s*Rating)\b/i, /(?:Premier|CS\s*Rating)[^0-9]{0,18}(\d{1,2}[,\s]\d{3}|\d{4,5})/i, 1000, 45000, true);
    if (prem !== null && validPrem(prem)) out.premier = prem;
    var pPrem = readCardMetric(/\b(?:Peak|Highest|Max)\s*(?:Premier|CS\s*Rating)\b/i, /(\d{1,2}[,\s]\d{3}|\d{4,5})/, 1000, 45000, true);
    if (pPrem !== null && validPrem(pPrem)) out.peakPremier = pPrem;

    // FACEIT ELO & Level (NEVER parse CS2 XP Lvl X/40 or Top 10%!)
    var fElo = readCardMetric(/\bFACEIT\b/i, /\bELO[^0-9]{0,10}(\d{3,4})\b/i, 300, 5500, true);
    if (fElo === null) {
      var feMatch = bodyClean.match(/FACEIT[^0-9]{0,20}(\d{3,4})\s*ELO/i) || bodyClean.match(/FACEIT\s*ELO[^0-9]{0,10}(\d{3,4})\b/i);
      if (feMatch) { var fev = parseInt(feMatch[1], 10); if (fev >= 300 && fev <= 5500) fElo = fev; }
    }
    if (fElo !== null) {
      out.faceitElo = fElo;
      out.faceitLevel = eloToFcLv(fElo);
    } else {
      var fLv = readCardMetric(/\bFACEIT\b/i, /FACEIT\s*(?:LVL|Level)\s*[:\-]?\s*(10|[1-9])\b/i, 1, 10, true);
      if (fLv !== null) out.faceitLevel = fLv;
    }

    // Leetify Rating (only if explicitly labeled)
    var lr = readCardMetric(/\bLeetify(?:\s*Rating)?\b/i, /Leetify(?:\s*Rating)?[^0-9+\-]{0,12}([+\-]?\d{1,2}(?:\.\d{1,2})?)/i, -15, 15, false);
    if (lr !== null) out.leetifyRating = lr;

    var hasNoBan = /\b(?:0|no)\s+(?:vac|game|faceit)?\s*bans?\b/i.test(bodyClean);
    if (!hasNoBan && /\b(?:VAC\s*BANNED|VAC\s*BAN|GAME\s*BAN|FACEIT\s*BAN(?:NED)?)\b/i.test(bodyClean)) out.banned = true;

    // When reading csst.at (aggregator), also parse embedded sub-cards for CSTracker & SCOPE.GG
    if (mode === 'csstat') {
      function parseSubSite(labelRe) {
        var nodes = document.querySelectorAll('section, article, div');
        for (var i = 0; i < nodes.length; i++) {
          var el = nodes[i];
          var raw = (el.innerText || '').trim();
          if (!raw || raw.length < 18 || raw.length > 520) continue;
          if (!labelRe.test(raw)) continue;
          if (el.querySelectorAll('div').length > 18) continue;
          var cl = cleanNoise(raw);
          var sub = {};
          var skd = cl.match(/K\s*\/\s*D(?:\s*ratio)?[^0-9]{0,10}(\d\.\d{1,2})/i);
          if (skd) { var v1 = parseFloat(skd[1]); if (v1 >= 0.15 && v1 <= 4.0) sub.kd = v1; }
          var swr = cl.match(/(?:Win\s*Rate|WR)[^0-9]{0,10}(\d{1,3}(?:\.\d)?)\s*%/i);
          if (swr) { var v2 = parseFloat(swr[1]); if (v2 >= 1 && v2 <= 100) sub.winRate = Number(v2.toFixed(1)); }
          var shs = cl.match(/(?:HS|Headshot)[^0-9]{0,10}(\d{1,3}(?:\.\d)?)\s*%/i);
          if (shs) { var v3 = parseFloat(shs[1]); if (v3 >= 1 && v3 <= 100) sub.hsPct = Math.round(v3); }
          var sadr = cl.match(/(?:\bADR\b|DPR)[^0-9]{0,10}(\d{2,3}(?:\.\d)?)/i);
          if (sadr) { var v4 = Math.round(parseFloat(sadr[1])); if (v4 >= 20 && v4 <= 165) sub.adr = v4; }
          var shltv = cl.match(/(?:HLTV(?:\s*rating)?|Rating)[^0-9]{0,10}(\d\.\d{2})/i);
          if (shltv) { var v5 = parseFloat(shltv[1]); if (v5 >= 0.30 && v5 <= 2.50) sub.hltvRating = v5; }
          var sp = cl.match(/(?:Premier|CS\s*Rating)[^0-9]{0,14}(\d{1,2}[,\s]\d{3}|\d{4,5})/i);
          if (sp) { var v6 = parseInt(sp[1].replace(/[,\s]/g, ''), 10); if (validPrem(v6)) sub.premier = v6; }
          var sfe = cl.match(/\bELO[^0-9]{0,10}(\d{3,4})\b/i);
          if (sfe) { var v7 = parseInt(sfe[1], 10); if (v7 >= 300 && v7 <= 5500) { sub.faceitElo = v7; sub.faceitLevel = eloToFcLv(v7); } }
          if (Object.keys(sub).length >= 1) return sub;
        }
        return null;
      }
      var subCt = parseSubSite(/cstracker/i);
      if (subCt) out.sub_cstracker = subCt;
      var subSc = parseSubSite(/scope\.gg|\bscope\b/i);
      if (subSc) out.sub_scope = subSc;
    }

    return JSON.stringify(out);
  } catch (e) { return '{}'; }
})();";
        }

        private void MergeExternalProfileData(string sid, string sourceKey, string sourceLabel, string curUrl, Dictionary<string, object> ext)
        {
            if (string.IsNullOrEmpty(sid) || ext == null || ext.Count == 0) return;

            Dictionary<string, object> subCt = ext.ContainsKey("sub_cstracker") ? ext["sub_cstracker"] as Dictionary<string, object> : null;
            Dictionary<string, object> subSc = ext.ContainsKey("sub_scope") ? ext["sub_scope"] as Dictionary<string, object> : null;
            ext.Remove("sub_cstracker");
            ext.Remove("sub_scope");

            string nowIso = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
            ext["v"] = EXT_SCHEMA_VERSION;
            ext["source"] = sourceLabel;
            ext["url"] = curUrl;
            ext["fetchedAt"] = nowIso;

            Dictionary<string, object> merged = null;
            lock (cacheLock)
            {
                if (profileCache.ContainsKey(sid) && profileCache[sid] is Dictionary<string, object>)
                    merged = new Dictionary<string, object>((Dictionary<string, object>)profileCache[sid]);
                else
                    merged = new Dictionary<string, object> { { "steam64_id", sid } };

                Dictionary<string, object> extMap = (merged.ContainsKey("extSources") && merged["extSources"] is Dictionary<string, object>)
                    ? new Dictionary<string, object>((Dictionary<string, object>)merged["extSources"])
                    : new Dictionary<string, object>();

                extMap[sourceKey] = ext;

                // If csst.at included sub-source summaries, populate them without overwriting direct fresher reads
                if (subCt != null && subCt.Count > 0)
                {
                    Dictionary<string, object> prevCt = extMap.ContainsKey("cstracker") ? extMap["cstracker"] as Dictionary<string, object> : null;
                    if (prevCt == null || GetInt(prevCt, "v", 0) < EXT_SCHEMA_VERSION || GetStr(prevCt, "via") == "csst.at")
                    {
                        subCt["v"] = EXT_SCHEMA_VERSION;
                        subCt["source"] = "CSTracker";
                        subCt["via"] = "csst.at";
                        subCt["fetchedAt"] = nowIso;
                        extMap["cstracker"] = subCt;
                    }
                }
                if (subSc != null && subSc.Count > 0)
                {
                    Dictionary<string, object> prevSc = extMap.ContainsKey("scope") ? extMap["scope"] as Dictionary<string, object> : null;
                    if (prevSc == null || GetInt(prevSc, "v", 0) < EXT_SCHEMA_VERSION || GetStr(prevSc, "via") == "csst.at")
                    {
                        subSc["v"] = EXT_SCHEMA_VERSION;
                        subSc["source"] = "SCOPE.GG";
                        subSc["via"] = "csst.at";
                        subSc["fetchedAt"] = nowIso;
                        extMap["scope"] = subSc;
                    }
                }
                merged["extSources"] = extMap;

                // Only fill missing display identity & bans; NEVER pollute merged["ranks"] (keeps Leetify row pure!)
                if (string.IsNullOrEmpty(GetStr(merged, "name")) && ext.ContainsKey("name"))
                    merged["name"] = ext["name"];
                if (ext.ContainsKey("avatar"))
                {
                    string normAv = NormalizeAvatarUrl(GetStr(ext, "avatar"));
                    if (!string.IsNullOrEmpty(normAv))
                    {
                        if (string.IsNullOrEmpty(GetStr(merged, "avatar"))) merged["avatar"] = normAv;
                        if (string.IsNullOrEmpty(GetStr(merged, "steamAvatarUrl"))) merged["steamAvatarUrl"] = normAv;
                    }
                }
                if (GetBool(ext, "banned", false))
                {
                    List<object> bans = new List<object>();
                    if (merged.ContainsKey("bans") && merged["bans"] is object[])
                        bans.AddRange((object[])merged["bans"]);
                    bool already = false;
                    foreach (object b in bans)
                    {
                        Dictionary<string, object> bd = b as Dictionary<string, object>;
                        if (bd != null && string.Equals(GetStr(bd, "platform"), sourceLabel, StringComparison.OrdinalIgnoreCase))
                        { already = true; break; }
                    }
                    if (!already)
                    {
                        bans.Add(new Dictionary<string, object> { { "platform", sourceLabel }, { "ban_type", "Ban" } });
                        merged["bans"] = bans.ToArray();
                    }
                }

                merged.Remove("_private");
                profileCache[sid] = merged;
            }

            SaveDiskCaches();
            PostToDash(new Dictionary<string, object> { { "type", "profileUpdated" }, { "steam64", sid }, { "profile", merged } });
            PostToDash(new Dictionary<string, object> { { "type", "overallProfileLoaded" }, { "steam64", sid }, { "profile", merged } });
            SetStatus("✅ 已從 " + sourceLabel + " 匯入玩家補充資訊");
        }

        private async Task AutoSyncExternalProfileAsync(string sid, bool force)
        {
            if (string.IsNullOrEmpty(sid) || !scraperReady || webScraper == null || webScraper.CoreWebView2 == null) return;
            if (!force)
            {
                DateTime lastTry;
                if (extSyncLastAttemptUtc.TryGetValue(sid, out lastTry) && (DateTime.UtcNow - lastTry).TotalHours < 6)
                    return;
            }
            if (isAutoSyncingExternal) return;
            isAutoSyncingExternal = true;
            extSyncLastAttemptUtc[sid] = DateTime.UtcNow;

            PostToDash(new Dictionary<string, object>
            {
                { "type", "externalSyncStatus" },
                { "steam64", sid },
                { "status", "syncing" },
                { "source", "csst.at" }
            });

            try
            {
                // Wait briefly if Leetify match list scraper is currently active
                int waitLoops = 0;
                while (isScrapingMatchListAU && waitLoops < 6) { await Task.Delay(500); waitLoops++; }
                if (isScrapingMatchListAU)
                {
                    PostToDash(new Dictionary<string, object> { { "type", "externalSyncStatus" }, { "steam64", sid }, { "status", "busy" }, { "source", "csst.at" } });
                    return;
                }

                string targetUrl = "https://csst.at/profile/" + sid;
                TaskCompletionSource<bool> navTcs = new TaskCompletionSource<bool>();
                EventHandler<CoreWebView2NavigationCompletedEventArgs> onNav = null;
                onNav = delegate(object s, CoreWebView2NavigationCompletedEventArgs e)
                {
                    navTcs.TrySetResult(e != null && e.IsSuccess);
                };
                webScraper.CoreWebView2.NavigationCompleted += onNav;
                try
                {
                    webScraper.CoreWebView2.Navigate(targetUrl);
                    Task completed = await Task.WhenAny(navTcs.Task, Task.Delay(9000));
                }
                finally
                {
                    try { webScraper.CoreWebView2.NavigationCompleted -= onNav; } catch { }
                }

                await Task.Delay(2200);
                string curUrl = webScraper.CoreWebView2.Source ?? "";
                if (curUrl.IndexOf("csst.at", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    PostToDash(new Dictionary<string, object> { { "type", "externalSyncStatus" }, { "steam64", sid }, { "status", "manual_required" }, { "source", "csst.at" } });
                    return;
                }

                string js = BuildExternalExtractorJs("csstat");
                string raw = await webScraper.CoreWebView2.ExecuteScriptAsync(js);
                string unescaped = UnescapeWebViewString(raw);
                Dictionary<string, object> ext = string.IsNullOrEmpty(unescaped) ? null : (jss.DeserializeObject(unescaped) as Dictionary<string, object>);
                if (ext == null || GetBool(ext, "_challenge", false))
                {
                    PostToDash(new Dictionary<string, object> { { "type", "externalSyncStatus" }, { "steam64", sid }, { "status", "manual_required" }, { "source", "csst.at" } });
                    return;
                }

                bool hasUseful = ext.ContainsKey("premier") || ext.ContainsKey("faceitElo") || ext.ContainsKey("faceitLevel") ||
                                 ext.ContainsKey("kd") || ext.ContainsKey("winRate") || ext.ContainsKey("hsPct") ||
                                 ext.ContainsKey("adr") || ext.ContainsKey("hltvRating") || ext.ContainsKey("leetifyRating") ||
                                 ext.ContainsKey("matches") || ext.ContainsKey("sub_cstracker") || ext.ContainsKey("sub_scope");
                if (!hasUseful)
                {
                    PostToDash(new Dictionary<string, object> { { "type", "externalSyncStatus" }, { "steam64", sid }, { "status", "manual_required" }, { "source", "csst.at" } });
                    return;
                }

                MergeExternalProfileData(sid, "csstat", "csst.at", curUrl, ext);
                PostToDash(new Dictionary<string, object> { { "type", "externalSyncStatus" }, { "steam64", sid }, { "status", "synced" }, { "source", "csst.at" } });
            }
            catch
            {
                PostToDash(new Dictionary<string, object> { { "type", "externalSyncStatus" }, { "steam64", sid }, { "status", "manual_required" }, { "source", "csst.at" } });
            }
            finally
            {
                isAutoSyncingExternal = false;
            }
        }

        private async Task TryIngestVisibleExternalProfileAsync(string url)
        {
            try
            {
                if (string.IsNullOrEmpty(url) || webLeetify == null || webLeetify.CoreWebView2 == null) return;
                string sourceKey = "";
                string sourceLabel = "";
                string domain = "";
                if (url.IndexOf("csst.at/profile/", StringComparison.OrdinalIgnoreCase) >= 0)
                { sourceKey = "csstat"; sourceLabel = "csst.at"; domain = "csst.at"; }
                else if (url.IndexOf("cstracker.gg/players/", StringComparison.OrdinalIgnoreCase) >= 0)
                { sourceKey = "cstracker"; sourceLabel = "CSTracker"; domain = "cstracker.gg"; }
                else if (url.IndexOf("app.scope.gg/profile/", StringComparison.OrdinalIgnoreCase) >= 0)
                { sourceKey = "scope"; sourceLabel = "SCOPE.GG"; domain = "scope.gg"; }
                else return;

                string sid = ExtractSteam64FromText(url);
                if (string.IsNullOrEmpty(sid)) return;

                await Task.Delay(1200);
                if (webLeetify == null || webLeetify.CoreWebView2 == null) return;
                string curUrl = webLeetify.CoreWebView2.Source ?? "";
                if (curUrl.IndexOf(domain, StringComparison.OrdinalIgnoreCase) < 0) return;

                string js = BuildExternalExtractorJs(sourceKey);
                string raw = await webLeetify.CoreWebView2.ExecuteScriptAsync(js);
                string unescaped = UnescapeWebViewString(raw);
                Dictionary<string, object> ext = string.IsNullOrEmpty(unescaped) ? null : (jss.DeserializeObject(unescaped) as Dictionary<string, object>);
                if (ext != null && GetBool(ext, "_challenge", false)) return;

                string[] numKeys = new string[] { "premier", "peakPremier", "faceitLevel", "faceitElo", "kd", "winRate", "hsPct", "adr", "hltvRating", "leetifyRating", "matches" };
                int numCnt = 0;
                if (ext != null)
                {
                    foreach (string nk in numKeys) if (ext.ContainsKey(nk)) numCnt++;
                }

                if (numCnt < 2)
                {
                    await Task.Delay(1800);
                    if (webLeetify == null || webLeetify.CoreWebView2 == null) return;
                    curUrl = webLeetify.CoreWebView2.Source ?? "";
                    if (curUrl.IndexOf(domain, StringComparison.OrdinalIgnoreCase) < 0) return;
                    raw = await webLeetify.CoreWebView2.ExecuteScriptAsync(js);
                    unescaped = UnescapeWebViewString(raw);
                    Dictionary<string, object> ext2 = string.IsNullOrEmpty(unescaped) ? null : (jss.DeserializeObject(unescaped) as Dictionary<string, object>);
                    if (ext2 != null && GetBool(ext2, "_challenge", false)) return;
                    if (ext2 != null && ext2.Count >= (ext == null ? 0 : ext.Count)) ext = ext2;
                }

                if (ext == null || ext.Count == 0) return;
                bool hasUseful = ext.ContainsKey("name") || ext.ContainsKey("avatar") || ext.ContainsKey("premier") ||
                                 ext.ContainsKey("peakPremier") || ext.ContainsKey("faceitLevel") || ext.ContainsKey("faceitElo") ||
                                 ext.ContainsKey("kd") || ext.ContainsKey("winRate") || ext.ContainsKey("hsPct") ||
                                 ext.ContainsKey("adr") || ext.ContainsKey("hltvRating") || ext.ContainsKey("leetifyRating") ||
                                 ext.ContainsKey("matches") || ext.ContainsKey("banned") ||
                                 ext.ContainsKey("sub_cstracker") || ext.ContainsKey("sub_scope");
                if (!hasUseful) return;

                MergeExternalProfileData(sid, sourceKey, sourceLabel, curUrl, ext);
                PostToDash(new Dictionary<string, object> { { "type", "externalSyncStatus" }, { "steam64", sid }, { "status", "synced" }, { "source", sourceLabel } });
            }
            catch { }
        }

        private static string ExtractSteam64FromText(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            Match m = Regex.Match(text, @"7656119\d{10}");
            if (m.Success) return m.Value;
            Match mScope = Regex.Match(text, @"app\.scope\.gg/profile/(\d{5,10})", RegexOptions.IgnoreCase);
            if (mScope.Success)
            {
                long accId;
                if (long.TryParse(mScope.Groups[1].Value, out accId) && accId > 0)
                    return (76561197960265728L + accId).ToString();
            }
            return "";
        }

        private string UnescapeWebViewString(string raw)
        {
            if (string.IsNullOrEmpty(raw) || raw == "null") return "";
            try
            {
                object o = jss.DeserializeObject(raw);
                return o != null ? o.ToString() : "";
            }
            catch { return raw.Trim('"'); }
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return "";
            return d[key].ToString();
        }

        private static int GetInt(Dictionary<string, object> d, string key, int def)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
            int v;
            return int.TryParse(d[key].ToString(), out v) ? v : def;
        }

        private static long GetLong(Dictionary<string, object> d, string key, long def)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
            long v;
            return long.TryParse(d[key].ToString(), out v) ? v : def;
        }

        private static double GetDouble(Dictionary<string, object> d, string key, double def)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
            double v;
            return double.TryParse(d[key].ToString(), System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out v) ? v : def;
        }

        private static bool GetBool(Dictionary<string, object> d, string key, bool def)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return def;
            bool v;
            return bool.TryParse(d[key].ToString(), out v) ? v : def;
        }

        private static object[] GetArray(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return null;
            return d[key] as object[];
        }

        [STAThread]
        public static void Main()
        {
            bool createdNew = false;
            singleInstanceMutex = new Mutex(true, "Local\\LeetifyStatsPC_SingleInstance_v3", out createdNew);
            if (!createdNew)
            {
                try
                {
                    using (EventWaitHandle ev = EventWaitHandle.OpenExisting("Local\\LeetifyStatsPC_WakeUpEvent_v3"))
                    {
                        ev.Set();
                    }
                }
                catch { }
                return;
            }
            try
            {
                wakeUpEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\LeetifyStatsPC_WakeUpEvent_v3");
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
            finally
            {
                try { if (wakeUpEvent != null) { wakeUpEvent.Dispose(); wakeUpEvent = null; } } catch { }
                try { if (singleInstanceMutex != null) { singleInstanceMutex.ReleaseMutex(); singleInstanceMutex.Dispose(); singleInstanceMutex = null; } } catch { }
            }
        }
    }
}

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
    public partial class MainForm : Form
    {

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);
        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_CAPTION_COLOR = 35;
        private const int DWMWA_TEXT_COLOR = 36;

        private const string APP_VERSION = "V6.0";
        private const string APP_DISPLAY_TAG = "";
        private const bool BETA_DEV_DISABLE_AUTO_UPDATE = false;
        private static readonly byte[] DpapiEntropy = Encoding.UTF8.GetBytes("LeetifyStatsPC::ApiKey::v1");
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
        private const int MAX_REQ_PER_MIN = 20;                     // unified token bucket budget
        private const int IDLE_AFTER_SEC = 300;                     // 5 min idle suspends WebView2
        private const int BEARER_CLEAR_IDLE_SEC = 1800;             // 30 min idle clears in-memory JWT
        private const long AVATAR_TTL_SEC = 7 * 86400;              // 7-day persistent avatar cache TTL
        private const int MAX_MATCH_CACHE = 500;
        private const int MAX_PROFILE_CACHE = 1000;

        private readonly string appDir;
        private readonly string sessionPath;
        private readonly string prefsPath;
        private readonly string profileCachePath;
        private readonly string matchCachePath;
        private readonly string matchHistoryAUCachePath;
        private readonly string avatarCachePath;
        private readonly string errorLogPath;
        private readonly object logLock = new object();
        private readonly string webDataDir;
        private readonly string mediaDir;

        private readonly HttpClient http;
        private readonly JavaScriptSerializer jss;
        private readonly SemaphoreSlim apiGate = new SemaphoreSlim(1, 1);
        private readonly object budgetLock = new object();
        private readonly Queue<DateTime> reqWindow = new Queue<DateTime>();
        private readonly Queue<Dictionary<string, object>> recentRequestLog = new Queue<Dictionary<string, object>>();
        private int consecutive429Count = 0;
        private DateTime lastApiCallUtc = DateTime.MinValue;
        private DateTime rateLimitUntilUtc = DateTime.MinValue;
        private readonly object inFlightLock = new object();
        private readonly Dictionary<string, Task<string>> inFlightHttpGets = new Dictionary<string, Task<string>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DateTime> negativeUrlCacheUtc = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private bool loginPollBusy = false;
        private DateTime lastMyselfApiAttemptUtc = DateTime.MinValue;

        private SplitContainer split;
        private Panel topBar;
        private Panel bottomBar;
        private WebView2 webDash;
        private WebView2 webLeetify;
        private WebView2 webScraper;
        private CoreWebView2Environment sharedEnv;
        private GlobalSystemMediaTransportControlsSessionManager smtcManager = null;
        private GlobalSystemMediaTransportControlsSession smtcHookedSession = null;
        private bool smtcHooked = false;

        private System.Windows.Forms.Timer idleWatchTimer;
        private bool isAppIdle = false;
        private DateTime idleSinceUtc = DateTime.MinValue;
        private string lastTopFingerprint = "";
        private string lastNavigatedMatchId = "";
        private string gsiAuthToken = "";
        private bool gsiLegacyNoAuthWarned = false;
        private Dictionary<string, Dictionary<string, object>> avatarCache = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);

        private PictureBox picAvatar;
        private string avatarLoadedUrl = "";
        private ToolTip navTip;
        private Button btnLogin;
        private Button btnSwitchAccount;
        private Button btnManualSync;
        private Button btnSyncMenu;
        private ContextMenuStrip syncDropMenu;
        private DateTime syncDropMenuClosedUtc = DateTime.MinValue;
        private ToolStripMenuItem syncMenuFetchAU;
        private ToolStripMenuItem syncMenuSwitchAcct;
        private ToolStripMenuItem syncMenuOpenSync;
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
        private int autoSyncMinutes = 15;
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
        private string pendingExpectedZipSha = "";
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

        // CS2 Official Game State Integration (F12 + V5.2 Smart Sync, Anti-Spectate, Buy Advice)
        private const int GSI_PORT = 47321;
        private TcpListener gsiListener;
        private CancellationTokenSource gsiCts;
        private bool gsiRunning = false;
        private string lastGsiMapPhase = "";
        private DateTime lastGsiPushUtc = DateTime.MinValue;
        private string lastGsiSig = "";
        private bool gsiPostMatchSyncScheduled = false;
        private CancellationTokenSource gsiPostMatchCts = null;
        private int gsiCurRoundNum = -1;
        private int gsiRoundStartDeaths = 0;
        private int gsiRoundStartAssists = 0;
        private string gsiLastRoundPhase = "";
        private string gsiLastMapName = "";
        private Dictionary<string, object> gsiLastCompletedRound = null;
        private bool gsiRoundDmgRecorded = false;

        // GSI self-player snapshot (locked against spectating other players)
        private string gsiSelfName = "";
        private string gsiSelfTeam = "";
        private int gsiSelfKills = 0;
        private int gsiSelfDeaths = 0;
        private int gsiSelfAssists = 0;
        private int gsiSelfMvps = 0;
        private int gsiSelfScore = 0;
        private int gsiSelfHp = 0;
        private int gsiSelfArmor = 0;
        private bool gsiSelfHelmet = false;
        private bool gsiSelfDefuseKit = false;
        private int gsiSelfMoney = 0;
        private int gsiSelfEquip = 0;
        private int gsiSelfRoundKills = 0;
        private int gsiSelfRoundKillHs = 0;
        private int gsiSelfRoundTotalDmg = -1;
        private int gsiSelfTotalMatchDmg = 0;
        private int gsiSelfRoundsTracked = 0;
        private Dictionary<string, object> gsiSelfWeapons = null;
        private bool gsiIsSpectating = false;
        private string gsiSpectatingName = "";

        // GSI-linked anti-429 smart sync state
        private bool initialFullSyncDone = false;
        private bool initialMatchListScraped = false;
        private DateTime lastSyncCompletedUtc = DateTime.MinValue;
        private DateTime lastMatchListScrapeUtc = DateTime.MinValue;
        private bool lastSyncWasManual = false;
        private bool lastSyncWasBrandNewMatch = false;
        private bool gsiMatchActive = false;
        private bool gsiAwaitingFinishedMatch = false;
        private bool gsiAutoRefreshStoppedForMatch = false;
        private string gsiPendingMatchMap = "";
        private int gsiPendingCtScore = 0;
        private int gsiPendingTScore = 0;
        private DateTime gsiPendingFinishedUtc = DateTime.MinValue;
        private string gsiPendingBaselineTopId = "";
        private string gsiSyncedMatchLabel = "";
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
        private string apiKeyProtectedCache = "";
        private string lastApiKeyResult = "ok";
        private string lastSyncSuccessUtc = "";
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
            avatarCachePath = Path.Combine(appDir, "cache_avatars_v1.json");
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

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetDllDirectory(string lpPathName);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void RunApp()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }

        [STAThread]
        public static void Main()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string internalDir = Path.Combine(baseDir, "_internal");
            if (Directory.Exists(internalDir))
            {
                try { SetDllDirectory(internalDir); } catch { }
                AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs args)
                {
                    try
                    {
                        string asmName = new System.Reflection.AssemblyName(args.Name).Name;
                        if (string.IsNullOrEmpty(asmName)) return null;
                        string candidate = Path.Combine(internalDir, asmName + ".dll");
                        if (File.Exists(candidate))
                            return System.Reflection.Assembly.LoadFrom(candidate);
                    }
                    catch { }
                    return null;
                };
            }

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
                RunApp();
            }
            finally
            {
                try { if (wakeUpEvent != null) { wakeUpEvent.Dispose(); wakeUpEvent = null; } } catch { }
                try { if (singleInstanceMutex != null) { singleInstanceMutex.ReleaseMutex(); singleInstanceMutex.Dispose(); singleInstanceMutex = null; } } catch { }
            }
        }
    }
}

using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;

namespace NBA2K23ShotTrainer;

public sealed class MainForm : Form
{
    // Refined Arena Scoreboard dark palette (2 core neutrals + 1 primary accent + semantic states)
    private static readonly Color BgWindow      = Color.FromArgb(16, 19, 26);
    private static readonly Color BgSurface     = Color.FromArgb(23, 28, 38);
    private static readonly Color BgCardActive  = Color.FromArgb(28, 34, 46);
    private static readonly Color BgInset       = Color.FromArgb(13, 16, 23);
    private static readonly Color BgControl     = Color.FromArgb(35, 43, 58);
    private static readonly Color BorderSubtle  = Color.FromArgb(37, 45, 61);
    private static readonly Color AccentOrange  = Color.FromArgb(240, 106, 40);
    private static readonly Color AccentBtn     = Color.FromArgb(194, 65, 12);   // #C2410C -> 5.18:1 with white (WCAG AA)
    private static readonly Color AccentBtnHov  = Color.FromArgb(214, 78, 22);
    private static readonly Color NeutralActive = Color.FromArgb(92, 122, 166);
    private static readonly Color StatusGreen   = Color.FromArgb(34, 197, 94);
    private static readonly Color StatusMint    = Color.FromArgb(94, 234, 212);
    private static readonly Color StatusAmber   = Color.FromArgb(245, 158, 11);
    private static readonly Color StatusRed     = Color.FromArgb(239, 68, 68);
    private static readonly Color TextPrimary   = Color.FromArgb(243, 245, 248);
    private static readonly Color TextSecondary = Color.FromArgb(186, 196, 212);
    private static readonly Color TextMuted     = Color.FromArgb(136, 148, 168);

    private readonly TrainerEngine _engine = new();
    private readonly ShotInspector _inspector = new();
    private readonly TrainerConfig _config;
    private readonly System.Windows.Forms.Timer _pollTimer;
    private readonly System.Windows.Forms.Timer _hotkeyTimer;

    private bool _trainerEnabled = true;
    private bool _suppressSync;
    private uint _lastObservedOutcomeSeq;
    private uint _lastObservedDecisionSeq;
    private DateTime _pendingLatchedAtUtc = DateTime.MinValue;
    private DateTime _lastAutoAttachTry = DateTime.MinValue;
    private ShotCategory? _recordingCategory;
    private readonly bool[] _prevKeyDown = new bool[4]; // F1..F4
    private readonly uint[] _lastPrdN = { 1, 1, 1 };
    private List<InspectorCandidate> _lastCandidates = new();
    private int _loggedShotsCount;
    private bool _hasRealLogEntries;

    // Header & Sidebar Navigation
    private StatusDot _statusDot = null!;
    private Label _lblStatus = null!;
    private Label _lblPageTitle = null!;
    private Label _lblPageSubtitle = null!;
    private readonly SidebarNavItem[] _navItems = new SidebarNavItem[5];
    private ModernButton _btnAttach = null!;
    private ModernButton _btnAdmin = null!;
    private ModernButton _btnMasterToggle = null!;

    // Pages (replaces native white TabControl)
    private Panel _pageControl = null!;
    private Panel _pageRoster = null!;
    private RosterEditorPanel _rosterPanel = null!;
    private Panel _pageTeamRoster = null!;
    private TeamRosterPanel _teamRosterPanel = null!;
    private Panel _pagePlayoffsRoster = null!;
    private TeamRosterPanel _playoffsRosterPanel = null!;
    private Panel _pageInspector = null!;

    // Shot Control ribbon & cards
    private SegmentedControl _segDetectMode = null!;
    private SegmentedControl _segFailMode = null!;
    private ModernToggle _tglAutoAttach = null!;
    private ModernToggle _tglBeep = null!;
    private ModernButton _btnResetAll = null!;
    private readonly CategoryCardUi[] _cards = new CategoryCardUi[3];
    private Label _lblLogCount = null!;
    private RichTextBox _rtbLog = null!;

    // Inspector controls
    private ModernButton _btnRecLayup = null!;
    private ModernButton _btnRecMid = null!;
    private ModernButton _btnRecThree = null!;
    private ModernButton _btnRecStop = null!;
    private Label _lblRecStatus = null!;
    private Label _lblLivePtrs = null!;
    private Label _lblInspectorEmpty = null!;
    private ListView _lvCandidates = null!;
    private ModernButton _btnApplyCandidate = null!;
    private ComboBox _cmbManualBase = null!;
    private TextBox _txtManualOffset = null!;
    private ComboBox _cmbManualKind = null!;
    private TextBox _txtManualP1 = null!;
    private TextBox _txtManualP2 = null!;
    private TextBox _txtManualP3 = null!;

    private sealed class CategoryCardUi
    {
        public RoundedPanel Container = null!;
        public Label Title = null!;
        public Label HotkeyChip = null!;
        public Label LastShotChip = null!;
        public ModernToggle ActiveSwitch = null!;
        public TextBox PercentInput = null!;
        public ModernButton BtnMinus = null!;
        public ModernButton BtnPlus = null!;
        public Label ModeBadge = null!;
        public ModernSlider Slider = null!;
        public Label NValue = null!;
        public Label NChance = null!;
        public ModernProgressBar PrdBar = null!;
        public Label Stats = null!;
        public Label BaseC = null!;
        public ModernButton ResetBtn = null!;
    }

    public MainForm()
    {
        _config = TrainerConfig.Load();

        Text = "NBA 2K23 Shot Trainer & Roster Editor";
        try
        {
            string? exePath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exePath))
                Icon = Icon.ExtractAssociatedIcon(exePath);
        }
        catch { /* fallback to default icon */ }
        Size = new Size(1220, 780);
        MinimumSize = new Size(1100, 710);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = BgWindow;
        ForeColor = TextPrimary;
        Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
        DoubleBuffered = true;
        KeyPreview = true;

        BuildUi();
        LoadConfigToUi();
        RefreshAllCategoryVisuals();
        ShowLogEmptyState();

        _pollTimer = new System.Windows.Forms.Timer { Interval = 60 };
        _pollTimer.Tick += OnPollTick;
        _pollTimer.Start();

        _hotkeyTimer = new System.Windows.Forms.Timer { Interval = 45 };
        _hotkeyTimer.Tick += OnHotkeyTick;
        _hotkeyTimer.Start();

        FormClosing += (_, _) =>
        {
            _pollTimer.Stop();
            _hotkeyTimer.Stop();
            _config.Save();
            _engine.Dispose();
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        GdiHelpers.EnableDarkTitleBar(Handle);
    }

    private void BuildUi()
    {
        // === LEFT NAVIGATION SIDEBAR ===
        var sidebar = new Panel
        {
            Dock = DockStyle.Left,
            Width = 192,
            BackColor = Color.FromArgb(20, 24, 33)
        };
        sidebar.Paint += (_, e) =>
        {
            using var pen = new Pen(BorderSubtle, 1f);
            e.Graphics.DrawLine(pen, sidebar.Width - 1, 0, sidebar.Width - 1, sidebar.Height);
        };

        var brandPanel = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = sidebar.BackColor };
        brandPanel.Paint += (_, e) =>
        {
            using var bar = new SolidBrush(AccentOrange);
            e.Graphics.FillRectangle(bar, 16, 17, 4, 30);
            using var pen = new Pen(BorderSubtle, 1f);
            e.Graphics.DrawLine(pen, 14, brandPanel.Height - 1, brandPanel.Width - 15, brandPanel.Height - 1);
        };
        var lblBrandTop = new Label
        {
            Text = "NBA 2K23",
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            ForeColor = TextPrimary,
            AutoSize = true,
            Location = new Point(28, 14)
        };
        var lblBrandSub = new Label
        {
            Text = "TRAINER & ROSTER",
            UseMnemonic = false,
            Font = new Font("Segoe UI", 7.4f, FontStyle.Bold),
            ForeColor = TextMuted,
            AutoSize = true,
            Location = new Point(28, 36)
        };
        brandPanel.Controls.AddRange(new Control[] { lblBrandTop, lblBrandSub });

        var navHost = new Panel { Dock = DockStyle.Fill, BackColor = sidebar.BackColor, Padding = new Padding(8, 12, 8, 8) };
        var lblNavHdr = new Label
        {
            Text = "MENU",
            Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
            ForeColor = TextMuted,
            AutoSize = true,
            Location = new Point(16, 12)
        };

        var navSpecs = new (string Title, string Icon)[]
        {
            ("Shot Control",    "target"),
            ("Roster Editor",   "roster"),
            ("Team Roster",     "teams"),
            ("Playoffs Roster", "trophy"),
            ("Shot Inspector",  "radar")
        };
        for (int i = 0; i < navSpecs.Length; i++)
        {
            int idx = i;
            var item = new SidebarNavItem
            {
                Text = navSpecs[i].Title,
                IconKind = navSpecs[i].Icon,
                IsSelected = i == 0,
                AccentColor = AccentOrange,
                Size = new Size(174, 42),
                Location = new Point(8, 34 + (i * 46))
            };
            item.Click += (_, _) => SwitchPage(idx);
            _navItems[i] = item;
            navHost.Controls.Add(item);
        }
        navHost.Controls.Add(lblNavHdr);

        // Sidebar footer: live game connection status
        var statusFooterWrap = new Panel { Dock = DockStyle.Bottom, Height = 84, BackColor = sidebar.BackColor, Padding = new Padding(10, 4, 11, 12) };
        var statusCard = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            CornerRadius = 10,
            SurfaceColor = BgInset,
            BorderColor = BorderSubtle,
            Padding = new Padding(10, 8, 8, 8)
        };
        _statusDot = new StatusDot
        {
            Location = new Point(10, 11),
            Size = new Size(9, 9),
            DotColor = StatusRed
        };
        var lblStatusCap = new Label
        {
            Text = "GAME STATUS",
            Font = new Font("Segoe UI", 7.2f, FontStyle.Bold),
            ForeColor = TextMuted,
            AutoSize = true,
            Location = new Point(24, 9)
        };
        _lblStatus = new Label
        {
            Text = "Menunggu NBA2K23.exe...",
            Font = new Font("Segoe UI", 7.9f),
            ForeColor = TextSecondary,
            AutoSize = false,
            Location = new Point(10, 26),
            Size = new Size(150, 36)
        };
        statusCard.Controls.AddRange(new Control[] { _statusDot, lblStatusCap, _lblStatus });
        statusFooterWrap.Controls.Add(statusCard);

        sidebar.Controls.Add(navHost);
        sidebar.Controls.Add(statusFooterWrap);
        sidebar.Controls.Add(brandPanel);

        // === RIGHT MAIN AREA (COMPACT TOP BAR + ACTIVE PAGE) ===
        var mainArea = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = BgWindow
        };

        var header = new Panel
        {
            Dock = DockStyle.Top,
            Width = ClientSize.Width - sidebar.Width,
            Height = 60,
            BackColor = BgSurface
        };
        header.Paint += (_, e) =>
        {
            using var pen = new Pen(BorderSubtle, 1f);
            e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
        };

        _lblPageTitle = new Label
        {
            Text = "Shot Control",
            Font = new Font("Segoe UI", 11.2f, FontStyle.Bold),
            ForeColor = TextPrimary,
            AutoSize = true,
            Location = new Point(20, 11)
        };
        _lblPageSubtitle = new Label
        {
            Text = "PRD & Infinite Shot Engine untuk tim user (Layup, Mid Range, 3PT)",
            UseMnemonic = false,
            Font = new Font("Segoe UI", 8.2f),
            ForeColor = TextMuted,
            AutoSize = true,
            Location = new Point(20, 34)
        };

        _btnAdmin = new ModernButton
        {
            Text = "Run Admin",
            Size = new Size(92, 34),
            CornerRadius = 8,
            FillColor = Color.FromArgb(120, 53, 15),
            ForeColor = TextPrimary,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(header.Width - 344, 13),
            Visible = false
        };
        _btnAdmin.Click += (_, _) => RestartAsAdmin();

        _btnAttach = new ModernButton
        {
            Text = "Attach",
            Size = new Size(96, 34),
            CornerRadius = 8,
            FillColor = BgControl,
            BorderColor = BorderSubtle,
            ForeColor = TextPrimary,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(header.Width - 246, 13)
        };
        _btnAttach.Click += (_, _) => OnAttachDetachClick();

        _btnMasterToggle = new ModernButton
        {
            Text = "ON  (F4)",
            Size = new Size(122, 34),
            CornerRadius = 8,
            FillColor = AccentBtn,
            HoverColor = AccentBtnHov,
            ForeColor = Color.White,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(header.Width - 142, 13)
        };
        _btnMasterToggle.Click += (_, _) => ToggleTrainerEnabled();

        header.Controls.AddRange(new Control[]
        {
            _lblPageTitle, _lblPageSubtitle, _btnAdmin, _btnAttach, _btnMasterToggle
        });

        // === CONTENT HOST (NO WHITE TAB CHROME) ===
        var contentHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = BgWindow
        };

        _pageControl = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = BgWindow,
            Padding = new Padding(18, 14, 18, 16)
        };

        _pageRoster = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = BgWindow,
            Padding = new Padding(18, 14, 18, 16),
            Visible = false
        };
        _rosterPanel = new RosterEditorPanel((msg, col) => AppendSystemLog(msg, col));
        _pageRoster.Controls.Add(_rosterPanel);

        _pageTeamRoster = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = BgWindow,
            Padding = new Padding(18, 14, 18, 16),
            Visible = false
        };
        _teamRosterPanel = new TeamRosterPanel(
            (msg, col) => AppendSystemLog(msg, col),
            playerIndex =>
            {
                SwitchPage(1);
                _rosterPanel.SelectPlayerByIndex(playerIndex);
            },
            isPlayoffs: false);
        _pageTeamRoster.Controls.Add(_teamRosterPanel);

        _pagePlayoffsRoster = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = BgWindow,
            Padding = new Padding(18, 14, 18, 16),
            Visible = false
        };
        _playoffsRosterPanel = new TeamRosterPanel(
            (msg, col) => AppendSystemLog(msg, col),
            playerIndex =>
            {
                SwitchPage(1);
                _rosterPanel.SelectPlayerByIndex(playerIndex);
            },
            isPlayoffs: true);
        _pagePlayoffsRoster.Controls.Add(_playoffsRosterPanel);

        _pageInspector = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = BgWindow,
            Padding = new Padding(18, 14, 18, 16),
            Visible = false
        };

        BuildShotControlPage(_pageControl);
        BuildInspectorPage(_pageInspector);

        contentHost.Controls.Add(_pageInspector);
        contentHost.Controls.Add(_pagePlayoffsRoster);
        contentHost.Controls.Add(_pageTeamRoster);
        contentHost.Controls.Add(_pageRoster);
        contentHost.Controls.Add(_pageControl);

        mainArea.Controls.Add(contentHost);
        mainArea.Controls.Add(header);

        Controls.Add(mainArea);
        Controls.Add(sidebar);
    }

    private void SwitchPage(int index)
    {
        for (int i = 0; i < _navItems.Length; i++)
            _navItems[i].IsSelected = i == index;

        _pageControl.Visible = index == 0;
        _pageRoster.Visible = index == 1;
        _pageTeamRoster.Visible = index == 2;
        _pagePlayoffsRoster.Visible = index == 3;
        _pageInspector.Visible = index == 4;

        if (index == 0)
        {
            _lblPageTitle.Text = "Shot Control";
            _lblPageSubtitle.Text = "PRD & Infinite Shot Engine untuk tim user (Layup, Mid Range, 3PT)";
            _pageControl.BringToFront();
        }
        else if (index == 1)
        {
            _lblPageTitle.Text = "Roster Editor";
            _lblPageSubtitle.Text = "Edit live Vitals, Attributes, Tendencies, Contract, Badges & Stats MyLeague";
            _pageRoster.BringToFront();
            _rosterPanel.EnsureInitialLoad();
        }
        else if (index == 2)
        {
            _lblPageTitle.Text = "Team Roster";
            _lblPageSubtitle.Text = "Edit 1 roster tim Regular Season sekaligus dalam format tabel & ekspor .xlsx / .csv";
            _pageTeamRoster.BringToFront();
            _teamRosterPanel.EnsureInitialLoad();
        }
        else if (index == 3)
        {
            _lblPageTitle.Text = "Playoffs Roster";
            _lblPageSubtitle.Text = "Roster & statistik Playoffs per tim (16 tim Playoffs aktif) dengan edit langsung & ekspor .xlsx / .csv";
            _pagePlayoffsRoster.BringToFront();
            _playoffsRosterPanel.EnsureInitialLoad();
        }
        else
        {
            _lblPageTitle.Text = "Shot Inspector";
            _lblPageSubtitle.Text = "Scan & inspeksi offset kategori tembakan pada memori NBA 2K23";
            _pageInspector.BringToFront();
        }
    }

    private void BuildShotControlPage(Panel page)
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = BgWindow
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));  // Unified control ribbon
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 316)); // 3 Category cards
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));  // Live Shot Log

        // === ROW 0: UNIFIED CONTROL RIBBON ===
        var ribbonWrap = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = BgWindow,
            Padding = new Padding(0, 0, 0, 10)
        };
        var ribbon = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            Width = 920,
            CornerRadius = 11,
            SurfaceColor = BgSurface,
            BorderColor = BorderSubtle
        };

        _segDetectMode = new SegmentedControl
        {
            Items = new[] { "Auto 3-Mode", "Manual" },
            Size = new Size(192, 32),
            Location = new Point(10, 8),
            TrackColor = BgInset,
            ActiveFill = Color.FromArgb(30, 68, 46),
            ActiveText = Color.FromArgb(134, 239, 172),
            InactiveText = TextMuted,
            BorderColor = BorderSubtle
        };
        _segDetectMode.SelectedIndexChanged += (_, _) => OnDetectModeSegmentChanged();

        var lblFail = new Label
        {
            Text = "PRD Gagal:",
            ForeColor = TextMuted,
            Font = new Font("Segoe UI", 8.6f),
            AutoSize = true,
            Location = new Point(216, 16)
        };

        _segFailMode = new SegmentedControl
        {
            Items = new[] { "Assist", "Strict" },
            Size = new Size(134, 32),
            Location = new Point(286, 8),
            TrackColor = BgInset,
            ActiveFill = BgControl,
            ActiveText = TextPrimary,
            InactiveText = TextMuted,
            BorderColor = BorderSubtle
        };
        _segFailMode.SelectedIndexChanged += (_, _) => OnFailModeSegmentChanged();

        var lblAutoAttach = new Label
        {
            Text = "Auto-Attach",
            ForeColor = TextSecondary,
            Font = new Font("Segoe UI", 8.5f),
            AutoSize = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(ribbon.Width - 332, 16),
            Cursor = Cursors.Hand
        };
        _tglAutoAttach = new ModernToggle
        {
            Size = new Size(36, 20),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(ribbon.Width - 256, 14),
            OnColor = StatusGreen
        };
        lblAutoAttach.Click += (_, _) => _tglAutoAttach.Checked = !_tglAutoAttach.Checked;
        _tglAutoAttach.CheckedChanged += (_, _) =>
        {
            if (_suppressSync) return;
            _config.AutoAttach = _tglAutoAttach.Checked;
            _config.Save();
        };

        var lblBeep = new Label
        {
            Text = "Beep",
            ForeColor = TextSecondary,
            Font = new Font("Segoe UI", 8.5f),
            AutoSize = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(ribbon.Width - 206, 16),
            Cursor = Cursors.Hand
        };
        _tglBeep = new ModernToggle
        {
            Size = new Size(36, 20),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(ribbon.Width - 168, 14),
            OnColor = NeutralActive
        };
        lblBeep.Click += (_, _) => _tglBeep.Checked = !_tglBeep.Checked;
        _tglBeep.CheckedChanged += (_, _) =>
        {
            if (_suppressSync) return;
            _config.BeepOnHotkey = _tglBeep.Checked;
            _config.Save();
        };

        _btnResetAll = new ModernButton
        {
            Text = "Reset Semua",
            Size = new Size(106, 30),
            CornerRadius = 7,
            FillColor = BgControl,
            BorderColor = BorderSubtle,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            ForeColor = TextSecondary,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(ribbon.Width - 116, 9)
        };
        _btnResetAll.Click += (_, _) =>
        {
            _engine.ResetPrd(null, resetStats: true);
            Array.Fill(_lastPrdN, 1u);
            RefreshAllCategoryVisuals();
            AppendSystemLog("Semua counter PRD (N=1) dan statistik direset.");
        };

        ribbon.Controls.AddRange(new Control[]
        {
            _segDetectMode, lblFail, _segFailMode, lblAutoAttach, _tglAutoAttach, lblBeep, _tglBeep, _btnResetAll
        });
        ribbonWrap.Controls.Add(ribbon);

        // === ROW 1: 3 CATEGORY CARDS ===
        var cardsGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = BgWindow,
            Margin = new Padding(0, 0, 0, 12)
        };
        cardsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        cardsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        cardsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34f));

        string[] titles = { "LAYUP", "MID RANGE", "3PT" };
        string[] hotkeys = { "F1", "F2", "F3" };
        for (int i = 0; i < 3; i++)
        {
            var card = BuildCategoryCard((ShotCategory)i, titles[i], hotkeys[i]);
            _cards[i] = card;
            cardsGrid.Controls.Add(card.Container, i, 0);
        }

        // === ROW 2: COLOR-CODED LIVE SHOT LOG ===
        var logCard = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            CornerRadius = 14,
            SurfaceColor = BgSurface,
            BorderColor = BorderSubtle,
            Padding = new Padding(14, 10, 14, 12)
        };

        var logHeader = new Panel
        {
            Dock = DockStyle.Top,
            Width = 860,
            Height = 28,
            BackColor = BgSurface
        };

        var lblLogTitle = new Label
        {
            Text = "LIVE SHOT LOG",
            ForeColor = TextSecondary,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(2, 5)
        };

        _lblLogCount = new Label
        {
            Text = "0 tembakan",
            ForeColor = TextMuted,
            Font = new Font("Segoe UI", 8.2f),
            AutoSize = true,
            Location = new Point(108, 6)
        };

        var btnClearLog = new ModernButton
        {
            Text = "Clear Log",
            Size = new Size(76, 24),
            CornerRadius = 6,
            FillColor = BgControl,
            BorderColor = BorderSubtle,
            Font = new Font("Segoe UI", 8f, FontStyle.Regular),
            ForeColor = TextSecondary,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(logHeader.Width - 78, 1)
        };
        btnClearLog.Click += (_, _) =>
        {
            _loggedShotsCount = 0;
            _hasRealLogEntries = false;
            _lblLogCount.Text = "0 tembakan";
            ShowLogEmptyState();
        };
        logHeader.Controls.AddRange(new Control[] { lblLogTitle, _lblLogCount, btnClearLog });

        var logInset = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            CornerRadius = 9,
            SurfaceColor = BgInset,
            BorderColor = Color.FromArgb(28, 34, 46),
            Padding = new Padding(8, 6, 6, 6)
        };

        _rtbLog = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            BackColor = BgInset,
            ForeColor = TextSecondary,
            Font = new Font("Consolas", 9f),
            ScrollBars = RichTextBoxScrollBars.Vertical,
            DetectUrls = false,
            HideSelection = false
        };
        logInset.Controls.Add(_rtbLog);

        logCard.Controls.Add(logInset);
        logCard.Controls.Add(logHeader);

        root.Controls.Add(ribbonWrap, 0, 0);
        root.Controls.Add(cardsGrid, 0, 1);
        root.Controls.Add(logCard, 0, 2);

        page.Controls.Add(root);
    }

    private CategoryCardUi BuildCategoryCard(ShotCategory category, string title, string hotkey)
    {
        var ui = new CategoryCardUi();

        ui.Container = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            CornerRadius = 14,
            SurfaceColor = BgSurface,
            BorderColor = BorderSubtle,
            Margin = new Padding(category == ShotCategory.Layup ? 0 : 7, 0, category == ShotCategory.ThreePoint ? 0 : 7, 0),
            Padding = new Padding(16, 14, 16, 12)
        };

        // 1) Header Row: Title + Hotkey chip + ToggleSwitch
        var headerRow = new Panel
        {
            Dock = DockStyle.Top,
            Width = 260,
            Height = 32,
            BackColor = BgSurface,
            Cursor = Cursors.Hand
        };
        headerRow.Click += (_, _) => OnCategoryAction(category, beep: false);

        ui.Title = new Label
        {
            Text = title,
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            ForeColor = TextPrimary,
            AutoSize = true,
            Location = new Point(0, 4),
            Cursor = Cursors.Hand
        };
        ui.Title.Click += (_, _) => OnCategoryAction(category, beep: false);

        ui.HotkeyChip = new Label
        {
            Text = hotkey,
            Font = new Font("Consolas", 8f, FontStyle.Bold),
            ForeColor = TextMuted,
            BackColor = BgInset,
            TextAlign = ContentAlignment.MiddleCenter,
            Size = new Size(28, 19),
            Location = new Point(category == ShotCategory.MidRange ? 104 : (category == ShotCategory.Layup ? 64 : 42), 6),
            Cursor = Cursors.Hand
        };
        ui.HotkeyChip.Click += (_, _) => OnCategoryAction(category, beep: false);

        ui.LastShotChip = new Label
        {
            Text = "LAST SHOT",
            Font = new Font("Segoe UI", 7f, FontStyle.Bold),
            ForeColor = Color.FromArgb(134, 239, 172),
            BackColor = Color.FromArgb(22, 54, 35),
            TextAlign = ContentAlignment.MiddleCenter,
            Size = new Size(64, 19),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(headerRow.Width - 112, 6),
            Visible = false
        };

        ui.ActiveSwitch = new ModernToggle
        {
            Size = new Size(42, 22),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(headerRow.Width - 42, 4),
            OnColor = AccentOrange
        };
        ui.ActiveSwitch.CheckedChanged += (_, _) =>
        {
            if (_suppressSync) return;
            OnCategorySwitchToggled(category, ui.ActiveSwitch.Checked);
        };
        headerRow.Controls.AddRange(new Control[] { ui.Title, ui.HotkeyChip, ui.LastShotChip, ui.ActiveSwitch });

        // 2) Hero Target Percentage Row: Clean Input Box + -/+ Steppers + Mode Pill
        var heroRow = new Panel
        {
            Dock = DockStyle.Top,
            Width = 260,
            Height = 48,
            BackColor = BgSurface
        };

        var pctBoxWrap = new RoundedPanel
        {
            Size = new Size(76, 36),
            Location = new Point(0, 6),
            CornerRadius = 8,
            SurfaceColor = BgInset,
            BorderColor = BorderSubtle,
            Padding = new Padding(6, 4, 6, 4)
        };

        ui.PercentInput = new TextBox
        {
            Text = "50",
            MaxLength = 3,
            BorderStyle = BorderStyle.None,
            BackColor = BgInset,
            ForeColor = TextPrimary,
            Font = new Font("Consolas", 15.5f, FontStyle.Bold),
            TextAlign = HorizontalAlignment.Right,
            Size = new Size(44, 26),
            Location = new Point(4, 5)
        };
        ui.PercentInput.KeyPress += (_, e) =>
        {
            if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar))
                e.Handled = true;
        };
        ui.PercentInput.TextChanged += (_, _) =>
        {
            if (_suppressSync) return;
            if (int.TryParse(ui.PercentInput.Text.Trim(), out int v))
            {
                int clamped = Math.Clamp(v, 0, 100);
                if (clamped != v)
                {
                    _suppressSync = true;
                    ui.PercentInput.Text = clamped.ToString();
                    ui.PercentInput.SelectionStart = ui.PercentInput.Text.Length;
                    _suppressSync = false;
                }
                _suppressSync = true;
                ui.Slider.SetValueSilent(clamped);
                _suppressSync = false;
                OnCategoryValueChanged(category, clamped);
            }
        };
        ui.PercentInput.Leave += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(ui.PercentInput.Text))
                SetCategoryUi((int)category, GetPercent(category));
        };

        var lblPctUnit = new Label
        {
            Text = "%",
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            ForeColor = TextMuted,
            AutoSize = true,
            Location = new Point(50, 7)
        };
        pctBoxWrap.Controls.AddRange(new Control[] { ui.PercentInput, lblPctUnit });

        ui.BtnMinus = new ModernButton
        {
            Text = "-",
            Size = new Size(28, 36),
            CornerRadius = 7,
            FillColor = BgControl,
            BorderColor = BorderSubtle,
            Font = new Font("Consolas", 12f, FontStyle.Bold),
            Location = new Point(82, 6)
        };
        ui.BtnMinus.Click += (_, _) => NudgeCategoryPercent(category, -1);

        ui.BtnPlus = new ModernButton
        {
            Text = "+",
            Size = new Size(28, 36),
            CornerRadius = 7,
            FillColor = BgControl,
            BorderColor = BorderSubtle,
            Font = new Font("Consolas", 12f, FontStyle.Bold),
            Location = new Point(114, 6)
        };
        ui.BtnPlus.Click += (_, _) => NudgeCategoryPercent(category, +1);

        ui.ModeBadge = new Label
        {
            Text = "PRD AKTIF",
            Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
            ForeColor = AccentOrange,
            TextAlign = ContentAlignment.MiddleRight,
            Size = new Size(110, 36),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(heroRow.Width - 110, 6)
        };

        heroRow.Controls.AddRange(new Control[] { pctBoxWrap, ui.BtnMinus, ui.BtnPlus, ui.ModeBadge });

        // 3) Modern Tactile Slider
        var sliderWrap = new Panel
        {
            Dock = DockStyle.Top,
            Height = 36,
            BackColor = BgSurface,
            Padding = new Padding(0, 2, 0, 6)
        };
        ui.Slider = new ModernSlider
        {
            Dock = DockStyle.Fill,
            Minimum = 0,
            Maximum = 100,
            ActiveColor = AccentOrange,
            TrackColor = BgControl
        };
        ui.Slider.ValueChanged += (_, _) =>
        {
            if (_suppressSync) return;
            _suppressSync = true;
            ui.PercentInput.Text = ui.Slider.Value.ToString();
            _suppressSync = false;
            OnCategoryValueChanged(category, ui.Slider.Value);
        };
        sliderWrap.Controls.Add(ui.Slider);

        // 4) Prominent Live N & P(N) Telemetry Card
        var nCard = new RoundedPanel
        {
            Dock = DockStyle.Top,
            Width = 260,
            Height = 82,
            CornerRadius = 10,
            SurfaceColor = BgInset,
            BorderColor = Color.FromArgb(30, 37, 50),
            Padding = new Padding(12, 9, 12, 10)
        };

        var lblAttemptCap = new Label
        {
            Text = "ATTEMPT",
            Font = new Font("Segoe UI", 7.2f, FontStyle.Bold),
            ForeColor = TextMuted,
            AutoSize = true,
            Location = new Point(12, 8)
        };
        ui.NValue = new Label
        {
            Text = "N = 1",
            Font = new Font("Consolas", 15.5f, FontStyle.Bold),
            ForeColor = TextPrimary,
            AutoSize = true,
            Location = new Point(10, 24)
        };

        var lblChanceCap = new Label
        {
            Text = "NEXT CHANCE",
            Font = new Font("Segoe UI", 7.2f, FontStyle.Bold),
            ForeColor = TextMuted,
            TextAlign = ContentAlignment.TopRight,
            Size = new Size(116, 15),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(nCard.Width - 128, 8)
        };
        ui.NChance = new Label
        {
            Text = "36,0%",
            Font = new Font("Consolas", 14.5f, FontStyle.Bold),
            ForeColor = TextPrimary,
            TextAlign = ContentAlignment.TopRight,
            Size = new Size(124, 28),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(nCard.Width - 136, 24)
        };

        ui.PrdBar = new ModernProgressBar
        {
            Dock = DockStyle.Bottom,
            Height = 7,
            FillColor = AccentOrange,
            TrackColor = Color.FromArgb(26, 32, 44)
        };

        nCard.Controls.AddRange(new Control[] { lblAttemptCap, ui.NValue, lblChanceCap, ui.NChance, ui.PrdBar });

        // 5) Stats Row
        ui.Stats = new Label
        {
            Text = "Made: 0/0 (0,0%)  |  Forced: 0",
            Font = new Font("Segoe UI", 8.4f),
            ForeColor = TextSecondary,
            Dock = DockStyle.Top,
            Height = 28,
            Padding = new Padding(2, 10, 0, 0)
        };

        // 6) Footer Row: Base C info + compact Reset N button
        var footerRow = new Panel
        {
            Dock = DockStyle.Bottom,
            Width = 260,
            Height = 28,
            BackColor = BgSurface
        };

        ui.BaseC = new Label
        {
            Text = "Base C: --% | Reset saat masuk",
            Font = new Font("Segoe UI", 8.1f),
            ForeColor = TextMuted,
            AutoSize = true,
            Location = new Point(2, 7)
        };

        ui.ResetBtn = new ModernButton
        {
            Text = "Reset N",
            Size = new Size(68, 25),
            CornerRadius = 6,
            FillColor = BgControl,
            BorderColor = BorderSubtle,
            Font = new Font("Segoe UI", 8f, FontStyle.Bold),
            ForeColor = TextSecondary,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(footerRow.Width - 68, 1)
        };
        ui.ResetBtn.Click += (_, _) =>
        {
            _engine.ResetPrd(category, resetStats: false);
            _lastPrdN[(int)category] = 1;
            RefreshCategoryCard((int)category, null);
            AppendSystemLog($"Counter PRD {title} direset ke N=1.");
        };
        footerRow.Controls.AddRange(new Control[] { ui.BaseC, ui.ResetBtn });

        ui.Container.Controls.Add(footerRow);
        ui.Container.Controls.Add(ui.Stats);
        ui.Container.Controls.Add(nCard);
        ui.Container.Controls.Add(sliderWrap);
        ui.Container.Controls.Add(heroRow);
        ui.Container.Controls.Add(headerRow);

        return ui;
    }

    private void BuildInspectorPage(Panel page)
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = BgWindow
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 86));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));

        var guideCard = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            CornerRadius = 11,
            SurfaceColor = BgSurface,
            BorderColor = BorderSubtle,
            Margin = new Padding(0, 0, 0, 10),
            Padding = new Padding(14, 8, 14, 8)
        };
        var lblGuide = new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = TextSecondary,
            Font = new Font("Segoe UI", 8.6f),
            Text = "Opsional (Auto-Detect Engine 2K23 sudah aktif otomatis). Gunakan tab ini hanya jika ingin mencari offset kustom:\n" +
                   "1) Attach -> masuk Freestyle.  2) Rekam Layup, Mid, dan 3PT (2-3 tembakan).  3) Klik Analyze -> Apply Auto-Detect."
        };
        guideCard.Controls.Add(lblGuide);

        var recCard = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            CornerRadius = 11,
            SurfaceColor = BgSurface,
            BorderColor = BorderSubtle,
            Margin = new Padding(0, 0, 0, 10),
            Padding = new Padding(12, 10, 12, 8)
        };

        _btnRecLayup = MakeInspectorBtn("Record Layup (0)", 134, 12, 10, BgControl, TextPrimary);
        _btnRecLayup.Click += (_, _) => SetRecording(ShotCategory.Layup);

        _btnRecMid = MakeInspectorBtn("Record Mid (0)", 128, 152, 10, BgControl, TextPrimary);
        _btnRecMid.Click += (_, _) => SetRecording(ShotCategory.MidRange);

        _btnRecThree = MakeInspectorBtn("Record 3PT (0)", 128, 286, 10, BgControl, TextPrimary);
        _btnRecThree.Click += (_, _) => SetRecording(ShotCategory.ThreePoint);

        _btnRecStop = MakeInspectorBtn("Stop", 66, 420, 10, Color.FromArgb(72, 36, 38), TextPrimary);
        _btnRecStop.Click += (_, _) => SetRecording(null);

        var btnAnalyze = MakeInspectorBtn("Analyze", 96, 492, 10, AccentBtn, Color.White);
        btnAnalyze.HoverColor = AccentBtnHov;
        btnAnalyze.Click += (_, _) => RunInspectorAnalysis();

        var btnClearSamples = MakeInspectorBtn("Clear", 70, 594, 10, BgControl, TextSecondary);
        btnClearSamples.Click += (_, _) =>
        {
            _inspector.Clear();
            _lvCandidates.Items.Clear();
            _lastCandidates.Clear();
            _lblInspectorEmpty.Visible = true;
            SetRecording(null);
            UpdateInspectorButtons();
        };

        _lblRecStatus = new Label
        {
            Text = "Idle (belum merekam)",
            ForeColor = TextMuted,
            Font = new Font("Segoe UI", 8.4f, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(14, 50)
        };

        _lblLivePtrs = new Label
        {
            Text = "RAX: -  |  RDI: -  |  ctrl: -  |  Raw: -",
            ForeColor = TextMuted,
            Font = new Font("Consolas", 8.4f),
            AutoSize = true,
            Location = new Point(290, 50)
        };

        recCard.Controls.AddRange(new Control[]
        {
            _btnRecLayup, _btnRecMid, _btnRecThree, _btnRecStop, btnAnalyze, btnClearSamples, _lblRecStatus, _lblLivePtrs
        });

        // Dark rounded table wrapper
        var tableCard = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            CornerRadius = 11,
            SurfaceColor = BgInset,
            BorderColor = BorderSubtle,
            Padding = new Padding(8)
        };

        _lvCandidates = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            BorderStyle = BorderStyle.None,
            BackColor = BgInset,
            ForeColor = TextPrimary,
            Font = new Font("Consolas", 9f),
            MultiSelect = false,
            OwnerDraw = true
        };
        _lvCandidates.Columns.Add("Base Pointer", 130);
        _lvCandidates.Columns.Add("Offset", 80);
        _lvCandidates.Columns.Add("Tipe", 98);
        _lvCandidates.Columns.Add("Skor", 62);
        _lvCandidates.Columns.Add("Nilai Terdeteksi (Layup / Mid / 3PT)", 480);
        _lvCandidates.DrawColumnHeader += (_, e) =>
        {
            using var bg = new SolidBrush(BgSurface);
            e.Graphics.FillRectangle(bg, e.Bounds);
            using var pen = new Pen(BorderSubtle);
            e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            TextRenderer.DrawText(e.Graphics, e.Header?.Text ?? "", new Font("Segoe UI", 8.5f, FontStyle.Bold),
                Rectangle.Inflate(e.Bounds, -6, 0), TextSecondary, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        };
        _lvCandidates.DrawItem += (_, e) => e.DrawDefault = true;
        _lvCandidates.DrawSubItem += (_, e) => e.DrawDefault = true;
        _lvCandidates.SelectedIndexChanged += OnCandidateSelected;

        _lblInspectorEmpty = new Label
        {
            Text = "Belum ada kandidat offset.\nRekam minimal 1-2 tembakan untuk Layup, Mid, dan 3PT saat attached, lalu klik Analyze.",
            ForeColor = TextMuted,
            BackColor = BgInset,
            Font = new Font("Segoe UI", 9f),
            TextAlign = ContentAlignment.MiddleCenter,
            Dock = DockStyle.Fill,
            Visible = true
        };

        tableCard.Controls.Add(_lblInspectorEmpty);
        tableCard.Controls.Add(_lvCandidates);
        _lblInspectorEmpty.BringToFront();

        // Bottom apply card
        var bottomCard = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            CornerRadius = 11,
            SurfaceColor = BgSurface,
            BorderColor = BorderSubtle,
            Margin = new Padding(0, 10, 0, 0),
            Padding = new Padding(12)
        };

        _btnApplyCandidate = MakeInspectorBtn("Apply Auto-Detect", 150, 12, 10, StatusGreen, Color.FromArgb(10, 18, 12));
        _btnApplyCandidate.Click += (_, _) => ApplyManualOrSelectedAutoDetect();

        var lblManual = new Label
        {
            Text = "Parameter Offset (terisi otomatis saat klik kandidat, atau ketik manual):",
            ForeColor = TextMuted,
            Font = new Font("Segoe UI", 8.3f),
            AutoSize = true,
            Location = new Point(174, 17)
        };

        _cmbManualBase = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 116,
            Location = new Point(12, 50),
            BackColor = BgInset,
            ForeColor = TextPrimary,
            FlatStyle = FlatStyle.Flat
        };
        _cmbManualBase.Items.AddRange(new object[] { "RAX (+0x990)", "RDI (Player)" });
        _cmbManualBase.SelectedIndex = 0;

        _txtManualOffset = MakeInputBox("0x000", 76, 136, 50);

        _cmbManualKind = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 112,
            Location = new Point(220, 50),
            BackColor = BgInset,
            ForeColor = TextPrimary,
            FlatStyle = FlatStyle.Flat
        };
        _cmbManualKind.Items.AddRange(new object[] { "Uint32 ID", "Float Dist" });
        _cmbManualKind.SelectedIndex = 0;

        _txtManualP1 = MakeInputBox("0", 88, 340, 50);
        _txtManualP2 = MakeInputBox("1", 88, 434, 50);
        _txtManualP3 = MakeInputBox("2", 88, 528, 50);

        var lblParamHint = new Label
        {
            Text = "ID: Layup / Mid / 3PT  |  Float: MaxLayup / Min3PT",
            ForeColor = TextMuted,
            Font = new Font("Segoe UI", 8.1f),
            AutoSize = true,
            Location = new Point(624, 54)
        };

        bottomCard.Controls.AddRange(new Control[]
        {
            _btnApplyCandidate, lblManual, _cmbManualBase, _txtManualOffset, _cmbManualKind,
            _txtManualP1, _txtManualP2, _txtManualP3, lblParamHint
        });

        root.Controls.Add(guideCard, 0, 0);
        root.Controls.Add(recCard, 0, 1);
        root.Controls.Add(tableCard, 0, 2);
        root.Controls.Add(bottomCard, 0, 3);

        page.Controls.Add(root);
    }

    private void LoadConfigToUi()
    {
        _suppressSync = true;
        SetCategoryUi(0, _config.LayupPercent);
        SetCategoryUi(1, _config.MidRangePercent);
        SetCategoryUi(2, _config.ThreePointPercent);
        _segDetectMode.SetIndexSilent(_config.DetectMode == DetectMode.Manual ? 1 : 0);
        _segFailMode.SetIndexSilent(_config.StrictMode ? 1 : 0);
        _tglAutoAttach.SetCheckedSilent(_config.AutoAttach);
        _tglBeep.SetCheckedSilent(_config.BeepOnHotkey);

        _cmbManualBase.SelectedIndex = Math.Clamp(_config.AutoDetect.BaseReg, 0, 1);
        _txtManualOffset.Text = $"0x{_config.AutoDetect.Offset:X}";
        _cmbManualKind.SelectedIndex = _config.DetectMode == DetectMode.AutoFloatDistance ? 1 : 0;
        if (_config.DetectMode == DetectMode.AutoFloatDistance)
        {
            _txtManualP1.Text = _config.AutoDetect.LayupMaxDist.ToString("0.##", CultureInfo.InvariantCulture);
            _txtManualP2.Text = _config.AutoDetect.ThreeMinDist.ToString("0.##", CultureInfo.InvariantCulture);
            _txtManualP3.Text = "";
        }
        else
        {
            _txtManualP1.Text = _config.AutoDetect.LayupId.ToString();
            _txtManualP2.Text = _config.AutoDetect.MidId.ToString();
            _txtManualP3.Text = _config.AutoDetect.ThreeId.ToString();
        }
        _suppressSync = false;
    }

    private void SetCategoryUi(int idx, int pct)
    {
        int clamped = Math.Clamp(pct, 0, 100);
        bool prev = _suppressSync;
        _suppressSync = true;
        _cards[idx].Slider.SetValueSilent(clamped);
        _cards[idx].PercentInput.Text = clamped.ToString();
        _suppressSync = prev;
    }

    private void NudgeCategoryPercent(ShotCategory cat, int delta)
    {
        int next = Math.Clamp(GetPercent(cat) + delta, 0, 100);
        SetCategoryUi((int)cat, next);
        OnCategoryValueChanged(cat, next);
    }

    private void OnCategoryValueChanged(ShotCategory cat, int newValue)
    {
        switch (cat)
        {
            case ShotCategory.Layup: _config.LayupPercent = newValue; break;
            case ShotCategory.MidRange: _config.MidRangePercent = newValue; break;
            case ShotCategory.ThreePoint: _config.ThreePointPercent = newValue; break;
        }
        _config.Save();
        PushSettingsToEngine();
        RefreshCategoryCard((int)cat, null);
    }

    private void OnDetectModeSegmentChanged()
    {
        if (_suppressSync) return;
        if (_segDetectMode.SelectedIndex == 1)
        {
            _config.DetectMode = DetectMode.Manual;
            AppendSystemLog("Mode diubah ke Manual Single-Category (F1 Layup / F2 Mid / F3 3PT).");
        }
        else
        {
            _config.DetectMode = DetectMode.AutoBuiltIn;
            _config.LayupEnabled = true;
            _config.MidRangeEnabled = true;
            _config.ThreePointEnabled = true;
            AppendSystemLog("Mode Auto-Detect 3-Mode aktif bersamaan (Layup, Mid Range, 3PT).");
        }
        _config.Save();
        PushSettingsToEngine();
        RefreshAllCategoryVisuals();
    }

    private void OnFailModeSegmentChanged()
    {
        if (_suppressSync) return;
        _config.StrictMode = _segFailMode.SelectedIndex == 1;
        _config.Save();
        PushSettingsToEngine();
        RefreshAllCategoryVisuals();
    }

    private void OnCategorySwitchToggled(ShotCategory cat, bool isOn)
    {
        if (_config.DetectMode == DetectMode.Manual)
        {
            _config.ManualCategory = cat;
            SetCategoryEnabled(cat, true);
            _config.Save();
            PushSettingsToEngine();
            RefreshAllCategoryVisuals();
            AppendSystemLog($"Kategori Manual aktif: {CategoryName(cat)} ({GetPercent(cat)}%).");
        }
        else
        {
            SetCategoryEnabled(cat, isOn);
            _config.Save();
            PushSettingsToEngine();
            RefreshAllCategoryVisuals();
            AppendSystemLog($"{CategoryName(cat)}: {(isOn ? $"AKTIF ({GetPercent(cat)}%)" : "OFF (alami)")}.");
        }
    }

    private void OnCategoryAction(ShotCategory cat, bool beep)
    {
        if (_config.DetectMode == DetectMode.Manual)
        {
            _config.ManualCategory = cat;
            SetCategoryEnabled(cat, true);
            _config.Save();
            PushSettingsToEngine();
            RefreshAllCategoryVisuals();
            AppendSystemLog($"Kategori Manual aktif: {CategoryName(cat)} ({GetPercent(cat)}%).");

            if (beep && _config.BeepOnHotkey)
            {
                int freq = cat switch { ShotCategory.Layup => 620, ShotCategory.MidRange => 820, _ => 1040 };
                Task.Run(() => Console.Beep(freq, 55));
            }
        }
        else
        {
            bool next = !IsCategoryEnabled(cat);
            SetCategoryEnabled(cat, next);
            _config.Save();
            PushSettingsToEngine();
            RefreshAllCategoryVisuals();
            AppendSystemLog($"{CategoryName(cat)}: {(next ? $"AKTIF ({GetPercent(cat)}%)" : "OFF (alami)")}.");

            if (beep && _config.BeepOnHotkey)
                Task.Run(() => Console.Beep(next ? 880 : 420, 55));
        }
    }

    private void ToggleTrainerEnabled()
    {
        _trainerEnabled = !_trainerEnabled;
        _btnMasterToggle.Text = _trainerEnabled ? "ON  (F4)" : "OFF  (F4)";
        _btnMasterToggle.FillColor = _trainerEnabled ? AccentBtn : BgControl;
        _btnMasterToggle.HoverColor = _trainerEnabled ? AccentBtnHov : Color.Empty;
        _btnMasterToggle.ForeColor = _trainerEnabled ? Color.White : TextMuted;
        PushSettingsToEngine();
        AppendSystemLog(_trainerEnabled ? "Trainer DIAKTIFKAN." : "Trainer DIJEDA (bypass ke hasil asli game).");

        if (_config.BeepOnHotkey)
            Task.Run(() => Console.Beep(_trainerEnabled ? 960 : 420, 70));
    }

    private void OnAttachDetachClick()
    {
        if (_engine.IsAttached)
        {
            _engine.Detach();
            Array.Fill(_lastPrdN, 1u);
            RefreshAllCategoryVisuals();
            UpdateConnectionUi(false, "Terputus dari NBA2K23.exe (hook dibersihkan).", false);
            AppendSystemLog("Detached dari NBA2K23.exe dan byte asli dikembalikan.");
            return;
        }

        TryAttach(manualClick: true);
    }

    private void TryAttach(bool manualClick)
    {
        var (ok, msg, denied) = _engine.Attach();
        if (ok)
        {
            _lastObservedOutcomeSeq = 0;
            _lastObservedDecisionSeq = 0;
            _pendingLatchedAtUtc = DateTime.MinValue;
            PushSettingsToEngine();
            UpdateConnectionUi(true, msg, false);
            AppendSystemLog(msg, StatusGreen);
        }
        else if (manualClick || denied)
        {
            UpdateConnectionUi(false, msg, denied);
            if (manualClick) AppendSystemLog(msg, StatusAmber);
        }
    }

    private void UpdateConnectionUi(bool connected, string message, bool showAdminBtn)
    {
        _statusDot.DotColor = connected ? StatusGreen : (showAdminBtn ? StatusAmber : StatusRed);
        _lblStatus.Text = message;
        _lblStatus.ForeColor = connected ? StatusGreen : (showAdminBtn ? StatusAmber : TextMuted);
        _btnAttach.Text = connected ? "Detach" : "Attach";
        _btnAdmin.Visible = showAdminBtn && !connected;
    }

    private void PushSettingsToEngine()
    {
        if (!_engine.HooksInstalled) return;

        _engine.SyncSettings(
            enabled: _trainerEnabled,
            strictMode: _config.StrictMode,
            detectMode: _config.DetectMode,
            manualCategory: _config.ManualCategory,
            layupPct: _config.LayupPercent,
            midPct: _config.MidRangePercent,
            threePct: _config.ThreePointPercent,
            layupEnabled: _config.DetectMode == DetectMode.Manual ? _config.ManualCategory == ShotCategory.Layup : _config.LayupEnabled,
            midEnabled: _config.DetectMode == DetectMode.Manual ? _config.ManualCategory == ShotCategory.MidRange : _config.MidRangeEnabled,
            threeEnabled: _config.DetectMode == DetectMode.Manual ? _config.ManualCategory == ShotCategory.ThreePoint : _config.ThreePointEnabled,
            autoCfg: _config.AutoDetect);
    }

    private void OnPollTick(object? sender, EventArgs e)
    {
        if (!_engine.IsAttached)
        {
            if (_btnAttach.Text == "Detach")
            {
                _engine.Detach();
                Array.Fill(_lastPrdN, 1u);
                RefreshAllCategoryVisuals();
                UpdateConnectionUi(false, "NBA2K23.exe ditutup. Menunggu game...", false);
                AppendSystemLog("NBA2K23.exe berhenti. Menunggu proses baru...", StatusAmber);
            }

            if (_config.AutoAttach && (DateTime.UtcNow - _lastAutoAttachTry).TotalSeconds >= 2.0)
            {
                _lastAutoAttachTry = DateTime.UtcNow;
                TryAttach(manualClick: false);
            }
            return;
        }

        TelemetrySnapshot? snap = _engine.ReadTelemetry();
        if (snap == null) return;
        TelemetrySnapshot t = snap.Value;

        _lblLivePtrs.Text = $"RAX: 0x{t.LastRax:X}  |  RDI: 0x{t.LastRdi:X}  |  ctrl: {(int)t.Cqpd}  |  Raw: {t.LastAutoRawVal}  |  Pend: {t.PendingActive}";

        for (int i = 0; i < 3; i++)
            RefreshCategoryCard(i, t);

        if (t.DecisionSeq != _lastObservedDecisionSeq)
        {
            bool firstDec = _lastObservedDecisionSeq == 0 && t.DecisionSeq > 1;
            _lastObservedDecisionSeq = t.DecisionSeq;
            if (t.PendingActive == 1)
                _pendingLatchedAtUtc = DateTime.UtcNow;

            if (!firstDec && _recordingCategory.HasValue && t.LastRax != 0)
            {
                byte[]? raxBytes = _engine.SafeReadRemoteStruct(t.LastRax, ShotInspector.RaxDumpLength);
                byte[]? rdiBytes = _engine.SafeReadRemoteStruct(t.LastRdi, ShotInspector.RdiDumpLength);
                _inspector.AddSample(new ShotStructSnapshot(
                    _recordingCategory.Value, DateTime.Now, t.LastRax, t.LastRdi, raxBytes, rdiBytes));
                UpdateInspectorButtons();
                AppendSystemLog($"[Inspector] Sample {CategoryName(_recordingCategory.Value)} direkam (total: {_inspector.CountFor(_recordingCategory.Value)}).");
            }
        }
        else if (t.PendingActive == 1 && _pendingLatchedAtUtc != DateTime.MinValue &&
                 (DateTime.UtcNow - _pendingLatchedAtUtc).TotalSeconds >= 3.5)
        {
            _engine.ClearPendingLatch();
            _pendingLatchedAtUtc = DateTime.MinValue;
        }
        else if (t.PendingActive == 0)
        {
            _pendingLatchedAtUtc = DateTime.MinValue;
        }

        if (t.OutcomeSeq > _lastObservedOutcomeSeq)
        {
            uint startSeq = _lastObservedOutcomeSeq == 0 && t.OutcomeSeq > TrainerEngine.RingSlotCount
                ? t.OutcomeSeq - TrainerEngine.RingSlotCount + 1
                : _lastObservedOutcomeSeq + 1;

            if (t.OutcomeSeq - startSeq >= TrainerEngine.RingSlotCount)
                startSeq = t.OutcomeSeq - TrainerEngine.RingSlotCount + 1;

            for (uint seq = startSeq; seq <= t.OutcomeSeq; seq++)
            {
                int slot = (int)((seq - 1) & (TrainerEngine.RingSlotCount - 1));
                ShotOutcomeEvent ev = t.RingEvents[slot];
                if (ev.Seq == seq)
                    OnOfficialShotOutcome(ev);
            }
            _lastObservedOutcomeSeq = t.OutcomeSeq;
        }
    }

    private void OnOfficialShotOutcome(ShotOutcomeEvent ev)
    {
        string playerName = _engine.ReadPlayerName(ev.PlayerPtr);
        string catTag = CategoryName(ev.Category);
        if (ev.IsThreeOfficial && ev.Category != ShotCategory.ThreePoint)
            catTag += "/3PT";

        var (outcomeText, outcomeColor) = ev.Outcome switch
        {
            OutcomeKind.MakeInfinite  => ("MAKE (Infinite >=99%)  |  N=1", StatusGreen),
            OutcomeKind.MakePrdForced => ($"MAKE (PRD Forced)  |  N reset -> {ev.NAfter}", StatusGreen),
            OutcomeKind.MakeNatural   => ($"MAKE (Natural)  |  N reset -> {ev.NAfter}", StatusMint),
            OutcomeKind.MissAssist    => ($"MISS (Assist)  |  N -> {ev.NAfter}", StatusAmber),
            OutcomeKind.MissStrict    => ($"MISS (Strict)  |  N -> {ev.NAfter}", StatusAmber),
            OutcomeKind.Blocked       => ($"BLOCKED  |  N -> {ev.NAfter}", StatusRed),
            OutcomeKind.MakePaused    => ("MAKE (Paused)", TextMuted),
            OutcomeKind.MissPaused    => ("MISS (Paused)", TextMuted),
            _                         => ("UNKNOWN", TextMuted)
        };

        PrepareRealLogBuffer();
        _loggedShotsCount++;
        _lblLogCount.Text = $"{_loggedShotsCount} tembakan";

        AppendColored($"[{DateTime.Now:HH:mm:ss}] ", TextMuted);
        AppendColored($"#{ev.Seq} ", TextMuted);
        AppendColored($"{playerName} ", TextPrimary);
        AppendColored($"[{catTag}] ", AccentOrange);

        if (ev.MatchedPending)
        {
            double pPct = ev.Threshold / (double)PrdMath.Scale * 100.0;
            double rPct = ev.Roll / (double)PrdMath.Scale * 100.0;
            AppendColored($"N={ev.NBefore}  P={pPct:F1}%  roll={rPct:F1}%  ->  ", TextSecondary);
        }
        else
        {
            AppendColored("(Dunk/Putback)  ->  ", TextSecondary);
        }

        AppendColored(outcomeText + Environment.NewLine, outcomeColor);
        _rtbLog.ScrollToCaret();
    }

    private void OnHotkeyTick(object? sender, EventArgs e)
    {
        int[] vkeys = { 0x70, 0x71, 0x72, 0x73 }; // VK_F1..VK_F4
        for (int i = 0; i < vkeys.Length; i++)
        {
            bool down = (GetAsyncKeyState(vkeys[i]) & 0x8000) != 0;
            if (down && !_prevKeyDown[i])
            {
                switch (i)
                {
                    case 0: OnCategoryAction(ShotCategory.Layup, beep: true); break;
                    case 1: OnCategoryAction(ShotCategory.MidRange, beep: true); break;
                    case 2: OnCategoryAction(ShotCategory.ThreePoint, beep: true); break;
                    case 3: ToggleTrainerEnabled(); break;
                }
            }
            _prevKeyDown[i] = down;
        }
    }

    private void RefreshAllCategoryVisuals()
    {
        _segDetectMode.SetIndexSilent(_config.DetectMode == DetectMode.Manual ? 1 : 0);
        _segFailMode.SetIndexSilent(_config.StrictMode ? 1 : 0);

        for (int i = 0; i < 3; i++)
            RefreshCategoryCard(i, null);
    }

    private void RefreshCategoryCard(int idx, TelemetrySnapshot? t)
    {
        var card = _cards[idx];
        var cat = (ShotCategory)idx;
        int pct = GetPercent(cat);

        bool isManual = _config.DetectMode == DetectMode.Manual;
        bool isActive = isManual ? (_config.ManualCategory == cat) : IsCategoryEnabled(cat);
        bool isLastAuto = !isManual && isActive && t.HasValue && t.Value.OutcomeSeq > 0 && t.Value.LastCategory == cat;

        Color surface = isLastAuto ? BgCardActive : BgSurface;
        card.Container.SurfaceColor = surface;
        card.Container.BorderColor = isLastAuto ? StatusGreen : BorderSubtle;
        card.Container.TopAccentColor = isLastAuto ? StatusGreen : Color.Empty;
        card.LastShotChip.Visible = isLastAuto;

        // Keep child container backcolors seamlessly matched to card surface
        foreach (Control c in card.Container.Controls)
        {
            if (c is Panel && c is not RoundedPanel)
                c.BackColor = surface;
        }

        card.ActiveSwitch.SetCheckedSilent(isActive);
        card.Title.ForeColor = isActive ? TextPrimary : TextMuted;

        if (t.HasValue)
            _lastPrdN[idx] = Math.Max(1u, t.Value.PrdN[idx]);

        uint currentN = _lastPrdN[idx];
        card.NValue.Text = $"N = {currentN}";

        if (!isActive)
        {
            card.ModeBadge.Text = isManual ? "STANDBY" : "OFF (ALAMI)";
            card.ModeBadge.ForeColor = TextMuted;
            card.Slider.ActiveColor = Color.FromArgb(72, 82, 100);
            card.NValue.ForeColor = TextMuted;
            card.NChance.Text = isManual ? "STANDBY" : "OFF";
            card.NChance.ForeColor = TextMuted;
            card.PrdBar.Value = 0;
            card.PrdBar.FillColor = Color.FromArgb(72, 82, 100);
            card.BaseC.Text = isManual ? "Klik switch / hotkey untuk pilih" : "Murni hasil asli game";
        }
        else if (pct >= 99)
        {
            card.ModeBadge.Text = "INFINITE";
            card.ModeBadge.ForeColor = StatusGreen;
            card.Slider.ActiveColor = StatusGreen;
            card.NValue.ForeColor = StatusGreen;
            card.NChance.Text = "100%";
            card.NChance.ForeColor = StatusGreen;
            card.PrdBar.Value = 100;
            card.PrdBar.FillColor = StatusGreen;
            card.BaseC.Text = "PRD Bypassed: 100% Force Make";
        }
        else if (pct == 0)
        {
            card.ModeBadge.Text = _config.StrictMode ? "STRICT 0%" : "NATURAL";
            card.ModeBadge.ForeColor = TextMuted;
            card.Slider.ActiveColor = Color.FromArgb(90, 102, 122);
            card.NValue.ForeColor = TextMuted;
            card.NChance.Text = "0,0%";
            card.NChance.ForeColor = TextMuted;
            card.PrdBar.Value = 0;
            card.PrdBar.FillColor = Color.FromArgb(90, 102, 122);
            card.BaseC.Text = _config.StrictMode ? "Strict: semua shot meleset" : "Assist: murni hasil asli";
        }
        else
        {
            double cPct = PrdMath.SolveC(pct) * 100.0;
            double nextPct = PrdMath.NextChancePercent(pct, currentN);
            bool guaranteed = nextPct >= 99.9;
            Color barCol = guaranteed ? StatusGreen : (currentN > 1 ? StatusAmber : NeutralActive);

            card.ModeBadge.Text = "PRD AKTIF";
            card.ModeBadge.ForeColor = TextSecondary;
            card.Slider.ActiveColor = AccentOrange;
            card.NValue.ForeColor = currentN > 1 ? StatusAmber : TextPrimary;
            card.NChance.Text = $"{nextPct:F1}%";
            card.NChance.ForeColor = guaranteed ? StatusGreen : (currentN > 1 ? StatusAmber : TextPrimary);
            card.PrdBar.Value = nextPct;
            card.PrdBar.FillColor = barCol;
            card.BaseC.Text = $"Base C: {cPct:F2}% | Reset saat masuk";
        }

        if (t.HasValue)
        {
            uint shots = t.Value.TotalShots[idx];
            uint makes = t.Value.TotalMakes[idx];
            uint forced = t.Value.ForcedMakes[idx];
            double rate = shots > 0 ? (makes * 100.0 / shots) : 0.0;
            card.Stats.Text = $"Made: {makes}/{shots} ({rate:F1}%)  |  Forced: {forced}";
        }
    }

    private void SetRecording(ShotCategory? cat)
    {
        _recordingCategory = cat;
        _lblRecStatus.Text = cat.HasValue
            ? $"MEREKAM: {CategoryName(cat.Value)} - lakukan tembakan {CategoryName(cat.Value)} di game!"
            : "Idle (rekaman dihentikan)";
        _lblRecStatus.ForeColor = cat.HasValue ? AccentOrange : TextMuted;
        UpdateInspectorButtons();
    }

    private void UpdateInspectorButtons()
    {
        _btnRecLayup.Text = $"Record Layup ({_inspector.CountFor(ShotCategory.Layup)})";
        _btnRecMid.Text = $"Record Mid ({_inspector.CountFor(ShotCategory.MidRange)})";
        _btnRecThree.Text = $"Record 3PT ({_inspector.CountFor(ShotCategory.ThreePoint)})";

        _btnRecLayup.FillColor = _recordingCategory == ShotCategory.Layup ? AccentBtn : BgControl;
        _btnRecMid.FillColor = _recordingCategory == ShotCategory.MidRange ? AccentBtn : BgControl;
        _btnRecThree.FillColor = _recordingCategory == ShotCategory.ThreePoint ? AccentBtn : BgControl;
    }

    private void RunInspectorAnalysis()
    {
        SetRecording(null);
        _lastCandidates = _inspector.Analyze();
        _lvCandidates.Items.Clear();

        if (_lastCandidates.Count == 0)
        {
            _lblInspectorEmpty.Visible = true;
            MessageBox.Show(
                "Belum cukup sampel atau tidak ada offset pembeda yang ditemukan.\n" +
                "Pastikan sudah merekam minimal 1-2 sampel untuk Layup, Mid Range, dan 3PT saat attached ke NBA2K23.exe.",
                "Shot Inspector", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _lblInspectorEmpty.Visible = false;

        foreach (var c in _lastCandidates)
        {
            var item = new ListViewItem(c.BaseRegName);
            item.SubItems.Add(c.OffsetHex);
            item.SubItems.Add(c.KindLabel);
            item.SubItems.Add(c.Score.ToString("F0"));
            item.SubItems.Add(c.Summary);
            item.Tag = c;
            _lvCandidates.Items.Add(item);
        }

        _lvCandidates.Items[0].Selected = true;
    }

    private void OnCandidateSelected(object? sender, EventArgs e)
    {
        if (_lvCandidates.SelectedItems.Count == 0) return;
        if (_lvCandidates.SelectedItems[0].Tag is not InspectorCandidate c) return;

        _cmbManualBase.SelectedIndex = c.BaseReg;
        _txtManualOffset.Text = $"0x{c.Offset:X}";
        _cmbManualKind.SelectedIndex = c.Kind == DetectMode.AutoFloatDistance ? 1 : 0;

        if (c.Kind == DetectMode.AutoUint32Id)
        {
            _txtManualP1.Text = c.LayupId.ToString();
            _txtManualP2.Text = c.MidId.ToString();
            _txtManualP3.Text = c.ThreeId.ToString();
        }
        else
        {
            _txtManualP1.Text = c.LayupMaxDist.ToString("0.###", CultureInfo.InvariantCulture);
            _txtManualP2.Text = c.ThreeMinDist.ToString("0.###", CultureInfo.InvariantCulture);
            _txtManualP3.Text = "";
        }
    }

    private void ApplyManualOrSelectedAutoDetect()
    {
        string offText = _txtManualOffset.Text.Trim();
        int offset;
        try
        {
            offset = offText.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? Convert.ToInt32(offText[2..], 16)
                : int.Parse(offText);
            if (offset < 0 || offset > 0x2000) throw new ArgumentOutOfRangeException();
        }
        catch
        {
            MessageBox.Show("Format offset tidak valid. Gunakan hex seperti 0x1A4 atau angka 0..8192.", "Offset Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var auto = _config.AutoDetect;
        auto.BaseReg = _cmbManualBase.SelectedIndex;
        auto.Offset = offset;

        if (_cmbManualKind.SelectedIndex == 0)
        {
            if (!uint.TryParse(_txtManualP1.Text.Trim(), out uint lId) ||
                !uint.TryParse(_txtManualP2.Text.Trim(), out uint mId) ||
                !uint.TryParse(_txtManualP3.Text.Trim(), out uint tId))
            {
                MessageBox.Show("Isi 3 angka Uint32 ID untuk Layup, Mid Range, dan 3PT.", "Input Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            auto.LayupId = lId;
            auto.MidId = mId;
            auto.ThreeId = tId;
            _config.DetectMode = DetectMode.AutoUint32Id;
        }
        else
        {
            string p1 = _txtManualP1.Text.Trim().Replace(',', '.');
            string p2 = _txtManualP2.Text.Trim().Replace(',', '.');
            if (!float.TryParse(p1, NumberStyles.Float, CultureInfo.InvariantCulture, out float maxL) ||
                !float.TryParse(p2, NumberStyles.Float, CultureInfo.InvariantCulture, out float minT))
            {
                MessageBox.Show("Isi angka float untuk Max Layup Distance dan Min 3PT Distance.", "Input Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            auto.LayupMaxDist = maxL;
            auto.ThreeMinDist = minT;
            _config.DetectMode = DetectMode.AutoFloatDistance;
        }

        _config.Save();
        PushSettingsToEngine();
        RefreshAllCategoryVisuals();
        AppendSystemLog($"Auto-Detect kustom diterapkan: {(_cmbManualBase.SelectedIndex == 0 ? "RAX" : "RDI")}+0x{offset:X}.", StatusGreen);
    }

    private void RestartAsAdmin()
    {
        try
        {
            string? exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return;
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas" });
            Close();
        }
        catch (Exception ex)
        {
            AppendSystemLog($"Gagal restart sebagai Admin: {ex.Message}", StatusRed);
        }
    }

    private void ShowLogEmptyState()
    {
        _rtbLog.Clear();
        AppendColored("Belum ada tembakan tercatat. Attach ke NBA2K23.exe lalu mulai bermain.\n", TextMuted);
    }

    private void PrepareRealLogBuffer()
    {
        if (!_hasRealLogEntries)
        {
            _rtbLog.Clear();
            _hasRealLogEntries = true;
        }
        else if (_rtbLog.TextLength > 18000)
        {
            _rtbLog.SelectionStart = 0;
            _rtbLog.SelectionLength = 6000;
            _rtbLog.ReadOnly = false;
            _rtbLog.SelectedText = "";
            _rtbLog.ReadOnly = true;
        }
    }

    private void AppendSystemLog(string message, Color? color = null)
    {
        PrepareRealLogBuffer();
        AppendColored($"[{DateTime.Now:HH:mm:ss}] ", TextMuted);
        AppendColored(message + Environment.NewLine, color ?? TextSecondary);
        _rtbLog.ScrollToCaret();
    }

    private void AppendColored(string text, Color color)
    {
        _rtbLog.SelectionStart = _rtbLog.TextLength;
        _rtbLog.SelectionLength = 0;
        _rtbLog.SelectionColor = color;
        _rtbLog.AppendText(text);
        _rtbLog.SelectionColor = _rtbLog.ForeColor;
    }

    private int GetPercent(ShotCategory cat) => cat switch
    {
        ShotCategory.Layup => _config.LayupPercent,
        ShotCategory.MidRange => _config.MidRangePercent,
        _ => _config.ThreePointPercent
    };

    private bool IsCategoryEnabled(ShotCategory cat) => cat switch
    {
        ShotCategory.Layup => _config.LayupEnabled,
        ShotCategory.MidRange => _config.MidRangeEnabled,
        _ => _config.ThreePointEnabled
    };

    private void SetCategoryEnabled(ShotCategory cat, bool enabled)
    {
        switch (cat)
        {
            case ShotCategory.Layup: _config.LayupEnabled = enabled; break;
            case ShotCategory.MidRange: _config.MidRangeEnabled = enabled; break;
            case ShotCategory.ThreePoint: _config.ThreePointEnabled = enabled; break;
        }
    }

    private static string CategoryName(ShotCategory cat) => cat switch
    {
        ShotCategory.Layup => "Layup",
        ShotCategory.MidRange => "Mid Range",
        _ => "3PT"
    };

    private static ModernButton MakeInspectorBtn(string text, int w, int x, int y, Color fill, Color fg)
    {
        return new ModernButton
        {
            Text = text,
            Size = new Size(w, 32),
            Location = new Point(x, y),
            CornerRadius = 8,
            FillColor = fill,
            BorderColor = fill == BgControl ? BorderSubtle : Color.Transparent,
            ForeColor = fg,
            Font = new Font("Segoe UI", 8.6f, FontStyle.Bold)
        };
    }

    private static TextBox MakeInputBox(string text, int width, int x, int y)
    {
        return new TextBox
        {
            Text = text,
            Width = width,
            Location = new Point(x, y),
            BackColor = BgInset,
            ForeColor = TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Consolas", 9.5f)
        };
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);
}

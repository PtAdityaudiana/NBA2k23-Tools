using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace NBA2K23ShotTrainer;

internal sealed class RosterEditorPanel : UserControl
{
    private static readonly Color BgWindow      = Color.FromArgb(16, 19, 26);
    private static readonly Color BgSurface     = Color.FromArgb(23, 28, 38);
    private static readonly Color BgInset       = Color.FromArgb(13, 16, 23);
    private static readonly Color BgControl     = Color.FromArgb(35, 43, 58);
    private static readonly Color BorderSubtle  = Color.FromArgb(37, 45, 61);
    private static readonly Color AccentBtn     = Color.FromArgb(194, 65, 12);
    private static readonly Color AccentBtnHov  = Color.FromArgb(214, 78, 22);
    private static readonly Color StatusGreen   = Color.FromArgb(34, 197, 94);
    private static readonly Color StatusAmber   = Color.FromArgb(245, 158, 11);
    private static readonly Color StatusRed     = Color.FromArgb(239, 68, 68);
    private static readonly Color TextPrimary   = Color.FromArgb(243, 245, 248);
    private static readonly Color TextSecondary = Color.FromArgb(186, 196, 212);
    private static readonly Color TextMuted     = Color.FromArgb(136, 148, 168);

    private readonly RosterEngine _roster = new();
    private readonly Action<string, Color?> _onStatusLog;

    private readonly PortraitLoader _portraits = new();
    private readonly System.Windows.Forms.Timer _portraitRepaintTimer;
    private volatile bool _portraitRepaintPending;
    private List<RosterPlayerSummary> _allPlayers = new();
    private List<RosterTeamInfo> _teams = new();
    private List<RosterPlayerSummary> _filteredPlayers = new();
    private RosterPlayerDetail? _currentDetail;
    private bool _suppressEvents;
    private int _sortMode;
    private bool _hasLoadedOnce;

    // Left sidebar
    private ComboBox _cmbSource = null!;
    private ModernButton _btnBrowseSource = null!;
    private TextBox _txtSearch = null!;
    private ModernButton _btnRefresh = null!;
    private ComboBox _cmbFilter = null!;
    private CheckBox _chkLeagueOnly = null!;
    private ModernButton _btnSort = null!;
    private Label _lblCount = null!;
    private ListBox _lstPlayers = null!;

    // Right editor shell
    private Panel _emptyOverlay = null!;
    private Label _lblEmptyMsg = null!;
    private Panel _editorHost = null!;
    private Panel _headerPortrait = null!;
    private Label _lblHeaderOvr = null!;
    private Label _lblHeaderName = null!;
    private Label _lblHeaderMeta = null!;
    private Label _lblSaveState = null!;
    private ModernButton _btnApply = null!;
    private ModernButton _btnReloadPlayer = null!;
    private ModernButton _btnImportProfile = null!;
    private ModernButton _btnExportProfile = null!;
    private SegmentedControl _subTabs = null!;
    private readonly Panel[] _subPages = new Panel[7];

    // === TAB 6: HOT ZONES (14) & SIGNATURE MOVES (42) ===
    private readonly ComboBox[] _hzCombos = new ComboBox[RosterSchema.HotZones.Length];
    private readonly Control[] _sigControls = new Control[RosterSchema.Signatures.Length];

    // === TAB 0: VITALS (all 36 requested fields + OVR/Height/Wingspan/Weight) ===
    private TextBox _vFirst = null!;
    private TextBox _vLast = null!;
    private ComboBox _vPersonality = null!;
    private NumericUpDown _vOvr = null!;
    private ComboBox _vPos1 = null!;
    private ComboBox _vPos2 = null!;
    private ComboBox _vPos3 = null!;
    private NumericUpDown _vFromId = null!;
    private ModernToggle _vWorldTeam = null!;
    private NumericUpDown _vNumber = null!;
    private TextBox _vNick = null!;
    private TextBox _vJerseyNick = null!;
    private ComboBox _vCreatedNick = null!;
    private ComboBox _vNameShowcase = null!;
    private ComboBox _vNameOrder = null!;
    private NumericUpDown _vBirthYear = null!;
    private NumericUpDown _vBirthMonth = null!;
    private NumericUpDown _vBirthDay = null!;
    private NumericUpDown _vAgeCalcYear = null!;
    private Label _vComputedAge = null!;
    private NumericUpDown _vDraftYear = null!;
    private NumericUpDown _vDraftRound = null!;
    private NumericUpDown _vDraftPick = null!;
    private ComboBox _vDraftedTeam = null!;
    private NumericUpDown _vYearsPro = null!;
    private ComboBox _vDomHand = null!;
    private ComboBox _vDomDunkHand = null!;
    private NumericUpDown _vPeakStart = null!;
    private NumericUpDown _vPeakEnd = null!;
    private NumericUpDown _vPlayForWinner = null!;
    private NumericUpDown _vFinancialSec = null!;
    private NumericUpDown _vLoyalty = null!;
    private ComboBox _vForceNonStarter = null!;
    private ModernToggle _vPlayInitiator = null!;
    private readonly ComboBox[] _vPlayTypes = new ComboBox[4];
    private NumericUpDown _vHeightCm = null!;
    private Label _vHeightFmt = null!;
    private NumericUpDown _vWingspanCm = null!;
    private Label _vWingspanFmt = null!;
    private NumericUpDown _vWeight = null!;
    private ComboBox _vPlayerType = null!;
    private ComboBox _vGLeagueTeam = null!;
    private ModernToggle _vIsHistoric = null!;
    private ModernToggle _vIsActive = null!;
    private ModernToggle _vIsHidden = null!;
    private ModernToggle _vIsGenerated = null!;
    private ModernToggle _vIsDraftProspect = null!;
    private ModernToggle _vWasDrafted = null!;
    private ModernToggle _vIsGLeagueSendDown = null!;
    private ModernToggle _vIsGLeague = null!;
    private ModernToggle _vRecentDraftSigning = null!;
    private ModernToggle _vProtectedExpansion = null!;
    private ModernToggle _vBecomeCoach = null!;
    private ModernToggle _vMustRetire = null!;
    private NumericUpDown _vBoomPct = null!;
    private NumericUpDown _vBustPct = null!;
    private NumericUpDown _vMinPot = null!;
    private NumericUpDown _vMaxPot = null!;

    // === TAB 1: ATTRIBUTES ===
    private CategorizedSliderGrid _attrGrid = null!;

    // === TAB 2: TENDENCIES ===
    private CategorizedSliderGrid _tendGrid = null!;

    // === TAB 3: CONTRACT (all 18 requested fields) ===
    private ComboBox _cThought = null!;
    private NumericUpDown _cOrigYears = null!;
    private NumericUpDown _cYearsLeft = null!;
    private NumericUpDown _cBirdYears = null!;
    private ComboBox _cOption = null!;
    private ModernToggle _cNoTrade = null!;
    private NumericUpDown _cExtLength = null!;
    private ComboBox _cExtOption = null!;
    private ModernToggle _cExtNoTrade = null!;
    private ComboBox _cContractType = null!;
    private NumericUpDown _cEuroStash = null!;
    private NumericUpDown _cTwoWayDays = null!;
    private Label _lblContractSummary = null!;
    private readonly NumericUpDown[] _salInputs = new NumericUpDown[RosterSchema.ContractYearCount];
    private readonly Label[] _salFormatted = new Label[RosterSchema.ContractYearCount];

    // === TAB 4: BADGES ===
    private CategorizedBadgeGrid _badgeGrid = null!;

    // === TAB 5: STATS (Sub-tabs: Season History & Awards | Career & Season Highs) ===
    private SegmentedControl _statsSubTabs = null!;
    private Panel _statsHistoryPage = null!;
    private Panel _statsHighsPage = null!;
    private readonly NumericUpDown[] _chInputs = new NumericUpDown[RosterSchema.CareerHighFields.Length];
    private readonly NumericUpDown[] _shInputs = new NumericUpDown[RosterSchema.SeasonHighFields.Length];

    // History & Awards controls
    private ComboBox _cmbSeason = null!;
    private Label _lblStatsEmpty = null!;
    private Panel _historyBody = null!;
    private TextBox _stStatsId = null!;
    private TextBox _stTeam = null!;
    private NumericUpDown _stGP = null!;
    private NumericUpDown _stGS = null!;
    private TextBox _stPpg = null!;
    private NumericUpDown _stOrebPg = null!;
    private NumericUpDown _stRebPg = null!;
    private NumericUpDown _stAstPg = null!;
    private NumericUpDown _stStlPg = null!;
    private NumericUpDown _stBlkPg = null!;
    private NumericUpDown _stTovPg = null!;
    private NumericUpDown _stFgaPg = null!;
    private NumericUpDown _st2paPg = null!;
    private NumericUpDown _st3paPg = null!;
    private NumericUpDown _stFgmPg = null!;
    private NumericUpDown _st2pmPg = null!;
    private NumericUpDown _st3pmPg = null!;
    private TextBox _stFgPct = null!;
    private TextBox _st2pPct = null!;
    private TextBox _st3pPct = null!;
    private NumericUpDown _stFtaPg = null!;
    private NumericUpDown _stFtmPg = null!;
    private TextBox _stFtPct = null!;
    private NumericUpDown _stMinPg = null!;
    private NumericUpDown _stPfPg = null!;
    private NumericUpDown _stPlusMinus = null!;

    // Awards controls
    private ModernToggle _awChamp = null!;
    private ModernToggle _awFinalsMvp = null!;
    private ModernToggle _awMvp = null!;
    private ComboBox _awAllNba = null!;
    private ComboBox _awAllDef = null!;
    private ModernToggle _awWestAllStar = null!;
    private ModernToggle _awEastAllStar = null!;
    private ComboBox _awAllRookie = null!;
    private ModernToggle _awRoy = null!;
    private ModernToggle _awSixthMan = null!;
    private ModernToggle _awDpoy = null!;
    private ModernToggle _awMip = null!;

    private sealed record FilterEntry(string Label, int TeamIndex, RosterPlayerGroup? GroupFilter)
    {
        public override string ToString() => Label;
    }

    private sealed record TeamIdOption(int TeamId, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly HoverWheelFilter _wheelFilter;

    public RosterEditorPanel(Action<string, Color?> onStatusLog)
    {
        _onStatusLog = onStatusLog;
        Dock = DockStyle.Fill;
        BackColor = BgWindow;
        ForeColor = TextPrimary;
        Font = new Font("Segoe UI", 9f);
        DoubleBuffered = true;

        BuildLayout();
        _wheelFilter = new HoverWheelFilter(this);
        Application.AddMessageFilter(_wheelFilter);

        _portraitRepaintTimer = new System.Windows.Forms.Timer { Interval = 80 };
        _portraitRepaintTimer.Tick += (_, _) =>
        {
            if (!_portraitRepaintPending) return;
            _portraitRepaintPending = false;
            _lstPlayers.Invalidate();
            _headerPortrait?.Invalidate();
        };
        _portraitRepaintTimer.Start();
    }

    public void EnsureInitialLoad()
    {
        _portraits.EnsureIndexedAsync(SchedulePortraitRepaint);
        if (!_hasLoadedOnce)
            RefreshRosterData(silentIfNotRunning: true);
    }

    public void SelectPlayerByIndex(int playerIndex)
    {
        EnsureInitialLoad();
        var target = _allPlayers.FirstOrDefault(p => p.Index == playerIndex);
        if (target == null)
        {
            RefreshRosterData(silentIfNotRunning: true);
            target = _allPlayers.FirstOrDefault(p => p.Index == playerIndex);
            if (target == null) return;
        }

        // Reset filters so the player is visible and selected in the list
        _suppressEvents = true;
        _txtSearch.Text = string.Empty;
        if (_cmbFilter.Items.Count > 0) _cmbFilter.SelectedIndex = 0;
        _suppressEvents = false;
        ApplyFilterAndSort();

        int row = _filteredPlayers.FindIndex(p => p.Index == playerIndex);
        if (row >= 0) _lstPlayers.SelectedIndex = row;
        else LoadPlayerToEditor(target);
    }

    private void SchedulePortraitRepaint() => _portraitRepaintPending = true;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _portraitRepaintTimer.Stop();
            _portraitRepaintTimer.Dispose();
            Application.RemoveMessageFilter(_wheelFilter);
            _portraits.Dispose();
            _roster.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed class HoverWheelFilter : IMessageFilter
    {
        private readonly RosterEditorPanel _owner;
        public HoverWheelFilter(RosterEditorPanel owner) => _owner = owner;

        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != 0x020A || !_owner.Visible || _owner.IsDisposed) return false;
            var screenPt = Cursor.Position;
            var ctl = Control.FromHandle(WindowFromPoint(screenPt));
            if (ctl == null) return false;
            // Don't hijack open ComboBox dropdowns or the left player ListBox
            if (ctl is ListBox) return false;
            for (Control? cur = ctl; cur != null; cur = cur.Parent)
            {
                if (cur is ComboBox cb && cb.DroppedDown) return false;
                if (cur is CategorizedSliderGrid grid && IsDescendantOf(grid, _owner))
                {
                    int delta = (short)((long)m.WParam >> 16);
                    grid.ScrollBy(-(delta / 120) * 56);
                    return true;
                }
                if (cur is CategorizedBadgeGrid bgrid && IsDescendantOf(bgrid, _owner))
                {
                    int delta = (short)((long)m.WParam >> 16);
                    bgrid.ScrollBy(-(delta / 120) * 56);
                    return true;
                }
                if (cur is ScrollableControl sc && sc.AutoScroll && sc.VerticalScroll.Visible && IsDescendantOf(sc, _owner))
                {
                    int delta = (short)((long)m.WParam >> 16);
                    int step = -(delta / 120) * 48;
                    int next = Math.Clamp(sc.VerticalScroll.Value + step, sc.VerticalScroll.Minimum, sc.VerticalScroll.Maximum);
                    sc.AutoScrollPosition = new Point(-sc.AutoScrollPosition.X, next);
                    return true;
                }
            }
            return false;
        }

        private static bool IsDescendantOf(Control child, Control ancestor)
        {
            for (Control? p = child; p != null; p = p.Parent)
                if (ReferenceEquals(p, ancestor)) return true;
            return false;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(Point pt);
    }

    private void BuildLayout()
    {
        var split = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = BgWindow
        };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 304));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // === LEFT SIDEBAR ===
        var leftCard = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            CornerRadius = 14,
            SurfaceColor = BgSurface,
            BorderColor = BorderSubtle,
            Padding = new Padding(12),
            Margin = new Padding(0, 0, 12, 0)
        };

        var topControls = new Panel { Dock = DockStyle.Top, Height = 168, BackColor = BgSurface };

        _cmbSource = new ComboBox
        {
            Location = new Point(0, 0),
            Size = new Size(232, 28),
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = BgInset,
            ForeColor = StatusAmber,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 8.4f, FontStyle.Bold),
            MaxDropDownItems = 18
        };
        _cmbSource.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            if (_cmbSource.SelectedItem is SaveSourceInfo src)
            {
                _roster.SetSource(src);
                _currentDetail = null;
                if (src.Kind is SaveSourceKind.CreatedPlayers or SaveSourceKind.DraftClass)
                {
                    _suppressEvents = true;
                    _chkLeagueOnly.Checked = false;
                    _txtSearch.Text = string.Empty;
                    _suppressEvents = false;
                }
                RefreshRosterData(silentIfNotRunning: false);
            }
        };

        _btnBrowseSource = new ModernButton
        {
            Text = "...",
            Size = new Size(32, 26),
            Location = new Point(236, 1),
            CornerRadius = 7,
            FillColor = BgControl,
            BorderColor = BorderSubtle,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            ForeColor = TextPrimary
        };
        _btnBrowseSource.Click += (_, _) => BrowseCustomSaveFile();

        var searchWrap = new RoundedPanel
        {
            Location = new Point(0, 34),
            Size = new Size(188, 32),
            CornerRadius = 8,
            SurfaceColor = BgInset,
            BorderColor = BorderSubtle,
            Padding = new Padding(8, 6, 8, 4)
        };
        _txtSearch = new TextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = BgInset,
            ForeColor = TextPrimary,
            Font = new Font("Segoe UI", 9f),
            PlaceholderText = "Cari pemain..."
        };
        _txtSearch.TextChanged += (_, _) => ApplyFilterAndSort();
        searchWrap.Controls.Add(_txtSearch);

        _btnRefresh = new ModernButton
        {
            Text = "Refresh",
            Size = new Size(74, 32),
            Location = new Point(194, 34),
            CornerRadius = 8,
            FillColor = BgControl,
            BorderColor = BorderSubtle,
            Font = new Font("Segoe UI", 8.4f, FontStyle.Bold),
            ForeColor = TextPrimary
        };
        _btnRefresh.Click += (_, _) =>
        {
            PopulateSources(preserveSelection: true);
            RefreshRosterData(silentIfNotRunning: false);
        };

        _cmbFilter = new ComboBox
        {
            Location = new Point(0, 74),
            Size = new Size(268, 28),
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = BgInset,
            ForeColor = TextPrimary,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 8.8f),
            MaxDropDownItems = 18
        };
        _cmbFilter.Items.Add(new FilterEntry("All Players", -1, null));
        _cmbFilter.SelectedIndex = 0;
        _cmbFilter.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            if (_cmbFilter.SelectedItem is FilterEntry fe && fe.TeamIndex < 0 && fe.GroupFilter.HasValue && _chkLeagueOnly.Checked)
            {
                _suppressEvents = true;
                _chkLeagueOnly.Checked = false;
                _suppressEvents = false;
            }
            ApplyFilterAndSort();
        };

        _chkLeagueOnly = new CheckBox
        {
            Text = "Hanya pemain di liga",
            AutoSize = true,
            ForeColor = TextSecondary,
            BackColor = BgSurface,
            Font = new Font("Segoe UI", 8.4f),
            Location = new Point(2, 108),
            Cursor = Cursors.Hand
        };
        _chkLeagueOnly.CheckedChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            if (_chkLeagueOnly.Checked && _cmbFilter.SelectedItem is FilterEntry fe && fe.TeamIndex < 0 && fe.GroupFilter.HasValue)
            {
                _suppressEvents = true;
                _cmbFilter.SelectedIndex = 0;
                _suppressEvents = false;
            }
            ApplyFilterAndSort();
        };

        _btnSort = new ModernButton
        {
            Text = "OVR v",
            Size = new Size(80, 24),
            Location = new Point(0, 134),
            CornerRadius = 6,
            FillColor = BgInset,
            BorderColor = BorderSubtle,
            Font = new Font("Segoe UI", 8f, FontStyle.Bold),
            ForeColor = TextSecondary
        };
        _btnSort.Click += (_, _) =>
        {
            _sortMode = (_sortMode + 1) % 3;
            _btnSort.Text = _sortMode switch { 0 => "OVR v", 1 => "OVR ^", _ => "Name A-Z" };
            ApplyFilterAndSort();
        };

        _lblCount = new Label
        {
            Text = "Count: 0",
            ForeColor = TextMuted,
            Font = new Font("Consolas", 8.5f),
            TextAlign = ContentAlignment.MiddleRight,
            Size = new Size(150, 24),
            Location = new Point(118, 134)
        };

        topControls.Controls.AddRange(new Control[] { _cmbSource, _btnBrowseSource, searchWrap, _btnRefresh, _cmbFilter, _chkLeagueOnly, _btnSort, _lblCount });
        PopulateSources(preserveSelection: false);

        var listInset = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            CornerRadius = 10,
            SurfaceColor = BgInset,
            BorderColor = Color.FromArgb(28, 34, 46),
            Padding = new Padding(4)
        };

        _lstPlayers = new ListBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = BgInset,
            ForeColor = TextPrimary,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 52,
            IntegralHeight = false
        };
        _lstPlayers.DrawItem += OnDrawPlayerItem;
        _lstPlayers.SelectedIndexChanged += OnPlayerSelected;
        listInset.Controls.Add(_lstPlayers);

        leftCard.Controls.Add(listInset);
        leftCard.Controls.Add(topControls);

        // === RIGHT EDITOR CARD ===
        var rightCard = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            CornerRadius = 14,
            SurfaceColor = BgSurface,
            BorderColor = BorderSubtle,
            Padding = new Padding(16, 14, 16, 14)
        };

        _emptyOverlay = new Panel { Dock = DockStyle.Fill, BackColor = BgSurface };
        _lblEmptyMsg = new Label
        {
            Dock = DockStyle.Fill,
            Text = "MyLeague Roster Editor\n\nKlik 'Refresh' untuk membaca roster aktif dari NBA2K23.exe,\nlalu pilih pemain di daftar sebelah kiri untuk mengedit\nVitals, Attributes, Tendencies, Contract, Badges, dan Stats.",
            ForeColor = TextMuted,
            Font = new Font("Segoe UI", 9.5f),
            TextAlign = ContentAlignment.MiddleCenter
        };
        _emptyOverlay.Controls.Add(_lblEmptyMsg);

        _editorHost = new Panel { Dock = DockStyle.Fill, BackColor = BgSurface, Visible = false };
        BuildRightEditorContent(_editorHost);

        rightCard.Controls.Add(_editorHost);
        rightCard.Controls.Add(_emptyOverlay);

        split.Controls.Add(leftCard, 0, 0);
        split.Controls.Add(rightCard, 1, 0);
        Controls.Add(split);
    }

    private void BuildRightEditorContent(Panel host)
    {
        var header = new Panel { Dock = DockStyle.Top, Width = 640, Height = 62, BackColor = BgSurface };

        _headerPortrait = new Panel
        {
            Size = new Size(48, 48),
            Location = new Point(0, 3),
            BackColor = BgSurface
        };
        _headerPortrait.Paint += (_, e) =>
        {
            var s = _currentDetail?.Summary;
            DrawAvatar(e.Graphics, new Rectangle(1, 1, 46, 46), s, BgInset, BorderSubtle);
        };

        _lblHeaderOvr = new Label
        {
            Text = "99",
            Size = new Size(42, 42),
            Location = new Point(56, 6),
            BackColor = Color.FromArgb(109, 40, 217),
            ForeColor = Color.White,
            Font = new Font("Consolas", 14f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter
        };

        _lblHeaderName = new Label
        {
            Text = "Player Name",
            Font = new Font("Segoe UI", 12.5f, FontStyle.Bold),
            ForeColor = TextPrimary,
            AutoSize = false,
            AutoEllipsis = true,
            UseMnemonic = false,
            Size = new Size(header.Width - 446, 26),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            Location = new Point(108, 3)
        };

        _lblHeaderMeta = new Label
        {
            Text = "#0 • PG • Team",
            Font = new Font("Segoe UI", 8.3f),
            ForeColor = TextMuted,
            AutoSize = false,
            AutoEllipsis = true,
            UseMnemonic = false,
            Size = new Size(header.Width - 446, 20),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            Location = new Point(108, 30)
        };

        _btnApply = new ModernButton
        {
            Text = "Apply Changes",
            Size = new Size(112, 34),
            CornerRadius = 8,
            FillColor = AccentBtn,
            HoverColor = AccentBtnHov,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 8.3f, FontStyle.Bold),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(header.Width - 112, 6)
        };
        _btnApply.Click += (_, _) => SaveCurrentPlayer();

        _btnReloadPlayer = new ModernButton
        {
            Text = "Reload",
            Size = new Size(64, 34),
            CornerRadius = 8,
            FillColor = BgControl,
            BorderColor = BorderSubtle,
            ForeColor = TextSecondary,
            Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(header.Width - 182, 6)
        };
        _btnReloadPlayer.Click += (_, _) => ReloadCurrentPlayer();

        _btnExportProfile = new ModernButton
        {
            Text = "Export",
            Size = new Size(66, 34),
            CornerRadius = 8,
            FillColor = BgControl,
            BorderColor = BorderSubtle,
            ForeColor = TextPrimary,
            Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(header.Width - 254, 6)
        };
        _btnExportProfile.Click += (_, _) => ShowExportProfileDialog();

        _btnImportProfile = new ModernButton
        {
            Text = "Import",
            Size = new Size(70, 34),
            CornerRadius = 8,
            FillColor = Color.FromArgb(29, 78, 216),
            HoverColor = Color.FromArgb(37, 99, 235),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 8.3f, FontStyle.Bold),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(header.Width - 330, 6)
        };
        _btnImportProfile.Click += (_, _) => ShowImportProfileDialog();

        _lblSaveState = new Label
        {
            Text = "",
            Font = new Font("Segoe UI", 7.9f),
            ForeColor = StatusGreen,
            TextAlign = ContentAlignment.MiddleRight,
            Size = new Size(330, 18),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(header.Width - 330, 42)
        };

        header.Controls.AddRange(new Control[]
        {
            _headerPortrait, _lblHeaderOvr, _lblHeaderName, _lblHeaderMeta,
            _btnImportProfile, _btnExportProfile, _btnReloadPlayer, _btnApply, _lblSaveState
        });

        var tabWrap = new Panel
        {
            Dock = DockStyle.Top,
            Height = 46,
            BackColor = BgSurface,
            Padding = new Padding(0, 4, 0, 8)
        };
        _subTabs = new SegmentedControl
        {
            Dock = DockStyle.Fill,
            Items = new[] { "Vitals", "Attributes", "Tendencies", "Contract", "Badges", "Stats", "HotZones & Sigs" },
            TrackColor = BgInset,
            ActiveFill = BgControl,
            ActiveText = TextPrimary,
            InactiveText = TextMuted,
            BorderColor = BorderSubtle,
            Font = new Font("Segoe UI", 8.1f, FontStyle.Bold)
        };
        _subTabs.SelectedIndexChanged += (_, _) => ShowSubTab(_subTabs.SelectedIndex);
        tabWrap.Controls.Add(_subTabs);

        var subHost = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            CornerRadius = 10,
            SurfaceColor = BgInset,
            BorderColor = Color.FromArgb(28, 34, 46),
            Padding = new Padding(12)
        };

        for (int i = 0; i < 7; i++)
        {
            _subPages[i] = new Panel { Dock = DockStyle.Fill, BackColor = BgInset, Visible = i == 0 };
            subHost.Controls.Add(_subPages[i]);
        }

        BuildVitalsTab(_subPages[0]);
        BuildAttributesTab(_subPages[1]);
        BuildTendenciesTab(_subPages[2]);
        BuildContractTab(_subPages[3]);
        BuildBadgesTab(_subPages[4]);
        BuildStatsTab(_subPages[5]);
        BuildHotZonesAndSigsTab(_subPages[6]);

        host.Controls.Add(subHost);
        host.Controls.Add(tabWrap);
        host.Controls.Add(header);
    }

    private void ShowSubTab(int index)
    {
        for (int i = 0; i < _subPages.Length; i++)
            _subPages[i].Visible = i == index;
        _subPages[index].BringToFront();
    }

    // =========================================================================
    // TAB 7: HOT ZONES (14) & SIGNATURE MOVES (42)
    // =========================================================================
    private void BuildHotZonesAndSigsTab(Panel page)
    {
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = BgInset };
        var grid = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            BackColor = BgInset,
            Padding = new Padding(2, 2, 16, 18),
            Location = new Point(0, 0)
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 188));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 188));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 188));

        int r = 0;

        // Header + Quick preset buttons for Hot Zones
        var hzTop = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = BgInset,
            Margin = new Padding(2, 2, 2, 6)
        };
        var lblHzHdr = new Label
        {
            Text = "HOT ZONES (14 COURT ZONES)",
            UseMnemonic = false,
            Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
            ForeColor = StatusAmber,
            AutoSize = true,
            Margin = new Padding(0, 5, 16, 0)
        };
        ModernButton MakePresetBtn(string text, int heat)
        {
            var b = new ModernButton
            {
                Text = text,
                Size = new Size(76, 24),
                CornerRadius = 6,
                FillColor = BgControl,
                BorderColor = BorderSubtle,
                ForeColor = TextSecondary,
                Font = new Font("Segoe UI", 7.6f, FontStyle.Bold),
                Margin = new Padding(0, 0, 6, 0)
            };
            b.Click += (_, _) =>
            {
                foreach (var cb in _hzCombos) cb.SelectedIndex = heat;
            };
            return b;
        }
        hzTop.Controls.AddRange(new Control[] { lblHzHdr, MakePresetBtn("All Cold", 0), MakePresetBtn("All Neutral", 1), MakePresetBtn("All Hot", 2) });
        grid.Controls.Add(hzTop, 0, r++);
        grid.SetColumnSpan(hzTop, 3);

        void AddSectionHeader(string text)
        {
            var lbl = new Label
            {
                Text = text,
                UseMnemonic = false,
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                ForeColor = StatusAmber,
                AutoSize = true,
                Margin = new Padding(2, 12, 2, 4)
            };
            grid.Controls.Add(lbl, 0, r++);
            grid.SetColumnSpan(lbl, 3);
        }

        void AddCell(string label, Control ctl, int col, int row)
        {
            var cell = new Panel { Size = new Size(182, 48), BackColor = BgInset, Margin = new Padding(2) };
            var l = new Label
            {
                Text = label,
                UseMnemonic = false,
                ForeColor = TextSecondary,
                Font = new Font("Segoe UI", 8f),
                AutoSize = true,
                Location = new Point(0, 0)
            };
            ctl.Location = new Point(0, 19);
            cell.Controls.AddRange(new Control[] { l, ctl });
            grid.Controls.Add(cell, col, row);
        }

        for (int i = 0; i < RosterSchema.HotZones.Length; i++)
        {
            var hz = RosterSchema.HotZones[i];
            var cb = MakeDarkCombo(RosterSchema.HotZoneNames, 174);
            cb.SelectedIndexChanged += (_, _) =>
            {
                cb.ForeColor = cb.SelectedIndex switch
                {
                    0 => Color.FromArgb(96, 165, 250),  // Cold = Ice Blue
                    2 => Color.FromArgb(248, 113, 113), // Hot = Coral Red
                    _ => TextPrimary
                };
            };
            _hzCombos[i] = cb;
            int col = i % 3;
            if (col == 0 && i > 0) r++;
            AddCell(hz.Field.Label, cb, col, r);
        }
        r++;

        // Signature Moves grouped by Shooting / Playmaking / Finishing
        string? curGrp = null;
        int colIdx = 0;
        for (int i = 0; i < RosterSchema.Signatures.Length; i++)
        {
            var sig = RosterSchema.Signatures[i];
            if (sig.Group != curGrp)
            {
                if (colIdx > 0) r++;
                curGrp = sig.Group;
                AddSectionHeader($"SIGNATURE MOVES — {curGrp.ToUpperInvariant()}");
                colIdx = 0;
            }

            Control ctl;
            if (sig.Field.Key == "ShotTiming")
            {
                ctl = MakeDarkCombo(RosterSchema.ShotTimingNames, 174);
            }
            else
            {
                ctl = MakeDarkNumeric(0, sig.Field.MaxValue, 174);
            }
            _sigControls[i] = ctl;
            AddCell(sig.Field.Label, ctl, colIdx, r);
            colIdx++;
            if (colIdx == 3) { colIdx = 0; r++; }
        }

        scroll.Controls.Add(grid);
        page.Controls.Add(scroll);
    }

    // =========================================================================
    // TAB 1: VITALS (All 36 requested fields + OVR / Height / Wingspan / Weight)
    // =========================================================================
    private void BuildVitalsTab(Panel page)
    {
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = BgInset };
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            BackColor = BgInset,
            Padding = new Padding(4, 2, 14, 10)
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        _vFirst = MakeDarkTextBox(200);
        _vLast = MakeDarkTextBox(200);
        _vPersonality = MakeDarkCombo(RosterSchema.PersonalityNames, 175);
        _vOvr = MakeDarkNumeric(25, 99, 80);

        _vPos1 = MakeDarkCombo(new[] { "PG", "SG", "SF", "PF", "C" }, 110);
        _vPos2 = MakeDarkCombo(RosterSchema.PositionNames, 110);
        _vPos3 = MakeDarkCombo(RosterSchema.PositionNames, 110);
        _vNumber = MakeDarkNumeric(0, 99, 80);

        _vFromId = MakeDarkNumeric(0, 65535, 100);
        _vWorldTeam = new ModernToggle { Size = new Size(40, 22), OnColor = StatusGreen };

        _vNick = MakeDarkTextBox(200);
        _vJerseyNick = MakeDarkTextBox(200);
        _vCreatedNick = MakeDarkCombo(RosterSchema.CreatedNicknameNames, 175);
        _vNameShowcase = MakeDarkCombo(RosterSchema.NameShowcaseNames, 150);
        _vNameOrder = MakeDarkCombo(RosterSchema.NameOrderNames, 175);

        _vBirthYear = MakeDarkNumeric(1930, 2030, 82);
        _vBirthMonth = MakeDarkNumeric(1, 12, 70);
        _vBirthDay = MakeDarkNumeric(1, 31, 70);
        _vAgeCalcYear = MakeDarkNumeric(1950, 2047, 82);
        _vComputedAge = new Label { ForeColor = StatusGreen, Font = new Font("Consolas", 8.8f, FontStyle.Bold), AutoSize = true, Location = new Point(90, 5) };
        _vBirthYear.ValueChanged += (_, _) => UpdateComputedAge();
        _vAgeCalcYear.ValueChanged += (_, _) => UpdateComputedAge();
        var ageWrap = new Panel { Size = new Size(210, 28), BackColor = BgInset };
        ageWrap.Controls.AddRange(new Control[] { _vAgeCalcYear, _vComputedAge });

        _vDraftYear = MakeDarkNumeric(0, 2100, 85);
        _vDraftRound = MakeDarkNumeric(0, 15, 80);
        _vDraftPick = MakeDarkNumeric(0, 63, 80);
        _vDraftedTeam = MakeDarkCombo(Array.Empty<string>(), 200);
        _vYearsPro = MakeDarkNumeric(0, 31, 80);

        _vDomHand = MakeDarkCombo(RosterSchema.HandNames, 120);
        _vDomDunkHand = MakeDarkCombo(RosterSchema.DunkHandNames, 120);
        _vPeakStart = MakeDarkNumeric(18, 50, 80);
        _vPeakEnd = MakeDarkNumeric(18, 55, 80);

        _vPlayForWinner = MakeDarkNumeric(0, 100, 80);
        _vFinancialSec = MakeDarkNumeric(0, 100, 80);
        _vLoyalty = MakeDarkNumeric(0, 100, 80);
        _vForceNonStarter = MakeDarkCombo(RosterSchema.ForceNonStarterNames, 165);
        _vPlayInitiator = new ModernToggle { Size = new Size(40, 22), OnColor = StatusGreen };

        for (int i = 0; i < 4; i++)
            _vPlayTypes[i] = MakeDarkCombo(RosterSchema.PlayTypeNames, 165);

        _vWeight = MakeDarkNumeric(120, 400, 88);
        _vHeightCm = MakeDarkNumeric(140, 250, 88);
        _vHeightCm.DecimalPlaces = 1;
        _vHeightCm.Increment = 0.5m;
        _vHeightFmt = new Label { ForeColor = TextMuted, Font = new Font("Consolas", 8.2f), AutoSize = true, Location = new Point(94, 5) };
        _vHeightCm.ValueChanged += (_, _) => _vHeightFmt.Text = RosterSchema.FormatHeight((double)_vHeightCm.Value);
        var hWrap = new Panel { Size = new Size(225, 28), BackColor = BgInset };
        hWrap.Controls.AddRange(new Control[] { _vHeightCm, _vHeightFmt });

        _vWingspanCm = MakeDarkNumeric(140, 270, 88);
        _vWingspanCm.DecimalPlaces = 1;
        _vWingspanCm.Increment = 0.5m;
        _vWingspanFmt = new Label { ForeColor = TextMuted, Font = new Font("Consolas", 8.2f), AutoSize = true, Location = new Point(94, 5) };
        _vWingspanCm.ValueChanged += (_, _) => _vWingspanFmt.Text = RosterSchema.FormatHeight((double)_vWingspanCm.Value);
        var wWrap = new Panel { Size = new Size(225, 28), BackColor = BgInset };
        wWrap.Controls.AddRange(new Control[] { _vWingspanCm, _vWingspanFmt });

        _vPlayerType         = MakeDarkCombo(RosterSchema.PlayerTypeNames, 195);
        _vGLeagueTeam        = MakeDarkCombo(RosterSchema.GLeagueTeamNames, 215);
        _vIsHistoric         = new ModernToggle { Size = new Size(40, 22), OnColor = StatusAmber };
        _vIsActive           = new ModernToggle { Size = new Size(40, 22), OnColor = StatusGreen };
        _vIsHidden           = new ModernToggle { Size = new Size(40, 22), OnColor = StatusRed };
        _vIsGenerated        = new ModernToggle { Size = new Size(40, 22), OnColor = StatusAmber };
        _vIsDraftProspect    = new ModernToggle { Size = new Size(40, 22), OnColor = StatusAmber };
        _vWasDrafted         = new ModernToggle { Size = new Size(40, 22), OnColor = StatusGreen };
        _vIsGLeagueSendDown  = new ModernToggle { Size = new Size(40, 22), OnColor = StatusAmber };
        _vIsGLeague          = new ModernToggle { Size = new Size(40, 22), OnColor = StatusAmber };
        _vRecentDraftSigning = new ModernToggle { Size = new Size(40, 22), OnColor = StatusGreen };
        _vProtectedExpansion = new ModernToggle { Size = new Size(40, 22), OnColor = StatusGreen };
        _vBecomeCoach        = new ModernToggle { Size = new Size(40, 22), OnColor = StatusGreen };
        _vMustRetire         = new ModernToggle { Size = new Size(40, 22), OnColor = StatusRed };

        _vBoomPct = MakeDarkNumeric(0, 100, 62);
        _vBustPct = MakeDarkNumeric(0, 100, 62);
        var boomBustWrap = new Panel { Size = new Size(225, 28), BackColor = BgInset };
        var lblBoom = new Label { Text = "Boom%", ForeColor = StatusGreen, Font = new Font("Segoe UI", 7.8f, FontStyle.Bold), AutoSize = true, Location = new Point(0, 5) };
        _vBoomPct.Location = new Point(44, 1);
        var lblBust = new Label { Text = "Bust%", ForeColor = StatusRed, Font = new Font("Segoe UI", 7.8f, FontStyle.Bold), AutoSize = true, Location = new Point(114, 5) };
        _vBustPct.Location = new Point(152, 1);
        boomBustWrap.Controls.AddRange(new Control[] { lblBoom, _vBoomPct, lblBust, _vBustPct });

        _vMinPot = MakeDarkNumeric(25, 99, 62);
        _vMaxPot = MakeDarkNumeric(25, 99, 62);
        var potRangeWrap = new Panel { Size = new Size(225, 28), BackColor = BgInset };
        var lblMinP = new Label { Text = "Min", ForeColor = TextMuted, Font = new Font("Segoe UI", 7.8f, FontStyle.Bold), AutoSize = true, Location = new Point(0, 5) };
        _vMinPot.Location = new Point(30, 1);
        var lblMaxP = new Label { Text = "Max", ForeColor = TextMuted, Font = new Font("Segoe UI", 7.8f, FontStyle.Bold), AutoSize = true, Location = new Point(102, 5) };
        _vMaxPot.Location = new Point(134, 1);
        potRangeWrap.Controls.AddRange(new Control[] { lblMinP, _vMinPot, lblMaxP, _vMaxPot });

        int r = 0;
        AddSectionHeader(grid, r++, "IDENTITY & NAMES");
        AddGridField(grid, r, 0, "First Name", _vFirst);
        AddGridField(grid, r++, 1, "Last Name", _vLast);
        AddGridField(grid, r, 0, "NickName", _vNick);
        AddGridField(grid, r++, 1, "Jersey NickName", _vJerseyNick);
        AddGridField(grid, r, 0, "Created Player NickName", _vCreatedNick);
        AddGridField(grid, r++, 1, "Name Showcase", _vNameShowcase);
        AddGridField(grid, r, 0, "Name Order", _vNameOrder);
        AddGridField(grid, r++, 1, "Personality", _vPersonality);

        AddSectionHeader(grid, r++, "POSITION, NUMBER & ORIGIN");
        AddGridField(grid, r, 0, "Position", _vPos1);
        AddGridField(grid, r++, 1, "2nd Position", _vPos2);
        AddGridField(grid, r, 0, "3rd Position", _vPos3);
        AddGridField(grid, r++, 1, "Number (Jersey #)", _vNumber);
        AddGridField(grid, r, 0, "From (College / Country ID)", _vFromId);
        AddGridField(grid, r++, 1, "Qualifies For World Team", _vWorldTeam);
        AddGridField(grid, r, 0, "Overall Rating (OVR)", _vOvr);
        AddGridField(grid, r++, 1, "Weight (lbs)", _vWeight);
        AddGridField(grid, r, 0, "Height (cm)", hWrap);
        AddGridField(grid, r++, 1, "Wingspan (cm)", wWrap);

        AddSectionHeader(grid, r++, "BIRTH, AGE & DRAFT");
        AddGridField(grid, r, 0, "Birth Year", _vBirthYear);
        AddGridField(grid, r++, 1, "Birth Month", _vBirthMonth);
        AddGridField(grid, r, 0, "Birth Day", _vBirthDay);
        AddGridField(grid, r++, 1, "Year of Age Calculation [*]", ageWrap);
        AddGridField(grid, r, 0, "Draft Year (0 = Undrafted)", _vDraftYear);
        AddGridField(grid, r++, 1, "Draft Round", _vDraftRound);
        AddGridField(grid, r, 0, "Draft Pick", _vDraftPick);
        AddGridField(grid, r++, 1, "Drafted Team", _vDraftedTeam);
        AddGridField(grid, r, 0, "Years Pro", _vYearsPro);
        AddGridField(grid, r++, 1, "Dominant Hand", _vDomHand);
        AddGridField(grid, r, 0, "Dominant Dunk Hand", _vDomDunkHand);
        AddGridField(grid, r++, 1, "Peak Start", _vPeakStart);
        AddGridField(grid, r++, 0, "Peak End", _vPeakEnd);

        AddSectionHeader(grid, r++, "MOTIVATIONS, ROLE & PLAY TYPES");
        AddGridField(grid, r, 0, "Play For Winner", _vPlayForWinner);
        AddGridField(grid, r++, 1, "Financial Security", _vFinancialSec);
        AddGridField(grid, r, 0, "Loyalty", _vLoyalty);
        AddGridField(grid, r++, 1, "Force Non-Starter", _vForceNonStarter);
        AddGridField(grid, r, 0, "Play Initiator", _vPlayInitiator);
        AddGridField(grid, r++, 1, "Play Type 1", _vPlayTypes[0]);
        AddGridField(grid, r, 0, "Play Type 2", _vPlayTypes[1]);
        AddGridField(grid, r++, 1, "Play Type 3", _vPlayTypes[2]);
        AddGridField(grid, r++, 0, "Play Type 4", _vPlayTypes[3]);

        AddSectionHeader(grid, r++, "STATUS, G-LEAGUE, BOOM/BUST & RETIREMENT");
        AddGridField(grid, r, 0, "Type", _vPlayerType);
        AddGridField(grid, r++, 1, "G-League Team Id", _vGLeagueTeam);
        AddGridField(grid, r, 0, "Boom Or Bust", boomBustWrap);
        AddGridField(grid, r++, 1, "Potential Range (Min / Max)", potRangeWrap);
        AddGridField(grid, r, 0, "Is Historic", _vIsHistoric);
        AddGridField(grid, r++, 1, "Is Active", _vIsActive);
        AddGridField(grid, r, 0, "Is Hidden", _vIsHidden);
        AddGridField(grid, r++, 1, "Is Generated", _vIsGenerated);
        AddGridField(grid, r, 0, "Is Draft Prospect", _vIsDraftProspect);
        AddGridField(grid, r++, 1, "Was Drafted", _vWasDrafted);
        AddGridField(grid, r, 0, "Is G-League Send Down", _vIsGLeagueSendDown);
        AddGridField(grid, r++, 1, "Is G-League", _vIsGLeague);
        AddGridField(grid, r, 0, "Recent Draft Signing", _vRecentDraftSigning);
        AddGridField(grid, r++, 1, "Is Protected In Team Expansion Draft", _vProtectedExpansion);
        AddGridField(grid, r, 0, "Become a Coach After Retirement", _vBecomeCoach);
        AddGridField(grid, r++, 1, "Must Retire Next Year", _vMustRetire);

        scroll.Controls.Add(grid);
        page.Controls.Add(scroll);
    }

    private void UpdateComputedAge()
    {
        int age = (int)_vAgeCalcYear.Value - (int)_vBirthYear.Value;
        _vComputedAge.Text = age is >= 14 and <= 80 ? $"Age: {age}" : "Age: -";
    }

    private void AddSectionHeader(TableLayoutPanel grid, int row, string title)
    {
        var lbl = new Label
        {
            Text = title,
            UseMnemonic = false,
            ForeColor = Color.FromArgb(148, 163, 184),
            Font = new Font("Segoe UI", 8f, FontStyle.Bold),
            Dock = DockStyle.Fill,
            Height = 26,
            Padding = new Padding(4, 10, 0, 2)
        };
        grid.Controls.Add(lbl, 0, row);
        grid.SetColumnSpan(lbl, 2);
    }

    private void AddGridField(TableLayoutPanel grid, int row, int col, string label, Control input)
    {
        var box = new Panel { Height = 52, Dock = DockStyle.Fill, BackColor = BgInset, Padding = new Padding(4, 2, 10, 2) };
        var lbl = new Label
        {
            Text = label,
            UseMnemonic = false,
            ForeColor = TextMuted,
            Font = new Font("Segoe UI", 8f, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(4, 1)
        };
        input.Location = new Point(4, 20);
        box.Controls.AddRange(new Control[] { lbl, input });
        grid.Controls.Add(box, col, row);
    }

    // =========================================================================
    // TAB 2: ATTRIBUTES (57 fields grouped directly by category, 3-col sliders)
    // =========================================================================
    private void BuildAttributesTab(Panel page)
    {
        var bar = BuildCompactActionHeader(
            "57 Attributes  •  8 Categories  (klik angka untuk ketik, geser slider untuk ubah)",
            "Set All 99",
            () => _attrGrid.SetAllValues(99));

        _attrGrid = new CategorizedSliderGrid(
            RosterSchema.Attributes,
            new[] { "Inside Scoring", "Outside Scoring", "Playmaking", "Defense", "Rebounding", "Athleticism", "Mental & Potential", "Durability" },
            minValue: 25,
            maxValue: 99)
        {
            Dock = DockStyle.Fill
        };

        page.Controls.Add(_attrGrid);
        page.Controls.Add(bar);
    }

    // =========================================================================
    // TAB 3: TENDENCIES (99 fields grouped directly by category, 3-col sliders)
    // =========================================================================
    private void BuildTendenciesTab(Panel page)
    {
        var bar = BuildCompactActionHeader(
            "99 Tendencies  •  7 Categories  (klik angka untuk ketik, geser slider untuk ubah)",
            "Reset All 0",
            () => _tendGrid.SetAllValues(0));

        _tendGrid = new CategorizedSliderGrid(
            RosterSchema.Tendencies,
            new[] { "Finishing", "Shooting", "Drive & Iso", "Dribbling", "Passing & IQ", "Post Play", "Defense" },
            minValue: 0,
            maxValue: 99)
        {
            Dock = DockStyle.Fill
        };

        page.Controls.Add(_tendGrid);
        page.Controls.Add(bar);
    }

    private static Panel BuildCompactActionHeader(string caption, string actionText, Action onAction)
    {
        var bar = new Panel { Dock = DockStyle.Top, Height = 32, BackColor = BgInset };
        var lbl = new Label
        {
            Text = caption,
            UseMnemonic = false,
            ForeColor = TextMuted,
            Font = new Font("Segoe UI", 8.1f),
            AutoSize = true,
            Location = new Point(12, 8)
        };
        var btn = new ModernButton
        {
            Text = actionText,
            Size = new Size(92, 24),
            CornerRadius = 6,
            FillColor = BgControl,
            BorderColor = BorderSubtle,
            ForeColor = TextSecondary,
            Font = new Font("Segoe UI", 8f, FontStyle.Bold),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(bar.Width - 108, 3)
        };
        btn.Click += (_, _) => onAction();
        bar.Controls.AddRange(new Control[] { lbl, btn });
        return bar;
    }

    // =========================================================================
    // TAB 4: CONTRACT (All 18 requested fields)
    // =========================================================================
    private void BuildContractTab(Panel page)
    {
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = BgInset };
        var host = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            BackColor = BgInset,
            Padding = new Padding(4, 2, 14, 12)
        };
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        _cThought = MakeDarkCombo(RosterSchema.ContractThoughtNames, 175);
        _cContractType = MakeDarkCombo(RosterSchema.ContractTypeNames, 175);
        _cOrigYears = MakeDarkNumeric(0, 7, 80);
        _cYearsLeft = MakeDarkNumeric(0, 7, 80);
        _cBirdYears = MakeDarkNumeric(0, 31, 80);
        _cOption = MakeDarkCombo(RosterSchema.ContractOptionNames, 175);
        _cNoTrade = new ModernToggle { Size = new Size(40, 22), OnColor = StatusAmber };
        _cExtLength = MakeDarkNumeric(0, 7, 80);
        _cExtOption = MakeDarkCombo(RosterSchema.ContractOptionNames, 175);
        _cExtNoTrade = new ModernToggle { Size = new Size(40, 22), OnColor = StatusAmber };
        _cEuroStash = MakeDarkNumeric(0, 7, 80);
        _cTwoWayDays = MakeDarkNumeric(0, 63, 80);

        int r = 0;
        AddSectionHeader(host, r++, "CONTRACT TERMS, OPTIONS & CLAUSES");
        AddGridField(host, r, 0, "Contract Thought", _cThought);
        AddGridField(host, r++, 1, "Contract Type", _cContractType);
        AddGridField(host, r, 0, "Original Contract Years", _cOrigYears);
        AddGridField(host, r++, 1, "Years Left On Contract", _cYearsLeft);
        AddGridField(host, r, 0, "BIRD_YEARS", _cBirdYears);
        AddGridField(host, r++, 1, "Contract Option", _cOption);
        AddGridField(host, r, 0, "No Trade", _cNoTrade);
        AddGridField(host, r++, 1, "Extension Length", _cExtLength);
        AddGridField(host, r, 0, "Extension Option", _cExtOption);
        AddGridField(host, r++, 1, "Extension No Trade", _cExtNoTrade);
        AddGridField(host, r, 0, "Euro-stash Years Left", _cEuroStash);
        AddGridField(host, r++, 1, "Two-way Days Left", _cTwoWayDays);

        // Salaries header + Clear button
        var salHdr = new Panel { Dock = DockStyle.Fill, Height = 34, BackColor = BgInset };
        _lblContractSummary = new Label
        {
            Text = "ANNUAL SALARIES — Total: $0 (0 Years)",
            ForeColor = StatusGreen,
            Font = new Font("Consolas", 9.2f, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(4, 10)
        };
        var btnClearContract = new ModernButton
        {
            Text = "Clear Salaries",
            Size = new Size(102, 24),
            CornerRadius = 6,
            FillColor = BgControl,
            BorderColor = BorderSubtle,
            Font = new Font("Segoe UI", 8f, FontStyle.Bold),
            ForeColor = TextSecondary,
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(salHdr.Width - 106, 6)
        };
        salHdr.Width = 560;
        btnClearContract.Location = new Point(salHdr.Width - 106, 6);
        btnClearContract.Click += (_, _) =>
        {
            for (int y = 0; y < RosterSchema.ContractYearCount; y++) _salInputs[y].Value = 0;
            UpdateContractSummary();
        };
        salHdr.Controls.AddRange(new Control[] { _lblContractSummary, btnClearContract });
        host.Controls.Add(salHdr, 0, r);
        host.SetColumnSpan(salHdr, 2);
        r++;

        // Year 1..6 in 2-column grid
        for (int y = 0; y < RosterSchema.ContractYearCount; y++)
        {
            int idx = y;
            var wrap = new Panel { Size = new Size(255, 28), BackColor = BgInset };
            var num = MakeDarkNumeric(0, 200_000_000, 145);
            num.Increment = 500_000;
            num.ThousandsSeparator = true;
            num.Location = new Point(0, 0);
            num.ValueChanged += (_, _) => UpdateContractSummary();
            var lblFmt = new Label
            {
                Text = "Empty",
                ForeColor = TextMuted,
                Font = new Font("Consolas", 8.6f),
                AutoSize = true,
                Location = new Point(152, 5)
            };
            wrap.Controls.AddRange(new Control[] { num, lblFmt });
            _salInputs[idx] = num;
            _salFormatted[idx] = lblFmt;

            AddGridField(host, r + (y / 2), y % 2, $"Year {y + 1} (USD)", wrap);
        }

        scroll.Controls.Add(host);
        page.Controls.Add(scroll);
    }

    // =========================================================================
    // TAB 5: BADGES (64 gameplay badges grouped directly by category)
    // =========================================================================
    private void BuildBadgesTab(Panel page)
    {
        var bar = new Panel { Dock = DockStyle.Top, Height = 32, BackColor = BgInset };
        var lbl = new Label
        {
            Text = "64 Badges  •  4 Categories  (hover ? untuk deskripsi, klik kiri/kanan: ubah level)",
            UseMnemonic = false,
            ForeColor = TextMuted,
            Font = new Font("Segoe UI", 8.1f),
            AutoSize = true,
            Location = new Point(12, 8)
        };
        var btnClear = new ModernButton
        {
            Text = "Clear All",
            Size = new Size(76, 24),
            CornerRadius = 6,
            FillColor = BgControl,
            BorderColor = BorderSubtle,
            ForeColor = TextSecondary,
            Font = new Font("Segoe UI", 8f, FontStyle.Bold),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(bar.Width - 92, 3)
        };
        btnClear.Click += (_, _) => _badgeGrid.SetAllLevels(0);

        var btnHof = new ModernButton
        {
            Text = "All HOF",
            Size = new Size(72, 24),
            CornerRadius = 6,
            FillColor = Color.FromArgb(109, 40, 217),
            HoverColor = Color.FromArgb(124, 58, 237),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 8f, FontStyle.Bold),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(bar.Width - 170, 3)
        };
        btnHof.Click += (_, _) => _badgeGrid.SetAllLevels(4);

        bar.Controls.AddRange(new Control[] { lbl, btnHof, btnClear });

        _badgeGrid = new CategorizedBadgeGrid(
            RosterSchema.Badges,
            new[] { "Finishing", "Shooting", "Playmaking", "Defense & Rebounding" })
        {
            Dock = DockStyle.Fill
        };

        page.Controls.Add(_badgeGrid);
        page.Controls.Add(bar);
    }

    // =========================================================================
    // TAB 6: STATS (History & Awards + Career/Season Highs)
    // =========================================================================
    private void BuildStatsTab(Panel page)
    {
        var topSwitchWrap = new Panel { Dock = DockStyle.Top, Height = 38, BackColor = BgInset, Padding = new Padding(0, 0, 0, 8) };
        _statsSubTabs = new SegmentedControl
        {
            Size = new Size(360, 30),
            Location = new Point(0, 0),
            Items = new[] { "Season History & Awards", "Career & Season Highs" },
            TrackColor = BgSurface,
            ActiveFill = BgControl,
            ActiveText = TextPrimary,
            InactiveText = TextMuted,
            BorderColor = BorderSubtle,
            Font = new Font("Segoe UI", 8.3f, FontStyle.Bold)
        };
        _statsSubTabs.SelectedIndexChanged += (_, _) =>
        {
            _statsHistoryPage.Visible = _statsSubTabs.SelectedIndex == 0;
            _statsHighsPage.Visible = _statsSubTabs.SelectedIndex == 1;
            if (_statsSubTabs.SelectedIndex == 0) _statsHistoryPage.BringToFront();
            else _statsHighsPage.BringToFront();
        };
        topSwitchWrap.Controls.Add(_statsSubTabs);

        var bodyHost = new Panel { Dock = DockStyle.Fill, BackColor = BgInset };
        _statsHistoryPage = new Panel { Dock = DockStyle.Fill, BackColor = BgInset };
        _statsHighsPage = new Panel { Dock = DockStyle.Fill, BackColor = BgInset, Visible = false };

        BuildStatsHistorySubPage(_statsHistoryPage);
        BuildStatsHighsSubPage(_statsHighsPage);

        bodyHost.Controls.Add(_statsHighsPage);
        bodyHost.Controls.Add(_statsHistoryPage);

        page.Controls.Add(bodyHost);
        page.Controls.Add(topSwitchWrap);
    }

    private void BuildStatsHistorySubPage(Panel page)
    {
        var topBar = new Panel { Dock = DockStyle.Top, Height = 36, BackColor = BgInset };
        var lblY = new Label { Text = "History:", ForeColor = TextMuted, Font = new Font("Segoe UI", 8.4f, FontStyle.Bold), AutoSize = true, Location = new Point(2, 8) };
        _cmbSeason = MakeDarkCombo(Array.Empty<string>(), 210);
        _cmbSeason.Location = new Point(62, 4);
        _cmbSeason.SelectedIndexChanged += (_, _) => { if (!_suppressEvents) LoadSelectedSeasonToInputs(); };

        var lblId = new Label { Text = "Stats ID:", ForeColor = TextMuted, Font = new Font("Segoe UI", 8.4f, FontStyle.Bold), AutoSize = true, Location = new Point(286, 8) };
        _stStatsId = new TextBox
        {
            Location = new Point(346, 4),
            Width = 68,
            ReadOnly = true,
            BackColor = BgSurface,
            ForeColor = TextMuted,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Consolas", 9f, FontStyle.Bold),
            TextAlign = HorizontalAlignment.Center
        };

        var lblGp = new Label { Text = "GP:", ForeColor = TextMuted, Font = new Font("Segoe UI", 8.4f, FontStyle.Bold), AutoSize = true, Location = new Point(426, 8) };
        _stGP = MakeDarkNumeric(0, 127, 56);
        _stGP.Location = new Point(454, 4);
        _stGP.ValueChanged += (_, _) => OnHistoryStatEdited("GP");

        var lblGs = new Label { Text = "GS:", ForeColor = TextMuted, Font = new Font("Segoe UI", 8.4f, FontStyle.Bold), AutoSize = true, Location = new Point(520, 8) };
        _stGS = MakeDarkNumeric(0, 127, 56);
        _stGS.Location = new Point(548, 4);
        _stGS.ValueChanged += (_, _) => OnHistoryStatEdited("GS");

        topBar.Controls.AddRange(new Control[] { lblY, _cmbSeason, lblId, _stStatsId, lblGp, _stGP, lblGs, _stGS });

        _lblStatsEmpty = new Label
        {
            Dock = DockStyle.Fill,
            Text = "Pemain ini belum memiliki catatan statistik musim (rookie / unassigned).",
            ForeColor = TextMuted,
            Font = new Font("Segoe UI", 9.2f),
            TextAlign = ContentAlignment.MiddleCenter,
            Visible = false
        };

        _historyBody = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = BgInset };
        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 3,
            BackColor = BgInset,
            Padding = new Padding(2, 4, 14, 12)
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34f));

        // Team row (read-only so season history team cannot be changed accidentally)
        _stTeam = new TextBox
        {
            Width = 230,
            ReadOnly = true,
            TabStop = false,
            BackColor = BgSurface,
            ForeColor = TextSecondary,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold)
        };
        var teamBox = new Panel { Height = 46, Dock = DockStyle.Fill, BackColor = BgInset };
        teamBox.Controls.Add(new Label { Text = "Team", ForeColor = TextMuted, Font = new Font("Segoe UI", 8f, FontStyle.Bold), AutoSize = true, Location = new Point(2, 0) });
        _stTeam.Location = new Point(2, 18);
        teamBox.Controls.Add(_stTeam);
        content.Controls.Add(teamBox, 0, 0);
        content.SetColumnSpan(teamBox, 2);

        _stPlusMinus = MakeDarkNumeric(-30000, 30000, 95);
        _stPlusMinus.ValueChanged += (_, _) => OnHistoryStatEdited("PM");
        AddStatCell(content, 0, 2, "+/- (Season Total)", _stPlusMinus);

        // Per-game & % inputs (Points/G and FG%/2P%/3P%/FT% are read-only & auto-calculated)
        _stPpg    = MakeAutoStatBox("0.0");
        _stOrebPg = MakeDecimalStat(0, 30,  () => OnHistoryStatEdited("OREB"));
        _stRebPg  = MakeDecimalStat(0, 50,  () => OnHistoryStatEdited("REB"));
        _stAstPg  = MakeDecimalStat(0, 40,  () => OnHistoryStatEdited("AST"));
        _stStlPg  = MakeDecimalStat(0, 20,  () => OnHistoryStatEdited("STL"));
        _stBlkPg  = MakeDecimalStat(0, 20,  () => OnHistoryStatEdited("BLK"));
        _stTovPg  = MakeDecimalStat(0, 25,  () => OnHistoryStatEdited("TOV"));
        _stMinPg  = MakeDecimalStat(0, 65,  () => OnHistoryStatEdited("MIN"));
        _stPfPg   = MakeDecimalStat(0, 10,  () => OnHistoryStatEdited("PF"));

        _stFgaPg  = MakeDecimalStat(0, 80,  () => OnHistoryStatEdited("FGA"));
        _st2paPg  = MakeDecimalStat(0, 80,  () => OnHistoryStatEdited("2PA"));
        _st3paPg  = MakeDecimalStat(0, 50,  () => OnHistoryStatEdited("3PA"));
        _stFgmPg  = MakeDecimalStat(0, 80,  () => OnHistoryStatEdited("FGM"));
        _st2pmPg  = MakeDecimalStat(0, 80,  () => OnHistoryStatEdited("2PM"));
        _st3pmPg  = MakeDecimalStat(0, 50,  () => OnHistoryStatEdited("3PM"));
        _stFgPct  = MakeAutoStatBox("0.0%");
        _st2pPct  = MakeAutoStatBox("0.0%");
        _st3pPct  = MakeAutoStatBox("0.0%");
        _stFtaPg  = MakeDecimalStat(0, 40,  () => OnHistoryStatEdited("FTA"));
        _stFtmPg  = MakeDecimalStat(0, 40,  () => OnHistoryStatEdited("FTM"));
        _stFtPct  = MakeAutoStatBox("0.0%");

        AddStatCell(content, 1, 0, "Points/G (Auto)", _stPpg);
        AddStatCell(content, 1, 1, "OREB/G",     _stOrebPg);
        AddStatCell(content, 1, 2, "Rebounds/G", _stRebPg);

        AddStatCell(content, 2, 0, "Assists/G",  _stAstPg);
        AddStatCell(content, 2, 1, "Steals/G",   _stStlPg);
        AddStatCell(content, 2, 2, "Blocks/G",   _stBlkPg);

        AddStatCell(content, 3, 0, "Turnover/G", _stTovPg);
        AddStatCell(content, 3, 1, "Minutes/G",  _stMinPg);
        AddStatCell(content, 3, 2, "Fouls/G",    _stPfPg);

        AddStatCell(content, 4, 0, "FGA/G",      _stFgaPg);
        AddStatCell(content, 4, 1, "2PA/G",      _st2paPg);
        AddStatCell(content, 4, 2, "3PA/G",      _st3paPg);

        AddStatCell(content, 5, 0, "FGM/G",      _stFgmPg);
        AddStatCell(content, 5, 1, "2PM/G",      _st2pmPg);
        AddStatCell(content, 5, 2, "3PM/G",      _st3pmPg);

        AddStatCell(content, 6, 0, "FG% (Auto)", _stFgPct);
        AddStatCell(content, 6, 1, "2P% (Auto)", _st2pPct);
        AddStatCell(content, 6, 2, "3P% (Auto)", _st3pPct);

        AddStatCell(content, 7, 0, "FTA/G",      _stFtaPg);
        AddStatCell(content, 7, 1, "FTM/G",      _stFtmPg);
        AddStatCell(content, 7, 2, "FT% (Auto)", _stFtPct);

        // === AWARDS SECTION ===
        var awHdr = new Label
        {
            Text = "SEASON AWARDS (tersimpan di record musim terpilih)",
            ForeColor = StatusAmber,
            Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
            Dock = DockStyle.Fill,
            Height = 28,
            Padding = new Padding(2, 10, 0, 2)
        };
        content.Controls.Add(awHdr, 0, 8);
        content.SetColumnSpan(awHdr, 3);

        _awAllNba    = MakeDarkCombo(RosterSchema.AllNbaRankNames, 130);
        _awAllDef    = MakeDarkCombo(RosterSchema.AllDefRookieRankNames, 130);
        _awAllRookie = MakeDarkCombo(RosterSchema.AllDefRookieRankNames, 130);
        _awAllNba.SelectedIndexChanged    += (_, _) => SyncSelectedSeasonAwards();
        _awAllDef.SelectedIndexChanged    += (_, _) => SyncSelectedSeasonAwards();
        _awAllRookie.SelectedIndexChanged += (_, _) => SyncSelectedSeasonAwards();

        _awChamp       = MakeAwardToggle();
        _awMvp         = MakeAwardToggle();
        _awFinalsMvp   = MakeAwardToggle();
        _awWestAllStar = MakeAwardToggle();
        _awEastAllStar = MakeAwardToggle();
        _awRoy         = MakeAwardToggle();
        _awSixthMan    = MakeAwardToggle();
        _awDpoy        = MakeAwardToggle();
        _awMip         = MakeAwardToggle();

        AddStatCell(content, 9,  0, "All-NBA Team",          _awAllNba);
        AddStatCell(content, 9,  1, "All-Defensive Team",    _awAllDef);
        AddStatCell(content, 9,  2, "All-Rookie Team",       _awAllRookie);

        AddStatCell(content, 10, 0, "Championship",          _awChamp);
        AddStatCell(content, 10, 1, "MVP",                   _awMvp);
        AddStatCell(content, 10, 2, "Finals MVP",            _awFinalsMvp);

        AddStatCell(content, 11, 0, "West All-Star (Starter)", _awWestAllStar);
        AddStatCell(content, 11, 1, "East All-Star (Reserve)", _awEastAllStar);
        AddStatCell(content, 11, 2, "Rookie Of The Year",    _awRoy);

        AddStatCell(content, 12, 0, "Sixth Man",             _awSixthMan);
        AddStatCell(content, 12, 1, "DPOY",                  _awDpoy);
        AddStatCell(content, 12, 2, "Most Improved Player",  _awMip);

        _historyBody.Controls.Add(content);

        page.Controls.Add(_historyBody);
        page.Controls.Add(_lblStatsEmpty);
        page.Controls.Add(topBar);
    }

    private void BuildStatsHighsSubPage(Panel page)
    {
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = BgInset };
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 3,
            BackColor = BgInset,
            Padding = new Padding(4, 2, 14, 12)
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26));

        grid.Controls.Add(new Label { Text = "STAT CATEGORY", ForeColor = TextMuted, Font = new Font("Segoe UI", 8f, FontStyle.Bold), Height = 24, Dock = DockStyle.Fill }, 0, 0);
        grid.Controls.Add(new Label { Text = "CAREER HIGH",   ForeColor = StatusAmber, Font = new Font("Segoe UI", 8f, FontStyle.Bold), Height = 24, Dock = DockStyle.Fill }, 1, 0);
        grid.Controls.Add(new Label { Text = "SEASON HIGH",   ForeColor = StatusGreen, Font = new Font("Segoe UI", 8f, FontStyle.Bold), Height = 24, Dock = DockStyle.Fill }, 2, 0);

        for (int i = 0; i < RosterSchema.CareerHighFields.Length; i++)
        {
            var ch = RosterSchema.CareerHighFields[i];
            var sh = RosterSchema.SeasonHighFields[i];
            var lbl = new Label
            {
                Text = ch.Label,
                ForeColor = TextPrimary,
                Font = new Font("Segoe UI", 8.8f),
                Height = 32,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            };
            var nCh = MakeDarkNumeric(0, ch.MaxValue, 86);
            var nSh = MakeDarkNumeric(0, sh.MaxValue, 86);
            nCh.Margin = new Padding(0, 3, 0, 3);
            nSh.Margin = new Padding(0, 3, 0, 3);
            int idx = i;
            nSh.ValueChanged += (_, _) =>
            {
                if (_suppressEvents) return;
                if (_shInputs[idx].Value > _chInputs[idx].Value)
                    _chInputs[idx].Value = _shInputs[idx].Value;
            };
            _chInputs[i] = nCh;
            _shInputs[i] = nSh;

            grid.Controls.Add(lbl, 0, i + 1);
            grid.Controls.Add(nCh, 1, i + 1);
            grid.Controls.Add(nSh, 2, i + 1);
        }

        scroll.Controls.Add(grid);
        page.Controls.Add(scroll);
    }

    private ModernToggle MakeAwardToggle()
    {
        var t = new ModernToggle { Size = new Size(40, 22), OnColor = StatusAmber };
        t.CheckedChanged += (_, _) => SyncSelectedSeasonAwards();
        return t;
    }

    private static TextBox MakeAutoStatBox(string initialText) => new()
    {
        Width = 84,
        ReadOnly = true,
        TabStop = false,
        BackColor = BgSurface,
        ForeColor = StatusAmber,
        BorderStyle = BorderStyle.FixedSingle,
        Font = new Font("Consolas", 9.2f, FontStyle.Bold),
        TextAlign = HorizontalAlignment.Right,
        Text = initialText
    };

    private NumericUpDown MakeDecimalStat(decimal min, decimal max, Action onChanged)
    {
        var n = MakeDarkNumeric((int)min, (int)max, 84);
        n.DecimalPlaces = 1;
        n.Increment = 0.5m;
        n.ValueChanged += (_, _) => onChanged();
        return n;
    }

    private void AddStatCell(TableLayoutPanel grid, int row, int col, string label, Control input)
    {
        var box = new Panel { Height = 48, Dock = DockStyle.Fill, BackColor = BgInset, Padding = new Padding(2, 2, 6, 2) };
        var lbl = new Label
        {
            Text = label,
            UseMnemonic = false,
            ForeColor = TextMuted,
            Font = new Font("Segoe UI", 7.9f, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(2, 0)
        };
        input.Location = new Point(2, 18);
        box.Controls.AddRange(new Control[] { lbl, input });
        grid.Controls.Add(box, col, row);
    }

    // =========================================================================
    // ROSTER SOURCE DISCOVERY (LIVE MEMORY / CREATED PLAYERS / SAVED ROSTERS)
    // =========================================================================
    private void PopulateSources(bool preserveSelection)
    {
        string prevPath = preserveSelection ? _roster.ActiveSource.FilePath : string.Empty;
        SaveSourceKind prevKind = preserveSelection ? _roster.ActiveSource.Kind : SaveSourceKind.LiveMemory;

        var sources = SaveFileDiscovery.DiscoverSources(includeCreatedAndDraft: true);
        _suppressEvents = true;
        _cmbSource.BeginUpdate();
        _cmbSource.Items.Clear();
        int matchIdx = 0;
        for (int i = 0; i < sources.Count; i++)
        {
            _cmbSource.Items.Add(sources[i]);
            if (preserveSelection && sources[i].Kind == prevKind &&
                string.Equals(sources[i].FilePath, prevPath, StringComparison.OrdinalIgnoreCase))
                matchIdx = i;
        }
        // Keep custom-browsed file if it wasn't in auto-discovered list
        if (preserveSelection && prevKind != SaveSourceKind.LiveMemory && matchIdx == 0 && File.Exists(prevPath))
        {
            _cmbSource.Items.Add(_roster.ActiveSource);
            matchIdx = _cmbSource.Items.Count - 1;
        }
        if (_cmbSource.Items.Count > 0) _cmbSource.SelectedIndex = matchIdx;
        _cmbSource.EndUpdate();
        _suppressEvents = false;
    }

    private void BrowseCustomSaveFile()
    {
        string? initDir = SaveFileDiscovery.FindSaveRemoteDirectory();
        using var ofd = new OpenFileDialog
        {
            Title = "Pilih File Roster / CreatedPlayers / DraftClass NBA 2K23",
            InitialDirectory = initDir ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Filter = "NBA 2K23 Save Files (RosterNBA*;CreatedPlayers;DraftClass*;MyLEAGUE*)|RosterNBA*;CreatedPlayers;DraftClass*;MyLEAGUE*|All Files (*.*)|*.*"
        };
        if (ofd.ShowDialog(FindForm()) != DialogResult.OK) return;

        string fn = Path.GetFileName(ofd.FileName);
        var kind = fn.StartsWith("CreatedPlayers", StringComparison.OrdinalIgnoreCase) ? SaveSourceKind.CreatedPlayers
                 : fn.StartsWith("DraftClass", StringComparison.OrdinalIgnoreCase) ? SaveSourceKind.DraftClass
                 : SaveSourceKind.Roster;
        var src = new SaveSourceInfo(kind, $"File: {fn}", ofd.FileName);
        _roster.SetSource(src);
        _suppressEvents = true;
        _cmbSource.Items.Add(src);
        _cmbSource.SelectedIndex = _cmbSource.Items.Count - 1;
        _suppressEvents = false;
        RefreshRosterData(silentIfNotRunning: false);
    }

    // =========================================================================
    // ROSTER LOAD / FILTER / SELECT
    // =========================================================================
    public void RefreshRosterData(bool silentIfNotRunning)
    {
        _hasLoadedOnce = true;
        _portraits.EnsureIndexedAsync(SchedulePortraitRepaint);
        var (ok, msg) = _roster.RefreshRoster(out var players, out var teams);
        if (!ok)
        {
            if (!silentIfNotRunning) _onStatusLog($"[Roster] {msg}", StatusAmber);
            _lblEmptyMsg.Text = $"NBA 2K23 Roster Editor\n\n{msg}\n\nPilih 'Created Players' atau file Roster di dropdown kiri atas\nuntuk langsung edit tanpa perlu masuk MyLeague!";
            return;
        }

        _allPlayers = players;
        _teams = teams;

        string? prevLabel = (_cmbFilter.SelectedItem as FilterEntry)?.Label;
        _suppressEvents = true;
        _cmbFilter.BeginUpdate();
        _cmbFilter.Items.Clear();
        _cmbFilter.Items.Add(new FilterEntry("All Players", -1, null));
        _cmbFilter.Items.Add(new FilterEntry("Draft Class", -1, RosterPlayerGroup.DraftClass));
        _cmbFilter.Items.Add(new FilterEntry("Unassigned Players", -1, RosterPlayerGroup.Unassigned));
        _cmbFilter.Items.Add(new FilterEntry("Free Agency", -1, RosterPlayerGroup.FreeAgency));
        foreach (var t in _teams)
            _cmbFilter.Items.Add(new FilterEntry(t.DisplayLabel, t.Index, RosterPlayerGroup.Team));

        int restoreIdx = 0;
        if (!string.IsNullOrEmpty(prevLabel))
        {
            for (int i = 0; i < _cmbFilter.Items.Count; i++)
                if (((FilterEntry)_cmbFilter.Items[i]!).Label == prevLabel) { restoreIdx = i; break; }
        }
        _cmbFilter.SelectedIndex = restoreIdx;
        _cmbFilter.EndUpdate();

        // Populate team dropdown for Drafted Team
        PopulateTeamDropdown(_vDraftedTeam, includeNone: true);

        _suppressEvents = false;
        ApplyFilterAndSort();
        _onStatusLog($"[Roster] {msg}", StatusGreen);
    }

    private void PopulateTeamDropdown(ComboBox cmb, bool includeNone)
    {
        cmb.BeginUpdate();
        cmb.Items.Clear();
        if (includeNone) cmb.Items.Add(new TeamIdOption(65535, "None / Undrafted"));
        var seenIds = new HashSet<int>();
        foreach (var t in _teams)
        {
            if (seenIds.Add(t.TeamId))
                cmb.Items.Add(new TeamIdOption(t.TeamId, t.DisplayLabel));
        }
        if (cmb.Items.Count > 0) cmb.SelectedIndex = 0;
        cmb.EndUpdate();
    }

    private static void SelectTeamOption(ComboBox cmb, int teamId)
    {
        for (int i = 0; i < cmb.Items.Count; i++)
        {
            if (cmb.Items[i] is TeamIdOption opt && opt.TeamId == teamId)
            {
                cmb.SelectedIndex = i;
                return;
            }
        }
        // Add custom/historic team ID cleanly so we never lose its value
        int added = cmb.Items.Add(new TeamIdOption(teamId, $"Team ID {teamId}"));
        cmb.SelectedIndex = added;
    }

    private static int GetSelectedTeamId(ComboBox cmb, int fallback) =>
        cmb.SelectedItem is TeamIdOption opt ? opt.TeamId : fallback;

    private void ApplyFilterAndSort()
    {
        string q = _txtSearch.Text.Trim();
        var filter = _cmbFilter.SelectedItem as FilterEntry;

        IEnumerable<RosterPlayerSummary> seq = _allPlayers;
        if (_chkLeagueOnly.Checked)
            seq = seq.Where(p => p.Group == RosterPlayerGroup.Team);
        if (filter != null)
        {
            if (filter.TeamIndex >= 0) seq = seq.Where(p => p.TeamIndex == filter.TeamIndex);
            else if (filter.GroupFilter.HasValue) seq = seq.Where(p => p.Group == filter.GroupFilter.Value);
        }
        if (!string.IsNullOrEmpty(q))
        {
            seq = seq.Where(p =>
                p.FullName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                p.Nickname.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                p.TeamName.Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        seq = _sortMode switch
        {
            0 => seq.OrderByDescending(p => p.Ovr).ThenBy(p => p.LastName, StringComparer.OrdinalIgnoreCase),
            1 => seq.OrderBy(p => p.Ovr).ThenBy(p => p.LastName, StringComparer.OrdinalIgnoreCase),
            _ => seq.OrderBy(p => p.LastName, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.FirstName, StringComparer.OrdinalIgnoreCase)
        };

        _filteredPlayers = seq.ToList();
        _lblCount.Text = $"Count: {_filteredPlayers.Count}";

        int prevAddrIdx = _currentDetail?.Summary.Index ?? -1;
        _suppressEvents = true;
        _lstPlayers.BeginUpdate();
        _lstPlayers.Items.Clear();
        int matchRow = -1;
        for (int i = 0; i < _filteredPlayers.Count; i++)
        {
            _lstPlayers.Items.Add(_filteredPlayers[i]);
            if (_filteredPlayers[i].Index == prevAddrIdx) matchRow = i;
        }
        if (matchRow >= 0) _lstPlayers.SelectedIndex = matchRow;
        _lstPlayers.EndUpdate();
        _suppressEvents = false;
    }

    private void OnDrawPlayerItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _filteredPlayers.Count) return;
        var p = _filteredPlayers[e.Index];
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        bool selected = (e.State & DrawItemState.Selected) != 0;
        using (var bgBrush = new SolidBrush(selected ? Color.FromArgb(35, 44, 62) : BgInset))
            g.FillRectangle(bgBrush, e.Bounds);

        using (var sepPen = new Pen(Color.FromArgb(24, 30, 42)))
            g.DrawLine(sepPen, e.Bounds.Left + 8, e.Bounds.Bottom - 1, e.Bounds.Right - 8, e.Bounds.Bottom - 1);

        var avRect = new Rectangle(e.Bounds.Left + 7, e.Bounds.Top + 7, 38, 38);
        DrawAvatar(g, avRect, p, selected ? Color.FromArgb(46, 58, 82) : BgSurface, Color.FromArgb(44, 54, 74));

        int textX = e.Bounds.Left + 52;
        int textW = e.Bounds.Width - 100;
        TextRenderer.DrawText(g, p.FirstName, new Font("Segoe UI", 8.2f),
            new Rectangle(textX, e.Bounds.Top + 4, textW, 15), TextMuted, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, p.LastName, new Font("Segoe UI", 9.6f, FontStyle.Bold),
            new Rectangle(textX, e.Bounds.Top + 18, textW, 18), TextPrimary, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, $"{p.PosDisplay} • {p.TeamName}", new Font("Segoe UI", 7.4f),
            new Rectangle(textX, e.Bounds.Top + 35, textW, 14), TextMuted, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        var ovrRect = new RectangleF(e.Bounds.Right - 42, e.Bounds.Top + 11, 34, 28);
        using (var ovrPath = GdiHelpers.CreateRoundedRect(ovrRect, 6f))
        using (var ovrBrush = new SolidBrush(OvrBadgeColor(p.Ovr)))
            g.FillPath(ovrBrush, ovrPath);
        TextRenderer.DrawText(g, p.Ovr.ToString(), new Font("Consolas", 10f, FontStyle.Bold),
            Rectangle.Round(ovrRect), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    private void DrawAvatar(Graphics g, Rectangle rect, RosterPlayerSummary? p, Color bgColor, Color borderColor)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;

        using var clipPath = new GraphicsPath();
        clipPath.AddEllipse(rect);
        using (var bg = new SolidBrush(bgColor))
            g.FillPath(bg, clipPath);

        Bitmap? bmp = p != null
            ? _portraits.GetCachedOrRequest(p.PhotoId, p.ActionShotId, p.GraphicId, SchedulePortraitRepaint)
            : null;

        if (bmp != null)
        {
            var prevClip = g.Clip;
            g.SetClip(clipPath, CombineMode.Intersect);
            g.DrawImage(bmp, rect);
            g.Clip = prevClip;
        }
        else if (p != null)
        {
            string initials = (p.FirstName.Length > 0 ? p.FirstName[0].ToString() : "") +
                              (p.LastName.Length > 0 ? p.LastName[0].ToString() : "");
            TextRenderer.DrawText(g, initials.ToUpperInvariant(), new Font("Segoe UI", rect.Width >= 44 ? 10.5f : 8.5f, FontStyle.Bold),
                rect, TextSecondary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        using var border = new Pen(borderColor, 1f);
        g.DrawEllipse(border, rect.X + 0.5f, rect.Y + 0.5f, rect.Width - 1f, rect.Height - 1f);
    }

    private static Color OvrBadgeColor(int ovr) => ovr switch
    {
        >= 95 => Color.FromArgb(109, 40, 217),
        >= 85 => Color.FromArgb(21, 128, 61),
        >= 75 => Color.FromArgb(29, 78, 216),
        _     => Color.FromArgb(51, 65, 85)
    };

    private void OnPlayerSelected(object? sender, EventArgs e)
    {
        if (_suppressEvents) return;
        if (_lstPlayers.SelectedIndex < 0 || _lstPlayers.SelectedIndex >= _filteredPlayers.Count) return;
        LoadPlayerToEditor(_filteredPlayers[_lstPlayers.SelectedIndex]);
    }

    private void ReloadCurrentPlayer()
    {
        if (_currentDetail == null) return;
        LoadPlayerToEditor(_currentDetail.Summary);
        _lblSaveState.Text = "Dimuat ulang dari memori.";
        _lblSaveState.ForeColor = TextMuted;
    }

    // =========================================================================
    // LOAD PLAYER INTO ALL 6 TABS
    // =========================================================================
    private void LoadPlayerToEditor(RosterPlayerSummary summary)
    {
        var detail = _roster.LoadPlayerDetail(summary);
        if (detail == null)
        {
            _onStatusLog($"[Roster] Gagal membaca detail {summary.FullName}.", StatusRed);
            return;
        }

        _currentDetail = detail;
        _emptyOverlay.Visible = false;
        _editorHost.Visible = true;
        _lblSaveState.Text = "";

        BindDetailToUi(detail);
    }

    private void BindDetailToUi(RosterPlayerDetail detail)
    {
        var summary = detail.Summary;
        _suppressEvents = true;
        byte[] raw = detail.RawBytes;

        // Header
        _headerPortrait.Invalidate();
        _lblHeaderOvr.Text = summary.Ovr.ToString();
        _lblHeaderOvr.BackColor = OvrBadgeColor(summary.Ovr);
        _lblHeaderName.Text = summary.FullName;
        float wLbs = BinaryPrimitives.ReadSingleLittleEndian(raw.AsSpan(RosterSchema.OffWeightLbs, 4));
        _lblHeaderMeta.Text = $"#{summary.Jersey} • {summary.PosDisplay} • {summary.TeamName} • {RosterSchema.FormatHeight(detail.HeightCm)} • {wLbs:F0} lbs";

        // 1) VITALS
        _vFirst.Text = RosterSchema.ReadUtf16(raw.AsSpan(RosterSchema.OffFirstName, 40));
        _vLast.Text = RosterSchema.ReadUtf16(raw.AsSpan(RosterSchema.OffLastName, 40));
        int emo = RosterSchema.DecodeAttribute(raw[RosterSchema.OffEmotionAttr]);
        _vPersonality.SelectedIndex = emo < 38 ? 0 : (emo < 63 ? 1 : (emo < 88 ? 2 : 3));
        _vOvr.Value = Math.Clamp(summary.Ovr, 25, 99);

        _vPos1.SelectedIndex = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldPos1), 0, 4);
        _vPos2.SelectedIndex = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldPos2), 0, 5);
        _vPos3.SelectedIndex = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldPos3), 0, 5);
        _vNumber.Value = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldJerseyNumber), 0, 99);
        _vFromId.Value = BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(RosterSchema.OffCollegeId, 2));
        _vWorldTeam.SetCheckedSilent(RosterSchema.ReadBitField(raw, RosterSchema.FldQualifiesWorld) != 0);

        _vNick.Text = RosterSchema.ReadUtf16(raw.AsSpan(RosterSchema.OffNickname, 32));
        _vJerseyNick.Text = RosterSchema.ReadUtf16(raw.AsSpan(RosterSchema.OffJerseyNickname, 32));
        _vCreatedNick.SelectedIndex = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldCreatedNickname), 0, RosterSchema.CreatedNicknameNames.Length - 1);
        _vNameShowcase.SelectedIndex = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldNameShowcase), 0, 3);
        _vNameOrder.SelectedIndex = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldNameOrder), 0, 1);

        _vBirthYear.Value = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldBirthYear), 1930, 2030);
        _vBirthMonth.Value = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldBirthMonth), 1, 12);
        _vBirthDay.Value = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldBirthDay), 1, 31);
        int rosterYr = RosterSchema.ReadBitField(raw, RosterSchema.FldRosterYear);
        int defaultCalcYr = detail.Seasons.Count > 0 && detail.Seasons[0].Year >= 2000 ? detail.Seasons[0].Year : 2023;
        _vAgeCalcYear.Value = Math.Clamp(rosterYr >= 1950 ? rosterYr : defaultCalcYr, 1950, 2047);
        UpdateComputedAge();

        int dyRaw = RosterSchema.ReadBitField(raw, RosterSchema.FldDraftYearRaw);
        _vDraftYear.Value = dyRaw > 0 ? Math.Clamp(1900 + dyRaw, 1947, 2100) : 0;
        _vDraftRound.Value = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldDraftRound), 0, 15);
        _vDraftPick.Value = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldDraftPick), 0, 63);
        ushort draftTeamId = BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(RosterSchema.OffDraftedTeamId, 2));
        SelectTeamOption(_vDraftedTeam, draftTeamId);
        _vYearsPro.Value = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldYearsPro), 0, 31);

        _vDomHand.SelectedIndex = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldDomHand), 0, 1);
        _vDomDunkHand.SelectedIndex = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldDomDunkHand), 0, 2);
        _vPeakStart.Value = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldPeakStart), 18, 50);
        _vPeakEnd.Value = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldPeakEnd), 18, 55);

        _vPlayForWinner.Value = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldPlayForWinner), 0, 100);
        _vFinancialSec.Value = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldFinancialSec), 0, 100);
        _vLoyalty.Value = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldLoyalty), 0, 100);
        _vForceNonStarter.SelectedIndex = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldForceNonStarter), 0, 2);
        _vPlayInitiator.SetCheckedSilent(RosterSchema.ReadBitField(raw, RosterSchema.FldPlayInitiator) != 0);
        _vPlayTypes[0].SelectedIndex = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldPlayType1), 0, RosterSchema.PlayTypeNames.Length - 1);
        _vPlayTypes[1].SelectedIndex = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldPlayType2), 0, RosterSchema.PlayTypeNames.Length - 1);
        _vPlayTypes[2].SelectedIndex = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldPlayType3), 0, RosterSchema.PlayTypeNames.Length - 1);
        _vPlayTypes[3].SelectedIndex = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldPlayType4), 0, RosterSchema.PlayTypeNames.Length - 1);

        _vWeight.Value = Math.Clamp((decimal)Math.Round(wLbs), 120, 400);
        _vHeightCm.Value = Math.Clamp((decimal)Math.Round(detail.HeightCm > 120 ? detail.HeightCm : 198.0, 1), 140, 250);
        _vHeightFmt.Text = RosterSchema.FormatHeight((double)_vHeightCm.Value);
        _vWingspanCm.Value = Math.Clamp((decimal)Math.Round(detail.WingspanCm > 120 ? detail.WingspanCm : 208.0, 1), 140, 270);
        _vWingspanFmt.Text = RosterSchema.FormatHeight((double)_vWingspanCm.Value);

        _vPlayerType.SelectedIndex = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldPlayerType), 0, RosterSchema.PlayerTypeNames.Length - 1);
        _vGLeagueTeam.SelectedIndex = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldGLeagueTeam), 0, RosterSchema.GLeagueTeamNames.Length - 1);
        _vIsHistoric.SetCheckedSilent(RosterSchema.ReadBitField(raw, RosterSchema.FldIsHistoric) != 0);
        _vIsActive.SetCheckedSilent(RosterSchema.ReadBitField(raw, RosterSchema.FldIsActive) != 0);
        _vIsHidden.SetCheckedSilent(RosterSchema.ReadBitField(raw, RosterSchema.FldIsHidden) != 0);
        _vIsGenerated.SetCheckedSilent(RosterSchema.ReadBitField(raw, RosterSchema.FldIsGenerated) != 0);
        _vIsDraftProspect.SetCheckedSilent(RosterSchema.ReadBitField(raw, RosterSchema.FldIsDraftProspect) != 0);
        _vWasDrafted.SetCheckedSilent(RosterSchema.ReadBitField(raw, RosterSchema.FldWasDrafted) != 0);
        _vIsGLeagueSendDown.SetCheckedSilent(RosterSchema.ReadBitField(raw, RosterSchema.FldIsGLeagueSendDown) != 0);
        _vIsGLeague.SetCheckedSilent(RosterSchema.ReadBitField(raw, RosterSchema.FldIsGLeague) != 0);
        _vRecentDraftSigning.SetCheckedSilent(RosterSchema.ReadBitField(raw, RosterSchema.FldRecentDraftSigning) != 0);
        _vProtectedExpansion.SetCheckedSilent(RosterSchema.ReadBitField(raw, RosterSchema.FldProtectedInDraft) != 0);
        _vBecomeCoach.SetCheckedSilent(RosterSchema.ReadBitField(raw, RosterSchema.FldBecomeCoach) != 0);
        _vMustRetire.SetCheckedSilent(RosterSchema.ReadBitField(raw, RosterSchema.FldMustRetireNextYear) != 0);
        _vBoomPct.Value = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldBoomPercent), 0, 100);
        _vBustPct.Value = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldBustPercent), 0, 100);
        _vMinPot.Value  = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldMinPotential), 25, 99);
        _vMaxPot.Value  = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldMaxPotential), 25, 99);

        // 2) ATTRIBUTES
        var attrVals = new int[RosterSchema.Attributes.Length];
        for (int i = 0; i < RosterSchema.Attributes.Length; i++)
            attrVals[i] = RosterSchema.DecodeAttribute(raw[RosterSchema.OffAttributes + i]);
        _attrGrid.SetValues(attrVals);

        // 3) TENDENCIES
        var tendVals = new int[RosterSchema.Tendencies.Length];
        for (int i = 0; i < RosterSchema.Tendencies.Length; i++)
            tendVals[i] = Math.Clamp((int)raw[RosterSchema.OffTendencies + i], 0, 99);
        _tendGrid.SetValues(tendVals);

        // 4) CONTRACT
        _cThought.SelectedIndex      = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldContractThought), 0, 4);
        _cOrigYears.Value            = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldOrigContractYrs), 0, 7);
        _cYearsLeft.Value            = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldYearsLeft), 0, 7);
        _cBirdYears.Value            = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldBirdYears), 0, 31);
        _cOption.SelectedIndex       = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldContractOption), 0, 3);
        _cNoTrade.SetCheckedSilent(RosterSchema.ReadBitField(raw, RosterSchema.FldNoTrade) != 0);
        _cExtLength.Value            = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldExtLength), 0, 7);
        _cExtOption.SelectedIndex    = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldExtOption), 0, 3);
        _cExtNoTrade.SetCheckedSilent(RosterSchema.ReadBitField(raw, RosterSchema.FldExtNoTrade) != 0);
        _cContractType.SelectedIndex = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldContractType), 0, 2);
        _cEuroStash.Value            = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldEuroStashYears), 0, 7);
        _cTwoWayDays.Value           = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldTwoWayDaysLeft), 0, 63);
        for (int y = 0; y < RosterSchema.ContractYearCount; y++)
            _salInputs[y].Value = Math.Clamp(RosterSchema.ReadContractWage(raw, y), 0, 200_000_000);
        UpdateContractSummary();

        // 5) BADGES
        var badgeLevels = new int[RosterSchema.Badges.Length];
        for (int i = 0; i < RosterSchema.Badges.Length; i++)
            badgeLevels[i] = RosterSchema.GetBadgeLevel(raw, i);
        _badgeGrid.SetLevels(badgeLevels);

        // 6A) CAREER & SEASON HIGHS
        for (int i = 0; i < RosterSchema.CareerHighFields.Length; i++)
        {
            _chInputs[i].Value = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.CareerHighFields[i]), 0, RosterSchema.CareerHighFields[i].MaxValue);
            _shInputs[i].Value = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.SeasonHighFields[i]), 0, RosterSchema.SeasonHighFields[i].MaxValue);
        }

        // 6B) SEASON HISTORY & AWARDS
        _cmbSeason.Items.Clear();
        if (detail.Seasons.Count == 0)
        {
            _historyBody.Visible = false;
            _lblStatsEmpty.Visible = true;
            _stStatsId.Text = "-";
            _stGP.Value = 0;
            _stGS.Value = 0;
        }
        else
        {
            _lblStatsEmpty.Visible = false;
            _historyBody.Visible = true;
            foreach (var s in detail.Seasons)
                _cmbSeason.Items.Add(s.HistoryLabel);
            _cmbSeason.SelectedIndex = 0;
            LoadSelectedSeasonToInputs();
        }

        // 7) HOT ZONES (14) & SIGNATURE MOVES (42)
        for (int i = 0; i < RosterSchema.HotZones.Length; i++)
        {
            int heat = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.HotZones[i].Field), 0, 2);
            _hzCombos[i].SelectedIndex = heat;
            _hzCombos[i].ForeColor = heat switch
            {
                0 => Color.FromArgb(96, 165, 250),
                2 => Color.FromArgb(248, 113, 113),
                _ => TextPrimary
            };
        }
        for (int i = 0; i < RosterSchema.Signatures.Length; i++)
        {
            var fld = RosterSchema.Signatures[i].Field;
            int val = Math.Clamp(RosterSchema.ReadBitField(raw, fld), 0, fld.MaxValue);
            if (_sigControls[i] is ComboBox cb) cb.SelectedIndex = Math.Clamp(val, 0, cb.Items.Count - 1);
            else if (_sigControls[i] is NumericUpDown nud) nud.Value = Math.Clamp(val, (int)nud.Minimum, (int)nud.Maximum);
        }

        _suppressEvents = false;
    }

    private SeasonStatRecord? ActiveSeasonRecord =>
        _currentDetail != null && _cmbSeason.SelectedIndex >= 0 && _cmbSeason.SelectedIndex < _currentDetail.Seasons.Count
            ? _currentDetail.Seasons[_cmbSeason.SelectedIndex]
            : null;

    private void LoadSelectedSeasonToInputs()
    {
        var rec = ActiveSeasonRecord;
        if (rec == null) return;

        bool prev = _suppressEvents;
        _suppressEvents = true;

        _stStatsId.Text = rec.TableIndex.ToString();
        var matchTeam = _teams.FirstOrDefault(t => t.TeamId == rec.TeamId);
        _stTeam.Text = matchTeam != null ? matchTeam.DisplayLabel : $"Team ID {rec.TeamId}";

        int gp = rec.GetField(RosterSchema.StatGP);
        int gs = rec.GetField(RosterSchema.StatGS);
        _stGP.Value = Math.Clamp(gp, 0, 127);
        _stGS.Value = Math.Clamp(gs, 0, 127);

        RefreshPerGameInputsFromRecord(rec);

        // Awards
        _awChamp.SetCheckedSilent(rec.GetField(RosterSchema.AwardChampion) != 0);
        _awFinalsMvp.SetCheckedSilent(rec.GetField(RosterSchema.AwardFinalsMvp) != 0);
        _awMvp.SetCheckedSilent(rec.GetField(RosterSchema.AwardMvp) != 0);
        _awAllNba.SelectedIndex = Math.Clamp(rec.GetField(RosterSchema.AwardAllNba), 0, 3);
        _awAllDef.SelectedIndex = Math.Clamp(rec.GetField(RosterSchema.AwardAllDef), 0, 2);
        _awWestAllStar.SetCheckedSilent(rec.GetField(RosterSchema.AwardAllStarS) != 0);
        _awEastAllStar.SetCheckedSilent(rec.GetField(RosterSchema.AwardAllStarR) != 0);
        _awAllRookie.SelectedIndex = Math.Clamp(rec.GetField(RosterSchema.AwardAllRookie), 0, 2);
        _awRoy.SetCheckedSilent(rec.GetField(RosterSchema.AwardRoy) != 0);
        _awSixthMan.SetCheckedSilent(rec.GetField(RosterSchema.AwardSixthMan) != 0);
        _awDpoy.SetCheckedSilent(rec.GetField(RosterSchema.AwardDpoy) != 0);
        _awMip.SetCheckedSilent(rec.GetField(RosterSchema.AwardMip) != 0);

        _suppressEvents = prev;
    }

    private void RefreshPerGameInputsFromRecord(SeasonStatRecord rec)
    {
        double gp = Math.Max(1, rec.GetField(RosterSchema.StatGP));
        int pts = rec.GetField(RosterSchema.StatPTS);
        int orb = rec.GetField(RosterSchema.StatORB);
        int drb = rec.GetField(RosterSchema.StatDRB);
        int ast = rec.GetField(RosterSchema.StatAST);
        int stl = rec.GetField(RosterSchema.StatSTL);
        int blk = rec.GetField(RosterSchema.StatBLK);
        int tov = rec.GetField(RosterSchema.StatTOV);
        int min = rec.GetField(RosterSchema.StatMIN);
        int pf  = rec.GetField(RosterSchema.StatPF);
        int fga = rec.GetField(RosterSchema.StatFGA);
        int fgm = rec.GetField(RosterSchema.StatFGM);
        int tpa = rec.GetField(RosterSchema.Stat3PA);
        int tpm = rec.GetField(RosterSchema.Stat3PM);
        int fta = rec.GetField(RosterSchema.StatFTA);
        int ftm = rec.GetField(RosterSchema.StatFTM);
        int pm  = rec.GetField(RosterSchema.StatPlusMinus);

        int twoPa = Math.Max(0, fga - tpa);
        int twoPm = Math.Max(0, fgm - tpm);

        _stPpg.Text = (pts / gp).ToString("0.0");
        SetDec(_stOrebPg, orb / gp);
        SetDec(_stRebPg, (orb + drb) / gp);
        SetDec(_stAstPg, ast / gp);
        SetDec(_stStlPg, stl / gp);
        SetDec(_stBlkPg, blk / gp);
        SetDec(_stTovPg, tov / gp);
        SetDec(_stMinPg, min / gp);
        SetDec(_stPfPg, pf / gp);

        SetDec(_stFgaPg, fga / gp);
        SetDec(_st2paPg, twoPa / gp);
        SetDec(_st3paPg, tpa / gp);
        SetDec(_stFgmPg, fgm / gp);
        SetDec(_st2pmPg, twoPm / gp);
        SetDec(_st3pmPg, tpm / gp);
        _stFgPct.Text = FormatPct(fgm, fga);
        _st2pPct.Text = FormatPct(twoPm, twoPa);
        _st3pPct.Text = FormatPct(tpm, tpa);

        SetDec(_stFtaPg, fta / gp);
        SetDec(_stFtmPg, ftm / gp);
        _stFtPct.Text = FormatPct(ftm, fta);
        _stPlusMinus.Value = Math.Clamp(pm, -30000, 30000);
    }

    private static string FormatPct(int made, int att) =>
        Math.Clamp(att > 0 ? made * 100.0 / att : 0.0, 0.0, 100.0).ToString("0.0") + "%";

    private static void SetDec(NumericUpDown n, double val)
    {
        decimal d = (decimal)Math.Round(val, 1);
        n.Value = Math.Clamp(d, n.Minimum, n.Maximum);
    }

    private void OnHistoryStatEdited(string changedKey)
    {
        if (_suppressEvents) return;
        var rec = ActiveSeasonRecord;
        if (rec == null) return;

        bool prev = _suppressEvents;
        _suppressEvents = true;

        int gp = Math.Max(1, (int)_stGP.Value);
        int ToTotal(NumericUpDown n) => (int)Math.Round((double)n.Value * gp);

        switch (changedKey)
        {
            case "GP":    rec.SetField(RosterSchema.StatGP, (int)_stGP.Value); break;
            case "GS":    rec.SetField(RosterSchema.StatGS, (int)_stGS.Value); break;
            case "PM":    rec.SetField(RosterSchema.StatPlusMinus, (int)_stPlusMinus.Value); break;
            case "OREB":  rec.SetField(RosterSchema.StatORB, ToTotal(_stOrebPg)); break;
            case "REB":
            {
                int totReb = ToTotal(_stRebPg);
                int orb = rec.GetField(RosterSchema.StatORB);
                if (totReb < orb) { rec.SetField(RosterSchema.StatORB, totReb); rec.SetField(RosterSchema.StatDRB, 0); }
                else rec.SetField(RosterSchema.StatDRB, totReb - orb);
                break;
            }
            case "AST":   rec.SetField(RosterSchema.StatAST, ToTotal(_stAstPg)); break;
            case "STL":   rec.SetField(RosterSchema.StatSTL, ToTotal(_stStlPg)); break;
            case "BLK":   rec.SetField(RosterSchema.StatBLK, ToTotal(_stBlkPg)); break;
            case "TOV":   rec.SetField(RosterSchema.StatTOV, ToTotal(_stTovPg)); break;
            case "MIN":   rec.SetField(RosterSchema.StatMIN, ToTotal(_stMinPg)); break;
            case "PF":    rec.SetField(RosterSchema.StatPF,  ToTotal(_stPfPg)); break;
            case "FGA":
            {
                int newFga = ToTotal(_stFgaPg);
                int tpa = Math.Min(rec.GetField(RosterSchema.Stat3PA), newFga);
                int twoPa = newFga - tpa;
                int tpm = Math.Min(rec.GetField(RosterSchema.Stat3PM), tpa);
                int twoPm = Math.Min(Math.Max(0, rec.GetField(RosterSchema.StatFGM) - rec.GetField(RosterSchema.Stat3PM)), twoPa);
                rec.SetField(RosterSchema.StatFGA, newFga);
                rec.SetField(RosterSchema.Stat3PA, tpa);
                rec.SetField(RosterSchema.Stat3PM, tpm);
                rec.SetField(RosterSchema.StatFGM, twoPm + tpm);
                RecalculateSeasonPoints(rec);
                break;
            }
            case "3PA":
            {
                int oldTpa = rec.GetField(RosterSchema.Stat3PA);
                int oldFga = rec.GetField(RosterSchema.StatFGA);
                int twoPa = Math.Max(0, oldFga - oldTpa);
                int newTpa = ToTotal(_st3paPg);
                int oldTpm = rec.GetField(RosterSchema.Stat3PM);
                int twoPm = Math.Max(0, rec.GetField(RosterSchema.StatFGM) - oldTpm);
                int newTpm = Math.Min(oldTpm, newTpa);
                rec.SetField(RosterSchema.Stat3PA, newTpa);
                rec.SetField(RosterSchema.StatFGA, twoPa + newTpa);
                if (newTpm != oldTpm)
                {
                    rec.SetField(RosterSchema.Stat3PM, newTpm);
                    rec.SetField(RosterSchema.StatFGM, twoPm + newTpm);
                    RecalculateSeasonPoints(rec);
                }
                break;
            }
            case "2PA":
            {
                int newTwoPa = ToTotal(_st2paPg);
                int tpa = rec.GetField(RosterSchema.Stat3PA);
                int tpm = rec.GetField(RosterSchema.Stat3PM);
                int oldTwoPm = Math.Max(0, rec.GetField(RosterSchema.StatFGM) - tpm);
                int newTwoPm = Math.Min(oldTwoPm, newTwoPa);
                rec.SetField(RosterSchema.StatFGA, newTwoPa + tpa);
                if (newTwoPm != oldTwoPm)
                {
                    rec.SetField(RosterSchema.StatFGM, newTwoPm + tpm);
                    RecalculateSeasonPoints(rec);
                }
                break;
            }
            case "FGM":
            {
                int newFgm = ToTotal(_stFgmPg);
                int tpm = Math.Min(rec.GetField(RosterSchema.Stat3PM), newFgm);
                int twoPm = newFgm - tpm;
                int tpa = Math.Max(rec.GetField(RosterSchema.Stat3PA), tpm);
                int twoPa = Math.Max(Math.Max(0, rec.GetField(RosterSchema.StatFGA) - rec.GetField(RosterSchema.Stat3PA)), twoPm);
                rec.SetField(RosterSchema.StatFGM, newFgm);
                rec.SetField(RosterSchema.Stat3PM, tpm);
                rec.SetField(RosterSchema.Stat3PA, tpa);
                rec.SetField(RosterSchema.StatFGA, twoPa + tpa);
                RecalculateSeasonPoints(rec);
                break;
            }
            case "3PM":
            {
                int oldTpm = rec.GetField(RosterSchema.Stat3PM);
                int oldFgm = rec.GetField(RosterSchema.StatFGM);
                int twoPm = Math.Max(0, oldFgm - oldTpm);
                int oldTpa = rec.GetField(RosterSchema.Stat3PA);
                int twoPa = Math.Max(Math.Max(0, rec.GetField(RosterSchema.StatFGA) - oldTpa), twoPm);
                int newTpm = ToTotal(_st3pmPg);
                int newTpa = Math.Max(oldTpa, newTpm);
                rec.SetField(RosterSchema.Stat3PM, newTpm);
                rec.SetField(RosterSchema.StatFGM, twoPm + newTpm);
                rec.SetField(RosterSchema.Stat3PA, newTpa);
                rec.SetField(RosterSchema.StatFGA, twoPa + newTpa);
                RecalculateSeasonPoints(rec);
                break;
            }
            case "2PM":
            {
                int twoPm = ToTotal(_st2pmPg);
                int tpm = rec.GetField(RosterSchema.Stat3PM);
                int oldTpa = rec.GetField(RosterSchema.Stat3PA);
                int tpa = Math.Max(oldTpa, tpm);
                int twoPa = Math.Max(Math.Max(0, rec.GetField(RosterSchema.StatFGA) - oldTpa), twoPm);
                rec.SetField(RosterSchema.StatFGM, twoPm + tpm);
                rec.SetField(RosterSchema.Stat3PA, tpa);
                rec.SetField(RosterSchema.StatFGA, twoPa + tpa);
                RecalculateSeasonPoints(rec);
                break;
            }
            case "FTA":
            {
                int newFta = ToTotal(_stFtaPg);
                rec.SetField(RosterSchema.StatFTA, newFta);
                if (rec.GetField(RosterSchema.StatFTM) > newFta)
                {
                    rec.SetField(RosterSchema.StatFTM, newFta);
                    RecalculateSeasonPoints(rec);
                }
                break;
            }
            case "FTM":
            {
                int newFtm = ToTotal(_stFtmPg);
                rec.SetField(RosterSchema.StatFTM, newFtm);
                if (rec.GetField(RosterSchema.StatFTA) < newFtm)
                    rec.SetField(RosterSchema.StatFTA, newFtm);
                RecalculateSeasonPoints(rec);
                break;
            }
        }

        // Refresh derived cells (Points/G, percentages, 2PA/2PM, Rebounds) without clobbering the actively edited numeric
        RefreshDerivedHistoryCells(rec, changedKey);
        _suppressEvents = prev;
    }

    private static void RecalculateSeasonPoints(SeasonStatRecord rec)
    {
        int fgm = rec.GetField(RosterSchema.StatFGM);
        int tpm = Math.Min(fgm, rec.GetField(RosterSchema.Stat3PM));
        int ftm = rec.GetField(RosterSchema.StatFTM);
        // PTS = 2*2PM + 3*3PM + FTM == 2*FGM + 3PM + FTM
        rec.SetField(RosterSchema.StatPTS, (2 * fgm) + tpm + ftm);
    }

    private void RefreshDerivedHistoryCells(SeasonStatRecord rec, string skipKey)
    {
        double gp = Math.Max(1, rec.GetField(RosterSchema.StatGP));
        int pts = rec.GetField(RosterSchema.StatPTS);
        int orb = rec.GetField(RosterSchema.StatORB);
        int drb = rec.GetField(RosterSchema.StatDRB);
        int fga = rec.GetField(RosterSchema.StatFGA);
        int fgm = rec.GetField(RosterSchema.StatFGM);
        int tpa = rec.GetField(RosterSchema.Stat3PA);
        int tpm = rec.GetField(RosterSchema.Stat3PM);
        int fta = rec.GetField(RosterSchema.StatFTA);
        int ftm = rec.GetField(RosterSchema.StatFTM);
        int twoPa = Math.Max(0, fga - tpa);
        int twoPm = Math.Max(0, fgm - tpm);

        if (skipKey == "GP") { RefreshPerGameInputsFromRecord(rec); return; }
        _stPpg.Text = (pts / gp).ToString("0.0");
        if (skipKey != "OREB")  SetDec(_stOrebPg, orb / gp);
        if (skipKey != "REB")   SetDec(_stRebPg, (orb + drb) / gp);
        if (skipKey != "FGA")   SetDec(_stFgaPg, fga / gp);
        if (skipKey != "2PA")   SetDec(_st2paPg, twoPa / gp);
        if (skipKey != "3PA")   SetDec(_st3paPg, tpa / gp);
        if (skipKey != "FGM")   SetDec(_stFgmPg, fgm / gp);
        if (skipKey != "2PM")   SetDec(_st2pmPg, twoPm / gp);
        if (skipKey != "3PM")   SetDec(_st3pmPg, tpm / gp);
        if (skipKey != "FTA")   SetDec(_stFtaPg, fta / gp);
        if (skipKey != "FTM")   SetDec(_stFtmPg, ftm / gp);
        _stFgPct.Text = FormatPct(fgm, fga);
        _st2pPct.Text = FormatPct(twoPm, twoPa);
        _st3pPct.Text = FormatPct(tpm, tpa);
        _stFtPct.Text = FormatPct(ftm, fta);
    }

    private void SyncSelectedSeasonAwards()
    {
        if (_suppressEvents) return;
        var rec = ActiveSeasonRecord;
        if (rec == null) return;

        rec.SetField(RosterSchema.AwardChampion,  _awChamp.Checked ? 1 : 0);
        rec.SetField(RosterSchema.AwardFinalsMvp, _awFinalsMvp.Checked ? 1 : 0);
        rec.SetField(RosterSchema.AwardMvp,       _awMvp.Checked ? 1 : 0);
        rec.SetField(RosterSchema.AwardAllNba,    Math.Max(0, _awAllNba.SelectedIndex));
        rec.SetField(RosterSchema.AwardAllDef,    Math.Max(0, _awAllDef.SelectedIndex));
        rec.SetField(RosterSchema.AwardAllStarS,  _awWestAllStar.Checked ? 1 : 0);
        rec.SetField(RosterSchema.AwardAllStarR,  _awEastAllStar.Checked ? 1 : 0);
        rec.SetField(RosterSchema.AwardAllRookie, Math.Max(0, _awAllRookie.SelectedIndex));
        rec.SetField(RosterSchema.AwardRoy,       _awRoy.Checked ? 1 : 0);
        rec.SetField(RosterSchema.AwardSixthMan,  _awSixthMan.Checked ? 1 : 0);
        rec.SetField(RosterSchema.AwardDpoy,      _awDpoy.Checked ? 1 : 0);
        rec.SetField(RosterSchema.AwardMip,       _awMip.Checked ? 1 : 0);
    }

    private void UpdateContractSummary()
    {
        long total = 0;
        int years = 0;
        for (int y = 0; y < RosterSchema.ContractYearCount; y++)
        {
            long s = (long)_salInputs[y].Value;
            _salFormatted[y].Text = s > 0 ? $"${s / 1_000_000.0:F2}M" : "Empty";
            _salFormatted[y].ForeColor = s > 0 ? StatusGreen : TextMuted;
            if (s > 0) { total += s; years++; }
        }
        _lblContractSummary.Text = $"ANNUAL SALARIES - Total: ${total:N0} ({years} {(years == 1 ? "Year" : "Years")})";
    }

    // =========================================================================
    // SAVE ALL 6 TABS BACK TO NBA 2K23 MEMORY
    // =========================================================================
    private void SaveCurrentPlayer()
    {
        if (_currentDetail == null) return;
        byte[] raw = _currentDetail.RawBytes;

        // 1) VITALS
        RosterSchema.WriteUtf16(raw.AsSpan(RosterSchema.OffFirstName, 40), _vFirst.Text.Trim());
        RosterSchema.WriteUtf16(raw.AsSpan(RosterSchema.OffLastName, 40), _vLast.Text.Trim());
        raw[RosterSchema.OffEmotionAttr] = RosterSchema.EncodeAttribute(RosterSchema.PersonalityValues[Math.Clamp(_vPersonality.SelectedIndex, 0, 3)]);
        raw[RosterSchema.OffOverall] = (byte)Math.Clamp((int)_vOvr.Value, 25, 99);

        RosterSchema.WriteBitField(raw, RosterSchema.FldPos1, _vPos1.SelectedIndex);
        RosterSchema.WriteBitField(raw, RosterSchema.FldPos2, _vPos2.SelectedIndex);
        RosterSchema.WriteBitField(raw, RosterSchema.FldPos3, _vPos3.SelectedIndex);
        RosterSchema.WriteBitField(raw, RosterSchema.FldJerseyNumber, (int)_vNumber.Value);
        BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(RosterSchema.OffCollegeId, 2), (ushort)_vFromId.Value);
        RosterSchema.WriteBitField(raw, RosterSchema.FldQualifiesWorld, _vWorldTeam.Checked ? 1 : 0);

        RosterSchema.WriteUtf16(raw.AsSpan(RosterSchema.OffNickname, 32), _vNick.Text.Trim());
        RosterSchema.WriteUtf16(raw.AsSpan(RosterSchema.OffJerseyNickname, 32), _vJerseyNick.Text.Trim());
        RosterSchema.WriteBitField(raw, RosterSchema.FldCreatedNickname, Math.Max(0, _vCreatedNick.SelectedIndex));
        RosterSchema.WriteBitField(raw, RosterSchema.FldNameShowcase, Math.Max(0, _vNameShowcase.SelectedIndex));
        RosterSchema.WriteBitField(raw, RosterSchema.FldNameOrder, Math.Max(0, _vNameOrder.SelectedIndex));

        RosterSchema.WriteBitField(raw, RosterSchema.FldBirthYear, (int)_vBirthYear.Value);
        RosterSchema.WriteBitField(raw, RosterSchema.FldBirthMonth, (int)_vBirthMonth.Value);
        RosterSchema.WriteBitField(raw, RosterSchema.FldBirthDay, (int)_vBirthDay.Value);
        RosterSchema.WriteBitField(raw, RosterSchema.FldRosterYear, (int)_vAgeCalcYear.Value);

        int dy = (int)_vDraftYear.Value;
        RosterSchema.WriteBitField(raw, RosterSchema.FldDraftYearRaw, dy >= 1900 ? Math.Clamp(dy - 1900, 0, 255) : 0);
        RosterSchema.WriteBitField(raw, RosterSchema.FldDraftRound, (int)_vDraftRound.Value);
        RosterSchema.WriteBitField(raw, RosterSchema.FldDraftPick, (int)_vDraftPick.Value);
        BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(RosterSchema.OffDraftedTeamId, 2), (ushort)GetSelectedTeamId(_vDraftedTeam, 65535));
        RosterSchema.WriteBitField(raw, RosterSchema.FldYearsPro, (int)_vYearsPro.Value);

        RosterSchema.WriteBitField(raw, RosterSchema.FldDomHand, Math.Max(0, _vDomHand.SelectedIndex));
        RosterSchema.WriteBitField(raw, RosterSchema.FldDomDunkHand, Math.Max(0, _vDomDunkHand.SelectedIndex));
        RosterSchema.WriteBitField(raw, RosterSchema.FldPeakStart, (int)_vPeakStart.Value);
        RosterSchema.WriteBitField(raw, RosterSchema.FldPeakEnd, (int)_vPeakEnd.Value);

        RosterSchema.WriteBitField(raw, RosterSchema.FldPlayForWinner, (int)_vPlayForWinner.Value);
        RosterSchema.WriteBitField(raw, RosterSchema.FldFinancialSec, (int)_vFinancialSec.Value);
        RosterSchema.WriteBitField(raw, RosterSchema.FldLoyalty, (int)_vLoyalty.Value);
        RosterSchema.WriteBitField(raw, RosterSchema.FldForceNonStarter, Math.Max(0, _vForceNonStarter.SelectedIndex));
        RosterSchema.WriteBitField(raw, RosterSchema.FldPlayInitiator, _vPlayInitiator.Checked ? 1 : 0);
        RosterSchema.WriteBitField(raw, RosterSchema.FldPlayType1, Math.Max(0, _vPlayTypes[0].SelectedIndex));
        RosterSchema.WriteBitField(raw, RosterSchema.FldPlayType2, Math.Max(0, _vPlayTypes[1].SelectedIndex));
        RosterSchema.WriteBitField(raw, RosterSchema.FldPlayType3, Math.Max(0, _vPlayTypes[2].SelectedIndex));
        RosterSchema.WriteBitField(raw, RosterSchema.FldPlayType4, Math.Max(0, _vPlayTypes[3].SelectedIndex));

        BinaryPrimitives.WriteSingleLittleEndian(raw.AsSpan(RosterSchema.OffWeightLbs, 4), (float)_vWeight.Value);
        _currentDetail.HeightCm = (double)_vHeightCm.Value;
        _currentDetail.WingspanCm = (double)_vWingspanCm.Value;

        RosterSchema.WriteBitField(raw, RosterSchema.FldPlayerType, Math.Max(0, _vPlayerType.SelectedIndex));
        RosterSchema.WriteBitField(raw, RosterSchema.FldGLeagueTeam, Math.Max(0, _vGLeagueTeam.SelectedIndex));
        RosterSchema.WriteBitField(raw, RosterSchema.FldIsHistoric, _vIsHistoric.Checked ? 1 : 0);
        RosterSchema.WriteBitField(raw, RosterSchema.FldIsActive, _vIsActive.Checked ? 1 : 0);
        RosterSchema.WriteBitField(raw, RosterSchema.FldIsHidden, _vIsHidden.Checked ? 1 : 0);
        RosterSchema.WriteBitField(raw, RosterSchema.FldIsGenerated, _vIsGenerated.Checked ? 1 : 0);
        RosterSchema.WriteBitField(raw, RosterSchema.FldIsDraftProspect, _vIsDraftProspect.Checked ? 1 : 0);
        RosterSchema.WriteBitField(raw, RosterSchema.FldWasDrafted, _vWasDrafted.Checked ? 1 : 0);
        RosterSchema.WriteBitField(raw, RosterSchema.FldIsGLeagueSendDown, _vIsGLeagueSendDown.Checked ? 1 : 0);
        RosterSchema.WriteBitField(raw, RosterSchema.FldIsGLeague, _vIsGLeague.Checked ? 1 : 0);
        RosterSchema.WriteBitField(raw, RosterSchema.FldRecentDraftSigning, _vRecentDraftSigning.Checked ? 1 : 0);
        RosterSchema.WriteBitField(raw, RosterSchema.FldProtectedInDraft, _vProtectedExpansion.Checked ? 1 : 0);
        RosterSchema.WriteBitField(raw, RosterSchema.FldBecomeCoach, _vBecomeCoach.Checked ? 1 : 0);
        RosterSchema.WriteBitField(raw, RosterSchema.FldMustRetireNextYear, _vMustRetire.Checked ? 1 : 0);
        RosterSchema.WriteBitField(raw, RosterSchema.FldBoomPercent, (int)_vBoomPct.Value);
        RosterSchema.WriteBitField(raw, RosterSchema.FldBustPercent, (int)_vBustPct.Value);
        RosterSchema.WriteBitField(raw, RosterSchema.FldMinPotential, (int)_vMinPot.Value);
        RosterSchema.WriteBitField(raw, RosterSchema.FldMaxPotential, (int)_vMaxPot.Value);

        // 2) ATTRIBUTES (sync Emotion back from Vitals Personality if user didn't separately change Attr[51])
        _attrGrid.CommitActiveEdit();
        for (int i = 0; i < RosterSchema.Attributes.Length; i++)
        {
            if (i == 51) continue; // Personality dropdown owns EmotionAbilityRaw (0x456)
            raw[RosterSchema.OffAttributes + i] = RosterSchema.EncodeAttribute(_attrGrid.GetValue(i));
        }

        // 3) TENDENCIES
        _tendGrid.CommitActiveEdit();
        for (int i = 0; i < RosterSchema.Tendencies.Length; i++)
            raw[RosterSchema.OffTendencies + i] = (byte)Math.Clamp(_tendGrid.GetValue(i), 0, 99);

        // 4) CONTRACT
        RosterSchema.WriteBitField(raw, RosterSchema.FldContractThought, Math.Max(0, _cThought.SelectedIndex));
        RosterSchema.WriteBitField(raw, RosterSchema.FldOrigContractYrs, (int)_cOrigYears.Value);
        RosterSchema.WriteBitField(raw, RosterSchema.FldYearsLeft, (int)_cYearsLeft.Value);
        RosterSchema.WriteBitField(raw, RosterSchema.FldBirdYears, (int)_cBirdYears.Value);
        RosterSchema.WriteBitField(raw, RosterSchema.FldContractOption, Math.Max(0, _cOption.SelectedIndex));
        RosterSchema.WriteBitField(raw, RosterSchema.FldNoTrade, _cNoTrade.Checked ? 1 : 0);
        RosterSchema.WriteBitField(raw, RosterSchema.FldExtLength, (int)_cExtLength.Value);
        RosterSchema.WriteBitField(raw, RosterSchema.FldExtOption, Math.Max(0, _cExtOption.SelectedIndex));
        RosterSchema.WriteBitField(raw, RosterSchema.FldExtNoTrade, _cExtNoTrade.Checked ? 1 : 0);
        RosterSchema.WriteBitField(raw, RosterSchema.FldContractType, Math.Max(0, _cContractType.SelectedIndex));
        RosterSchema.WriteBitField(raw, RosterSchema.FldEuroStashYears, (int)_cEuroStash.Value);
        RosterSchema.WriteBitField(raw, RosterSchema.FldTwoWayDaysLeft, (int)_cTwoWayDays.Value);
        for (int y = 0; y < RosterSchema.ContractYearCount; y++)
            RosterSchema.WriteContractWage(raw, y, (int)_salInputs[y].Value);

        // 5) BADGES
        for (int i = 0; i < RosterSchema.Badges.Length; i++)
            RosterSchema.SetBadgeLevel(raw, i, _badgeGrid.GetLevel(i));

        // 6) CAREER & SEASON HIGHS + ACTIVE SEASON AWARDS
        for (int i = 0; i < RosterSchema.CareerHighFields.Length; i++)
        {
            int sh = (int)_shInputs[i].Value;
            int ch = Math.Max((int)_chInputs[i].Value, sh);
            if (_chInputs[i].Value != ch) _chInputs[i].Value = ch;
            RosterSchema.WriteBitField(raw, RosterSchema.CareerHighFields[i], ch);
            RosterSchema.WriteBitField(raw, RosterSchema.SeasonHighFields[i], sh);
        }
        SyncSelectedSeasonAwards();

        // 7) HOT ZONES (14) & SIGNATURE MOVES (42)
        for (int i = 0; i < RosterSchema.HotZones.Length; i++)
            RosterSchema.WriteBitField(raw, RosterSchema.HotZones[i].Field, Math.Clamp(_hzCombos[i].SelectedIndex, 0, 2));
        for (int i = 0; i < RosterSchema.Signatures.Length; i++)
        {
            var fld = RosterSchema.Signatures[i].Field;
            int val = _sigControls[i] is ComboBox cb ? Math.Max(0, cb.SelectedIndex)
                    : (_sigControls[i] is NumericUpDown nud ? (int)nud.Value : 0);
            RosterSchema.WriteBitField(raw, fld, Math.Clamp(val, 0, fld.MaxValue));
        }

        var (ok, msg) = _roster.SavePlayerDetail(_currentDetail);
        _lblSaveState.Text = ok
            ? (msg.Contains("RAM", StringComparison.Ordinal)
                ? $"Tersimpan ke {Path.GetFileName(_roster.ActiveSource.FilePath)} + RAM!"
                : (_roster.IsFileMode ? $"Tersimpan ke {Path.GetFileName(_roster.ActiveSource.FilePath)}!" : "Tersimpan ke NBA2K23!"))
            : "Gagal menyimpan!";
        _lblSaveState.ForeColor = ok ? StatusGreen : StatusRed;

        if (ok)
        {
            _lblHeaderOvr.Text = _currentDetail.Summary.Ovr.ToString();
            _lblHeaderOvr.BackColor = OvrBadgeColor(_currentDetail.Summary.Ovr);
            _lblHeaderName.Text = _currentDetail.Summary.FullName;
            _lblHeaderMeta.Text = $"#{_currentDetail.Summary.Jersey} • {_currentDetail.Summary.PosDisplay} • {_currentDetail.Summary.TeamName} • {RosterSchema.FormatHeight(_currentDetail.HeightCm)} • {_vWeight.Value:F0} lbs";
            _lstPlayers.Invalidate();
            _onStatusLog($"[Roster] {msg}", StatusGreen);
        }
        else
        {
            _onStatusLog($"[Roster] {msg}", StatusRed);
        }
    }

    // =========================================================================
    // EXPORT TEMPLATE & IMPORT PROFILE (JSON / CSV / COPY FROM ROSTER PLAYER)
    // =========================================================================
    private void ShowExportProfileDialog()
    {
        if (_currentDetail == null) return;

        using var dlg = new Form
        {
            Text = "Export Player Profile / Template",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(430, 206),
            BackColor = BgSurface,
            ForeColor = TextPrimary,
            Font = new Font("Segoe UI", 9f)
        };
        dlg.HandleCreated += (_, _) => GdiHelpers.EnableDarkTitleBar(dlg.Handle);

        var lblTitle = new Label
        {
            Text = $"Export profil: {_currentDetail.Summary.FullName}",
            UseMnemonic = false,
            ForeColor = TextPrimary,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(20, 16)
        };
        var segFmt = new SegmentedControl
        {
            Location = new Point(20, 48),
            Size = new Size(390, 34),
            Items = new[] { "JSON Profile (.json)", "CSV Template (.csv)" },
            TrackColor = BgInset,
            ActiveFill = Color.FromArgb(29, 78, 216),
            ActiveText = Color.White,
            InactiveText = TextMuted,
            BorderColor = BorderSubtle,
            Font = new Font("Segoe UI", 8.6f, FontStyle.Bold)
        };
        var lblHint = new Label
        {
            Text = "Berisi Vitals, 57 Attributes, 99 Tendencies, 64 Badges, 14 Hot Zones, dan 42 Signature Moves — siap diedit sebagai template Created Player.",
            UseMnemonic = false,
            ForeColor = TextMuted,
            Font = new Font("Segoe UI", 8f),
            Size = new Size(390, 44),
            Location = new Point(20, 92)
        };
        var btnCancel = new ModernButton
        {
            Text = "Batal",
            Size = new Size(88, 34),
            Location = new Point(220, 154),
            CornerRadius = 8,
            FillColor = BgControl,
            BorderColor = BorderSubtle,
            ForeColor = TextSecondary,
            Font = new Font("Segoe UI", 8.6f, FontStyle.Bold)
        };
        btnCancel.Click += (_, _) => { dlg.DialogResult = DialogResult.Cancel; dlg.Close(); };

        var btnGo = new ModernButton
        {
            Text = "Export...",
            Size = new Size(96, 34),
            Location = new Point(314, 154),
            CornerRadius = 8,
            FillColor = AccentBtn,
            HoverColor = AccentBtnHov,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 8.6f, FontStyle.Bold)
        };
        btnGo.Click += (_, _) => { dlg.DialogResult = DialogResult.OK; dlg.Close(); };

        dlg.Controls.AddRange(new Control[] { lblTitle, segFmt, lblHint, btnCancel, btnGo });
        if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;

        bool isJson = segFmt.SelectedIndex == 0;
        string safe = TeamRosterExporter.SanitizeFileName(_currentDetail.Summary.FullName);
        using var sfd = new SaveFileDialog
        {
            Title = "Simpan Player Profile Template",
            Filter = isJson ? "JSON Profile (*.json)|*.json" : "CSV Profile (*.csv)|*.csv",
            DefaultExt = isJson ? "json" : "csv",
            FileName = $"{safe}_profile.{(isJson ? "json" : "csv")}"
        };
        if (sfd.ShowDialog(FindForm()) != DialogResult.OK) return;

        try
        {
            if (isJson) PlayerProfileIo.ExportToJson(_currentDetail, sfd.FileName);
            else PlayerProfileIo.ExportToCsv(_currentDetail, sfd.FileName);

            _lblSaveState.Text = $"Template diekspor: {Path.GetFileName(sfd.FileName)}";
            _lblSaveState.ForeColor = StatusGreen;
            _onStatusLog($"[Roster] Export template {_currentDetail.Summary.FullName} -> {sfd.FileName}", StatusGreen);
        }
        catch (Exception ex)
        {
            _lblSaveState.Text = $"Gagal export: {ex.Message}";
            _lblSaveState.ForeColor = StatusRed;
        }
    }

    private void ShowImportProfileDialog()
    {
        if (_currentDetail == null) return;

        PlayerProfileData? parsed = null;

        using var dlg = new Form
        {
            Text = $"Import Profile -> {_currentDetail.Summary.FullName}",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(490, 412),
            BackColor = BgSurface,
            ForeColor = TextPrimary,
            Font = new Font("Segoe UI", 9f)
        };
        dlg.HandleCreated += (_, _) => GdiHelpers.EnableDarkTitleBar(dlg.Handle);

        var segSource = new SegmentedControl
        {
            Location = new Point(20, 16),
            Size = new Size(450, 32),
            Items = new[] { "Dari File (.json / .csv)", "Copy dari Pemain Roster" },
            TrackColor = BgInset,
            ActiveFill = Color.FromArgb(29, 78, 216),
            ActiveText = Color.White,
            InactiveText = TextMuted,
            BorderColor = BorderSubtle,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
        };

        // Source panel A: File picker
        var pnlFile = new Panel { Location = new Point(20, 58), Size = new Size(450, 36), BackColor = BgSurface };
        var txtPath = new TextBox
        {
            Location = new Point(0, 4),
            Size = new Size(346, 26),
            ReadOnly = true,
            BackColor = BgInset,
            ForeColor = TextSecondary,
            BorderStyle = BorderStyle.FixedSingle,
            PlaceholderText = "Pilih file .json atau .csv..."
        };
        var btnBrowse = new ModernButton
        {
            Text = "Pilih File...",
            Location = new Point(354, 2),
            Size = new Size(96, 30),
            CornerRadius = 7,
            FillColor = BgControl,
            BorderColor = BorderSubtle,
            ForeColor = TextPrimary,
            Font = new Font("Segoe UI", 8.3f, FontStyle.Bold)
        };
        pnlFile.Controls.AddRange(new Control[] { txtPath, btnBrowse });

        // Source panel B: Copy from existing roster player
        var pnlCopy = new Panel { Location = new Point(20, 58), Size = new Size(450, 36), BackColor = BgSurface, Visible = false };
        var cmbSrcPlayer = new ComboBox
        {
            Location = new Point(0, 4),
            Size = new Size(450, 28),
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = BgInset,
            ForeColor = TextPrimary,
            FlatStyle = FlatStyle.Flat,
            MaxDropDownItems = 18
        };
        var sortedPlayers = _allPlayers
            .Where(p => p.Index != _currentDetail.Summary.Index)
            .OrderByDescending(p => p.Ovr)
            .ThenBy(p => p.LastName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (var sp in sortedPlayers)
            cmbSrcPlayer.Items.Add($"{sp.Ovr} - {sp.FullName} ({sp.PosDisplay}, {sp.TeamName})");
        pnlCopy.Controls.Add(cmbSrcPlayer);

        var lblSecHdr = new Label
        {
            Text = "Pilih kategori yang akan diterapkan (wajah & tinggi badan aman):",
            UseMnemonic = false,
            ForeColor = TextSecondary,
            Font = new Font("Segoe UI", 8.3f, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(20, 104)
        };

        CheckBox MakeChk(string text, int x, int y, bool def) => new()
        {
            Text = text,
            UseMnemonic = false,
            Location = new Point(x, y),
            Size = new Size(220, 22),
            Checked = def,
            ForeColor = TextPrimary,
            BackColor = BgSurface,
            Font = new Font("Segoe UI", 8.6f)
        };

        var chkAttrs  = MakeChk("Attributes (0)",       22, 130, true);
        var chkTends  = MakeChk("Tendencies (0)",      250, 130, true);
        var chkBadges = MakeChk("Badges (0)",           22, 156, true);
        var chkHz     = MakeChk("Hot Zones (0)",       250, 156, true);
        var chkSigs   = MakeChk("Signature Moves (0)",  22, 182, true);
        var chkVitals = MakeChk("Vitals & Bio (0)",    250, 182, false);

        var txtLog = new TextBox
        {
            Location = new Point(20, 214),
            Size = new Size(450, 104),
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = BgInset,
            ForeColor = TextSecondary,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Consolas", 8.3f),
            Text = "Pilih file .json / .csv atau pilih pemain NBA sumber untuk melihat pratinjau field yang akan diimpor."
        };

        var chkAutoSave = new CheckBox
        {
            Text = "Langsung simpan ke memori NBA2K23 (Apply Changes)",
            Location = new Point(22, 326),
            AutoSize = true,
            Checked = true,
            ForeColor = StatusAmber,
            BackColor = BgSurface,
            Font = new Font("Segoe UI", 8.4f, FontStyle.Bold)
        };

        var btnCancel = new ModernButton
        {
            Text = "Batal",
            Size = new Size(88, 34),
            Location = new Point(268, 362),
            CornerRadius = 8,
            FillColor = BgControl,
            BorderColor = BorderSubtle,
            ForeColor = TextSecondary,
            Font = new Font("Segoe UI", 8.6f, FontStyle.Bold)
        };
        btnCancel.Click += (_, _) => { dlg.DialogResult = DialogResult.Cancel; dlg.Close(); };

        var btnImportGo = new ModernButton
        {
            Text = "Terapkan",
            Size = new Size(106, 34),
            Location = new Point(364, 362),
            CornerRadius = 8,
            FillColor = AccentBtn,
            HoverColor = AccentBtnHov,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 8.6f, FontStyle.Bold),
            Enabled = false
        };
        btnImportGo.Click += (_, _) => { dlg.DialogResult = DialogResult.OK; dlg.Close(); };

        void RefreshPreview()
        {
            if (parsed == null)
            {
                btnImportGo.Enabled = false;
                return;
            }
            chkAttrs.Text  = $"Attributes ({parsed.Attributes.Count})";
            chkTends.Text  = $"Tendencies ({parsed.Tendencies.Count})";
            chkBadges.Text = $"Badges ({parsed.Badges.Count})";
            chkHz.Text     = $"Hot Zones ({parsed.HotZones.Count})";
            chkSigs.Text   = $"Signature Moves ({parsed.Signatures.Count})";
            chkVitals.Text = $"Vitals & Bio ({parsed.Vitals.Count})";

            chkAttrs.Checked  = parsed.Attributes.Count > 0;
            chkTends.Checked  = parsed.Tendencies.Count > 0;
            chkBadges.Checked = parsed.Badges.Count > 0;
            chkHz.Checked     = parsed.HotZones.Count > 0;
            chkSigs.Checked   = parsed.Signatures.Count > 0;
            chkVitals.Checked = false; // Always default OFF to protect created player's face/name/body

            var lines = new List<string>
            {
                $"Sumber : {parsed.SourceName}",
                $"Target : {_currentDetail.Summary.FullName}",
                $"Siap   : {parsed.Attributes.Count} Attr | {parsed.Tendencies.Count} Tend | {parsed.Badges.Count} Badge | {parsed.HotZones.Count} HZ | {parsed.Signatures.Count} Sig | {parsed.Vitals.Count} Vital"
            };
            if (parsed.Warnings.Count > 0)
            {
                lines.Add($"Peringatan ({parsed.Warnings.Count} field dilewati):");
                foreach (var w in parsed.Warnings.Take(20)) lines.Add("  - " + w);
            }
            txtLog.Text = string.Join(Environment.NewLine, lines);
            btnImportGo.Enabled = parsed.Attributes.Count + parsed.Tendencies.Count + parsed.Badges.Count +
                                  parsed.HotZones.Count + parsed.Signatures.Count + parsed.Vitals.Count > 0;
        }

        btnBrowse.Click += (_, _) =>
        {
            using var ofd = new OpenFileDialog
            {
                Title = "Pilih Player Profile (.json / .csv)",
                Filter = "Player Profile (*.json;*.csv)|*.json;*.csv|JSON (*.json)|*.json|CSV (*.csv)|*.csv"
            };
            if (ofd.ShowDialog(dlg) != DialogResult.OK) return;
            try
            {
                txtPath.Text = ofd.FileName;
                parsed = PlayerProfileIo.ParseFile(ofd.FileName);
                RefreshPreview();
            }
            catch (Exception ex)
            {
                parsed = null;
                txtLog.Text = $"Gagal membaca file: {ex.Message}";
                btnImportGo.Enabled = false;
            }
        };

        cmbSrcPlayer.SelectedIndexChanged += (_, _) =>
        {
            if (cmbSrcPlayer.SelectedIndex < 0 || cmbSrcPlayer.SelectedIndex >= sortedPlayers.Count) return;
            var srcDetail = _roster.LoadPlayerDetail(sortedPlayers[cmbSrcPlayer.SelectedIndex]);
            if (srcDetail != null)
            {
                parsed = PlayerProfileIo.ExtractFromPlayer(srcDetail);
                RefreshPreview();
            }
        };

        segSource.SelectedIndexChanged += (_, _) =>
        {
            bool fileMode = segSource.SelectedIndex == 0;
            pnlFile.Visible = fileMode;
            pnlCopy.Visible = !fileMode;
            if (!fileMode && cmbSrcPlayer.Items.Count > 0 && cmbSrcPlayer.SelectedIndex < 0)
                cmbSrcPlayer.SelectedIndex = 0;
        };

        dlg.Controls.AddRange(new Control[]
        {
            segSource, pnlFile, pnlCopy, lblSecHdr,
            chkAttrs, chkTends, chkBadges, chkHz, chkSigs, chkVitals,
            txtLog, chkAutoSave, btnCancel, btnImportGo
        });

        if (dlg.ShowDialog(FindForm()) != DialogResult.OK || parsed == null) return;

        var opt = new ProfileImportOptions
        {
            ImportAttributes = chkAttrs.Checked,
            ImportTendencies = chkTends.Checked,
            ImportBadges     = chkBadges.Checked,
            ImportHotZones   = chkHz.Checked,
            ImportSignatures = chkSigs.Checked,
            ImportVitals     = chkVitals.Checked
        };

        var summary = PlayerProfileIo.ApplyToPlayer(_currentDetail, parsed, opt);
        BindDetailToUi(_currentDetail);

        if (chkAutoSave.Checked)
        {
            SaveCurrentPlayer();
            _lblSaveState.Text = $"Import & simpan OK ({summary.Total} field)!";
        }
        else
        {
            _lblSaveState.Text = $"Diimpor {summary.Total} field (klik Apply Changes)";
            _lblSaveState.ForeColor = StatusAmber;
        }
        _onStatusLog($"[Roster] Import ke {_currentDetail.Summary.FullName}: {summary.Attributes} Attr, {summary.Tendencies} Tend, {summary.Badges} Badge, {summary.HotZones} HZ, {summary.Signatures} Sig, {summary.Vitals} Vital.", StatusGreen);
    }

    private static TextBox MakeDarkTextBox(int width) => new()
    {
        Width = width,
        BackColor = BgSurface,
        ForeColor = TextPrimary,
        BorderStyle = BorderStyle.FixedSingle,
        Font = new Font("Segoe UI", 9f)
    };

    private static NumericUpDown MakeDarkNumeric(int min, int max, int width) => new()
    {
        Minimum = min,
        Maximum = max,
        Width = width,
        BackColor = BgInset,
        ForeColor = TextPrimary,
        BorderStyle = BorderStyle.FixedSingle,
        Font = new Font("Consolas", 9.2f, FontStyle.Bold),
        TextAlign = HorizontalAlignment.Right
    };

    private static ComboBox MakeDarkCombo(string[] items, int width)
    {
        var c = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = width,
            BackColor = BgSurface,
            ForeColor = TextPrimary,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 8.5f)
        };
        if (items.Length > 0)
        {
            c.Items.AddRange(items);
            c.SelectedIndex = 0;
        }
        return c;
    }
}

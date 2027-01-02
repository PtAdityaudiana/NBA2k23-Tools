using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Reflection;

namespace NBA2K23ShotTrainer;

/// <summary>
/// Team-centric spreadsheet roster editor: pick any NBA team on the left and
/// view/edit all players on that team together across Season Stats, Vitals,
/// Attributes, Tendencies, and Contract without searching one by one.
/// </summary>
internal sealed class TeamRosterPanel : UserControl
{
    private static readonly Color BgWindow      = Color.FromArgb(16, 19, 26);
    private static readonly Color BgSurface     = Color.FromArgb(23, 28, 38);
    private static readonly Color BgInset       = Color.FromArgb(13, 16, 23);
    private static readonly Color BgControl     = Color.FromArgb(35, 43, 58);
    private static readonly Color BgRowAlt      = Color.FromArgb(17, 21, 30);
    private static readonly Color BgRowSel      = Color.FromArgb(34, 45, 66);
    private static readonly Color BorderSubtle  = Color.FromArgb(37, 45, 61);
    private static readonly Color AccentBtn     = Color.FromArgb(194, 65, 12);
    private static readonly Color AccentBtnHov  = Color.FromArgb(214, 78, 22);
    private static readonly Color StatusGreen   = Color.FromArgb(34, 197, 94);
    private static readonly Color StatusAmber   = Color.FromArgb(245, 158, 11);
    private static readonly Color StatusRed     = Color.FromArgb(239, 68, 68);
    private static readonly Color TextPrimary   = Color.FromArgb(243, 245, 248);
    private static readonly Color TextSecondary = Color.FromArgb(186, 196, 212);
    private static readonly Color TextMuted     = Color.FromArgb(136, 148, 168);

    private sealed class TeamRowState
    {
        public RosterPlayerDetail Detail { get; init; } = null!;
        public bool IsPlayoffs { get; init; }
        public bool Dirty { get; set; }
        public SeasonStatRecord? CurrentSeason => IsPlayoffs
            ? Detail.PlayoffStats
            : (Detail.Seasons.Count > 0 ? Detail.Seasons[0] : null);
    }

    private sealed record ColSpec(
        string Key,
        string Header,
        int Width,
        bool ReadOnly,
        bool IsCheckbox,
        bool IsAutoAccent,
        Func<TeamRowState, object> GetSortValue,
        Func<TeamRowState, object> GetDisplayValue,
        Action<TeamRowState, object?>? ApplyEdit);

    private readonly RosterEngine _roster = new();
    private readonly Action<string, Color?> _onStatusLog;
    private readonly Action<int> _onOpenFullPlayer;
    private readonly bool _isPlayoffs;

    private List<RosterPlayerSummary> _allPlayers = new();
    private List<RosterTeamInfo> _teams = new();
    private List<RosterTeamInfo> _filteredTeams = new();
    private Dictionary<int, string> _teamNameById = new();
    private Dictionary<int, SeasonStatRecord> _playoffStatsByUid = new();
    private Dictionary<int, PlayoffTeamRecord> _playoffRecords = new();
    private RosterTeamInfo? _selectedTeam;
    private List<TeamRowState> _teamRows = new();

    private bool _hasLoadedOnce;
    private bool _suppressEvents;
    private int _activeView; // 0=Player Stats, 1=Team Stats, 2=Vitals, 3=Attributes, 4=Tendencies, 5=Contract
    private string _subGroupFilter = "All";
    private string _sortColKey = "PPG";
    private bool _sortDesc = true;
    private List<ColSpec> _activeCols = new();

    // Left team sidebar
    private ComboBox? _cmbSource;
    private TextBox _txtTeamSearch = null!;
    private ModernButton _btnRefresh = null!;
    private Label _lblTeamCount = null!;
    private ListBox _lstTeams = null!;

    // Right spreadsheet area
    private Panel _emptyOverlay = null!;
    private Label _lblEmptyMsg = null!;
    private Panel _workspaceHost = null!;
    private Label _lblTeamTitle = null!;
    private Label _lblTeamMeta = null!;
    private Label _lblSaveState = null!;
    private ModernButton _btnOpenFull = null!;
    private ModernButton _btnExport = null!;
    private ModernButton _btnReload = null!;
    private ModernButton _btnSaveTeam = null!;
    private SegmentedControl _viewTabs = null!;
    private Panel _subFilterBar = null!;
    private FlowLayoutPanel _subFilterFlow = null!;
    private DataGridView _grid = null!;

    public TeamRosterPanel(Action<string, Color?> onStatusLog, Action<int> onOpenFullPlayer, bool isPlayoffs = false)
    {
        _onStatusLog = onStatusLog;
        _onOpenFullPlayer = onOpenFullPlayer;
        _isPlayoffs = isPlayoffs;

        Dock = DockStyle.Fill;
        BackColor = BgWindow;
        ForeColor = TextPrimary;
        Font = new Font("Segoe UI", 9f);
        DoubleBuffered = true;

        BuildLayout();
    }

    public void EnsureInitialLoad()
    {
        if (!_hasLoadedOnce)
            RefreshTeams(silentIfNotRunning: true);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _roster.Dispose();
        base.Dispose(disposing);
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
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 248));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // === LEFT TEAM SIDEBAR ===
        var leftCard = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            CornerRadius = 14,
            SurfaceColor = BgSurface,
            BorderColor = BorderSubtle,
            Padding = new Padding(12),
            Margin = new Padding(0, 0, 12, 0)
        };

        int topOffset = _isPlayoffs ? 0 : 34;
        var topBar = new Panel { Dock = DockStyle.Top, Height = 64 + topOffset, BackColor = BgSurface };

        if (!_isPlayoffs)
        {
            _cmbSource = new ComboBox
            {
                Location = new Point(0, 0),
                Size = new Size(212, 28),
                DropDownStyle = ComboBoxStyle.DropDownList,
                BackColor = BgInset,
                ForeColor = StatusAmber,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
                MaxDropDownItems = 18
            };
            _cmbSource.SelectedIndexChanged += (_, _) =>
            {
                if (_suppressEvents) return;
                if (_cmbSource.SelectedItem is SaveSourceInfo src)
                {
                    _roster.SetSource(src);
                    _selectedTeam = null;
                    RefreshTeams(silentIfNotRunning: false);
                }
            };
            topBar.Controls.Add(_cmbSource);
            PopulateSources(preserveSelection: false);
        }

        var searchWrap = new RoundedPanel
        {
            Location = new Point(0, topOffset),
            Size = new Size(138, 32),
            CornerRadius = 8,
            SurfaceColor = BgInset,
            BorderColor = BorderSubtle,
            Padding = new Padding(8, 6, 8, 4)
        };
        _txtTeamSearch = new TextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = BgInset,
            ForeColor = TextPrimary,
            Font = new Font("Segoe UI", 8.8f),
            PlaceholderText = "Cari tim..."
        };
        _txtTeamSearch.TextChanged += (_, _) => ApplyTeamFilter();
        searchWrap.Controls.Add(_txtTeamSearch);

        _btnRefresh = new ModernButton
        {
            Text = "Refresh",
            Size = new Size(68, 32),
            Location = new Point(144, topOffset),
            CornerRadius = 8,
            FillColor = BgControl,
            BorderColor = BorderSubtle,
            Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
            ForeColor = TextPrimary
        };
        _btnRefresh.Click += (_, _) =>
        {
            if (!_isPlayoffs) PopulateSources(preserveSelection: true);
            RefreshTeams(silentIfNotRunning: false);
        };

        _lblTeamCount = new Label
        {
            Text = _isPlayoffs ? "0 tim playoffs" : "0 tim liga",
            ForeColor = TextMuted,
            Font = new Font("Consolas", 8.2f),
            Location = new Point(2, 40 + topOffset),
            AutoSize = true
        };

        topBar.Controls.AddRange(new Control[] { searchWrap, _btnRefresh, _lblTeamCount });

        var listInset = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            CornerRadius = 10,
            SurfaceColor = BgInset,
            BorderColor = Color.FromArgb(28, 34, 46),
            Padding = new Padding(4)
        };

        _lstTeams = new ListBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = BgInset,
            ForeColor = TextPrimary,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 40,
            IntegralHeight = false
        };
        _lstTeams.DrawItem += OnDrawTeamItem;
        _lstTeams.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            if (_lstTeams.SelectedIndex >= 0 && _lstTeams.SelectedIndex < _filteredTeams.Count)
                LoadSelectedTeam(_filteredTeams[_lstTeams.SelectedIndex]);
        };
        listInset.Controls.Add(_lstTeams);

        leftCard.Controls.Add(listInset);
        leftCard.Controls.Add(topBar);

        // === RIGHT TEAM ROSTER SPREADSHEET ===
        var rightCard = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            CornerRadius = 14,
            SurfaceColor = BgSurface,
            BorderColor = BorderSubtle,
            Padding = new Padding(14, 12, 14, 12)
        };

        _emptyOverlay = new Panel { Dock = DockStyle.Fill, BackColor = BgSurface };
        _lblEmptyMsg = new Label
        {
            Dock = DockStyle.Fill,
            Text = _isPlayoffs
                ? "Playoffs Team Roster Editor\n\nKlik 'Refresh' untuk memuat tim & statistik Playoffs aktif dari NBA2K23.exe."
                : "Team Roster Editor\n\nKlik 'Refresh' untuk memuat 30 tim aktif dari NBA2K23.exe,\nlalu pilih tim di sebelah kiri untuk mengedit seluruh pemain tim sekaligus.",
            ForeColor = TextMuted,
            Font = new Font("Segoe UI", 9.5f),
            TextAlign = ContentAlignment.MiddleCenter
        };
        _emptyOverlay.Controls.Add(_lblEmptyMsg);

        _workspaceHost = new Panel { Dock = DockStyle.Fill, BackColor = BgSurface, Visible = false };
        BuildWorkspace(_workspaceHost);

        rightCard.Controls.Add(_workspaceHost);
        rightCard.Controls.Add(_emptyOverlay);

        split.Controls.Add(leftCard, 0, 0);
        split.Controls.Add(rightCard, 1, 0);
        Controls.Add(split);
    }

    private void BuildWorkspace(Panel host)
    {
        var header = new Panel { Dock = DockStyle.Top, Width = 720, Height = 58, BackColor = BgSurface };

        _lblTeamTitle = new Label
        {
            Text = "Team Name",
            Font = new Font("Segoe UI", 13f, FontStyle.Bold),
            ForeColor = TextPrimary,
            AutoSize = true,
            Location = new Point(2, 2)
        };

        _lblTeamMeta = new Label
        {
            Text = "0 Pemain • Klik sel untuk edit langsung, double-klik nama untuk Full Editor",
            UseMnemonic = false,
            Font = new Font("Segoe UI", 8.2f),
            ForeColor = TextMuted,
            AutoSize = true,
            Location = new Point(2, 28)
        };

        _btnSaveTeam = new ModernButton
        {
            Text = "Save Team",
            Size = new Size(96, 32),
            CornerRadius = 8,
            FillColor = AccentBtn,
            HoverColor = AccentBtnHov,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 8.4f, FontStyle.Bold),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(header.Width - 96, 4)
        };
        _btnSaveTeam.Click += (_, _) => SaveDirtyTeamRows();

        _btnReload = new ModernButton
        {
            Text = "Reload",
            Size = new Size(64, 32),
            CornerRadius = 8,
            FillColor = BgControl,
            BorderColor = BorderSubtle,
            ForeColor = TextSecondary,
            Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(header.Width - 166, 4)
        };
        _btnReload.Click += (_, _) =>
        {
            if (_selectedTeam != null) LoadSelectedTeam(_selectedTeam);
        };

        _btnExport = new ModernButton
        {
            Text = "Export",
            Size = new Size(72, 32),
            CornerRadius = 8,
            FillColor = Color.FromArgb(29, 78, 216),
            HoverColor = Color.FromArgb(37, 99, 235),
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 8.3f, FontStyle.Bold),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(header.Width - 244, 4)
        };
        _btnExport.Click += (_, _) => ShowExportDialog();

        _btnOpenFull = new ModernButton
        {
            Text = "Full Editor",
            Size = new Size(82, 32),
            CornerRadius = 8,
            FillColor = BgControl,
            BorderColor = BorderSubtle,
            ForeColor = TextPrimary,
            Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(header.Width - 332, 4)
        };
        _btnOpenFull.Click += (_, _) => OpenSelectedRowInFullEditor();

        _lblSaveState = new Label
        {
            Text = "",
            Font = new Font("Segoe UI", 8f),
            ForeColor = StatusGreen,
            TextAlign = ContentAlignment.MiddleRight,
            Size = new Size(332, 18),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(header.Width - 332, 39)
        };

        header.Controls.AddRange(new Control[]
        {
            _lblTeamTitle, _lblTeamMeta, _btnOpenFull, _btnExport, _btnReload, _btnSaveTeam, _lblSaveState
        });

        // View tabs
        var tabWrap = new Panel
        {
            Dock = DockStyle.Top,
            Height = 42,
            BackColor = BgSurface,
            Padding = new Padding(0, 2, 0, 6)
        };
        _viewTabs = new SegmentedControl
        {
            Dock = DockStyle.Fill,
            Items = _isPlayoffs
                ? new[] { "Playoff Stats", "Team Stats" }
                : new[] { "Season Stats", "Team Stats", "Vitals & OVR", "Attributes", "Tendencies", "Contract" },
            TrackColor = BgInset,
            ActiveFill = BgControl,
            ActiveText = TextPrimary,
            InactiveText = TextMuted,
            BorderColor = BorderSubtle,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
        };
        _viewTabs.SelectedIndexChanged += (_, _) =>
        {
            _activeView = _viewTabs.SelectedIndex;
            if (!_isPlayoffs)
            {
                _subGroupFilter = _activeView == 3 ? "Inside Scoring" : (_activeView == 4 ? "Finishing" : "All");
                _sortColKey = _activeView == 0 ? "PPG" : "OVR";
                _sortDesc = true;
            }
            else
            {
                _sortColKey = "PPG";
                _sortDesc = true;
            }
            RebuildSubFilterBar();
            RebuildGrid();
        };
        tabWrap.Controls.Add(_viewTabs);

        // Optional sub-category pill strip (for Attributes & Tendencies)
        _subFilterBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 34,
            BackColor = BgSurface,
            Visible = false,
            Padding = new Padding(0, 0, 0, 6)
        };
        _subFilterFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = BgSurface,
            WrapContents = false,
            AutoScroll = false
        };
        _subFilterBar.Controls.Add(_subFilterFlow);

        // Grid container
        var gridWrap = new RoundedPanel
        {
            Dock = DockStyle.Fill,
            CornerRadius = 10,
            SurfaceColor = BgInset,
            BorderColor = Color.FromArgb(28, 34, 46),
            Padding = new Padding(4)
        };

        _grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            BackgroundColor = BgInset,
            BorderStyle = BorderStyle.None,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single,
            GridColor = Color.FromArgb(28, 35, 49),
            EnableHeadersVisualStyles = false,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.CellSelect,
            EditMode = DataGridViewEditMode.EditOnEnter,
            ColumnHeadersHeight = 34,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None,
            ScrollBars = ScrollBars.Both
        };
        // Smooth 60 FPS scrolling via DoubleBuffered
        typeof(DataGridView).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.SetValue(_grid, true);

        _grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Color.FromArgb(21, 27, 38),
            ForeColor = TextSecondary,
            SelectionBackColor = Color.FromArgb(21, 27, 38),
            SelectionForeColor = TextPrimary,
            Font = new Font("Segoe UI", 8.2f, FontStyle.Bold),
            Alignment = DataGridViewContentAlignment.MiddleCenter,
            Padding = new Padding(4, 0, 4, 0)
        };
        _grid.DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = BgInset,
            ForeColor = TextPrimary,
            SelectionBackColor = BgRowSel,
            SelectionForeColor = Color.White,
            Font = new Font("Consolas", 9f),
            Alignment = DataGridViewContentAlignment.MiddleCenter,
            Padding = new Padding(4, 0, 4, 0)
        };
        _grid.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = BgRowAlt,
            SelectionBackColor = BgRowSel,
            SelectionForeColor = Color.White
        };
        _grid.RowTemplate.Height = 32;

        _grid.ColumnHeaderMouseClick += OnGridHeaderClick;
        _grid.CellEndEdit += OnGridCellEndEdit;
        _grid.CurrentCellDirtyStateChanged += OnGridDirtyCheckBox;
        _grid.CellDoubleClick += OnGridCellDoubleClick;
        _grid.DataError += (_, e) => { e.ThrowException = false; };

        gridWrap.Controls.Add(_grid);

        host.Controls.Add(gridWrap);
        host.Controls.Add(_subFilterBar);
        host.Controls.Add(tabWrap);
        host.Controls.Add(header);
    }

    private void PopulateSources(bool preserveSelection)
    {
        if (_cmbSource == null) return;
        string prevPath = preserveSelection ? _roster.ActiveSource.FilePath : string.Empty;
        SaveSourceKind prevKind = preserveSelection ? _roster.ActiveSource.Kind : SaveSourceKind.LiveMemory;

        var sources = SaveFileDiscovery.DiscoverSources(includeCreatedAndDraft: false);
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
        if (_cmbSource.Items.Count > 0) _cmbSource.SelectedIndex = matchIdx;
        _cmbSource.EndUpdate();
        _suppressEvents = false;
    }

    // =========================================================================
    // LOAD TEAMS & TEAM PLAYERS
    // =========================================================================
    public void RefreshTeams(bool silentIfNotRunning)
    {
        _hasLoadedOnce = true;
        var (ok, msg) = _roster.RefreshRoster(out var players, out var teams);
        if (!ok)
        {
            if (!silentIfNotRunning) _onStatusLog($"[TeamRoster] {msg}", StatusAmber);
            _lblEmptyMsg.Text = $"{(_isPlayoffs ? "Playoffs Roster Editor" : "Team Roster Editor")}\n\n{msg}\n\n{(_isPlayoffs ? "Klik 'Refresh' setelah membuka MyLeague di NBA 2K23." : "Pilih file Roster di dropdown kiri atas untuk langsung edit tanpa MyLeague, atau klik 'Refresh' saat game berjalan.")}";
            return;
        }

        _allPlayers = players;
        _teamNameById = teams.GroupBy(t => t.TeamId).ToDictionary(g => g.Key, g => g.First().FullName);
        if (_isPlayoffs)
        {
            var (poOk, poGames, poMsg) = _roster.LoadPlayoffStats(out _playoffStatsByUid, out _playoffRecords);
            if (!poOk || poGames == 0)
            {
                _teams = new List<RosterTeamInfo>();
                _teamRows.Clear();
                _selectedTeam = null;
                _workspaceHost.Visible = false;
                _emptyOverlay.Visible = true;
                _lblEmptyMsg.Text = "Playoffs Team Roster\n\nBelum ada pertandingan Playoffs yang dimainkan di save MyLeague saat ini.\nMainkan atau simulasikan minimal 1 game Playoffs lalu klik 'Refresh'.";
                ApplyTeamFilter();
                if (!silentIfNotRunning) _onStatusLog($"[PlayoffsRoster] {poMsg}", StatusAmber);
                return;
            }

            _teams = teams
                .Where(t => _playoffRecords.ContainsKey(t.TeamId))
                .OrderByDescending(t => _playoffRecords[t.TeamId].Wins)
                .ThenBy(t => _playoffRecords[t.TeamId].Losses)
                .ThenBy(t => t.TeamId)
                .ToList();
            msg = poMsg;
        }
        else
        {
            if (_roster.IsFileMode) _playoffRecords = new Dictionary<int, PlayoffTeamRecord>();
            else _roster.LoadRegularSeasonTeamStats(out _playoffRecords);
            _teams = teams.Where(t => t.PlayerCount > 0 || t.Index < 30).OrderBy(t => t.TeamId).ToList();
        }

        ApplyTeamFilter();

        if (_selectedTeam != null)
        {
            var match = _teams.FirstOrDefault(t => t.Index == _selectedTeam.Index);
            if (match != null) LoadSelectedTeam(match);
            else if (_filteredTeams.Count > 0) _lstTeams.SelectedIndex = 0;
        }
        else if (_filteredTeams.Count > 0)
        {
            _lstTeams.SelectedIndex = 0;
        }

        _onStatusLog($"[{(_isPlayoffs ? "PlayoffsRoster" : "TeamRoster")}] {msg}", StatusGreen);
    }

    private void ApplyTeamFilter()
    {
        string q = _txtTeamSearch.Text.Trim();
        _filteredTeams = string.IsNullOrEmpty(q)
            ? _teams.ToList()
            : _teams.Where(t =>
                t.FullName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                t.TeamId.ToString().Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        _lblTeamCount.Text = _isPlayoffs ? $"{_filteredTeams.Count} tim playoffs" : $"{_filteredTeams.Count} tim liga";

        int prevTeamIdx = _selectedTeam?.Index ?? -1;
        _suppressEvents = true;
        _lstTeams.BeginUpdate();
        _lstTeams.Items.Clear();
        int matchIdx = -1;
        for (int i = 0; i < _filteredTeams.Count; i++)
        {
            _lstTeams.Items.Add(_filteredTeams[i]);
            if (_filteredTeams[i].Index == prevTeamIdx) matchIdx = i;
        }
        if (matchIdx >= 0) _lstTeams.SelectedIndex = matchIdx;
        _lstTeams.EndUpdate();
        _suppressEvents = false;
    }

    private void OnDrawTeamItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _filteredTeams.Count) return;
        var t = _filteredTeams[e.Index];
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        bool selected = (e.State & DrawItemState.Selected) != 0;
        using (var bg = new SolidBrush(selected ? BgRowSel : BgInset))
            g.FillRectangle(bg, e.Bounds);

        using (var sep = new Pen(Color.FromArgb(24, 30, 42)))
            g.DrawLine(sep, e.Bounds.Left + 8, e.Bounds.Bottom - 1, e.Bounds.Right - 8, e.Bounds.Bottom - 1);

        if (selected)
        {
            using var bar = new SolidBrush(Color.FromArgb(240, 106, 40));
            g.FillRectangle(bar, e.Bounds.Left + 2, e.Bounds.Top + 7, 3, e.Bounds.Height - 14);
        }

        var nameRect = new Rectangle(e.Bounds.Left + 10, e.Bounds.Top + 3, e.Bounds.Width - 46, 18);
        TextRenderer.DrawText(g, t.FullName, new Font("Segoe UI", 8.6f, selected ? FontStyle.Bold : FontStyle.Regular),
            nameRect, selected ? TextPrimary : TextSecondary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        var subRect = new Rectangle(e.Bounds.Left + 10, e.Bounds.Top + 21, e.Bounds.Width - 46, 15);
        string subText = _playoffRecords.TryGetValue(t.TeamId, out var recItem)
            ? (_isPlayoffs ? $"Playoffs {recItem.Display}  •  ID {t.TeamId}" : $"Record {recItem.Display}  •  ID {t.TeamId}")
            : $"Team ID {t.TeamId}";
        TextRenderer.DrawText(g, subText, new Font("Segoe UI", 7.3f),
            subRect, _isPlayoffs ? StatusAmber : TextMuted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        var pill = new RectangleF(e.Bounds.Right - 34, e.Bounds.Top + 10, 26, 20);
        using (var pp = GdiHelpers.CreateRoundedRect(pill, 5f))
        using (var pb = new SolidBrush(selected ? Color.FromArgb(52, 66, 92) : BgSurface))
            g.FillPath(pb, pp);
        TextRenderer.DrawText(g, t.PlayerCount.ToString(), new Font("Consolas", 8f, FontStyle.Bold),
            Rectangle.Round(pill), TextSecondary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    private void LoadSelectedTeam(RosterTeamInfo team)
    {
        _selectedTeam = team;
        var summaries = _allPlayers
            .Where(p => p.Group == RosterPlayerGroup.Team && p.TeamIndex == team.Index)
            .OrderByDescending(p => p.Ovr)
            .ThenBy(p => p.LastName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var rows = new List<TeamRowState>(summaries.Count);
        foreach (var s in summaries)
        {
            var detail = _roster.LoadPlayerDetail(s);
            if (detail != null)
            {
                if (_isPlayoffs && _playoffStatsByUid.TryGetValue(s.UniqueId, out var poStats))
                    detail.PlayoffStats = poStats;
                rows.Add(new TeamRowState { Detail = detail, IsPlayoffs = _isPlayoffs });
            }
        }

        _teamRows = rows;
        _emptyOverlay.Visible = false;
        _workspaceHost.Visible = true;

        double avgOvr = rows.Count > 0 ? rows.Average(r => r.Detail.Summary.Ovr) : 0;
        _lblTeamTitle.Text = team.FullName;
        string recBadge = _playoffRecords.TryGetValue(team.TeamId, out var rec)
            ? (_isPlayoffs ? $"Playoffs {rec.Display}  •  " : $"Record {rec.Display}  •  ")
            : "";
        _lblTeamMeta.Text = $"{recBadge}{rows.Count} Pemain  •  Avg OVR {avgOvr:F1}  •  2x klik nama = Full Editor";
        UpdateDirtyLabel();

        RebuildSubFilterBar();
        RebuildGrid();
    }

    private void UpdateDirtyLabel()
    {
        int dirty = _teamRows.Count(r => r.Dirty);
        if (dirty > 0)
        {
            _lblSaveState.Text = $"{dirty} pemain diubah (belum disimpan)";
            _lblSaveState.ForeColor = StatusAmber;
        }
        else
        {
            _lblSaveState.Text = "";
        }
    }

    // =========================================================================
    // SUB-CATEGORY PILLS FOR ATTRIBUTES & TENDENCIES
    // =========================================================================
    private void RebuildSubFilterBar()
    {
        _subFilterFlow.Controls.Clear();
        if (_isPlayoffs)
        {
            _subFilterBar.Visible = false;
            return;
        }
        (string Group, string Label)[]? groups = _activeView switch
        {
            3 => new[]
            {
                ("Inside Scoring", "Inside"),
                ("Outside Scoring", "Outside"),
                ("Playmaking", "Playmaking"),
                ("Defense", "Defense"),
                ("Rebounding", "Rebound"),
                ("Athleticism", "Athletic"),
                ("Mental & Potential", "Mental"),
                ("Durability", "Durability")
            },
            4 => new[]
            {
                ("Finishing", "Finishing"),
                ("Shooting", "Shooting"),
                ("Drive & Iso", "Drive & Iso"),
                ("Dribbling", "Dribbling"),
                ("Passing & IQ", "Passing & IQ"),
                ("Post Play", "Post Play"),
                ("Defense", "Defense")
            },
            _ => null
        };

        if (groups == null)
        {
            _subFilterBar.Visible = false;
            return;
        }

        _subFilterBar.Visible = true;
        foreach (var (grp, label) in groups)
        {
            string targetGroup = grp;
            bool active = string.Equals(_subGroupFilter, targetGroup, StringComparison.OrdinalIgnoreCase);
            var btn = new ModernButton
            {
                Text = label,
                Size = new Size(TextRenderer.MeasureText(label, new Font("Segoe UI", 8f, FontStyle.Bold)).Width + 16, 24),
                CornerRadius = 6,
                FillColor = active ? Color.FromArgb(46, 60, 86) : BgInset,
                BorderColor = active ? Color.FromArgb(96, 165, 250) : BorderSubtle,
                ForeColor = active ? TextPrimary : TextMuted,
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                Margin = new Padding(0, 2, 5, 0)
            };
            btn.Click += (_, _) =>
            {
                _subGroupFilter = targetGroup;
                RebuildSubFilterBar();
                RebuildGrid();
            };
            _subFilterFlow.Controls.Add(btn);
        }
    }

    // =========================================================================
    // COLUMN DEFINITIONS PER VIEW
    // =========================================================================
    private List<ColSpec> BuildColumnsForView()
    {
        var cols = new List<ColSpec>
        {
            new("NAME", "NAME", 156, ReadOnly: true, IsCheckbox: false, IsAutoAccent: false,
                r => r.Detail.Summary.LastName,
                r => (r.Dirty ? "● " : "") + ShortPlayerName(r.Detail.Summary),
                null),
            new("POS", "POS", 52, ReadOnly: true, IsCheckbox: false, IsAutoAccent: false,
                r => r.Detail.Summary.Pos1,
                r => RosterSchema.PositionNames[Math.Clamp(r.Detail.Summary.Pos1, 0, 4)],
                null)
        };

        switch (_activeView)
        {
            case 0: // SEASON STATS / PLAYOFF STATS
                if (_isPlayoffs)
                {
                    cols.Add(new("GP", "GP", 46, true, false, false,
                        r => r.CurrentSeason != null ? r.CurrentSeason.GetField(RosterSchema.StatGP) : 0,
                        r => r.CurrentSeason != null ? r.CurrentSeason.GetField(RosterSchema.StatGP).ToString() : "0",
                        null));
                }
                else
                {
                    cols.Add(StatIntCol("GP", "GP", 46, RosterSchema.StatGP, 0, 127));
                }
                cols.Add(StatIntCol("GS", "GS", 46, RosterSchema.StatGS, 0, 127));
                cols.Add(new("PPG", "PPG", 56, true, false, true,
                    r => StatPerGame(r, RosterSchema.StatPTS),
                    r => StatPerGame(r, RosterSchema.StatPTS).ToString("0.0"),
                    null));
                cols.Add(StatPgCol("ORPG", "ORPG", 56, "OREB", r => StatPerGame(r, RosterSchema.StatORB)));
                cols.Add(StatPgCol("DRPG", "DRPG", 56, "DREB", r => StatPerGame(r, RosterSchema.StatDRB)));
                cols.Add(new("RPG", "RPG", 56, true, false, true,
                    r => StatPerGame(r, RosterSchema.StatORB) + StatPerGame(r, RosterSchema.StatDRB),
                    r => (StatPerGame(r, RosterSchema.StatORB) + StatPerGame(r, RosterSchema.StatDRB)).ToString("0.0"),
                    null));
                cols.Add(StatPgCol("APG",  "APG",  54, "AST",  r => StatPerGame(r, RosterSchema.StatAST)));
                cols.Add(StatPgCol("SPG",  "SPG",  54, "STL",  r => StatPerGame(r, RosterSchema.StatSTL)));
                cols.Add(StatPgCol("BPG",  "BPG",  54, "BLK",  r => StatPerGame(r, RosterSchema.StatBLK)));
                cols.Add(StatPgCol("TOPG", "TOPG", 56, "TOV",  r => StatPerGame(r, RosterSchema.StatTOV)));
                cols.Add(StatPgCol("FGM",  "FGM",  54, "FGM",  r => StatPerGame(r, RosterSchema.StatFGM)));
                cols.Add(StatPgCol("FGA",  "FGA",  54, "FGA",  r => StatPerGame(r, RosterSchema.StatFGA)));
                cols.Add(StatPctCol("FGPCT", "FG%", 58, RosterSchema.StatFGM, RosterSchema.StatFGA));
                cols.Add(StatPgCol("3PM",  "3PM",  54, "3PM",  r => StatPerGame(r, RosterSchema.Stat3PM)));
                cols.Add(StatPgCol("3PA",  "3PA",  54, "3PA",  r => StatPerGame(r, RosterSchema.Stat3PA)));
                cols.Add(StatPctCol("3PPCT", "3P%", 58, RosterSchema.Stat3PM, RosterSchema.Stat3PA));
                cols.Add(StatPgCol("FTM",  "FTM",  54, "FTM",  r => StatPerGame(r, RosterSchema.StatFTM)));
                cols.Add(StatPgCol("FTA",  "FTA",  54, "FTA",  r => StatPerGame(r, RosterSchema.StatFTA)));
                cols.Add(StatPctCol("FTPCT", "FT%", 58, RosterSchema.StatFTM, RosterSchema.StatFTA));
                cols.Add(StatPgCol("MPG",  "MPG",  56, "MIN",  r => StatPerGame(r, RosterSchema.StatMIN)));
                cols.Add(StatPgCol("PF",   "PF",   50, "PF",   r => StatPerGame(r, RosterSchema.StatPF)));
                cols.Add(StatIntCol("PM", "+/-", 56, RosterSchema.StatPlusMinus, -30000, 30000));
                break;

            case 2: // VITALS & OVR
                cols.Add(new("OVR", "OVR", 62, false, false, true,
                    r => (int)r.Detail.RawBytes[RosterSchema.OffOverall],
                    r => (int)r.Detail.RawBytes[RosterSchema.OffOverall],
                    (r, v) => { if (TryInt(v, 25, 99, out int n)) { r.Detail.RawBytes[RosterSchema.OffOverall] = (byte)n; r.Detail.Summary.Ovr = n; } }));
                cols.Add(BitIntCol("NUM", "#", 46, RosterSchema.FldJerseyNumber, 0, 99));
                cols.Add(new("AGE", "Age", 50, true, false, false,
                    r => ComputeAge(r), r => ComputeAge(r), null));
                cols.Add(new("HT", "Height", 64, true, false, false,
                    r => r.Detail.HeightCm, r => RosterSchema.FormatHeight(r.Detail.HeightCm).Split(' ')[0], null));
                cols.Add(new("WT", "Weight", 62, false, false, false,
                    r => (int)Math.Round(BinaryPrimitives.ReadSingleLittleEndian(r.Detail.RawBytes.AsSpan(RosterSchema.OffWeightLbs, 4))),
                    r => (int)Math.Round(BinaryPrimitives.ReadSingleLittleEndian(r.Detail.RawBytes.AsSpan(RosterSchema.OffWeightLbs, 4))),
                    (r, v) => { if (TryInt(v, 120, 400, out int n)) BinaryPrimitives.WriteSingleLittleEndian(r.Detail.RawBytes.AsSpan(RosterSchema.OffWeightLbs, 4), n); }));
                cols.Add(BitIntCol("YPRO", "Yrs Pro", 62, RosterSchema.FldYearsPro, 0, 31));
                cols.Add(BitIntCol("PKS",  "Peak S",  58, RosterSchema.FldPeakStart, 18, 50));
                cols.Add(BitIntCol("PKE",  "Peak E",  58, RosterSchema.FldPeakEnd, 18, 55));
                cols.Add(BitIntCol("MINP", "MinPot",  60, RosterSchema.FldMinPotential, 25, 99));
                cols.Add(BitIntCol("MAXP", "MaxPot",  60, RosterSchema.FldMaxPotential, 25, 99));
                cols.Add(BitIntCol("BOOM", "Boom%",   58, RosterSchema.FldBoomPercent, 0, 100));
                cols.Add(BitIntCol("BUST", "Bust%",   58, RosterSchema.FldBustPercent, 0, 100));
                cols.Add(BitIntCol("LOY",  "Loyalty", 62, RosterSchema.FldLoyalty, 0, 100));
                cols.Add(BitIntCol("WIN",  "PlayWin", 64, RosterSchema.FldPlayForWinner, 0, 100));
                cols.Add(BitIntCol("FIN",  "FinSec",  58, RosterSchema.FldFinancialSec, 0, 100));
                cols.Add(BitBoolCol("RET", "Retire",  56, RosterSchema.FldMustRetireNextYear));
                break;

            case 3: // ATTRIBUTES (by selected group)
                cols.Add(new("OVR", "OVR", 62, false, false, true,
                    r => (int)r.Detail.RawBytes[RosterSchema.OffOverall],
                    r => (int)r.Detail.RawBytes[RosterSchema.OffOverall],
                    (r, v) => { if (TryInt(v, 25, 99, out int n)) { r.Detail.RawBytes[RosterSchema.OffOverall] = (byte)n; r.Detail.Summary.Ovr = n; } }));
                foreach (var a in RosterSchema.Attributes.Where(x => x.Group == _subGroupFilter))
                {
                    int idx = a.Index;
                    string shortHdr = ShortAttrHeader(a.Name);
                    cols.Add(new($"A_{idx}", shortHdr, Math.Clamp(shortHdr.Length * 7 + 18, 56, 104), false, false, false,
                        r => RosterSchema.DecodeAttribute(r.Detail.RawBytes[RosterSchema.OffAttributes + idx]),
                        r => RosterSchema.DecodeAttribute(r.Detail.RawBytes[RosterSchema.OffAttributes + idx]),
                        (r, v) => { if (TryInt(v, 25, 99, out int n)) r.Detail.RawBytes[RosterSchema.OffAttributes + idx] = RosterSchema.EncodeAttribute(n); }));
                }
                break;

            case 4: // TENDENCIES (by selected group)
                foreach (var t in RosterSchema.Tendencies.Where(x => x.Group == _subGroupFilter))
                {
                    int idx = t.Index;
                    string shortHdr = ShortAttrHeader(t.Name);
                    cols.Add(new($"T_{idx}", shortHdr, Math.Clamp(shortHdr.Length * 7 + 18, 56, 108), false, false, false,
                        r => (int)r.Detail.RawBytes[RosterSchema.OffTendencies + idx],
                        r => (int)r.Detail.RawBytes[RosterSchema.OffTendencies + idx],
                        (r, v) => { if (TryInt(v, 0, 99, out int n)) r.Detail.RawBytes[RosterSchema.OffTendencies + idx] = (byte)n; }));
                }
                break;

            case 5: // CONTRACT
                cols.Add(new("OVR", "OVR", 62, true, false, true,
                    r => r.Detail.Summary.Ovr, r => r.Detail.Summary.Ovr, null));
                cols.Add(BitIntCol("OYRS", "Orig Yrs", 68, RosterSchema.FldOrigContractYrs, 0, 7));
                cols.Add(BitIntCol("YLFT", "Yrs Left", 68, RosterSchema.FldYearsLeft, 0, 7));
                cols.Add(BitIntCol("BIRD", "Bird Yrs", 66, RosterSchema.FldBirdYears, 0, 31));
                cols.Add(BitBoolCol("NTC", "No Trade", 78, RosterSchema.FldNoTrade));
                for (int y = 0; y < RosterSchema.ContractYearCount; y++)
                {
                    int yr = y;
                    cols.Add(new($"W{yr}", $"Year {yr + 1} ($)", 94, false, false, false,
                        r => RosterSchema.ReadContractWage(r.Detail.RawBytes, yr),
                        r => RosterSchema.ReadContractWage(r.Detail.RawBytes, yr).ToString("N0"),
                        (r, v) =>
                        {
                            string s = (v?.ToString() ?? "").Replace(",", "").Replace(".", "").Replace("$", "").Trim();
                            if (int.TryParse(s, out int amt))
                                RosterSchema.WriteContractWage(r.Detail.RawBytes, yr, Math.Clamp(amt, 0, 200_000_000));
                        }));
                }
                break;
        }

        return cols;
    }

    private static ColSpec BitIntCol(string key, string hdr, int w, BitFieldDef def, int min, int max) =>
        new(key, hdr, w, false, false, false,
            r => RosterSchema.ReadBitField(r.Detail.RawBytes, def),
            r => RosterSchema.ReadBitField(r.Detail.RawBytes, def),
            (r, v) => { if (TryInt(v, min, max, out int n)) RosterSchema.WriteBitField(r.Detail.RawBytes, def, n); });

    private static ColSpec BitBoolCol(string key, string hdr, int w, BitFieldDef def) =>
        new(key, hdr, w, false, true, false,
            r => RosterSchema.ReadBitField(r.Detail.RawBytes, def),
            r => RosterSchema.ReadBitField(r.Detail.RawBytes, def) != 0,
            (r, v) => RosterSchema.WriteBitField(r.Detail.RawBytes, def, v is bool b && b ? 1 : 0));

    private static ColSpec StatIntCol(string key, string hdr, int w, BitFieldDef def, int min, int max) =>
        new(key, hdr, w, false, false, false,
            r => r.CurrentSeason != null ? r.CurrentSeason.GetField(def) : 0,
            r => r.CurrentSeason != null ? r.CurrentSeason.GetField(def).ToString() : "-",
            (r, v) =>
            {
                if (r.CurrentSeason == null) return;
                if (TryInt(v, min, max, out int n))
                {
                    r.CurrentSeason.SetField(def, n);
                    if (r.CurrentSeason.IsPlayoffAggregate) r.CurrentSeason.PlayoffDirty = true;
                }
            });

    private static ColSpec StatPgCol(string key, string hdr, int w, string editKey, Func<TeamRowState, double> getPg) =>
        new(key, hdr, w, false, false, false,
            r => getPg(r),
            r => r.CurrentSeason != null ? getPg(r).ToString("0.0") : "-",
            (r, v) => ApplySeasonPgEdit(r, editKey, v));

    private static ColSpec StatPctCol(string key, string hdr, int w, BitFieldDef madeDef, BitFieldDef attDef) =>
        new(key, hdr, w, true, false, true,
            r => StatPct(r, madeDef, attDef),
            r => r.CurrentSeason != null ? (StatPct(r, madeDef, attDef).ToString("0.0") + "%") : "-",
            null);

    private static double StatPerGame(TeamRowState r, BitFieldDef def)
    {
        var rec = r.CurrentSeason;
        if (rec == null) return 0;
        int gp = rec.GetField(RosterSchema.StatGP);
        return gp > 0 ? rec.GetField(def) / (double)gp : 0;
    }

    private static double StatPct(TeamRowState r, BitFieldDef madeDef, BitFieldDef attDef)
    {
        var rec = r.CurrentSeason;
        if (rec == null) return 0;
        int att = rec.GetField(attDef);
        return att > 0 ? Math.Clamp(rec.GetField(madeDef) * 100.0 / att, 0.0, 100.0) : 0.0;
    }

    private static void ApplySeasonPgEdit(TeamRowState row, string editKey, object? rawVal)
    {
        var rec = row.CurrentSeason;
        if (rec == null) return;
        if (!TryDouble(rawVal, 0, 150, out double pg)) return;

        int gp = rec.GetField(RosterSchema.StatGP);
        if (gp <= 0)
        {
            gp = 1;
            rec.SetField(RosterSchema.StatGP, 1);
        }
        int tot = (int)Math.Round(pg * gp);

        switch (editKey)
        {
            case "OREB": rec.SetField(RosterSchema.StatORB, tot); break;
            case "DREB": rec.SetField(RosterSchema.StatDRB, tot); break;
            case "AST":  rec.SetField(RosterSchema.StatAST, tot); break;
            case "STL":  rec.SetField(RosterSchema.StatSTL, tot); break;
            case "BLK":  rec.SetField(RosterSchema.StatBLK, tot); break;
            case "TOV":  rec.SetField(RosterSchema.StatTOV, tot); break;
            case "MIN":  rec.SetField(RosterSchema.StatMIN, tot); break;
            case "PF":   rec.SetField(RosterSchema.StatPF,  tot); break;
            case "FGA":
            {
                int tpa = Math.Min(rec.GetField(RosterSchema.Stat3PA), tot);
                int twoPa = tot - tpa;
                int tpm = Math.Min(rec.GetField(RosterSchema.Stat3PM), tpa);
                int twoPm = Math.Min(Math.Max(0, rec.GetField(RosterSchema.StatFGM) - rec.GetField(RosterSchema.Stat3PM)), twoPa);
                rec.SetField(RosterSchema.StatFGA, tot);
                rec.SetField(RosterSchema.Stat3PA, tpa);
                rec.SetField(RosterSchema.Stat3PM, tpm);
                rec.SetField(RosterSchema.StatFGM, twoPm + tpm);
                RecalcPts(rec);
                break;
            }
            case "3PA":
            {
                int oldTpa = rec.GetField(RosterSchema.Stat3PA);
                int twoPa = Math.Max(0, rec.GetField(RosterSchema.StatFGA) - oldTpa);
                int oldTpm = rec.GetField(RosterSchema.Stat3PM);
                int twoPm = Math.Max(0, rec.GetField(RosterSchema.StatFGM) - oldTpm);
                int newTpm = Math.Min(oldTpm, tot);
                rec.SetField(RosterSchema.Stat3PA, tot);
                rec.SetField(RosterSchema.StatFGA, twoPa + tot);
                if (newTpm != oldTpm)
                {
                    rec.SetField(RosterSchema.Stat3PM, newTpm);
                    rec.SetField(RosterSchema.StatFGM, twoPm + newTpm);
                    RecalcPts(rec);
                }
                break;
            }
            case "FGM":
            {
                int tpm = Math.Min(rec.GetField(RosterSchema.Stat3PM), tot);
                int twoPm = tot - tpm;
                int tpa = Math.Max(rec.GetField(RosterSchema.Stat3PA), tpm);
                int twoPa = Math.Max(Math.Max(0, rec.GetField(RosterSchema.StatFGA) - rec.GetField(RosterSchema.Stat3PA)), twoPm);
                rec.SetField(RosterSchema.StatFGM, tot);
                rec.SetField(RosterSchema.Stat3PM, tpm);
                rec.SetField(RosterSchema.Stat3PA, tpa);
                rec.SetField(RosterSchema.StatFGA, twoPa + tpa);
                RecalcPts(rec);
                break;
            }
            case "3PM":
            {
                int oldTpm = rec.GetField(RosterSchema.Stat3PM);
                int twoPm = Math.Max(0, rec.GetField(RosterSchema.StatFGM) - oldTpm);
                int oldTpa = rec.GetField(RosterSchema.Stat3PA);
                int twoPa = Math.Max(Math.Max(0, rec.GetField(RosterSchema.StatFGA) - oldTpa), twoPm);
                int newTpa = Math.Max(oldTpa, tot);
                rec.SetField(RosterSchema.Stat3PM, tot);
                rec.SetField(RosterSchema.StatFGM, twoPm + tot);
                rec.SetField(RosterSchema.Stat3PA, newTpa);
                rec.SetField(RosterSchema.StatFGA, twoPa + newTpa);
                RecalcPts(rec);
                break;
            }
            case "FTA":
            {
                rec.SetField(RosterSchema.StatFTA, tot);
                if (rec.GetField(RosterSchema.StatFTM) > tot)
                {
                    rec.SetField(RosterSchema.StatFTM, tot);
                    RecalcPts(rec);
                }
                break;
            }
            case "FTM":
            {
                rec.SetField(RosterSchema.StatFTM, tot);
                if (rec.GetField(RosterSchema.StatFTA) < tot)
                    rec.SetField(RosterSchema.StatFTA, tot);
                RecalcPts(rec);
                break;
            }
        }
        if (rec.IsPlayoffAggregate) rec.PlayoffDirty = true;
    }

    private static void RecalcPts(SeasonStatRecord rec)
    {
        int fgm = rec.GetField(RosterSchema.StatFGM);
        int tpm = Math.Min(fgm, rec.GetField(RosterSchema.Stat3PM));
        int ftm = rec.GetField(RosterSchema.StatFTM);
        rec.SetField(RosterSchema.StatPTS, (2 * fgm) + tpm + ftm);
    }

    // =========================================================================
    // GRID RENDER, SORT, INLINE EDIT & SAVE
    // =========================================================================
    private void RebuildGrid()
    {
        if (_activeView == 1)
        {
            RebuildPlayoffTeamStatsGrid();
            return;
        }

        _suppressEvents = true;
        _grid.SuspendLayout();
        _grid.Columns.Clear();
        _grid.Rows.Clear();

        _activeCols = BuildColumnsForView();
        SortRowsInPlace();

        for (int c = 0; c < _activeCols.Count; c++)
        {
            var spec = _activeCols[c];
            string arrow = spec.Key == _sortColKey ? (_sortDesc ? " ▼" : " ▲") : "";
            DataGridViewColumn col = spec.IsCheckbox
                ? new DataGridViewCheckBoxColumn()
                : new DataGridViewTextBoxColumn();
            col.Name = spec.Key;
            col.HeaderText = spec.Header + arrow;
            col.Width = spec.Width;
            col.ReadOnly = spec.ReadOnly;
            col.SortMode = DataGridViewColumnSortMode.Programmatic;
            col.Frozen = c == 0;

            if (c == 0)
            {
                col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
                col.DefaultCellStyle.Font = new Font("Segoe UI", 8.8f, FontStyle.Bold);
                col.DefaultCellStyle.Padding = new Padding(8, 0, 4, 0);
                col.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleLeft;
            }
            else if (spec.IsAutoAccent)
            {
                col.DefaultCellStyle.ForeColor = StatusAmber;
                col.DefaultCellStyle.Font = new Font("Consolas", 9f, FontStyle.Bold);
            }
            else if (spec.ReadOnly)
            {
                col.DefaultCellStyle.ForeColor = TextSecondary;
            }

            _grid.Columns.Add(col);
        }

        foreach (var row in _teamRows)
        {
            int rIdx = _grid.Rows.Add();
            var dgvRow = _grid.Rows[rIdx];
            dgvRow.Tag = row;
            PopulateGridRow(dgvRow, row);
        }

        _grid.ResumeLayout();
        _suppressEvents = false;
    }

    private void RebuildPlayoffTeamStatsGrid()
    {
        _suppressEvents = true;
        _grid.SuspendLayout();
        _grid.Columns.Clear();
        _grid.Rows.Clear();
        _activeCols.Clear();

        var colDefs = new (string Key, string Header, int Width, bool Accent)[]
        {
            ("METRIC", "METRIC / GAME", 214, false),
            ("RES",    "W-L / RES",      88, false),
            ("PTS",    "PTS",            56, true),
            ("OPP",    "OPP",            56, false),
            ("DIFF",   "+/-",            58, true),
            ("OREB",   "OREB",           54, false),
            ("DREB",   "DREB",           54, false),
            ("REB",    "REB",            54, true),
            ("AST",    "AST",            52, false),
            ("STL",    "STL",            52, false),
            ("BLK",    "BLK",            52, false),
            ("TOV",    "TOV",            52, false),
            ("FGM",    "FGM",            54, false),
            ("FGA",    "FGA",            54, false),
            ("FGPCT",  "FG%",            58, true),
            ("3PM",    "3PM",            52, false),
            ("3PA",    "3PA",            52, false),
            ("3PPCT",  "3P%",            58, true),
            ("FTM",    "FTM",            52, false),
            ("FTA",    "FTA",            52, false),
            ("FTPCT",  "FT%",            58, true),
            ("PF",     "PF",             48, false)
        };

        for (int c = 0; c < colDefs.Length; c++)
        {
            var cd = colDefs[c];
            var col = new DataGridViewTextBoxColumn
            {
                Name = cd.Key,
                HeaderText = cd.Header,
                Width = cd.Width,
                ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                Frozen = c == 0
            };
            if (c == 0)
            {
                col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
                col.DefaultCellStyle.Font = new Font("Segoe UI", 8.6f, FontStyle.Bold);
                col.DefaultCellStyle.Padding = new Padding(8, 0, 4, 0);
                col.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleLeft;
            }
            else if (cd.Accent)
            {
                col.DefaultCellStyle.ForeColor = StatusAmber;
                col.DefaultCellStyle.Font = new Font("Consolas", 9f, FontStyle.Bold);
            }
            _grid.Columns.Add(col);
        }

        if (_selectedTeam != null && _playoffRecords.TryGetValue(_selectedTeam.TeamId, out var rec))
        {
            double div = Math.Max(1, rec.Games);
            var tm = rec.TeamTotals;
            var op = rec.OppTotals;

            string FmtSigned(double v, string fmt) => (v > 0 ? "+" : "") + v.ToString(fmt);
            string FmtPct(double v) => (v * 100.0).ToString("0.0") + "%";

            void AddAvgRow(string label, string res, PlayoffTeamStatTotals s, PlayoffTeamStatTotals opp, Color? labelColor = null)
            {
                double diff = (s.Pts - opp.Pts) / div;
                int idx = _grid.Rows.Add(
                    label, res,
                    (s.Pts / div).ToString("0.0"), (opp.Pts / div).ToString("0.0"), FmtSigned(diff, "0.0"),
                    (s.Orb / div).ToString("0.0"), (s.Drb / div).ToString("0.0"), (s.Reb / div).ToString("0.0"),
                    (s.Ast / div).ToString("0.0"), (s.Stl / div).ToString("0.0"), (s.Blk / div).ToString("0.0"), (s.Tov / div).ToString("0.0"),
                    (s.Fgm / div).ToString("0.0"), (s.Fga / div).ToString("0.0"), FmtPct(s.FgPct),
                    (s.Tpm / div).ToString("0.0"), (s.Tpa / div).ToString("0.0"), FmtPct(s.TpPct),
                    (s.Ftm / div).ToString("0.0"), (s.Fta / div).ToString("0.0"), FmtPct(s.FtPct),
                    (s.Pf / div).ToString("0.0"));
                var row = _grid.Rows[idx];
                if (labelColor.HasValue) row.Cells[0].Style.ForeColor = labelColor.Value;
                row.Cells[4].Style.ForeColor = diff >= 0 ? StatusGreen : StatusRed;
            }

            void AddTotRow(string label, string res, PlayoffTeamStatTotals s, PlayoffTeamStatTotals opp, bool? won = null, Color? labelColor = null)
            {
                int diff = s.Pts - opp.Pts;
                int idx = _grid.Rows.Add(
                    label, res,
                    s.Pts.ToString(), opp.Pts.ToString(), (diff > 0 ? "+" : "") + diff,
                    s.Orb.ToString(), s.Drb.ToString(), s.Reb.ToString(),
                    s.Ast.ToString(), s.Stl.ToString(), s.Blk.ToString(), s.Tov.ToString(),
                    s.Fgm.ToString(), s.Fga.ToString(), FmtPct(s.FgPct),
                    s.Tpm.ToString(), s.Tpa.ToString(), FmtPct(s.TpPct),
                    s.Ftm.ToString(), s.Fta.ToString(), FmtPct(s.FtPct),
                    s.Pf.ToString());
                var row = _grid.Rows[idx];
                if (labelColor.HasValue) row.Cells[0].Style.ForeColor = labelColor.Value;
                if (won.HasValue)
                {
                    row.Cells[1].Style.ForeColor = won.Value ? StatusGreen : StatusRed;
                    row.Cells[1].Style.Font = new Font("Consolas", 8.8f, FontStyle.Bold);
                }
                row.Cells[4].Style.ForeColor = diff >= 0 ? StatusGreen : StatusRed;
            }

            AddAvgRow("Team Avg / Game", rec.Display, tm, op, TextPrimary);
            AddAvgRow("Opponent Avg / Game", $"{rec.Losses}-{rec.Wins}", op, tm, TextSecondary);

            double ptDiff = (tm.Pts - op.Pts) / div;
            int diffIdx = _grid.Rows.Add(
                "Differential (+/-)", FmtSigned(ptDiff, "0.0"),
                FmtSigned(ptDiff, "0.0"), FmtSigned(-ptDiff, "0.0"), FmtSigned(ptDiff, "0.0"),
                FmtSigned((tm.Orb - op.Orb) / div, "0.0"), FmtSigned((tm.Drb - op.Drb) / div, "0.0"), FmtSigned((tm.Reb - op.Reb) / div, "0.0"),
                FmtSigned((tm.Ast - op.Ast) / div, "0.0"), FmtSigned((tm.Stl - op.Stl) / div, "0.0"), FmtSigned((tm.Blk - op.Blk) / div, "0.0"), FmtSigned((tm.Tov - op.Tov) / div, "0.0"),
                FmtSigned((tm.Fgm - op.Fgm) / div, "0.0"), FmtSigned((tm.Fga - op.Fga) / div, "0.0"), FmtSigned((tm.FgPct - op.FgPct) * 100.0, "0.0") + "%",
                FmtSigned((tm.Tpm - op.Tpm) / div, "0.0"), FmtSigned((tm.Tpa - op.Tpa) / div, "0.0"), FmtSigned((tm.TpPct - op.TpPct) * 100.0, "0.0") + "%",
                FmtSigned((tm.Ftm - op.Ftm) / div, "0.0"), FmtSigned((tm.Fta - op.Fta) / div, "0.0"), FmtSigned((tm.FtPct - op.FtPct) * 100.0, "0.0") + "%",
                FmtSigned((tm.Pf - op.Pf) / div, "0.0"));
            _grid.Rows[diffIdx].Cells[0].Style.ForeColor = StatusAmber;
            _grid.Rows[diffIdx].Cells[1].Style.ForeColor = ptDiff >= 0 ? StatusGreen : StatusRed;
            _grid.Rows[diffIdx].Cells[4].Style.ForeColor = ptDiff >= 0 ? StatusGreen : StatusRed;

            AddTotRow("Team Totals", $"{rec.Games} GP", tm, op, labelColor: TextPrimary);
            AddTotRow("Opponent Totals", $"{rec.Games} GP", op, tm, labelColor: TextSecondary);

            foreach (var g in rec.GameLog)
            {
                string oppName = _teamNameById.TryGetValue(g.OpponentTeamId, out var nm) ? nm : $"Team {g.OpponentTeamId}";
                string label = $"G{g.GameNumber} {(g.IsHome ? "vs" : "@")} {oppName}";
                AddTotRow(label, g.ResultDisplay, g.Team, g.Opp, won: g.Won, labelColor: TextSecondary);
            }
        }

        _grid.ResumeLayout();
        _suppressEvents = false;
    }

    private void PopulateGridRow(DataGridViewRow dgvRow, TeamRowState state)
    {
        for (int c = 0; c < _activeCols.Count; c++)
        {
            var spec = _activeCols[c];
            dgvRow.Cells[c].Value = spec.GetDisplayValue(state);
            if (_activeView == 0 && state.CurrentSeason == null && !spec.ReadOnly)
                dgvRow.Cells[c].ReadOnly = true;
        }
        dgvRow.Cells[0].Style.ForeColor = state.Dirty ? StatusAmber : TextPrimary;
    }

    private void SortRowsInPlace()
    {
        var spec = _activeCols.FirstOrDefault(c => c.Key == _sortColKey) ?? _activeCols[0];
        _teamRows.Sort((a, b) =>
        {
            object va = spec.GetSortValue(a);
            object vb = spec.GetSortValue(b);
            int cmp = (va, vb) switch
            {
                (double da, double db) => da.CompareTo(db),
                (int ia, int ib) => ia.CompareTo(ib),
                (string sa, string sb) => string.Compare(sa, sb, StringComparison.OrdinalIgnoreCase),
                _ => Comparer<object>.Default.Compare(va, vb)
            };
            if (cmp == 0) cmp = b.Detail.Summary.Ovr.CompareTo(a.Detail.Summary.Ovr);
            return _sortDesc ? -cmp : cmp;
        });
    }

    private void OnGridHeaderClick(object? sender, DataGridViewCellMouseEventArgs e)
    {
        if (_activeView == 1) return;
        if (e.ColumnIndex < 0 || e.ColumnIndex >= _activeCols.Count) return;
        string clickedKey = _activeCols[e.ColumnIndex].Key;
        if (_sortColKey == clickedKey) _sortDesc = !_sortDesc;
        else { _sortColKey = clickedKey; _sortDesc = clickedKey != "NAME"; }
        RebuildGrid();
    }

    private void OnGridDirtyCheckBox(object? sender, EventArgs e)
    {
        if (_grid.IsCurrentCellDirty && _grid.CurrentCell is DataGridViewCheckBoxCell)
            _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
    }

    private void OnGridCellEndEdit(object? sender, DataGridViewCellEventArgs e)
    {
        if (_suppressEvents || _activeView == 1 || e.RowIndex < 0 || e.ColumnIndex < 0) return;
        var dgvRow = _grid.Rows[e.RowIndex];
        if (dgvRow.Tag is not TeamRowState state) return;
        var spec = _activeCols[e.ColumnIndex];
        if (spec.ReadOnly || spec.ApplyEdit == null) return;

        spec.ApplyEdit(state, dgvRow.Cells[e.ColumnIndex].Value);
        state.Dirty = true;

        _suppressEvents = true;
        PopulateGridRow(dgvRow, state);
        _suppressEvents = false;
        UpdateDirtyLabel();
    }

    private void OnGridCellDoubleClick(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.RowIndex >= 0 && e.ColumnIndex == 0)
            OpenSelectedRowInFullEditor();
    }

    private void OpenSelectedRowInFullEditor()
    {
        if (_grid.CurrentCell == null) return;
        int rIdx = _grid.CurrentCell.RowIndex;
        if (rIdx < 0 || rIdx >= _grid.Rows.Count) return;
        if (_grid.Rows[rIdx].Tag is TeamRowState state)
            _onOpenFullPlayer(state.Detail.Summary.Index);
    }

    private void ShowExportDialog()
    {
        if (_teams.Count == 0)
        {
            _lblSaveState.Text = "Muat roster tim terlebih dahulu (klik Refresh).";
            _lblSaveState.ForeColor = StatusAmber;
            return;
        }

        _grid.EndEdit();

        using var dlg = new Form
        {
            Text = _isPlayoffs ? "Export Playoffs Roster" : "Export Team Roster",
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(430, 246),
            BackColor = BgSurface,
            ForeColor = TextPrimary,
            Font = new Font("Segoe UI", 9f)
        };
        dlg.HandleCreated += (_, _) => GdiHelpers.EnableDarkTitleBar(dlg.Handle);

        var lblTeam = new Label
        {
            Text = _isPlayoffs ? "Pilih Tim Playoffs yang Akan Diekspor" : "Pilih Tim yang Akan Diekspor",
            ForeColor = TextSecondary,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(20, 18)
        };
        var cmbTeam = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Location = new Point(20, 40),
            Size = new Size(390, 28),
            BackColor = BgInset,
            ForeColor = TextPrimary,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 9.2f),
            MaxDropDownItems = 16
        };
        int defaultIdx = 0;
        for (int i = 0; i < _teams.Count; i++)
        {
            string extra = _playoffRecords.TryGetValue(_teams[i].TeamId, out var pr)
                ? (_isPlayoffs ? $"  (Playoffs {pr.Display} • {_teams[i].PlayerCount} pemain)" : $"  ({pr.Display} • {_teams[i].PlayerCount} pemain)")
                : $"  ({_teams[i].PlayerCount} pemain)";
            cmbTeam.Items.Add(_teams[i].DisplayLabel + extra);
            if (_selectedTeam != null && _teams[i].Index == _selectedTeam.Index) defaultIdx = i;
        }
        cmbTeam.SelectedIndex = defaultIdx;

        var lblFmt = new Label
        {
            Text = "Format Output",
            ForeColor = TextSecondary,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(20, 82)
        };
        var segFmt = new SegmentedControl
        {
            Location = new Point(20, 104),
            Size = new Size(390, 34),
            Items = new[] { "Excel Workbook (.xlsx)", "CSV Spreadsheet (.csv)" },
            TrackColor = BgInset,
            ActiveFill = Color.FromArgb(29, 78, 216),
            ActiveText = Color.White,
            InactiveText = TextMuted,
            BorderColor = BorderSubtle,
            Font = new Font("Segoe UI", 8.8f, FontStyle.Bold)
        };

        var lblHint = new Label
        {
            Text = _isPlayoffs
                ? "Urutan sheet: 1. Playoff Stats • 2. Team Stats"
                : "Urutan sheet: 1. Season Stats • 2. Team Stats • 3. Vitals & OVR • 4. Attributes • 5. Tendencies • 6. Contract",
            UseMnemonic = false,
            ForeColor = TextMuted,
            Font = new Font("Segoe UI", 7.9f),
            AutoSize = false,
            Location = new Point(20, 146),
            Size = new Size(390, 34)
        };
        segFmt.SelectedIndexChanged += (_, _) =>
        {
            if (_isPlayoffs)
            {
                lblHint.Text = segFmt.SelectedIndex == 0
                    ? "Urutan sheet .xlsx: 1. Playoff Stats • 2. Team Stats (header beku, filter & lebar otomatis)."
                    : "File .csv UTF-8 BOM berisi tabel Playoff Stats dan Team Stats secara rapi.";
            }
            else
            {
                lblHint.Text = segFmt.SelectedIndex == 0
                    ? "Urutan sheet .xlsx: 1. Season Stats • 2. Team Stats • 3. Vitals & OVR • 4. Attributes • 5. Tendencies • 6. Contract."
                    : "File .csv UTF-8 BOM berisi seluruh tabel rapi mulai dari Season Stats, Team Stats, Vitals & OVR, Attributes, Tendencies, hingga Contract.";
            }
        };

        var btnCancel = new ModernButton
        {
            Text = "Batal",
            Size = new Size(88, 34),
            Location = new Point(220, 194),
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
            Location = new Point(314, 194),
            CornerRadius = 8,
            FillColor = AccentBtn,
            HoverColor = AccentBtnHov,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 8.6f, FontStyle.Bold)
        };
        btnGo.Click += (_, _) => { dlg.DialogResult = DialogResult.OK; dlg.Close(); };

        dlg.Controls.AddRange(new Control[] { lblTeam, cmbTeam, lblFmt, segFmt, lblHint, btnCancel, btnGo });
        dlg.AcceptButton = null;

        if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;

        var chosenTeam = _teams[Math.Clamp(cmbTeam.SelectedIndex, 0, _teams.Count - 1)];
        var format = segFmt.SelectedIndex == 0 ? RosterExportFormat.Xlsx : RosterExportFormat.Csv;

        // Use in-memory rows (including any edits) if exporting the currently loaded team; otherwise load fresh from NBA2K23
        List<RosterPlayerDetail> exportDetails;
        if (_selectedTeam != null && chosenTeam.Index == _selectedTeam.Index && _teamRows.Count > 0)
        {
            exportDetails = _teamRows.Select(r => r.Detail).ToList();
        }
        else
        {
            exportDetails = new List<RosterPlayerDetail>();
            var teamSummaries = _allPlayers
                .Where(p => p.Group == RosterPlayerGroup.Team && p.TeamIndex == chosenTeam.Index)
                .ToList();
            foreach (var s in teamSummaries)
            {
                var d = _roster.LoadPlayerDetail(s);
                if (d != null)
                {
                    if (_isPlayoffs && _playoffStatsByUid.TryGetValue(s.UniqueId, out var poStats))
                        d.PlayoffStats = poStats;
                    exportDetails.Add(d);
                }
            }
        }

        if (exportDetails.Count == 0)
        {
            _lblSaveState.Text = $"Tidak ada pemain ditemukan di {chosenTeam.FullName}.";
            _lblSaveState.ForeColor = StatusAmber;
            return;
        }

        string ext = format == RosterExportFormat.Xlsx ? "xlsx" : "csv";
        string safeTeam = TeamRosterExporter.SanitizeFileName(chosenTeam.FullName);
        string suffix = _isPlayoffs ? "Playoffs_Roster" : "Roster";
        using var sfd = new SaveFileDialog
        {
            Title = _isPlayoffs ? $"Export {chosenTeam.FullName} Playoffs Roster" : $"Export {chosenTeam.FullName} Roster",
            Filter = format == RosterExportFormat.Xlsx
                ? "Excel Workbook (*.xlsx)|*.xlsx"
                : "CSV Spreadsheet (*.csv)|*.csv",
            DefaultExt = ext,
            FileName = $"{safeTeam}_{suffix}_{DateTime.Now:yyyyMMdd}.{ext}"
        };

        if (sfd.ShowDialog(FindForm()) != DialogResult.OK) return;

        try
        {
            PlayoffTeamRecord? poRec = _playoffRecords.TryGetValue(chosenTeam.TeamId, out var pr) ? pr : null;
            TeamRosterExporter.ExportTeam(chosenTeam, exportDetails, sfd.FileName, format, _isPlayoffs, poRec, _teamNameById);
            string fname = Path.GetFileName(sfd.FileName);
            _lblSaveState.Text = $"Export sukses: {fname}";
            _lblSaveState.ForeColor = StatusGreen;
            _onStatusLog($"[{(_isPlayoffs ? "PlayoffsRoster" : "TeamRoster")}] Export {chosenTeam.FullName} ({exportDetails.Count} pemain) -> {sfd.FileName}", StatusGreen);
        }
        catch (Exception ex)
        {
            _lblSaveState.Text = $"Gagal export: {ex.Message}";
            _lblSaveState.ForeColor = StatusRed;
            _onStatusLog($"[TeamRoster] Gagal export: {ex.Message}", StatusRed);
        }
    }

    private void SaveDirtyTeamRows()
    {
        _grid.EndEdit();
        var dirtyRows = _teamRows.Where(r => r.Dirty).ToList();
        if (dirtyRows.Count == 0)
        {
            _lblSaveState.Text = "Tidak ada perubahan untuk disimpan.";
            _lblSaveState.ForeColor = TextMuted;
            return;
        }

        var (batchOk, batchMsg) = _roster.SavePlayersBatch(dirtyRows.Select(r => r.Detail).ToList());
        int saved = batchOk ? dirtyRows.Count : 0;
        string? lastErr = batchOk ? null : batchMsg;
        if (batchOk)
            foreach (var row in dirtyRows) row.Dirty = false;

        if (_isPlayoffs && saved > 0)
            _roster.LoadPlayoffStats(out _playoffStatsByUid, out _playoffRecords);

        _suppressEvents = true;
        if (_activeView == 1)
        {
            RebuildPlayoffTeamStatsGrid();
        }
        else
        {
            foreach (DataGridViewRow dgvRow in _grid.Rows)
                if (dgvRow.Tag is TeamRowState st) PopulateGridRow(dgvRow, st);
        }
        _suppressEvents = false;

        if (lastErr == null)
        {
            _lblSaveState.Text = _roster.IsFileMode
                ? $"{saved} pemain disimpan ke {Path.GetFileName(_roster.ActiveSource.FilePath)}!"
                : $"{saved} pemain disimpan ke NBA2K23!";
            _lblSaveState.ForeColor = StatusGreen;
            _onStatusLog($"[TeamRoster] {_selectedTeam?.FullName}: {batchMsg}", StatusGreen);
        }
        else
        {
            _lblSaveState.Text = lastErr;
            _lblSaveState.ForeColor = StatusRed;
            _onStatusLog($"[TeamRoster] Gagal menyimpan: {lastErr}", StatusRed);
        }
    }

    // =========================================================================
    // SMALL HELPERS
    // =========================================================================
    private static string ShortPlayerName(RosterPlayerSummary s)
    {
        if (string.IsNullOrWhiteSpace(s.FirstName)) return s.LastName;
        return $"{s.FirstName[0]}. {s.LastName}";
    }

    private static int ComputeAge(TeamRowState r)
    {
        int by = RosterSchema.ReadBitField(r.Detail.RawBytes, RosterSchema.FldBirthYear);
        int ry = RosterSchema.ReadBitField(r.Detail.RawBytes, RosterSchema.FldRosterYear);
        int refYr = ry >= 1950 ? ry : (r.CurrentSeason?.Year is >= 2000 and <= 2100 ? r.CurrentSeason.Year : 2023);
        int age = refYr - by;
        return age is >= 14 and <= 80 ? age : 0;
    }

    private static string ShortAttrHeader(string name) => name
        .Replace("Durability - ", "Dur ")
        .Replace("Three-Point Shot", "3PT Shot")
        .Replace("Mid-Range Shot", "Mid Shot")
        .Replace("Offensive Consistency", "Off Cons")
        .Replace("Defensive Consistency", "Def Cons")
        .Replace("Offensive Rebound", "Off Reb")
        .Replace("Defensive Rebound", "Def Reb")
        .Replace("Perimeter Defense", "Perim Def")
        .Replace("Interior Defense", "Int Def")
        .Replace("Lateral Quickness", "Lat Quick")
        .Replace("Pass Perception", "Pass Perc")
        .Replace("Help Defense IQ", "Help Def")
        .Replace("Speed With Ball", "Spd w/Ball")
        .Replace("Standing Dunk", "Stand Dunk")
        .Replace("Driving Dunk", "Drive Dunk")
        .Replace("Driving Layup", "Layup");

    private static bool TryInt(object? val, int min, int max, out int result)
    {
        string s = (val?.ToString() ?? "").Trim();
        if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ||
            int.TryParse(s, NumberStyles.Integer, CultureInfo.CurrentCulture, out n))
        {
            result = Math.Clamp(n, min, max);
            return true;
        }
        result = 0;
        return false;
    }

    private static bool TryDouble(object? val, double min, double max, out double result)
    {
        string s = (val?.ToString() ?? "").Trim().Replace(',', '.');
        if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
        {
            result = Math.Clamp(d, min, max);
            return true;
        }
        result = 0;
        return false;
    }
}

using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace NBA2K23ShotTrainer;

public enum RosterPlayerGroup
{
    Team,
    FreeAgency,
    DraftClass,
    Unassigned
}

public sealed record RosterTeamInfo(
    int Index,
    int TeamId,
    string City,
    string Name,
    long Address,
    int PlayerCount)
{
    public string FullName => string.IsNullOrWhiteSpace(City) ? Name : $"{City} {Name}";
    public string DisplayLabel => $"{TeamId} - {FullName}";
}

public sealed class RosterPlayerSummary
{
    public int Index { get; init; }
    public long Address { get; init; }
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string Nickname { get; set; } = string.Empty;
    public int Ovr { get; set; }
    public int Pos1 { get; set; }
    public int Pos2 { get; set; }
    public int Jersey { get; set; }
    public int TeamIndex { get; set; } = -1;
    public string TeamName { get; set; } = string.Empty;
    public RosterPlayerGroup Group { get; set; }
    public int PhotoId { get; set; }
    public int ActionShotId { get; set; }
    public int GraphicId { get; set; }
    public int UniqueId { get; set; }

    public string FullName => $"{FirstName} {LastName}".Trim();
    public string PosDisplay => Pos2 <= 4 && Pos2 != Pos1
        ? $"{RosterSchema.PositionNames[Pos1]}/{RosterSchema.PositionNames[Pos2]}"
        : RosterSchema.PositionNames[Math.Clamp(Pos1, 0, 4)];
}

public sealed class SeasonStatRecord
{
    public int SlotIndex { get; init; } // 0 = Current Year, 1 = Current Year - 1, ...
    public int TableIndex { get; init; } // Official Stats ID
    public long Address { get; init; }
    public byte[] RawBytes { get; init; } = new byte[RosterSchema.SeasonStatsStride];
    public bool IsPlayoffAggregate { get; init; }
    public bool PlayoffDirty { get; set; }
    public List<long> PlayoffBoxLineAddrs { get; } = new();

    public int TeamId
    {
        get => BinaryPrimitives.ReadUInt16LittleEndian(RawBytes.AsSpan(0, 2));
        set => BinaryPrimitives.WriteUInt16LittleEndian(RawBytes.AsSpan(0, 2), (ushort)Math.Clamp(value, 0, 65535));
    }

    public int Jersey
    {
        get => RawBytes[4];
        set => RawBytes[4] = (byte)Math.Clamp(value, 0, 99);
    }

    public int Year
    {
        get => 1900 + RawBytes[5];
        set => RawBytes[5] = (byte)Math.Clamp(value - 1900, 0, 255);
    }

    public string HistoryLabel
    {
        get
        {
            string rel = SlotIndex == 0 ? "Current Year" : $"Current Year - {SlotIndex}";
            string yr = Year >= 1940 && Year <= 2100 ? $" ({Year - 1}-{Year % 100:D2})" : "";
            return rel + yr;
        }
    }

    public int GetField(BitFieldDef def) => RosterSchema.ReadBitField(RawBytes, def);
    public void SetField(BitFieldDef def, int value) => RosterSchema.WriteBitField(RawBytes, def, value);
}

public sealed class RosterPlayerDetail
{
    public RosterPlayerSummary Summary { get; init; } = null!;
    public byte[] RawBytes { get; init; } = new byte[RosterSchema.PlayerStride];
    public long BodyAddress { get; init; }
    public double HeightCm { get; set; }
    public double WingspanCm { get; set; }
    public List<SeasonStatRecord> Seasons { get; init; } = new();
    public SeasonStatRecord? PlayoffStats { get; set; }
}

public readonly record struct PlayoffTeamStatTotals(
    int Pts, int Orb, int Drb, int Ast, int Stl, int Blk, int Tov,
    int Fgm, int Fga, int Tpm, int Tpa, int Ftm, int Fta, int Pf)
{
    public int Reb => Orb + Drb;
    public double FgPct => Fga > 0 ? Math.Clamp(Fgm / (double)Fga, 0.0, 1.0) : 0.0;
    public double TpPct => Tpa > 0 ? Math.Clamp(Tpm / (double)Tpa, 0.0, 1.0) : 0.0;
    public double FtPct => Fta > 0 ? Math.Clamp(Ftm / (double)Fta, 0.0, 1.0) : 0.0;

    public PlayoffTeamStatTotals Add(in PlayoffTeamStatTotals o) => new(
        Pts + o.Pts, Orb + o.Orb, Drb + o.Drb, Ast + o.Ast, Stl + o.Stl, Blk + o.Blk, Tov + o.Tov,
        Fgm + o.Fgm, Fga + o.Fga, Tpm + o.Tpm, Tpa + o.Tpa, Ftm + o.Ftm, Fta + o.Fta, Pf + o.Pf);
}

public sealed record PlayoffGameTeamLine(
    int GameNumber,
    bool IsHome,
    int OpponentTeamId,
    PlayoffTeamStatTotals Team,
    PlayoffTeamStatTotals Opp)
{
    public bool Won => Team.Pts > Opp.Pts;
    public int Diff => Team.Pts - Opp.Pts;
    public string ResultDisplay => $"{(Won ? "W" : "L")} {Team.Pts}-{Opp.Pts}";
}

public sealed class PlayoffTeamRecord
{
    public int TeamId { get; }
    public int Wins { get; set; }
    public int Losses { get; set; }
    public PlayoffTeamStatTotals TeamTotals { get; set; }
    public PlayoffTeamStatTotals OppTotals { get; set; }
    public List<PlayoffGameTeamLine> GameLog { get; } = new();

    public PlayoffTeamRecord(int teamId, int wins = 0, int losses = 0)
    {
        TeamId = teamId;
        Wins = wins;
        Losses = losses;
    }

    public int Games => Wins + Losses;
    public string Display => $"{Wins}-{Losses}";
}

public sealed class RosterEngine : IDisposable
{
    private const long RosterDirDefaultRva = 0x6CB9420;
    private const long SeasonGlobalPtrRva  = 0x6CB8438; // g_Season* (Schedule +0x28, BoxScoreStatBank +0x1B6B4)
    private const long CreatedPoolPtrRva   = 0x6CB83B0; // g_CreatedPlayerPool* (500 x 0x678: PLAYERDATA + APPEARANCEDATA @ +0x4F0)
    private const int  CreatedPlayerStride = 0x678;
    private const int RosterDirEntrySize   = 0x20;
    private const int RosterDirScanCount   = 64;

    private IntPtr _hProcess = IntPtr.Zero;
    private int _pid;
    private long _modBase;
    private long _modEnd;
    private SaveFileSession? _fileSession;

    public SaveSourceInfo ActiveSource { get; private set; } = new(SaveSourceKind.LiveMemory, "Live Memory (NBA2K23.exe)", string.Empty);
    public bool IsFileMode => ActiveSource.Kind != SaveSourceKind.LiveMemory;

    public long PlayerTableAddr { get; private set; }
    public int PlayerCount { get; private set; }
    public long TeamTableAddr { get; private set; }
    public int TeamCount { get; private set; }
    public long SeasonStatsAddr { get; private set; }
    public int SeasonStatsCount { get; private set; }

    public bool IsConnected => IsFileMode ? _fileSession != null : (_hProcess != IntPtr.Zero && IsProcessAlive());

    public void SetSource(SaveSourceInfo source)
    {
        ActiveSource = source;
        _fileSession = null;
    }

    public (bool Success, string Message) RefreshRoster(
        out List<RosterPlayerSummary> players,
        out List<RosterTeamInfo> teams)
    {
        players = new List<RosterPlayerSummary>();
        teams = new List<RosterTeamInfo>();

        if (IsFileMode)
        {
            try
            {
                _fileSession = SaveFileSession.Open(ActiveSource.FilePath, ActiveSource.Kind);
                var (fp, ft) = _fileSession.ReadAllSummaries();
                players = fp;
                teams = ft;
                return (true, $"File dimuat: {ActiveSource.DisplayLabel} ({players.Count} pemain{(teams.Count > 0 ? $", {teams.Count} tim" : "")}).");
            }
            catch (Exception ex)
            {
                _fileSession = null;
                return (false, $"Gagal memuat {Path.GetFileName(ActiveSource.FilePath)}: {ex.Message}");
            }
        }

        if (!EnsureProcess(out string err))
            return (false, err);

        if (!ResolveRosterTables(out string tblErr))
            return (false, tblErr);

        var teamMap = new Dictionary<long, RosterTeamInfo>();
        var teamByIdx = new Dictionary<int, RosterTeamInfo>();

        if (TeamTableAddr != 0 && TeamCount > 0 && TeamCount <= 512)
        {
            byte[] tBuf = new byte[TeamCount * RosterSchema.TeamStride];
            if (ReadBytes(TeamTableAddr, tBuf))
            {
                for (int i = 0; i < TeamCount; i++)
                {
                    int off = i * RosterSchema.TeamStride;
                    ReadOnlySpan<byte> span = tBuf.AsSpan(off, RosterSchema.TeamStride);
                    string name = RosterSchema.ReadUtf16(span.Slice(RosterSchema.OffTeamName, 40));
                    string city = RosterSchema.ReadUtf16(span.Slice(RosterSchema.OffTeamCity, 40));
                    if (string.IsNullOrWhiteSpace(name)) continue;

                    int tid = span[RosterSchema.OffTeamId];
                    long addr = TeamTableAddr + i * (long)RosterSchema.TeamStride;

                    var info = new RosterTeamInfo(i, tid, city, name, addr, 0);
                    teamMap[addr] = info;
                    teamByIdx[i] = info;
                }
            }
        }

        int count = Math.Clamp(PlayerCount, 0, 8000);
        byte[] pBuf = new byte[count * RosterSchema.PlayerStride];
        if (!ReadBytes(PlayerTableAddr, pBuf))
            return (false, "Gagal membaca PlayerTable dari NBA2K23.exe. Pastikan roster/MyLeague sudah dimuat.");

        var activeTeamPlayerCounts = new Dictionary<int, int>();

        for (int i = 0; i < count; i++)
        {
            int off = i * RosterSchema.PlayerStride;
            ReadOnlySpan<byte> span = pBuf.AsSpan(off, RosterSchema.PlayerStride);
            string last = RosterSchema.ReadUtf16(span.Slice(RosterSchema.OffLastName, 40));
            string first = RosterSchema.ReadUtf16(span.Slice(RosterSchema.OffFirstName, 40));
            if (string.IsNullOrWhiteSpace(last) && string.IsNullOrWhiteSpace(first))
                continue;

            string nick = RosterSchema.ReadUtf16(span.Slice(RosterSchema.OffNickname, 32));
            long tPtr = BinaryPrimitives.ReadInt64LittleEndian(span.Slice(RosterSchema.OffTeamPtr, 8));
            int cachedOvr = span[RosterSchema.OffOverall];
            int ovr = RosterSchema.EstimateOvrIfZero(span);
            int pos1 = RosterSchema.ReadBitField(span, RosterSchema.FldPos1);
            int pos2 = RosterSchema.ReadBitField(span, RosterSchema.FldPos2);
            int jersey = RosterSchema.ReadBitField(span, RosterSchema.FldJerseyNumber);
            bool isDraftProspect = RosterSchema.ReadBitField(span, RosterSchema.FldIsDraftProspect) != 0;
            short metaB2 = BinaryPrimitives.ReadInt16LittleEndian(span.Slice(RosterSchema.OffDraftedTeamId, 2));
            short metaB8 = BinaryPrimitives.ReadInt16LittleEndian(span.Slice(RosterSchema.OffPortraitTeamId, 2));
            int photoId = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(RosterSchema.OffPhotoId, 2));
            int actionShotId = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(RosterSchema.OffActionShotId, 2));
            int graphicId = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(RosterSchema.OffGraphicId, 2));
            int uniqueId = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(RosterSchema.OffPlayerUniqueId, 2));
            int sal1 = RosterSchema.ReadContractWage(span, 0);

            int teamIdx = -1;
            string teamName = string.Empty;
            RosterPlayerGroup group;

            if (isDraftProspect)
            {
                group = RosterPlayerGroup.DraftClass;
                teamName = "Draft Class";
            }
            else if (tPtr != 0 && teamMap.TryGetValue(tPtr, out var tInfo))
            {
                teamIdx = tInfo.Index;
                teamName = tInfo.FullName;
                group = RosterPlayerGroup.Team;
                activeTeamPlayerCounts[teamIdx] = activeTeamPlayerCounts.GetValueOrDefault(teamIdx) + 1;
            }
            else if (cachedOvr > 0 && metaB8 < 100 && (metaB2 >= 0 || sal1 == 0))
            {
                group = RosterPlayerGroup.FreeAgency;
                teamName = "Free Agency";
            }
            else
            {
                group = RosterPlayerGroup.Unassigned;
                teamName = "Unassigned";
            }

            players.Add(new RosterPlayerSummary
            {
                Index = i,
                Address = PlayerTableAddr + i * (long)RosterSchema.PlayerStride,
                FirstName = first,
                LastName = last,
                Nickname = nick,
                Ovr = ovr,
                Pos1 = Math.Clamp(pos1, 0, 4),
                Pos2 = Math.Clamp(pos2, 0, 5),
                Jersey = jersey,
                TeamIndex = teamIdx,
                TeamName = teamName,
                Group = group,
                PhotoId = photoId,
                ActionShotId = actionShotId,
                GraphicId = graphicId,
                UniqueId = uniqueId
            });
        }

        foreach (var kv in teamByIdx.OrderBy(x => x.Key))
        {
            int pCnt = activeTeamPlayerCounts.GetValueOrDefault(kv.Key);
            if (kv.Key < 30 || pCnt > 0)
                teams.Add(kv.Value with { PlayerCount = pCnt });
        }

        return (true, $"Roster dimuat: {players.Count} pemain, {teams.Count} tim.");
    }

    public RosterPlayerDetail? LoadPlayerDetail(RosterPlayerSummary summary)
    {
        if (IsFileMode)
            return _fileSession?.LoadPlayerDetail(summary);

        if (!IsConnected || summary.Address == 0) return null;

        byte[] raw = new byte[RosterSchema.PlayerStride];
        if (!ReadBytes(summary.Address, raw)) return null;

        long bodyPtr = BinaryPrimitives.ReadInt64LittleEndian(raw.AsSpan(RosterSchema.OffBodyPtr, 8));
        double heightCm = 0;
        double wingspanCm = 0;
        if (bodyPtr > 0x10000 && bodyPtr < 0x7FFFFFFFFFFFL)
        {
            byte[] b4 = new byte[4];
            if (ReadBytes(bodyPtr, b4))
            {
                heightCm = BinaryPrimitives.ReadUInt16LittleEndian(b4.AsSpan(0, 2)) / 100.0;
                wingspanCm = BinaryPrimitives.ReadUInt16LittleEndian(b4.AsSpan(2, 2)) / 100.0;
            }
        }

        // Load all 25 season slots starting at 0x0D4 (slot 0 = Current Year, slot 1 = Current Year - 1, ...)
        var seasons = new List<SeasonStatRecord>();
        if (SeasonStatsAddr != 0 && SeasonStatsCount > 0)
        {
            for (int slot = 0; slot < RosterSchema.SeasonSlotCount; slot++)
            {
                short idx = BinaryPrimitives.ReadInt16LittleEndian(raw.AsSpan(RosterSchema.OffSeasonIdxArray + slot * 2, 2));
                if (idx < 0 || idx >= SeasonStatsCount) continue;

                long sAddr = SeasonStatsAddr + idx * (long)RosterSchema.SeasonStatsStride;
                byte[] sRaw = new byte[RosterSchema.SeasonStatsStride];
                if (!ReadBytes(sAddr, sRaw)) continue;

                seasons.Add(new SeasonStatRecord
                {
                    SlotIndex = slot,
                    TableIndex = idx,
                    Address = sAddr,
                    RawBytes = sRaw
                });
            }
        }

        return new RosterPlayerDetail
        {
            Summary = summary,
            RawBytes = raw,
            BodyAddress = bodyPtr,
            HeightCm = heightCm,
            WingspanCm = wingspanCm,
            Seasons = seasons
        };
    }

    public (bool Success, string Message) SavePlayerDetail(RosterPlayerDetail detail)
    {
        if (IsFileMode)
        {
            if (_fileSession == null) return (false, "File roster belum dimuat.");
            var (ok, msg) = _fileSession.SavePlayerDetail(detail, flushToDisk: true);
            if (ok && ActiveSource.Kind == SaveSourceKind.CreatedPlayers && TrySyncCreatedPlayerToLiveRam(detail))
                return (true, $"{msg} + disinkronkan ke RAM NBA2K23!");
            return (ok, msg);
        }

        if (!IsConnected) return (false, "NBA2K23.exe tidak terhubung.");

        // Clear CachedOverallValid so NBA 2K23 immediately recalculates true OVR from updated attributes
        RosterSchema.WriteBitField(detail.RawBytes, RosterSchema.FldCachedOverallValid, 0);

        if (!WritePlayerSafeRanges(detail.Summary.Address, detail.RawBytes, detail.BodyAddress, detail.HeightCm, detail.WingspanCm, out string writeErr))
            return (false, writeErr);

        // Write all loaded SeasonStats records (stats + awards)
        foreach (var s in detail.Seasons)
        {
            if (s.Address > 0x10000)
                WriteBytes(s.Address, s.RawBytes);
        }

        // Write modified Playoff aggregate stats back across played BOXSCORE_STATLINE entries
        if (detail.PlayoffStats != null && detail.PlayoffStats.PlayoffDirty && detail.PlayoffStats.PlayoffBoxLineAddrs.Count > 0)
        {
            SavePlayoffBoxScores(detail.PlayoffStats);
            detail.PlayoffStats.PlayoffDirty = false;
        }

        // Sync summary for instant sidebar refresh
        detail.Summary.LastName = RosterSchema.ReadUtf16(detail.RawBytes.AsSpan(RosterSchema.OffLastName, 40));
        detail.Summary.FirstName = RosterSchema.ReadUtf16(detail.RawBytes.AsSpan(RosterSchema.OffFirstName, 40));
        detail.Summary.Nickname = RosterSchema.ReadUtf16(detail.RawBytes.AsSpan(RosterSchema.OffNickname, 32));
        detail.Summary.Ovr = RosterSchema.EstimateOvrIfZero(detail.RawBytes);
        detail.Summary.Pos1 = Math.Clamp(RosterSchema.ReadBitField(detail.RawBytes, RosterSchema.FldPos1), 0, 4);
        detail.Summary.Pos2 = Math.Clamp(RosterSchema.ReadBitField(detail.RawBytes, RosterSchema.FldPos2), 0, 5);
        detail.Summary.Jersey = RosterSchema.ReadBitField(detail.RawBytes, RosterSchema.FldJerseyNumber);

        return (true, $"Perubahan untuk {detail.Summary.FullName} berhasil disimpan ke memori NBA2K23.");
    }

    private bool WritePlayerSafeRanges(long playerAddr, byte[] rawBytes, long bodyAddr, double heightCm, double wingspanCm, out string error)
    {
        error = string.Empty;
        // Write ONLY verified pointer-free regions of the 0x4F0 PLAYERDATA struct
        var safeRanges = new (int Offset, int Length)[]
        {
            (0x000, 0x060), // LastName, FirstName, Weight
            (0x06C, 0x00C), // BirthYear/Month/Day, Jersey, PeakStart/End, SeasonHighDefReb
            (0x0B0, 0x004), // CollegeId (From), DraftedTeamId
            (0x0D0, 0x004), // Pos1/2/3, DominantHand, DominantDunkHand
            (0x108, 0x008), // IsoSpin, HotZoneThreeCenter
            (0x138, 0x004), // TwoWayNBADaysLeft
            (0x144, 0x004), // PlayType1..4, PlayInitiator
            (0x154, 0x020), // NameOrder, DraftYear, Highs, ShotJumper/Release/Contested, HotZones, IsoStepback, PostHook/1Step/SpinShot
            (0x17C, 0x004), // PostFade, ShotSpin
            (0x180, 0x068), // Wage1..6, QualifiesForWorldSquad, NickName, JerseyNickName
            (0x208, 0x014), // Loyalty, PlayForWinner, FinancialSec, LayupPackage, ResignStatus, HotZoneThreeRightCenter
            (0x2CC, 0x008), // DunkPackage5..12
            (0x2D8, 0x018), // ForceNonStarter, FreeThrow, IsoHesitation, TripleThreat, DunkPackage13..15, DraftedPick
            (0x310, 0x070), // DraftRound, CachedOverallValid, Contract/Ext, Highs, HotZones, DunkPackage1..4, Sigs
            (RosterSchema.OffOverall, RosterSchema.PlayerStride - RosterSchema.OffOverall), // OVR, 57 Attrs, 99 Tends, Badges
        };

        foreach (var (off, len) in safeRanges)
        {
            if (!WriteBytes(playerAddr + off, rawBytes.AsSpan(off, len)))
            {
                error = $"Gagal menulis blok 0x{off:X3} ke memori NBA2K23.";
                return false;
            }
        }

        if (bodyAddr > 0x10000 && bodyAddr < 0x7FFFFFFFFFFFL && heightCm >= 120 && heightCm <= 260)
        {
            byte[] hw = new byte[4];
            BinaryPrimitives.WriteUInt16LittleEndian(hw.AsSpan(0, 2), (ushort)Math.Clamp((int)Math.Round(heightCm * 100.0), 12000, 26000));
            BinaryPrimitives.WriteUInt16LittleEndian(hw.AsSpan(2, 2), (ushort)Math.Clamp((int)Math.Round(wingspanCm * 100.0), 12000, 28000));
            WriteBytes(bodyAddr, hw);
        }
        return true;
    }

    /// <summary>
    /// If NBA2K23.exe is running with g_CreatedPlayerPool ([MOD + 0x6CB83B0]) loaded in RAM,
    /// mirrors the saved CreatedPlayer slot directly into live RAM (preserving live pointers &amp; clearing CachedOverallValid)
    /// so Create-a-Player reflects edits immediately without restarting the game.
    /// </summary>
    private bool TrySyncCreatedPlayerToLiveRam(RosterPlayerDetail detail)
    {
        if (detail.Summary.Index < 0 || detail.Summary.Index >= 500) return false;
        if (!EnsureProcess(out _)) return false;

        byte[] ptrBuf = new byte[8];
        if (!ReadBytes(_modBase + CreatedPoolPtrRva, ptrBuf)) return false;
        long poolPtr = BinaryPrimitives.ReadInt64LittleEndian(ptrBuf);
        if (poolPtr < 0x10000 || poolPtr > 0x7FFFFFFFFFFFL) return false;

        long slotAddr = poolPtr + detail.Summary.Index * (long)CreatedPlayerStride;
        byte[] liveRaw = new byte[RosterSchema.PlayerStride];
        if (!ReadBytes(slotAddr, liveRaw)) return false;

        // Verify slot's Appearance pointer points to slotAddr + 0x4F0 (exact CREATED_PLAYER layout check)
        long liveAppPtr = BinaryPrimitives.ReadInt64LittleEndian(liveRaw.AsSpan(RosterSchema.OffBodyPtr, 8));
        if (liveAppPtr != slotAddr + RosterSchema.PlayerStride) return false;

        // Merge only edited fields onto liveRaw so unknown flags/accessories/face bitfields in live RAM stay untouched!
        // Copy safe ranges except keep unknown bitfields in 0x318 etc.? Even better: copy our detail.RawBytes's mapped fields
        // onto liveRaw? Wait: detail.RawBytes came from CreatedPlayers file which has exact bitfields for mapped fields,
        // while liveRaw has exact accessories/face/tattoos! Copy ONLY our mapped ranges/bitfields onto liveRaw:
        Buffer.BlockCopy(detail.RawBytes, RosterSchema.OffLastName, liveRaw, RosterSchema.OffLastName, 80); // Last + First
        Buffer.BlockCopy(detail.RawBytes, RosterSchema.OffWeightLbs, liveRaw, RosterSchema.OffWeightLbs, 4);
        Buffer.BlockCopy(detail.RawBytes, RosterSchema.OffNickname, liveRaw, RosterSchema.OffNickname, 64); // Nick + JerseyNick
        liveRaw[RosterSchema.OffOverall] = detail.RawBytes[RosterSchema.OffOverall];
        Buffer.BlockCopy(detail.RawBytes, RosterSchema.OffAttributes, liveRaw, RosterSchema.OffAttributes, RosterSchema.Attributes.Length);
        Buffer.BlockCopy(detail.RawBytes, RosterSchema.OffTendencies, liveRaw, RosterSchema.OffTendencies, RosterSchema.Tendencies.Length);
        for (int i = 0; i < RosterSchema.Badges.Length; i++)
            RosterSchema.SetBadgeLevel(liveRaw, i, RosterSchema.GetBadgeLevel(detail.RawBytes, i));
        foreach (var hz in RosterSchema.HotZones)
            RosterSchema.WriteBitField(liveRaw, hz.Field, RosterSchema.ReadBitField(detail.RawBytes, hz.Field));
        foreach (var sig in RosterSchema.Signatures)
            RosterSchema.WriteBitField(liveRaw, sig.Field, RosterSchema.ReadBitField(detail.RawBytes, sig.Field));
        for (int y = 0; y < RosterSchema.ContractYearCount; y++)
            RosterSchema.WriteContractWage(liveRaw, y, RosterSchema.ReadContractWage(detail.RawBytes, y));

        // Copy mapped Vitals/Contract bitfields
        BitFieldDef[] mappedBits =
        {
            RosterSchema.FldBirthYear, RosterSchema.FldBirthMonth, RosterSchema.FldBirthDay,
            RosterSchema.FldJerseyNumber, RosterSchema.FldPeakStart, RosterSchema.FldPeakEnd,
            RosterSchema.FldPos1, RosterSchema.FldPos2, RosterSchema.FldPos3,
            RosterSchema.FldDomHand, RosterSchema.FldDomDunkHand,
            RosterSchema.FldPlayType1, RosterSchema.FldPlayType2, RosterSchema.FldPlayType3, RosterSchema.FldPlayType4,
            RosterSchema.FldPlayInitiator, RosterSchema.FldNameOrder, RosterSchema.FldDraftYearRaw,
            RosterSchema.FldCreatedNickname, RosterSchema.FldLoyalty, RosterSchema.FldPlayForWinner,
            RosterSchema.FldFinancialSec, RosterSchema.FldForceNonStarter, RosterSchema.FldDraftPick,
            RosterSchema.FldDraftRound, RosterSchema.FldRosterYear, RosterSchema.FldNameShowcase,
            RosterSchema.FldYearsPro, RosterSchema.FldMinPotential, RosterSchema.FldMaxPotential,
            RosterSchema.FldBoomPercent, RosterSchema.FldBustPercent, RosterSchema.FldMustRetireNextYear
        };
        foreach (var bf in mappedBits)
            RosterSchema.WriteBitField(liveRaw, bf, RosterSchema.ReadBitField(detail.RawBytes, bf));

        // Force NBA 2K23 to recalculate live OVR immediately
        RosterSchema.WriteBitField(liveRaw, RosterSchema.FldCachedOverallValid, 0);

        return WritePlayerSafeRanges(slotAddr, liveRaw, liveAppPtr, detail.HeightCm, detail.WingspanCm, out _);
    }

    public (bool Success, string Message) SavePlayersBatch(IReadOnlyList<RosterPlayerDetail> details)
    {
        if (IsFileMode)
            return _fileSession != null
                ? _fileSession.SaveBatch(details)
                : (false, "File roster belum dimuat.");

        int ok = 0;
        string? lastErr = null;
        foreach (var d in details)
        {
            var (s, m) = SavePlayerDetail(d);
            if (s) ok++; else lastErr = m;
        }
        return lastErr == null
            ? (true, $"{ok} pemain disimpan ke NBA2K23!")
            : (false, $"Tersimpan {ok}/{details.Count}: {lastErr}");
    }

    /// <summary>
    /// Reads all played Playoffs games (TimePeriod == 3, Status == 2) from g_Season->Schedule
    /// and aggregates each player's Playoffs stats & per-team stats from g_Season->BoxScoreStatBank.
    /// </summary>
    public (bool Success, int GamesPlayed, string Message) LoadPlayoffStats(
        out Dictionary<int, SeasonStatRecord> byUniqueId,
        out Dictionary<int, PlayoffTeamRecord> teamRecords) =>
        LoadSeasonBoxScoreStats(targetTimePeriod: 3, out byUniqueId, out teamRecords);

    /// <summary>
    /// Reads all played Regular Season games (TimePeriod == 2, Status == 2) from g_Season->Schedule
    /// and aggregates per-team Regular Season stats & game logs from g_Season->BoxScoreStatBank.
    /// </summary>
    public (bool Success, int GamesPlayed, string Message) LoadRegularSeasonTeamStats(
        out Dictionary<int, PlayoffTeamRecord> teamRecords) =>
        LoadSeasonBoxScoreStats(targetTimePeriod: 2, out _, out teamRecords);

    private (bool Success, int GamesPlayed, string Message) LoadSeasonBoxScoreStats(
        int targetTimePeriod,
        out Dictionary<int, SeasonStatRecord> byUniqueId,
        out Dictionary<int, PlayoffTeamRecord> teamRecords)
    {
        byUniqueId = new Dictionary<int, SeasonStatRecord>();
        teamRecords = new Dictionary<int, PlayoffTeamRecord>();
        string label = targetTimePeriod == 3 ? "Playoffs" : "Regular Season";

        if (!EnsureProcess(out string err))
            return (false, 0, err);

        byte[] ptrBuf = new byte[8];
        if (!ReadBytes(_modBase + SeasonGlobalPtrRva, ptrBuf))
            return (false, 0, "Gagal membaca pointer g_Season dari NBA2K23.exe.");

        long seasonPtr = BinaryPrimitives.ReadInt64LittleEndian(ptrBuf);
        if (seasonPtr < 0x10000 || seasonPtr > 0x7FFFFFFFFFFFL)
            return (false, 0, "Data Season / Playoffs belum dimuat di MyLeague.");

        const int ScheduleOffset = 0x28;
        const int ScheduleSize   = 111688;
        const int BankOffset     = 0x1B6B4;
        const int BankSize       = 1087012;
        const int GameStride     = 60;
        const int LineStride     = 24;

        byte[] sched = new byte[ScheduleSize];
        byte[] bank  = new byte[BankSize];
        if (!ReadBytes(seasonPtr + ScheduleOffset, sched) || !ReadBytes(seasonPtr + BankOffset, bank))
            return (false, 0, $"Gagal membaca Schedule & BoxScoreStatBank {label}.");

        int numGames = Math.Clamp(BinaryPrimitives.ReadInt32LittleEndian(sched.AsSpan(0x19848, 4)), 0, 1740);
        int matchedGames = 0;

        var totals = new Dictionary<int, int[]>(); // [gp, gs, pts, orb, drb, ast, stl, blk, tov, fgm, fga, tpm, tpa, ftm, fta, min, pf, pm]
        var lineAddrs = new Dictionary<int, List<long>>();
        var playerTid = new Dictionary<int, int>();

        for (int g = 0; g < numGames; g++)
        {
            int off = g * GameStride;
            uint flags = BinaryPrimitives.ReadUInt32LittleEndian(sched.AsSpan(off + 0x38, 4));
            int timePeriod = (int)((flags >> 6) & 7);
            int status     = (int)((flags >> 11) & 3);
            if (timePeriod != targetTimePeriod || status != 2) continue; // 2=REG, 3=PLAYOFFS; Status 2=PLAYED

            matchedGames++;
            int homeTid = BinaryPrimitives.ReadUInt16LittleEndian(sched.AsSpan(off + 0x0C, 2));
            int awayTid = BinaryPrimitives.ReadUInt16LittleEndian(sched.AsSpan(off + 0x0E, 2));
            if (!teamRecords.TryGetValue(homeTid, out var homeRec)) { homeRec = new PlayoffTeamRecord(homeTid); teamRecords[homeTid] = homeRec; }
            if (!teamRecords.TryGetValue(awayTid, out var awayRec)) { awayRec = new PlayoffTeamRecord(awayTid); teamRecords[awayTid] = awayRec; }

            uint bs0 = BinaryPrimitives.ReadUInt32LittleEndian(sched.AsSpan(off + 0x14, 4));
            int lineIdx = (int)(bs0 & 0xFFFF);
            int nHome   = (int)((bs0 >> 16) & 0xFF);
            int nAway   = (int)((bs0 >> 24) & 0xFF);
            int totalLines = nHome + nAway;

            PlayoffTeamStatTotals homeTot = default, awayTot = default;
            for (int k = 0; k < totalLines; k++)
            {
                int lo = (lineIdx + k) * LineStride;
                if (lo + LineStride > bank.Length) break;

                uint w0 = BinaryPrimitives.ReadUInt32LittleEndian(bank.AsSpan(lo, 4));
                if (((w0 >> 16) & 1) == 0) continue; // InUse == 0

                int pid = (int)(w0 & 0xFFFF);
                int min = (int)((w0 >> 17) & 0x7F);
                int pm  = (sbyte)((w0 >> 24) & 0xFF);

                uint w1 = BinaryPrimitives.ReadUInt32LittleEndian(bank.AsSpan(lo + 4, 4));
                int fgm = (int)(w1 & 0xFF);
                int fga = (int)((w1 >> 8) & 0x1FF);
                int tpm = (int)((w1 >> 17) & 0x7F);
                int tpa = (int)((w1 >> 24) & 0xFF);

                uint w2 = BinaryPrimitives.ReadUInt32LittleEndian(bank.AsSpan(lo + 8, 4));
                int fta = (int)(w2 & 0xFF);
                int stl = (int)((w2 >> 8) & 0xFF);
                int blk = (int)((w2 >> 16) & 0xFF);
                int drb = (int)((w2 >> 24) & 0xFF);

                uint w4 = BinaryPrimitives.ReadUInt32LittleEndian(bank.AsSpan(lo + 16, 4));
                int ast = (int)(w4 & 0x7F);
                int ftm = (int)((w4 >> 7) & 0x7F);
                int orb = (int)((w4 >> 14) & 0xFF);
                int tov = (int)((w4 >> 22) & 0x7F);

                uint w5 = BinaryPrimitives.ReadUInt32LittleEndian(bank.AsSpan(lo + 20, 4));
                int pf  = (int)((w5 >> 8) & 0x0F);
                int gs  = (int)((w5 >> 12) & 1);

                int pts = (2 * fgm) + tpm + ftm;
                var lineTot = new PlayoffTeamStatTotals(pts, orb, drb, ast, stl, blk, tov, fgm, fga, tpm, tpa, ftm, fta, pf);
                if (k < nHome) homeTot = homeTot.Add(in lineTot);
                else awayTot = awayTot.Add(in lineTot);

                if (targetTimePeriod != 3) continue; // Regular Season player stats come from SeasonStats table

                // Skip DNP entries (0 min & 0 stats)
                if (min == 0 && pts == 0 && orb == 0 && drb == 0 && ast == 0 && stl == 0 && blk == 0 && fga == 0 && fta == 0 && tov == 0)
                    continue;

                if (!totals.TryGetValue(pid, out var t))
                {
                    t = new int[18];
                    totals[pid] = t;
                    lineAddrs[pid] = new List<long>();
                }
                t[0]  += 1;   // GP
                t[1]  += gs;  // GS
                t[2]  += pts; // PTS
                t[3]  += orb; // ORB
                t[4]  += drb; // DRB
                t[5]  += ast; // AST
                t[6]  += stl; // STL
                t[7]  += blk; // BLK
                t[8]  += tov; // TOV
                t[9]  += fgm; // FGM
                t[10] += fga; // FGA
                t[11] += tpm; // 3PM
                t[12] += tpa; // 3PA
                t[13] += ftm; // FTM
                t[14] += fta; // FTA
                t[15] += min; // MIN
                t[16] += pf;  // PF
                t[17] += pm;  // +/-
                lineAddrs[pid].Add(seasonPtr + BankOffset + lo);
                playerTid[pid] = k < nHome ? homeTid : awayTid;
            }

            if (homeTot.Pts == 0 && awayTot.Pts == 0) continue;

            if (homeTot.Pts > awayTot.Pts) { homeRec.Wins++; awayRec.Losses++; }
            else if (awayTot.Pts > homeTot.Pts) { awayRec.Wins++; homeRec.Losses++; }

            homeRec.TeamTotals = homeRec.TeamTotals.Add(in homeTot);
            homeRec.OppTotals  = homeRec.OppTotals.Add(in awayTot);
            homeRec.GameLog.Add(new PlayoffGameTeamLine(homeRec.GameLog.Count + 1, true, awayTid, homeTot, awayTot));

            awayRec.TeamTotals = awayRec.TeamTotals.Add(in awayTot);
            awayRec.OppTotals  = awayRec.OppTotals.Add(in homeTot);
            awayRec.GameLog.Add(new PlayoffGameTeamLine(awayRec.GameLog.Count + 1, false, homeTid, awayTot, homeTot));
        }

        foreach (var kv in totals)
        {
            int pid = kv.Key;
            var t = kv.Value;
            var rec = new SeasonStatRecord
            {
                SlotIndex = 0,
                TableIndex = pid,
                Address = 0,
                IsPlayoffAggregate = true
            };
            rec.TeamId = playerTid.GetValueOrDefault(pid, 0);
            rec.SetField(RosterSchema.StatGP, t[0]);
            rec.SetField(RosterSchema.StatGS, t[1]);
            rec.SetField(RosterSchema.StatPTS, t[2]);
            rec.SetField(RosterSchema.StatORB, t[3]);
            rec.SetField(RosterSchema.StatDRB, t[4]);
            rec.SetField(RosterSchema.StatAST, t[5]);
            rec.SetField(RosterSchema.StatSTL, t[6]);
            rec.SetField(RosterSchema.StatBLK, t[7]);
            rec.SetField(RosterSchema.StatTOV, t[8]);
            rec.SetField(RosterSchema.StatFGM, t[9]);
            rec.SetField(RosterSchema.StatFGA, t[10]);
            rec.SetField(RosterSchema.Stat3PM, t[11]);
            rec.SetField(RosterSchema.Stat3PA, t[12]);
            rec.SetField(RosterSchema.StatFTM, t[13]);
            rec.SetField(RosterSchema.StatFTA, t[14]);
            rec.SetField(RosterSchema.StatMIN, t[15]);
            rec.SetField(RosterSchema.StatPF,  t[16]);
            rec.SetField(RosterSchema.StatPlusMinus, t[17]);
            rec.PlayoffBoxLineAddrs.AddRange(lineAddrs[pid]);
            byUniqueId[pid] = rec;
        }

        return (true, matchedGames, $"{label} dimuat: {matchedGames} game, {teamRecords.Count} tim" + (targetTimePeriod == 3 ? $", {byUniqueId.Count} pemain." : "."));
    }

    private void SavePlayoffBoxScores(SeasonStatRecord agg)
    {
        int n = agg.PlayoffBoxLineAddrs.Count;
        if (n <= 0) return;

        int Dist(int total, int idx, int min, int max)
        {
            int q = total / n;
            int r = total - (q * n);
            int val = q + (r > 0 && idx < r ? 1 : (r < 0 && idx < -r ? -1 : 0));
            return Math.Clamp(val, min, max);
        }

        int gs  = agg.GetField(RosterSchema.StatGS);
        int orb = agg.GetField(RosterSchema.StatORB);
        int drb = agg.GetField(RosterSchema.StatDRB);
        int ast = agg.GetField(RosterSchema.StatAST);
        int stl = agg.GetField(RosterSchema.StatSTL);
        int blk = agg.GetField(RosterSchema.StatBLK);
        int tov = agg.GetField(RosterSchema.StatTOV);
        int fgm = agg.GetField(RosterSchema.StatFGM);
        int fga = agg.GetField(RosterSchema.StatFGA);
        int tpm = agg.GetField(RosterSchema.Stat3PM);
        int tpa = agg.GetField(RosterSchema.Stat3PA);
        int ftm = agg.GetField(RosterSchema.StatFTM);
        int fta = agg.GetField(RosterSchema.StatFTA);
        int min = agg.GetField(RosterSchema.StatMIN);
        int pf  = agg.GetField(RosterSchema.StatPF);
        int pm  = agg.GetField(RosterSchema.StatPlusMinus);

        byte[] line = new byte[24];
        for (int i = 0; i < n; i++)
        {
            long addr = agg.PlayoffBoxLineAddrs[i];
            if (!ReadBytes(addr, line)) continue;

            int gMin = Dist(min, i, 0, 127);
            int gPm  = Dist(pm,  i, -128, 127);
            int gTpm = Dist(tpm, i, 0, 127);
            int gTpa = Math.Max(gTpm, Dist(tpa, i, 0, 255));
            int gFgm = Math.Max(gTpm, Dist(fgm, i, 0, 255));
            int gFga = Math.Max(Math.Max(gFgm, gTpa), Dist(fga, i, 0, 511));
            int gFtm = Dist(ftm, i, 0, 127);
            int gFta = Math.Max(gFtm, Dist(fta, i, 0, 255));
            int gOrb = Dist(orb, i, 0, 255);
            int gDrb = Dist(drb, i, 0, 255);
            int gAst = Dist(ast, i, 0, 127);
            int gStl = Dist(stl, i, 0, 255);
            int gBlk = Dist(blk, i, 0, 255);
            int gTov = Dist(tov, i, 0, 127);
            int gPf  = Dist(pf,  i, 0, 15);
            int gGs  = i < gs ? 1 : 0;

            uint w0 = BinaryPrimitives.ReadUInt32LittleEndian(line.AsSpan(0, 4));
            w0 = (w0 & 0x0001FFFFu) | ((uint)gMin << 17) | ((uint)(byte)(sbyte)gPm << 24);
            uint w1 = (uint)gFgm | ((uint)gFga << 8) | ((uint)gTpm << 17) | ((uint)gTpa << 24);
            uint w2 = (uint)gFta | ((uint)gStl << 8) | ((uint)gBlk << 16) | ((uint)gDrb << 24);
            uint w4 = BinaryPrimitives.ReadUInt32LittleEndian(line.AsSpan(16, 4));
            w4 = (w4 & 0xE0000000u) | (uint)gAst | ((uint)gFtm << 7) | ((uint)gOrb << 14) | ((uint)gTov << 22);
            uint w5 = BinaryPrimitives.ReadUInt32LittleEndian(line.AsSpan(20, 4));
            w5 = (w5 & 0xFFFFE0FFu) | ((uint)gPf << 8) | ((uint)gGs << 12);

            BinaryPrimitives.WriteUInt32LittleEndian(line.AsSpan(0, 4), w0);
            BinaryPrimitives.WriteUInt32LittleEndian(line.AsSpan(4, 4), w1);
            BinaryPrimitives.WriteUInt32LittleEndian(line.AsSpan(8, 4), w2);
            BinaryPrimitives.WriteUInt32LittleEndian(line.AsSpan(16, 4), w4);
            BinaryPrimitives.WriteUInt32LittleEndian(line.AsSpan(20, 4), w5);

            WriteBytes(addr, line);
        }
    }

    private bool ResolveRosterTables(out string error)
    {
        error = string.Empty;
        PlayerTableAddr = 0; PlayerCount = 0;
        TeamTableAddr = 0; TeamCount = 0;
        SeasonStatsAddr = 0; SeasonStatsCount = 0;

        long dirBase = _modBase + RosterDirDefaultRva;
        byte[] dirBuf = new byte[RosterDirScanCount * RosterDirEntrySize];
        if (!ReadBytes(dirBase, dirBuf))
        {
            error = "Gagal membaca Roster Manager di NBA2K23.exe.";
            return false;
        }

        for (int i = 0; i < RosterDirScanCount; i++)
        {
            int off = i * RosterDirEntrySize;
            long dataPtr = BinaryPrimitives.ReadInt64LittleEndian(dirBuf.AsSpan(off, 8));
            long descPtr = BinaryPrimitives.ReadInt64LittleEndian(dirBuf.AsSpan(off + 8, 8));
            if (dataPtr < 0x10000 || dataPtr > 0x7FFFFFFFFFFFL) continue;
            if (descPtr < _modBase || descPtr >= _modEnd) continue;

            byte[] desc = new byte[0x64];
            if (!ReadBytes(descPtr, desc)) continue;
            int stride = BinaryPrimitives.ReadInt32LittleEndian(desc.AsSpan(0x20, 4));
            int count  = BinaryPrimitives.ReadInt32LittleEndian(desc.AsSpan(0x5C, 4));

            if (stride == RosterSchema.PlayerStride && count >= 100 && PlayerTableAddr == 0)
            {
                PlayerTableAddr = dataPtr;
                PlayerCount = count;
            }
            else if (stride == RosterSchema.TeamStride && count >= 30 && TeamTableAddr == 0)
            {
                TeamTableAddr = dataPtr;
                TeamCount = count;
            }
            else if (stride == RosterSchema.SeasonStatsStride && count >= 5000 && SeasonStatsAddr == 0)
            {
                SeasonStatsAddr = dataPtr;
                SeasonStatsCount = count;
            }
        }

        if (PlayerTableAddr == 0 || PlayerCount == 0)
        {
            error = "Roster PlayerTable belum dimuat di memori. Masuk ke MyLeague / Roster terlebih dahulu lalu klik Refresh.";
            return false;
        }

        return true;
    }

    private bool EnsureProcess(out string error)
    {
        error = string.Empty;
        if (IsConnected) return true;

        DisposeHandle();
        var procs = Process.GetProcessesByName("NBA2K23");
        if (procs.Length == 0)
        {
            error = "NBA2K23.exe tidak ditemukan. Jalankan game lalu masuk MyLeague.";
            return false;
        }

        try
        {
            Process target = procs[0];
            _pid = target.Id;
            _hProcess = OpenProcess(0x0010 | 0x0020 | 0x0008 | 0x0400, false, _pid);
            if (_hProcess == IntPtr.Zero)
            {
                int errCode = Marshal.GetLastWin32Error();
                error = errCode == 5
                    ? "Access Denied (Error 5). Jalankan trainer sebagai Administrator."
                    : $"Gagal membuka NBA2K23.exe (Win32 error {errCode}).";
                return false;
            }

            ProcessModule? mod = target.MainModule;
            if (mod == null)
            {
                DisposeHandle();
                error = "Gagal membaca MainModule NBA2K23.exe.";
                return false;
            }

            _modBase = mod.BaseAddress.ToInt64();
            _modEnd = _modBase + mod.ModuleMemorySize;
            return true;
        }
        catch (Exception ex)
        {
            DisposeHandle();
            error = $"Error koneksi roster: {ex.Message}";
            return false;
        }
        finally
        {
            foreach (var p in procs) p.Dispose();
        }
    }

    private bool IsProcessAlive() => _hProcess != IntPtr.Zero && GetExitCodeProcess(_hProcess, out uint c) && c == 259;

    private bool ReadBytes(long addr, byte[] buf) =>
        ReadProcessMemory(_hProcess, new IntPtr(addr), buf, buf.Length, out int read) && read == buf.Length;

    private bool WriteBytes(long addr, ReadOnlySpan<byte> data)
    {
        byte[] tmp = data.ToArray();
        return WriteProcessMemory(_hProcess, new IntPtr(addr), tmp, tmp.Length, out int written) && written == tmp.Length;
    }

    private void DisposeHandle()
    {
        if (_hProcess != IntPtr.Zero)
        {
            CloseHandle(_hProcess);
            _hProcess = IntPtr.Zero;
        }
        _pid = 0;
        _modBase = 0;
        _modEnd = 0;
    }

    public void Dispose() => DisposeHandle();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, int dwSize, out int lpNumberOfBytesRead);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, int nSize, out int lpNumberOfBytesWritten);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(IntPtr hProcess, out uint lpExitCode);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);
}

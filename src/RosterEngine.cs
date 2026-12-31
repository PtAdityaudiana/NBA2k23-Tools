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
}

public sealed class RosterEngine : IDisposable
{
    private const long RosterDirDefaultRva = 0x6CB9420;
    private const int RosterDirEntrySize   = 0x20;
    private const int RosterDirScanCount   = 64;

    private IntPtr _hProcess = IntPtr.Zero;
    private int _pid;
    private long _modBase;
    private long _modEnd;

    public long PlayerTableAddr { get; private set; }
    public int PlayerCount { get; private set; }
    public long TeamTableAddr { get; private set; }
    public int TeamCount { get; private set; }
    public long SeasonStatsAddr { get; private set; }
    public int SeasonStatsCount { get; private set; }

    public bool IsConnected => _hProcess != IntPtr.Zero && IsProcessAlive();

    public (bool Success, string Message) RefreshRoster(
        out List<RosterPlayerSummary> players,
        out List<RosterTeamInfo> teams)
    {
        players = new List<RosterPlayerSummary>();
        teams = new List<RosterTeamInfo>();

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
                GraphicId = graphicId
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
        if (!IsConnected) return (false, "NBA2K23.exe tidak terhubung.");

        // Write ONLY verified pointer-free regions of the 0x4F0 PLAYERDATA struct
        // Skips 0x060..0x067 (CurrentTeam*) and 0x078..0x0AF (ContractTeam*, Head*, Appearance*, Skin*, Acc*, Boost*, Blacktop*)
        var safeRanges = new (int Offset, int Length)[]
        {
            (0x000, 0x060), // LastName, FirstName, Weight
            (0x06C, 0x00C), // BirthYear/Month/Day, Jersey, PeakStart/End, SeasonHighDefReb
            (0x0B0, 0x004), // CollegeId (From), DraftedTeamId
            (0x0D0, 0x004), // Pos1/2/3, DominantHand, DominantDunkHand
            (0x138, 0x004), // TwoWayNBADaysLeft
            (0x144, 0x004), // PlayType1..4, PlayInitiator
            (0x154, 0x01C), // NameOrder, DraftYear, CareerHighs, SeasonHighs, CreatedNickname
            (0x180, 0x068), // Wage1..6, QualifiesForWorldSquad, NickName, JerseyNickName
            (0x208, 0x010), // Loyalty, PlayForWinner, FinancialSecurity, ContractThought (ResignStatus)
            (0x2D8, 0x018), // ForceNonStarter, DraftedPick
            (0x310, 0x070), // DraftRound, ContractOption, ExtNoTrade, Career/SeasonHigh Reb/Ast/Min, FreeAgencyType, RosterYear, YearsLeft, ContractLength, ExtLength/Option, NoTrade, NameShowcase, YearsPro, BirdYears, EuroStash
            (RosterSchema.OffOverall, RosterSchema.PlayerStride - RosterSchema.OffOverall), // OVR, 57 Attrs, 99 Tends, Badges
        };

        foreach (var (off, len) in safeRanges)
        {
            if (!WriteBytes(detail.Summary.Address + off, detail.RawBytes.AsSpan(off, len)))
                return (false, $"Gagal menulis blok 0x{off:X3} ke memori NBA2K23.");
        }

        // Write Height & Wingspan to Appearance struct if valid
        if (detail.BodyAddress > 0x10000 && detail.BodyAddress < 0x7FFFFFFFFFFFL && detail.HeightCm >= 120 && detail.HeightCm <= 260)
        {
            byte[] hw = new byte[4];
            BinaryPrimitives.WriteUInt16LittleEndian(hw.AsSpan(0, 2), (ushort)Math.Clamp((int)Math.Round(detail.HeightCm * 100.0), 12000, 26000));
            BinaryPrimitives.WriteUInt16LittleEndian(hw.AsSpan(2, 2), (ushort)Math.Clamp((int)Math.Round(detail.WingspanCm * 100.0), 12000, 28000));
            WriteBytes(detail.BodyAddress, hw);
        }

        // Write all loaded SeasonStats records (stats + awards)
        foreach (var s in detail.Seasons)
        {
            if (s.Address > 0x10000)
                WriteBytes(s.Address, s.RawBytes);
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

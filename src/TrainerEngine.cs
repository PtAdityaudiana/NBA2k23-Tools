using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace NBA2K23ShotTrainer;

public enum ShotCategory
{
    Layup = 0,
    MidRange = 1,
    ThreePoint = 2
}

public enum DetectMode : uint
{
    Manual = 0,
    AutoUint32Id = 1,
    AutoFloatDistance = 2,
    AutoBuiltIn = 3
}

public enum OutcomeKind : uint
{
    None = 0,
    MakeInfinite = 1,
    MakePrdForced = 2,
    MakeNatural = 3,
    MissAssist = 4,
    MissStrict = 5,
    Blocked = 6,
    MakePaused = 7,
    MissPaused = 8
}

public readonly record struct ShotOutcomeEvent(
    uint Seq,
    ShotCategory Category,
    OutcomeKind Outcome,
    uint NBefore,
    uint NAfter,
    uint Roll,
    uint Threshold,
    uint SliderPct,
    ulong PlayerPtr,
    bool IsThreeOfficial,
    bool MatchedPending);

public readonly record struct TelemetrySnapshot(
    uint Cqpd,
    uint Enabled,
    uint StrictMode,
    DetectMode DetectMode,
    ShotCategory ManualCategory,
    uint[] SliderPct,
    uint[] PrdCScaled,
    uint[] PrdN,
    uint OutcomeSeq,
    uint DecisionSeq,
    ShotCategory LastCategory,
    uint LastAutoRawVal,
    ulong LastRax,
    ulong LastRdi,
    uint[] TotalShots,
    uint[] TotalMakes,
    uint[] ForcedMakes,
    uint PendingActive,
    ulong PendingPlayer,
    uint PendingWasBlocked,
    ShotOutcomeEvent[] RingEvents);

public sealed class TrainerEngine : IDisposable
{
    // Verified unique AOBs in NBA2K23.exe
    public static readonly byte[] AobInject     = { 0x89, 0xB0, 0x3C, 0x02, 0x00, 0x00, 0x48 };
    public static readonly byte[] OrigInject    = { 0x89, 0xB0, 0x3C, 0x02, 0x00, 0x00 };             // 6 bytes: mov [rax+23C], esi

    public static readonly byte[] AobMade2Pm    = { 0x66, 0xFF, 0x44, 0x3B, 0x08, 0x66, 0xFF, 0x47, 0x08, 0xE8 };
    public static readonly byte[] OrigMade2Pm   = { 0x66, 0xFF, 0x44, 0x3B, 0x08 };                   // 5 bytes: inc word ptr [rbx+rdi+0x08]

    public static readonly byte[] AobMade3Pm    = { 0x66, 0xFF, 0x44, 0x3B, 0x0C, 0x66, 0xFF, 0x47, 0x0C, 0xE8 };
    public static readonly byte[] OrigMade3Pm   = { 0x66, 0xFF, 0x44, 0x3B, 0x0C };                   // 5 bytes: inc word ptr [rbx+rdi+0x0C]

    public static readonly byte[] AobMissed2Pa  = { 0x66, 0xFF, 0x44, 0x2F, 0x0A, 0x66, 0xFF, 0x47, 0x0A, 0xE8 };
    public static readonly byte[] OrigMissed2Pa = { 0x66, 0xFF, 0x44, 0x2F, 0x0A };                   // 5 bytes: inc word ptr [rdi+rbp+0x0A]

    public static readonly byte[] AobMissed3Pa  = { 0x66, 0xFF, 0x44, 0x39, 0x0E, 0x66, 0xFF, 0x47, 0x0E, 0x41 };
    public static readonly byte[] OrigMissed3Pa = { 0x66, 0xFF, 0x44, 0x39, 0x0E };                   // 5 bytes: inc word ptr [rcx+rdi+0x0E]

    public static readonly byte[] AobBlockEvt   = { 0x66, 0xFF, 0x84, 0x8F, 0x50, 0x04, 0x00, 0x00, 0x48, 0x8D, 0x05 };
    public static readonly byte[] OrigBlockEvt  = { 0x66, 0xFF, 0x84, 0x8F, 0x50, 0x04, 0x00, 0x00 }; // 8 bytes: inc word ptr [rdi+rcx*4+0x450]

    // Built-in engine shot classifier AOBs (verified 1 unique hit each in NBA2K23.exe):
    // 1) History_DetermineShotType(Player* rcx) -> 3=Dunk, 4=Layup, 5=JumpShot, 0=Heave, 1/6/7/8=Putback/Inside
    public static readonly byte[] AobHistShotType = {
        0x48, 0x89, 0x5C, 0x24, 0x10, 0x57, 0x48, 0x83, 0xEC, 0x40,
        0xF7, 0x81, 0x30, 0x04, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00
    };
    // 2) PROB_FN 3PT call site: `85 C0 74 17 45 33 C0 48 8D 0D ?? ?? ?? ?? 48 8B D5 E8 ?? ?? ?? ?? 85 C0 0F 45 DE`
    private static readonly byte[] AobProb3PtHead = { 0x85, 0xC0, 0x74, 0x17, 0x45, 0x33, 0xC0, 0x48, 0x8D, 0x0D };
    private static readonly byte[] AobProb3PtMid  = { 0x48, 0x8B, 0xD5, 0xE8 };
    private static readonly byte[] AobProb3PtTail = { 0x85, 0xC0, 0x0F, 0x45, 0xDE };

    // 3) ActiveUserPlayerArray lookup (from INJECT2 function: `48 8D 0D ?? ?? ?? ?? 48 69 C0 B0 00 00 00 48 8B 04 08`)
    private static readonly byte[] AobUserArrHead = { 0x48, 0x8D, 0x0D };
    private static readonly byte[] AobUserArrTail = { 0x48, 0x69, 0xC0, 0xB0, 0x00, 0x00, 0x00, 0x48, 0x8B, 0x04, 0x08 };

    // Player* -> Control* (+0x988 -> +0x08 controllerSlot: -1=CPU, 0+=Human), Team* (+0xA18), PlayerBio* (+0xAF0)
    public const int PlayerControlOffset = 0x988;
    public const int PlayerTeamOffset    = 0xA18;
    public const int PlayerBioOffset     = 0xAF0;
    public const int BioLastNameOffset   = 0x00;
    public const int BioFirstNameOffset  = 0x28;

    // SharedState layout inside allocated 0x3000 cave
    public const int CaveSize            = 0x3000;
    public const int OffCqpd             = 0x000;
    public const int OffEnabled          = 0x004;
    public const int OffStrictMode       = 0x008;
    public const int OffDetectMode       = 0x00C;
    public const int OffManualCategory   = 0x010;
    public const int OffAutoBaseReg      = 0x014;
    public const int OffAutoOffset       = 0x018;
    public const int OffAutoLayupId      = 0x01C;
    public const int OffAutoMidId        = 0x020;
    public const int OffAutoThreeId      = 0x024;
    public const int OffAutoLayupMaxDist = 0x028;
    public const int OffAutoThreeMinDist = 0x02C;

    public const int OffSliderPct        = 0x030; // uint32[3]
    public const int OffPrdCScaled       = 0x03C; // uint32[3]
    public const int OffPrdN             = 0x048; // uint32[3]

    public const int OffOutcomeSeq       = 0x054;
    public const int OffDecisionSeq      = 0x058;
    public const int OffLastCategory     = 0x05C;
    public const int OffLastAutoRawVal   = 0x060;
    public const int OffRngState         = 0x064; // uint64
    public const int OffLastRax          = 0x070; // uint64
    public const int OffLastRdi          = 0x078; // uint64

    public const int OffTotalShots       = 0x080; // uint32[3]
    public const int OffTotalMakes       = 0x08C; // uint32[3]
    public const int OffForcedMakes      = 0x098; // uint32[3]

    // Pending Shot Latch (set by INJECT, consumed & cleared by Box Score outcome hooks)
    public const int OffPendingActive     = 0x0A4;
    public const int OffPendingPlayer     = 0x0A8; // uint64
    public const int OffPendingCat        = 0x0B0;
    public const int OffPendingDecision   = 0x0B4; // 0=Assist natural, 1=Force Make, 2=Strict Force Miss
    public const int OffPendingOrigEsi    = 0x0B8;
    public const int OffPendingSliderPct  = 0x0BC;
    public const int OffPendingNBefore    = 0x0C0;
    public const int OffPendingRoll       = 0x0C4;
    public const int OffPendingThreshold  = 0x0C8;
    public const int OffPendingStrict     = 0x0CC;
    public const int OffPendingWasBlocked = 0x0D0;
    public const int OffPendingEnabled    = 0x0D4;
    public const int OffCategoryEnabled   = 0x0D8; // uint32[3]: independent ON/OFF per category
    public const int OffGameRulesPtr      = 0x0E8; // uint64: &GameRules (for IsBehindThreePointLine)
    public const int OffFnIs3PtPtr        = 0x0F0; // uint64: IsBehindThreePointLine(rules, player, 0)
    public const int OffFnShotTypePtr     = 0x0F8; // uint64: History_DetermineShotType(player)
    public const int OffUserArrPtr        = 0x100; // uint64: &ActiveUserPlayerArray (stride 0xB0)

    // 16-slot outcome ring buffer (0x200..0x4FF, 48 bytes per slot)
    public const int RingOffset    = 0x200;
    public const int RingSlotCount = 16;
    public const int RingSlotSize  = 48;
    public const int TelemetryReadSize = RingOffset + RingSlotCount * RingSlotSize; // 0x500

    // Code offsets inside cave
    public const int CaveInjectOffset     = 0x0600;
    public const int CaveCommitOffset     = 0x0C00;
    public const int CaveMade2PmOffset    = 0x1000;
    public const int CaveMade3PmOffset    = 0x1060;
    public const int CaveMissed2PaOffset  = 0x10C0;
    public const int CaveMissed3PaOffset  = 0x1120;
    public const int CaveBlockEvtOffset   = 0x1180;
    public const int CaveIsUserTeamOffset = 0x1200;

    private IntPtr _hProcess = IntPtr.Zero;
    private int _processId;
    private long _moduleBase;
    private int _moduleSize;
    private long _caveAddr;
    private bool _hooksInstalled;

    private long _injectAddr;
    private long _made2PmAddr;
    private long _made3PmAddr;
    private long _missed2PaAddr;
    private long _missed3PaAddr;
    private long _blockEvtAddr;
    private long _gameRulesAddr;
    private long _fnIs3PtAddr;
    private long _fnShotTypeAddr;
    private long _userArrAddr;

    private readonly Dictionary<ulong, string> _playerNameCache = new();

    public bool IsAttached => _hProcess != IntPtr.Zero && IsProcessAlive();
    public bool HooksInstalled => _hooksInstalled && IsAttached;
    public bool BuiltInAutoDetectReady => _gameRulesAddr != 0 && _fnIs3PtAddr != 0 && _fnShotTypeAddr != 0;
    public int ProcessId => _processId;
    public long InjectAddress => _injectAddr;
    public long CaveAddress => _caveAddr;

    public (bool Success, string Message, bool AccessDenied) Attach(string processName = "NBA2K23")
    {
        Detach();

        var procs = Process.GetProcessesByName(processName);
        if (procs.Length == 0)
            return (false, $"Proses {processName}.exe tidak ditemukan. Jalankan game terlebih dahulu.", false);

        Process target = procs[0];
        try
        {
            _processId = target.Id;
            IntPtr hProc = OpenProcess(
                ProcessAccessFlags.VirtualMemoryOperation |
                ProcessAccessFlags.VirtualMemoryRead |
                ProcessAccessFlags.VirtualMemoryWrite |
                ProcessAccessFlags.QueryInformation,
                false,
                _processId);

            if (hProc == IntPtr.Zero)
            {
                int err = Marshal.GetLastWin32Error();
                bool denied = err == 5;
                return (false, denied
                    ? "Access Denied (Error 5). Klik 'Run Admin' untuk mengakses NBA2K23.exe."
                    : $"Gagal OpenProcess (Win32 error {err}).", denied);
            }

            _hProcess = hProc;

            ProcessModule? mainMod = target.MainModule;
            if (mainMod == null)
            {
                Detach();
                return (false, "Gagal membaca MainModule NBA2K23.exe.", false);
            }

            _moduleBase = mainMod.BaseAddress.ToInt64();
            _moduleSize = mainMod.ModuleMemorySize;

            if (!ScanAllHookPatterns(out string scanErr))
            {
                Detach();
                return (false, scanErr, false);
            }

            if (!InstallHooks(out string hookErr))
            {
                Detach();
                return (false, hookErr, false);
            }

            string autoTag = BuiltInAutoDetectReady ? "Auto 3 Mode" : "Manual";
            return (true, $"Attached: NBA2K23.exe (PID {_processId}) | 6 Hook • {autoTag}", false);
        }
        catch (Exception ex)
        {
            Detach();
            bool denied = ex is System.ComponentModel.Win32Exception w32 && w32.NativeErrorCode == 5;
            return (false, $"Error attach: {ex.Message}", denied);
        }
        finally
        {
            foreach (var p in procs) p.Dispose();
        }
    }

    public void Detach()
    {
        if (_hProcess != IntPtr.Zero)
        {
            if (_hooksInstalled && IsProcessAlive())
            {
                try
                {
                    if (_injectAddr != 0) WriteProtectedBytes(_injectAddr, OrigInject);
                    if (_made2PmAddr != 0) WriteProtectedBytes(_made2PmAddr, OrigMade2Pm);
                    if (_made3PmAddr != 0) WriteProtectedBytes(_made3PmAddr, OrigMade3Pm);
                    if (_missed2PaAddr != 0) WriteProtectedBytes(_missed2PaAddr, OrigMissed2Pa);
                    if (_missed3PaAddr != 0) WriteProtectedBytes(_missed3PaAddr, OrigMissed3Pa);
                    if (_blockEvtAddr != 0) WriteProtectedBytes(_blockEvtAddr, OrigBlockEvt);
                    Thread.Sleep(60);
                    if (_caveAddr != 0)
                        VirtualFreeEx(_hProcess, new IntPtr(_caveAddr), UIntPtr.Zero, MemFreeType.Release);
                }
                catch
                {
                    // Game may have already exited while detaching.
                }
            }

            CloseHandle(_hProcess);
            _hProcess = IntPtr.Zero;
        }

        _hooksInstalled = false;
        _processId = 0;
        _moduleBase = 0;
        _moduleSize = 0;
        _caveAddr = 0;
        _injectAddr = 0;
        _made2PmAddr = 0;
        _made3PmAddr = 0;
        _missed2PaAddr = 0;
        _missed3PaAddr = 0;
        _blockEvtAddr = 0;
        _gameRulesAddr = 0;
        _fnIs3PtAddr = 0;
        _fnShotTypeAddr = 0;
        _userArrAddr = 0;
        _playerNameCache.Clear();
    }

    public bool IsProcessAlive()
    {
        if (_hProcess == IntPtr.Zero) return false;
        return GetExitCodeProcess(_hProcess, out uint code) && code == 259; // STILL_ACTIVE
    }

    private bool ScanAllHookPatterns(out string error)
    {
        error = string.Empty;
        long inject = 0, made2 = 0, made3 = 0, miss2 = 0, miss3 = 0, blk = 0;
        long histShotType = 0, gameRules = 0, fnIs3Pt = 0, userArr = 0;

        const int chunkSize = 4 * 1024 * 1024;
        byte[] buffer = new byte[chunkSize + 64];
        int offset = 0;

        while (offset < _moduleSize && (inject == 0 || made2 == 0 || made3 == 0 || miss2 == 0 || miss3 == 0 || blk == 0 || histShotType == 0 || fnIs3Pt == 0 || userArr == 0))
        {
            int toRead = Math.Min(chunkSize, _moduleSize - offset);
            if (ReadProcessMemory(_hProcess, new IntPtr(_moduleBase + offset), buffer, toRead, out int bytesRead) && bytesRead > 0)
            {
                ReadOnlySpan<byte> span = buffer.AsSpan(0, bytesRead);
                if (inject == 0)       { int i = span.IndexOf(AobInject); if (i >= 0) inject = _moduleBase + offset + i; }
                if (made2 == 0)        { int i = span.IndexOf(AobMade2Pm); if (i >= 0) made2 = _moduleBase + offset + i; }
                if (made3 == 0)        { int i = span.IndexOf(AobMade3Pm); if (i >= 0) made3 = _moduleBase + offset + i; }
                if (miss2 == 0)        { int i = span.IndexOf(AobMissed2Pa); if (i >= 0) miss2 = _moduleBase + offset + i; }
                if (miss3 == 0)        { int i = span.IndexOf(AobMissed3Pa); if (i >= 0) miss3 = _moduleBase + offset + i; }
                if (blk == 0)          { int i = span.IndexOf(AobBlockEvt); if (i >= 0) blk = _moduleBase + offset + i; }
                if (histShotType == 0) { int i = span.IndexOf(AobHistShotType); if (i >= 0) histShotType = _moduleBase + offset + i; }
                if (userArr == 0)
                {
                    int searchFrom = 0;
                    while (searchFrom < bytesRead - 18)
                    {
                        int relIdx = span.Slice(searchFrom).IndexOf(AobUserArrTail);
                        if (relIdx < 0) break;
                        int tailIdx = searchFrom + relIdx;
                        int headIdx = tailIdx - 7;
                        if (headIdx >= 0 && span.Slice(headIdx, 3).SequenceEqual(AobUserArrHead))
                        {
                            long hitAddr = _moduleBase + offset + headIdx;
                            int leaDisp = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(headIdx + 3, 4));
                            userArr = hitAddr + 7 + leaDisp;
                            break;
                        }
                        searchFrom = tailIdx + 1;
                    }
                }
                if (fnIs3Pt == 0)
                {
                    int searchFrom = 0;
                    while (searchFrom < bytesRead - 27)
                    {
                        int relIdx = span.Slice(searchFrom).IndexOf(AobProb3PtHead);
                        if (relIdx < 0) break;
                        int idx = searchFrom + relIdx;
                        if (idx + 27 <= bytesRead &&
                            span.Slice(idx + 14, 4).SequenceEqual(AobProb3PtMid) &&
                            span.Slice(idx + 22, 5).SequenceEqual(AobProb3PtTail))
                        {
                            long hitAddr = _moduleBase + offset + idx;
                            int leaDisp = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(idx + 10, 4));
                            int callDisp = BinaryPrimitives.ReadInt32LittleEndian(span.Slice(idx + 18, 4));
                            gameRules = hitAddr + 14 + leaDisp;
                            fnIs3Pt = hitAddr + 22 + callDisp;
                            break;
                        }
                        searchFrom = idx + 1;
                    }
                }
            }
            offset += Math.Max(1, toRead - 48);
        }

        if (inject == 0) { error = "AOB INJECT tidak ditemukan. Pastikan NBA2K23.exe sudah selesai loading dan tidak sedang di-hook CE lain."; return false; }
        if (made2 == 0 || made3 == 0 || miss2 == 0 || miss3 == 0 || blk == 0)
        {
            error = $"Sebagian AOB Box Score tidak ditemukan (2PM=0x{made2:X}, 3PM=0x{made3:X}, 2PA=0x{miss2:X}, 3PA=0x{miss3:X}, BLK=0x{blk:X}).";
            return false;
        }

        _injectAddr = inject;
        _made2PmAddr = made2;
        _made3PmAddr = made3;
        _missed2PaAddr = miss2;
        _missed3PaAddr = miss3;
        _blockEvtAddr = blk;
        _fnShotTypeAddr = histShotType;
        _gameRulesAddr = gameRules;
        _fnIs3PtAddr = fnIs3Pt;
        _userArrAddr = userArr;
        return true;
    }

    private bool InstallHooks(out string error)
    {
        error = string.Empty;

        long minHook = Math.Min(_injectAddr, Math.Min(_made2PmAddr, Math.Min(_made3PmAddr, Math.Min(_missed2PaAddr, Math.Min(_missed3PaAddr, _blockEvtAddr)))));
        long maxHook = Math.Max(_injectAddr, Math.Max(_made2PmAddr, Math.Max(_made3PmAddr, Math.Max(_missed2PaAddr, Math.Max(_missed3PaAddr, _blockEvtAddr)))));
        long cave = AllocateNear(_hProcess, (minHook + maxHook) / 2, CaveSize, minHook, maxHook);
        if (cave == 0)
        {
            error = "Gagal mengalokasikan code cave (±2GB dari NBA2K23.exe).";
            return false;
        }

        _caveAddr = cave;

        // Zero entire cave and seed SharedState
        byte[] zeroInit = new byte[TelemetryReadSize];
        WriteU32(zeroInit, OffPrdN + 0, 1);
        WriteU32(zeroInit, OffPrdN + 4, 1);
        WriteU32(zeroInit, OffPrdN + 8, 1);
        WriteU32(zeroInit, OffCategoryEnabled + 0, 1);
        WriteU32(zeroInit, OffCategoryEnabled + 4, 1);
        WriteU32(zeroInit, OffCategoryEnabled + 8, 1);
        BinaryPrimitives.WriteUInt64LittleEndian(zeroInit.AsSpan(OffGameRulesPtr, 8), unchecked((ulong)_gameRulesAddr));
        BinaryPrimitives.WriteUInt64LittleEndian(zeroInit.AsSpan(OffFnIs3PtPtr, 8), unchecked((ulong)_fnIs3PtAddr));
        BinaryPrimitives.WriteUInt64LittleEndian(zeroInit.AsSpan(OffFnShotTypePtr, 8), unchecked((ulong)_fnShotTypeAddr));
        BinaryPrimitives.WriteUInt64LittleEndian(zeroInit.AsSpan(OffUserArrPtr, 8), unchecked((ulong)_userArrAddr));
        ulong seed = (ulong)Stopwatch.GetTimestamp() ^ 0xA5A55A5A12345678UL;
        if (seed == 0) seed = 0x9E3779B97F4A7C15UL;
        BinaryPrimitives.WriteUInt64LittleEndian(zeroInit.AsSpan(OffRngState, 8), seed);

        if (!WriteMemory(_caveAddr, zeroInit))
        {
            error = "Gagal inisialisasi SharedState.";
            return false;
        }

        byte[] shellInject     = BuildInjectShellcode(_caveAddr, _injectAddr + OrigInject.Length);
        byte[] shellIsUserTeam = BuildIsUserTeamSubroutine();
        byte[] shellCommit     = BuildCommitOutcomeSubroutine();
        byte[] shellMade2      = BuildOutcomeTrampoline(CaveMade2PmOffset,   playerRegIsR14: true,  isMade: true,  isThree: false, OrigMade2Pm,   _caveAddr, _made2PmAddr + OrigMade2Pm.Length);
        byte[] shellMade3      = BuildOutcomeTrampoline(CaveMade3PmOffset,   playerRegIsR14: true,  isMade: true,  isThree: true,  OrigMade3Pm,   _caveAddr, _made3PmAddr + OrigMade3Pm.Length);
        byte[] shellMiss2      = BuildOutcomeTrampoline(CaveMissed2PaOffset, playerRegIsR14: false, isMade: false, isThree: false, OrigMissed2Pa, _caveAddr, _missed2PaAddr + OrigMissed2Pa.Length);
        byte[] shellMiss3      = BuildOutcomeTrampoline(CaveMissed3PaOffset, playerRegIsR14: false, isMade: false, isThree: true,  OrigMissed3Pa, _caveAddr, _missed3PaAddr + OrigMissed3Pa.Length);
        byte[] shellBlock      = BuildBlockTrampoline(_caveAddr, _blockEvtAddr + OrigBlockEvt.Length);

        if (!WriteMemory(_caveAddr + CaveInjectOffset,     shellInject)     ||
            !WriteMemory(_caveAddr + CaveIsUserTeamOffset, shellIsUserTeam) ||
            !WriteMemory(_caveAddr + CaveCommitOffset,     shellCommit)     ||
            !WriteMemory(_caveAddr + CaveMade2PmOffset,    shellMade2)      ||
            !WriteMemory(_caveAddr + CaveMade3PmOffset,    shellMade3)      ||
            !WriteMemory(_caveAddr + CaveMissed2PaOffset,  shellMiss2)      ||
            !WriteMemory(_caveAddr + CaveMissed3PaOffset,  shellMiss3)      ||
            !WriteMemory(_caveAddr + CaveBlockEvtOffset,   shellBlock))
        {
            error = "Gagal menulis shellcode ke code cave.";
            return false;
        }

        FlushInstructionCache(_hProcess, new IntPtr(_caveAddr), (UIntPtr)CaveSize);

        var patches = new (long Addr, byte[] Orig, int CaveOff)[]
        {
            (_made2PmAddr,   OrigMade2Pm,   CaveMade2PmOffset),
            (_made3PmAddr,   OrigMade3Pm,   CaveMade3PmOffset),
            (_missed2PaAddr, OrigMissed2Pa, CaveMissed2PaOffset),
            (_missed3PaAddr, OrigMissed3Pa, CaveMissed3PaOffset),
            (_blockEvtAddr,  OrigBlockEvt,  CaveBlockEvtOffset),
            (_injectAddr,    OrigInject,    CaveInjectOffset),
        };

        var applied = new List<(long Addr, byte[] Orig)>();
        foreach (var (addr, orig, caveOff) in patches)
        {
            byte[] jmp = BuildNearJump(addr, _caveAddr + caveOff, orig.Length);
            if (!WriteProtectedBytes(addr, jmp))
            {
                foreach (var (a, o) in applied) WriteProtectedBytes(a, o);
                error = $"Gagal mem-patch alamat 0x{addr:X}.";
                return false;
            }
            applied.Add((addr, orig));
        }

        _hooksInstalled = true;
        return true;
    }

    public static byte[] BuildNearJump(long fromAddr, long toAddr, int totalLength)
    {
        if (totalLength < 5) throw new ArgumentOutOfRangeException(nameof(totalLength));
        long rel = toAddr - (fromAddr + 5);
        if (rel < int.MinValue || rel > int.MaxValue)
            throw new InvalidOperationException($"Near jump out of range: 0x{fromAddr:X} -> 0x{toAddr:X}");

        byte[] patch = new byte[totalLength];
        patch[0] = 0xE9;
        BinaryPrimitives.WriteInt32LittleEndian(patch.AsSpan(1, 4), (int)rel);
        for (int i = 5; i < totalLength; i++) patch[i] = 0x90;
        return patch;
    }

    /// <summary>
    /// Decision Hook at INJECT (mov [rax+0x23C], esi):
    /// - Verifies shooter Player* `rdi` belongs to the USER'S TEAM via `CaveIsUserTeamOffset`
    ///   (`[[rdi+0x988]+0x08] != -1` OR `[rdi+0xA18]` matches a human slot's Team* in `ActiveUserPlayerArray[0..3]`).
    /// - Latches ONE PRD roll per shot attempt (`pendingActive`) so trajectory retries / layup gather+release double-calls
    ///   reuse the exact same decision without double-rolling, double-logging, or corrupting N.
    /// - Never mutates `prdN` or official log; those commit atomically inside the Box Score outcome hooks.
    /// </summary>
    public static byte[] BuildInjectShellcode(long caveBase, long returnAddr)
    {
        var a = new X64Assembler();

        // Save flags, general registers (including rax, rbp), and volatile xmm0..xmm5 (Windows x64 ABI)
        a.Emit(0x9C);                               // pushfq
        a.Emit(0x50);                               // push rax
        a.Emit(0x53);                               // push rbx
        a.Emit(0x51);                               // push rcx
        a.Emit(0x52);                               // push rdx
        a.Emit(0x55);                               // push rbp
        a.Emit(0x41, 0x50);                         // push r8
        a.Emit(0x41, 0x51);                         // push r9
        a.Emit(0x41, 0x52);                         // push r10
        a.Emit(0x41, 0x53);                         // push r11
        a.Emit(0x48, 0x83, 0xEC, 0x60);             // sub rsp, 0x60
        a.Emit(0xF3, 0x0F, 0x7F, 0x04, 0x24);       // movdqu [rsp+0x00], xmm0
        a.Emit(0xF3, 0x0F, 0x7F, 0x4C, 0x24, 0x10); // movdqu [rsp+0x10], xmm1
        a.Emit(0xF3, 0x0F, 0x7F, 0x54, 0x24, 0x20); // movdqu [rsp+0x20], xmm2
        a.Emit(0xF3, 0x0F, 0x7F, 0x5C, 0x24, 0x30); // movdqu [rsp+0x30], xmm3
        a.Emit(0xF3, 0x0F, 0x7F, 0x64, 0x24, 0x40); // movdqu [rsp+0x40], xmm4
        a.Emit(0xF3, 0x0F, 0x7F, 0x6C, 0x24, 0x50); // movdqu [rsp+0x50], xmm5

        // r10 = &SharedState
        a.LeaR10Rip(CaveInjectOffset, 0);

        // Verify shooter rdi belongs to the USER'S TEAM (either human-controlled [[rdi+0x988]+0x08] != -1
        // or same Team* [rdi+0xA18] as ActiveUserPlayerArray[0..3]). Never matches CPU opponent team!
        a.Emit(0x48, 0x89, 0xC3);                                  // mov rbx, rax (preserve shot struct ptr across helper!)
        a.Emit(0x48, 0x89, 0xF9);                                  // mov rcx, rdi (Player*)
        a.CallCaveOffset(CaveInjectOffset, CaveIsUserTeamOffset);
        a.Emit(0x85, 0xC0);                                        // test eax, eax
        a.Jz("done_no_touch");
        a.Emit(0x48, 0x89, 0xD8);                                  // mov rax, rbx (restore shot struct ptr)

        // Record pointers for Shot Inspector (even if paused)
        a.Emit(0x49, 0x89, 0x82); a.EmitI32(OffLastRax);
        a.Emit(0x49, 0x89, 0xBA); a.EmitI32(OffLastRdi);

        // If pendingActive == 1 && pendingPlayer == rdi -> REUSE latched decision (handles retry loop & gather+release!)
        a.Emit(0x41, 0x81, 0xBA); a.EmitI32(OffPendingActive); a.EmitU32(1);
        a.Jne("new_decision");
        a.Emit(0x49, 0x3B, 0xBA); a.EmitI32(OffPendingPlayer);     // cmp rdi, [r10 + OffPendingPlayer]
        a.Jne("new_decision");

        // Reuse latched decision
        a.Emit(0x41, 0x81, 0xBA); a.EmitI32(OffPendingEnabled); a.EmitU32(0);
        a.Je("done_no_touch");
        a.Emit(0x41, 0x8B, 0x82); a.EmitI32(OffPendingDecision);   // mov eax, [r10 + OffPendingDecision]
        a.Emit(0x83, 0xF8, 0x01);                                  // cmp eax, 1 (Force Make)
        a.Jne("reuse_chk_miss");
        a.Emit(0xBE); a.EmitU32(1);                                // mov esi, 1
        a.Jmp("done_no_touch");
        a.Label("reuse_chk_miss");
        a.Emit(0x83, 0xF8, 0x02);                                  // cmp eax, 2 (Strict Force Miss)
        a.Jne("done_no_touch");                                    // 0 = Assist natural -> leave game esi
        a.Emit(0x31, 0xF6);                                        // xor esi, esi
        a.Jmp("done_no_touch");

        // Brand-new user shot attempt: determine category ecx (0=Layup, 1=Mid, 2=3PT)
        a.Label("new_decision");
        a.Emit(0x41, 0x8B, 0x8A); a.EmitI32(OffManualCategory);
        a.Emit(0x41, 0x8B, 0x92); a.EmitI32(OffDetectMode);
        a.Emit(0x85, 0xD2);
        a.Jz("cat_ready");

        // Mode 3: Built-in engine classifier (all 3 categories active simultaneously!)
        a.Emit(0x83, 0xFA, (byte)DetectMode.AutoBuiltIn);
        a.Jne("custom_auto_detect");

        // 3a) Call IsBehindThreePointLine(rcx = GameRulesPtr, rdx = rdi [Player*], r8d = 0)
        a.Emit(0x49, 0x8B, 0x82); a.EmitI32(OffFnIs3PtPtr);        // mov rax, [r10 + OffFnIs3PtPtr]
        a.Emit(0x48, 0x85, 0xC0);                                  // test rax, rax
        a.Jz("builtin_fallback");
        a.Emit(0x49, 0x8B, 0x8A); a.EmitI32(OffGameRulesPtr);      // mov rcx, [r10 + OffGameRulesPtr]
        a.Emit(0x48, 0x85, 0xC9);                                  // test rcx, rcx
        a.Jz("builtin_fallback");
        a.Emit(0x48, 0x89, 0xE5);                                  // mov rbp, rsp
        a.Emit(0x48, 0x83, 0xE4, 0xF0);                            // and rsp, -16
        a.Emit(0x48, 0x83, 0xEC, 0x20);                            // sub rsp, 0x20 (shadow space)
        a.Emit(0x48, 0x89, 0xFA);                                  // mov rdx, rdi (Player*)
        a.Emit(0x45, 0x31, 0xC0);                                  // xor r8d, r8d
        a.Emit(0xFF, 0xD0);                                        // call rax
        a.Emit(0x48, 0x89, 0xEC);                                  // mov rsp, rbp
        a.LeaR10Rip(CaveInjectOffset, 0);                          // reload r10 (volatile across call)
        a.Emit(0x41, 0x89, 0x82); a.EmitI32(OffLastAutoRawVal);    // store 3PT result telemetry
        a.Emit(0x85, 0xC0);                                        // test eax, eax
        a.Jz("builtin_check_2pt");
        a.Emit(0xB9); a.EmitU32(2);                                // 3PT (2)
        a.Jmp("cat_ready");

        // 3b) 2-Pointer: call History_DetermineShotType(rcx = rdi [Player*])
        //     Returns: 5=JumpShot/Fade/Hook, 0=Heave -> Mid Range (1); 3=Dunk, 4=Layup/Floater, 1/6/7/8=Putback/Inside -> Layup (0)
        a.Label("builtin_check_2pt");
        a.Emit(0x49, 0x8B, 0x82); a.EmitI32(OffFnShotTypePtr);     // mov rax, [r10 + OffFnShotTypePtr]
        a.Emit(0x48, 0x85, 0xC0);
        a.Jz("builtin_fallback");
        // Safety check: ensure [rdi + 0x990] != 0 && [[rdi + 0x990] + 0x108] != 0 before calling History_DetermineShotType
        a.Emit(0x48, 0x8B, 0x97); a.EmitI32(0x990);                // mov rdx, [rdi + 0x990]
        a.Emit(0x48, 0x85, 0xD2);                                  // test rdx, rdx
        a.Jz("builtin_fallback");
        a.Emit(0x48, 0x83, 0xBA); a.EmitI32(0x108); a.Emit(0x00);  // cmp qword ptr [rdx + 0x108], 0
        a.Jz("builtin_fallback");

        a.Emit(0x48, 0x89, 0xE5);                                  // mov rbp, rsp
        a.Emit(0x48, 0x83, 0xE4, 0xF0);                            // and rsp, -16
        a.Emit(0x48, 0x83, 0xEC, 0x20);                            // sub rsp, 0x20
        a.Emit(0x48, 0x89, 0xF9);                                  // mov rcx, rdi (Player*)
        a.Emit(0xFF, 0xD0);                                        // call rax
        a.Emit(0x48, 0x89, 0xEC);                                  // mov rsp, rbp
        a.LeaR10Rip(CaveInjectOffset, 0);
        a.Emit(0x89, 0xC2);                                        // mov edx, eax
        a.Emit(0x81, 0xCA); a.EmitU32(0x1000);                     // or edx, 0x1000 (tag as 2PT enum)
        a.Emit(0x41, 0x89, 0x92); a.EmitI32(OffLastAutoRawVal);
        a.Emit(0x83, 0xF8, 0x05);                                  // cmp eax, 5 (Jump Shot / Post Fade / Hook)
        a.Je("builtin_is_mid");
        a.Emit(0x85, 0xC0);                                        // test eax, eax (0 = Heave)
        a.Je("builtin_is_mid");
        a.Emit(0x31, 0xC9);                                        // Layup / Dunk / Floater / Putback (0)
        a.Jmp("cat_ready");

        a.Label("builtin_is_mid");
        a.Emit(0xB9); a.EmitU32(1);                                // Mid Range (1)
        a.Jmp("cat_ready");

        a.Label("builtin_fallback");
        a.Emit(0x41, 0x8B, 0x8A); a.EmitI32(OffManualCategory);
        a.Jmp("cat_ready");

        // Modes 1 & 2: Custom Shot Inspector offset auto-detect
        a.Label("custom_auto_detect");
        a.Emit(0x49, 0x89, 0xC0);                                  // mov r8, rax
        a.Emit(0x41, 0x81, 0xBA); a.EmitI32(OffAutoBaseReg); a.EmitU32(1);
        a.Emit(0x4C, 0x0F, 0x44, 0xC7);                            // cmove r8, rdi
        a.Emit(0x4D, 0x85, 0xC0);
        a.Jz("cat_ready");

        a.Emit(0x41, 0x8B, 0x92); a.EmitI32(OffAutoOffset);
        a.Emit(0x45, 0x8B, 0x0C, 0x10);                            // mov r9d, [r8 + rdx]
        a.Emit(0x45, 0x89, 0x8A); a.EmitI32(OffLastAutoRawVal);

        a.Emit(0x41, 0x81, 0xBA); a.EmitI32(OffDetectMode); a.EmitU32(2);
        a.Je("auto_float");

        // Mode 1: Uint32 ID
        a.Emit(0x45, 0x3B, 0x8A); a.EmitI32(OffAutoLayupId);
        a.Jne("chk_mid_id");
        a.Emit(0x31, 0xC9);
        a.Jmp("cat_ready");

        a.Label("chk_mid_id");
        a.Emit(0x45, 0x3B, 0x8A); a.EmitI32(OffAutoMidId);
        a.Jne("chk_three_id");
        a.Emit(0xB9); a.EmitU32(1);
        a.Jmp("cat_ready");

        a.Label("chk_three_id");
        a.Emit(0x45, 0x3B, 0x8A); a.EmitI32(OffAutoThreeId);
        a.Jne("cat_ready");
        a.Emit(0xB9); a.EmitU32(2);
        a.Jmp("cat_ready");

        // Mode 2: Float32 Distance
        a.Label("auto_float");
        a.Emit(0x66, 0x41, 0x0F, 0x6E, 0xC1);                      // movd xmm0, r9d
        a.Emit(0x41, 0x0F, 0x2E, 0x82); a.EmitI32(OffAutoLayupMaxDist);
        a.Jp("cat_ready");
        a.Jbe("auto_is_layup");
        a.Emit(0x41, 0x0F, 0x2E, 0x82); a.EmitI32(OffAutoThreeMinDist);
        a.Jae("auto_is_three");
        a.Emit(0xB9); a.EmitU32(1);
        a.Jmp("cat_ready");

        a.Label("auto_is_layup");
        a.Emit(0x31, 0xC9);
        a.Jmp("cat_ready");

        a.Label("auto_is_three");
        a.Emit(0xB9); a.EmitU32(2);

        a.Label("cat_ready");
        a.Emit(0x83, 0xF9, 0x02);
        a.Jbe("cat_ok");
        a.Emit(0x31, 0xC9);
        a.Label("cat_ok");

        // Populate common Pending fields
        a.Emit(0x49, 0x89, 0xBA); a.EmitI32(OffPendingPlayer);
        a.Emit(0x41, 0x89, 0x8A); a.EmitI32(OffPendingCat);
        a.Emit(0x41, 0x89, 0xB2); a.EmitI32(OffPendingOrigEsi);
        a.Emit(0x41, 0xC7, 0x82); a.EmitI32(OffPendingWasBlocked); a.EmitU32(0);

        // Copy effective enabled = (masterEnabled && categoryEnabled[cat]), strictMode, sliderPct[cat], prdN[cat]
        a.Emit(0x41, 0x8B, 0x82); a.EmitI32(OffEnabled);           // eax = master enabled
        a.Emit(0x85, 0xC0);
        a.Jz("eff_en_done");
        a.Emit(0x41, 0x83, 0xBC, 0x8A); a.EmitI32(OffCategoryEnabled); a.Emit(0x01); // cmp dword ptr [r10 + rcx*4 + OffCategoryEnabled], 1
        a.Je("eff_en_done");
        a.Emit(0x31, 0xC0);                                        // xor eax, eax (this category is toggled OFF)
        a.Label("eff_en_done");
        a.Emit(0x41, 0x89, 0x82); a.EmitI32(OffPendingEnabled);
        a.Emit(0x41, 0x8B, 0x92); a.EmitI32(OffStrictMode);
        a.Emit(0x41, 0x89, 0x92); a.EmitI32(OffPendingStrict);

        a.Emit(0x45, 0x8B, 0x84, 0x8A); a.EmitI32(OffSliderPct);   // r8d = sliderPct[cat]
        a.Emit(0x45, 0x89, 0x82); a.EmitI32(OffPendingSliderPct);

        a.Emit(0x45, 0x8B, 0x8C, 0x8A); a.EmitI32(OffPrdN);        // r9d = prdN[cat]
        a.Emit(0x45, 0x85, 0xC9);
        a.Jnz("n_ok");
        a.Emit(0x41, 0xB9); a.EmitU32(1);
        a.Label("n_ok");
        a.Emit(0x45, 0x89, 0x8A); a.EmitI32(OffPendingNBefore);

        // If disabled (paused): latch pendingDecision=0, roll=0, thresh=0, active=1, bump decisionSeq
        a.Emit(0x85, 0xC0);                                        // test eax (enabled), eax
        a.Jnz("is_enabled");
        a.Emit(0x41, 0xC7, 0x82); a.EmitI32(OffPendingDecision); a.EmitU32(0);
        a.Emit(0x41, 0xC7, 0x82); a.EmitI32(OffPendingRoll); a.EmitU32(0);
        a.Emit(0x41, 0xC7, 0x82); a.EmitI32(OffPendingThreshold); a.EmitU32(0);
        a.Jmp("latch_finish");

        a.Label("is_enabled");
        // Slider >= 99: bypass PRD -> force make (pendingDecision=1)
        a.Emit(0x41, 0x83, 0xF8, 99);
        a.Jb("check_zero");
        a.Emit(0x41, 0xC7, 0x82); a.EmitI32(OffPendingRoll); a.EmitU32(0);
        a.Emit(0x41, 0xC7, 0x82); a.EmitI32(OffPendingThreshold); a.EmitU32((uint)PrdMath.Scale);
        a.Emit(0x41, 0xC7, 0x82); a.EmitI32(OffPendingDecision); a.EmitU32(1);
        a.Emit(0xBE); a.EmitU32(1);                                // mov esi, 1
        a.Jmp("latch_finish");

        // Slider == 0
        a.Label("check_zero");
        a.Emit(0x45, 0x85, 0xC0);
        a.Jnz("run_prd");
        a.Emit(0x41, 0xC7, 0x82); a.EmitI32(OffPendingRoll); a.EmitU32((uint)(PrdMath.Scale - 1));
        a.Emit(0x41, 0xC7, 0x82); a.EmitI32(OffPendingThreshold); a.EmitU32(0);
        a.Emit(0x41, 0x81, 0xBA); a.EmitI32(OffStrictMode); a.EmitU32(1);
        a.Jne("zero_assist");
        a.Emit(0x41, 0xC7, 0x82); a.EmitI32(OffPendingDecision); a.EmitU32(2);
        a.Emit(0x31, 0xF6);                                        // xor esi, esi
        a.Jmp("latch_finish");
        a.Label("zero_assist");
        a.Emit(0x41, 0xC7, 0x82); a.EmitI32(OffPendingDecision); a.EmitU32(0);
        a.Jmp("latch_finish");

        // 1 <= slider <= 98: PRD roll ONCE
        a.Label("run_prd");
        a.Emit(0x41, 0x8B, 0x84, 0x8A); a.EmitI32(OffPrdCScaled);
        a.Emit(0x41, 0xF7, 0xE1);                                  // mul r9d -> edx:eax
        a.Emit(0x85, 0xD2);
        a.Jnz("clamp_thresh");
        a.Emit(0x3D); a.EmitU32((uint)PrdMath.Scale);
        a.Jbe("thresh_ok");
        a.Label("clamp_thresh");
        a.Emit(0xB8); a.EmitU32((uint)PrdMath.Scale);
        a.Label("thresh_ok");
        a.Emit(0x89, 0xC3);                                        // ebx = threshold
        a.Emit(0x41, 0x89, 0x9A); a.EmitI32(OffPendingThreshold);

        // xorshift64* PRNG
        a.Emit(0x49, 0x8B, 0x82); a.EmitI32(OffRngState);
        a.Emit(0x48, 0x85, 0xC0);
        a.Jnz("rng_nz");
        a.Emit(0x48, 0xB8); a.EmitU64(0x9E3779B97F4A7C15UL);
        a.Label("rng_nz");
        a.Emit(0x48, 0x89, 0xC2);
        a.Emit(0x48, 0xC1, 0xEA, 12);
        a.Emit(0x48, 0x31, 0xD0);
        a.Emit(0x48, 0x89, 0xC2);
        a.Emit(0x48, 0xC1, 0xE2, 25);
        a.Emit(0x48, 0x31, 0xD0);
        a.Emit(0x48, 0x89, 0xC2);
        a.Emit(0x48, 0xC1, 0xEA, 27);
        a.Emit(0x48, 0x31, 0xD0);
        a.Emit(0x49, 0x89, 0x82); a.EmitI32(OffRngState);
        a.Emit(0x48, 0xBA); a.EmitU64(0x2545F4914F6CDD1DUL);
        a.Emit(0x48, 0x0F, 0xAF, 0xC2);
        a.Emit(0x48, 0xC1, 0xE8, 32);
        a.Emit(0x31, 0xD2);
        a.Emit(0x41, 0xB8); a.EmitU32((uint)PrdMath.Scale);
        a.Emit(0x41, 0xF7, 0xF0);                                  // edx = roll (0..999_999)
        a.Emit(0x41, 0x89, 0x92); a.EmitI32(OffPendingRoll);

        a.Emit(0x39, 0xDA);                                        // cmp edx, ebx
        a.Jae("prd_fail");

        // PRD PROC -> Force Make (decision = 1)
        a.Emit(0x41, 0xC7, 0x82); a.EmitI32(OffPendingDecision); a.EmitU32(1);
        a.Emit(0xBE); a.EmitU32(1);
        a.Jmp("latch_finish");

        a.Label("prd_fail");
        a.Emit(0x41, 0x81, 0xBA); a.EmitI32(OffStrictMode); a.EmitU32(1);
        a.Jne("prd_assist");
        // Strict fail -> Force Miss (decision = 2)
        a.Emit(0x41, 0xC7, 0x82); a.EmitI32(OffPendingDecision); a.EmitU32(2);
        a.Emit(0x31, 0xF6);
        a.Jmp("latch_finish");

        a.Label("prd_assist");
        // Assist fail -> keep original esi (decision = 0)
        a.Emit(0x41, 0xC7, 0x82); a.EmitI32(OffPendingDecision); a.EmitU32(0);

        a.Label("latch_finish");
        a.Emit(0x41, 0xC7, 0x82); a.EmitI32(OffPendingActive); a.EmitU32(1);
        a.Emit(0x41, 0xFF, 0x82); a.EmitI32(OffDecisionSeq);

        a.Label("done_no_touch");
        a.Emit(0xF3, 0x0F, 0x6F, 0x6C, 0x24, 0x50); // movdqu xmm5, [rsp+0x50]
        a.Emit(0xF3, 0x0F, 0x6F, 0x64, 0x24, 0x40); // movdqu xmm4, [rsp+0x40]
        a.Emit(0xF3, 0x0F, 0x6F, 0x5C, 0x24, 0x30); // movdqu xmm3, [rsp+0x30]
        a.Emit(0xF3, 0x0F, 0x6F, 0x54, 0x24, 0x20); // movdqu xmm2, [rsp+0x20]
        a.Emit(0xF3, 0x0F, 0x6F, 0x4C, 0x24, 0x10); // movdqu xmm1, [rsp+0x10]
        a.Emit(0xF3, 0x0F, 0x6F, 0x04, 0x24);       // movdqu xmm0, [rsp+0x00]
        a.Emit(0x48, 0x83, 0xC4, 0x60);             // add rsp, 0x60
        a.Emit(0x41, 0x5B);                         // pop r11
        a.Emit(0x41, 0x5A);                         // pop r10
        a.Emit(0x41, 0x59);                         // pop r9
        a.Emit(0x41, 0x58);                         // pop r8
        a.Emit(0x5D);                               // pop rbp
        a.Emit(0x5A);                               // pop rdx
        a.Emit(0x59);                               // pop rcx
        a.Emit(0x5B);                               // pop rbx
        a.Emit(0x58);                               // pop rax
        a.Emit(0x9D);                               // popfq

        // Original instruction: mov [rax+0x0000023C], esi
        a.Emit(OrigInject);

        if (returnAddr == 0)
            a.Emit(0xC3);
        else
            a.JmpAbsolute(caveBase + CaveInjectOffset, returnAddr);

        return a.Build();
    }

    /// <summary>
    /// Shared helper placed at CaveIsUserTeamOffset:
    ///   uint32 is_user_team_player(rcx = Player*, r10 = &SharedState) -> eax = 1 if human or user's team, 0 if CPU opponent.
    /// Clobbers rax, rdx, r8, r9; preserves rbx, rcx, rdi, rsi, r10, r11.
    /// </summary>
    public static byte[] BuildIsUserTeamSubroutine()
    {
        var a = new X64Assembler();

        a.Emit(0x31, 0xC0);                                        // xor eax, eax
        a.Emit(0x48, 0x85, 0xC9);                                  // test rcx, rcx
        a.Jz("iut_ret");

        // 1) Direct human controller check: [[shooter + 0x988] + 0x08] != -1 (0xFFFFFFFF = CPU, 0+ = Human)
        a.Emit(0x48, 0x8B, 0x91); a.EmitI32(PlayerControlOffset);  // mov rdx, [rcx + 0x988]
        a.Emit(0x48, 0x85, 0xD2);                                  // test rdx, rdx
        a.Jz("iut_check_team");
        a.Emit(0x44, 0x8B, 0x42, 0x08);                            // mov r8d, [rdx + 0x08]
        a.Emit(0x45, 0x89, 0x82); a.EmitI32(OffCqpd);              // telemetry: controller slot
        a.Emit(0x41, 0x83, 0xF8, 0xFF);                            // cmp r8d, -1
        a.Jne("iut_yes");

        // 2) User's team check: compare [shooter + 0xA18] (Team*) against ActiveUserPlayerArray[0..3]->Team*
        a.Label("iut_check_team");
        a.Emit(0x4C, 0x8B, 0x81); a.EmitI32(PlayerTeamOffset);     // mov r8, [rcx + 0xA18]
        a.Emit(0x4D, 0x85, 0xC0);                                  // test r8, r8
        a.Jz("iut_ret");
        a.Emit(0x49, 0x8B, 0x92); a.EmitI32(OffUserArrPtr);        // mov rdx, [r10 + OffUserArrPtr]
        a.Emit(0x48, 0x85, 0xD2);                                  // test rdx, rdx
        a.Jz("iut_ret");
        a.Emit(0x41, 0xB9); a.EmitU32(4);                          // mov r9d, 4 (check human slots 0..3)

        a.Label("iut_loop");
        a.Emit(0x48, 0x8B, 0x02);                                  // mov rax, [rdx]
        a.Emit(0x48, 0x85, 0xC0);                                  // test rax, rax
        a.Jz("iut_next");
        a.Emit(0x4C, 0x3B, 0x80); a.EmitI32(PlayerTeamOffset);     // cmp r8, [rax + 0xA18]
        a.Jne("iut_next");
        // Confirm the matching ActiveUserPlayerArray slot is genuinely human-controlled
        a.Emit(0x48, 0x8B, 0x80); a.EmitI32(PlayerControlOffset);  // mov rax, [rax + 0x988]
        a.Emit(0x48, 0x85, 0xC0);                                  // test rax, rax
        a.Jz("iut_next");
        a.Emit(0x83, 0x78, 0x08, 0xFF);                            // cmp dword ptr [rax + 0x08], -1
        a.Jne("iut_yes");

        a.Label("iut_next");
        a.Emit(0x48, 0x81, 0xC2); a.EmitI32(0xB0);                 // add rdx, 0xB0
        a.Emit(0x41, 0xFF, 0xC9);                                  // dec r9d
        a.Jnz("iut_loop");
        a.Emit(0x31, 0xC0);                                        // xor eax, eax
        a.Emit(0xC3);                                              // ret

        a.Label("iut_yes");
        a.Emit(0xB8); a.EmitU32(1);                                // mov eax, 1
        a.Label("iut_ret");
        a.Emit(0xC3);                                              // ret

        return a.Build();
    }

    /// <summary>
    /// Shared subroutine placed at CaveCommitOffset:
    ///   void commit_outcome(rcx = Player*, edx = isMade [0|1], r8d = isThree [0|1])
    /// Caller trampoline already preserved rax..r11 and rflags.
    /// Commits official Box Score outcome ONCE, resets prdN=1 on make, increments prdN on miss/block,
    /// writes a 48-byte entry to the 16-slot ring buffer, and clears pendingActive.
    /// </summary>
    public static byte[] BuildCommitOutcomeSubroutine()
    {
        var a = new X64Assembler();

        a.LeaR10Rip(CaveCommitOffset, 0);        // r10 = &SharedState
        a.Emit(0x48, 0x89, 0xCF);                // mov rdi, rcx (Player*)
        a.Emit(0x89, 0xD6);                      // mov esi, edx (isMade)
        a.Emit(0x44, 0x89, 0xC3);                // mov ebx, r8d (isThree)

        a.Emit(0x48, 0x85, 0xFF);                // test rdi, rdi
        a.Jz("ret_now");

        // Match pending shot first (handles player-switch mid-air!)
        a.Emit(0x45, 0x31, 0xDB);                // xor r11d, r11d (matchedPending = 0)
        a.Emit(0x41, 0x81, 0xBA); a.EmitI32(OffPendingActive); a.EmitU32(1);
        a.Jne("check_unlatched");
        a.Emit(0x49, 0x3B, 0xBA); a.EmitI32(OffPendingPlayer);
        a.Jne("check_unlatched");
        a.Emit(0x41, 0xBB); a.EmitU32(1);        // mov r11d, 1 (matchedPending = 1)
        a.Jmp("do_commit");

        // Unlatched shot (e.g. uncontested dunk/putback that didn't go through INJECT): verify user's team
        a.Label("check_unlatched");
        a.Emit(0x48, 0x89, 0xF9);                // mov rcx, rdi (Player*)
        a.CallCaveOffset(CaveCommitOffset, CaveIsUserTeamOffset);
        a.Emit(0x85, 0xC0);                      // test eax, eax
        a.Jz("ret_now");

        a.Label("do_commit");
        // Choose category ecx (0..2)
        a.Emit(0x45, 0x85, 0xDB);                // test r11d, r11d
        a.Jz("cat_unlatched");
        a.Emit(0x41, 0x8B, 0x8A); a.EmitI32(OffPendingCat);
        a.Jmp("cat_clamp");

        a.Label("cat_unlatched");
        a.Emit(0x85, 0xDB);                      // test ebx, ebx (isThree?)
        a.Jz("cat_unlatched_2pt");
        a.Emit(0xB9); a.EmitU32(2);              // 3PT
        a.Jmp("cat_clamp");

        a.Label("cat_unlatched_2pt");
        a.Emit(0x41, 0x81, 0xBA); a.EmitI32(OffDetectMode); a.EmitU32(0);
        a.Jne("cat_unlatched_layup");
        a.Emit(0x41, 0x8B, 0x8A); a.EmitI32(OffManualCategory);
        a.Jmp("cat_clamp");

        a.Label("cat_unlatched_layup");
        a.Emit(0x31, 0xC9);                      // Layup/Dunk (0)

        a.Label("cat_clamp");
        a.Emit(0x83, 0xF9, 0x02);
        a.Jbe("cat_ok");
        a.Emit(0x31, 0xC9);
        a.Label("cat_ok");

        // r9d = current prdN[cat] (clamped >= 1)
        a.Emit(0x45, 0x8B, 0x8C, 0x8A); a.EmitI32(OffPrdN);
        a.Emit(0x45, 0x85, 0xC9);
        a.Jnz("cur_n_ok");
        a.Emit(0x41, 0xB9); a.EmitU32(1);
        a.Label("cur_n_ok");

        // Branch on isMade (esi == 1 vs 0)
        a.Emit(0x85, 0xF6);                      // test esi, esi
        a.Jz("handle_miss");

        // === MADE SHOT ===
        // ALWAYS reset prdN[cat] = 1 when the ball actually goes in!
        a.Emit(0x41, 0xC7, 0x84, 0x8A); a.EmitI32(OffPrdN); a.EmitU32(1);
        a.Emit(0x41, 0xFF, 0x84, 0x8A); a.EmitI32(OffTotalShots);
        a.Emit(0x41, 0xFF, 0x84, 0x8A); a.EmitI32(OffTotalMakes);

        // Compute outcomeCode in r8d
        a.Emit(0x45, 0x85, 0xDB);                // matchedPending?
        a.Jz("made_natural");
        a.Emit(0x41, 0x81, 0xBA); a.EmitI32(OffPendingEnabled); a.EmitU32(0);
        a.Jne("made_chk_inf");
        a.Emit(0x41, 0xB8); a.EmitU32((uint)OutcomeKind.MakePaused);
        a.Jmp("write_ring");

        a.Label("made_chk_inf");
        a.Emit(0x41, 0x81, 0xBA); a.EmitI32(OffPendingSliderPct); a.EmitU32(99);
        a.Jb("made_chk_forced");
        a.Emit(0x41, 0xB8); a.EmitU32((uint)OutcomeKind.MakeInfinite);
        a.Jmp("write_ring");

        a.Label("made_chk_forced");
        a.Emit(0x41, 0x81, 0xBA); a.EmitI32(OffPendingDecision); a.EmitU32(1);
        a.Jne("made_natural");
        a.Emit(0x41, 0x81, 0xBA); a.EmitI32(OffPendingOrigEsi); a.EmitU32(0);
        a.Jne("made_natural");
        a.Emit(0x41, 0xFF, 0x84, 0x8A); a.EmitI32(OffForcedMakes);
        a.Emit(0x41, 0xB8); a.EmitU32((uint)OutcomeKind.MakePrdForced);
        a.Jmp("write_ring");

        a.Label("made_natural");
        a.Emit(0x41, 0xB8); a.EmitU32((uint)OutcomeKind.MakeNatural);
        a.Jmp("write_ring");

        // === MISSED / BLOCKED SHOT ===
        a.Label("handle_miss");
        a.Emit(0x41, 0xFF, 0x84, 0x8A); a.EmitI32(OffTotalShots);

        // Determine outcomeCode in r8d
        a.Emit(0x45, 0x85, 0xDB);                // matchedPending?
        a.Jz("miss_unlatched");
        a.Emit(0x41, 0x81, 0xBA); a.EmitI32(OffPendingWasBlocked); a.EmitU32(1);
        a.Jne("miss_chk_paused");
        a.Emit(0x41, 0xB8); a.EmitU32((uint)OutcomeKind.Blocked);
        a.Jmp("miss_update_n");

        a.Label("miss_chk_paused");
        a.Emit(0x41, 0x81, 0xBA); a.EmitI32(OffPendingEnabled); a.EmitU32(0);
        a.Jne("miss_chk_strict");
        a.Emit(0x41, 0xB8); a.EmitU32((uint)OutcomeKind.MissPaused);
        a.Jmp("write_ring");                     // paused -> do not increment N

        a.Label("miss_chk_strict");
        a.Emit(0x41, 0x81, 0xBA); a.EmitI32(OffPendingStrict); a.EmitU32(1);
        a.Jne("miss_assist_code");
        a.Emit(0x41, 0xB8); a.EmitU32((uint)OutcomeKind.MissStrict);
        a.Jmp("miss_update_n");

        a.Label("miss_unlatched");
        a.Emit(0x41, 0x81, 0xBA); a.EmitI32(OffPendingWasBlocked); a.EmitU32(1);
        a.Jne("miss_assist_code");
        a.Emit(0x41, 0xB8); a.EmitU32((uint)OutcomeKind.Blocked);
        a.Jmp("miss_update_n");

        a.Label("miss_assist_code");
        a.Emit(0x41, 0xB8); a.EmitU32((uint)OutcomeKind.MissAssist);

        a.Label("miss_update_n");
        // Increment prdN[cat] ONLY if master enabled==1, categoryEnabled[cat]==1, and 1 <= sliderPct[cat] <= 98
        a.Emit(0x41, 0x81, 0xBA); a.EmitI32(OffEnabled); a.EmitU32(1);
        a.Jne("write_ring");
        a.Emit(0x41, 0x83, 0xBC, 0x8A); a.EmitI32(OffCategoryEnabled); a.Emit(0x01);
        a.Jne("write_ring");
        a.Emit(0x41, 0x8B, 0x84, 0x8A); a.EmitI32(OffSliderPct);
        a.Emit(0x83, 0xF8, 0x01);                // cmp eax, 1
        a.Jb("write_ring");
        a.Emit(0x83, 0xF8, 98);                  // cmp eax, 98
        a.Ja("write_ring");
        a.Emit(0x41, 0xFF, 0xC1);                // inc r9d
        a.Emit(0x45, 0x89, 0x8C, 0x8A); a.EmitI32(OffPrdN);

        // === WRITE 48-BYTE RING BUFFER ENTRY ===
        a.Label("write_ring");
        // seq = ++outcomeSeq; slotAddr (rax) = r10 + RingOffset + ((seq - 1) & 15) * 48
        a.Emit(0x41, 0x8B, 0x82); a.EmitI32(OffOutcomeSeq);
        a.Emit(0xFF, 0xC0);                      // inc eax
        a.Emit(0x41, 0x89, 0x82); a.EmitI32(OffOutcomeSeq);
        a.Emit(0x41, 0x89, 0x8A); a.EmitI32(OffLastCategory);

        a.Emit(0x8D, 0x50, 0xFF);                // lea edx, [rax - 1]
        a.Emit(0x83, 0xE2, 0x0F);                // and edx, 15
        a.Emit(0x48, 0x6B, 0xD2, RingSlotSize);  // imul rdx, rdx, 48
        a.Emit(0x89, 0xC6);                      // mov esi, eax (preserve seq in esi)
        a.Emit(0x49, 0x8D, 0x84, 0x12); a.EmitI32(RingOffset); // lea rax, [r10 + rdx + RingOffset]

        a.Emit(0x89, 0x30);                      // [rax+0x00] = seq (esi)
        a.Emit(0x89, 0x48, 0x04);                // [rax+0x04] = category (ecx)
        a.Emit(0x44, 0x89, 0x40, 0x08);          // [rax+0x08] = outcomeCode (r8d)

        // nAfter = prdN[cat]
        a.Emit(0x41, 0x8B, 0x94, 0x8A); a.EmitI32(OffPrdN);    // mov edx, [r10 + rcx*4 + OffPrdN]
        a.Emit(0x89, 0x50, 0x10);                // [rax+0x10] = nAfter

        // Fill nBefore, roll, threshold, sliderPct (from pending if matched, else current defaults)
        a.Emit(0x45, 0x85, 0xDB);
        a.Jz("ring_unlatched_meta");

        a.Emit(0x41, 0x8B, 0x92); a.EmitI32(OffPendingNBefore);
        a.Emit(0x89, 0x50, 0x0C);                // [rax+0x0C] = nBefore
        a.Emit(0x41, 0x8B, 0x92); a.EmitI32(OffPendingRoll);
        a.Emit(0x89, 0x50, 0x14);                // [rax+0x14] = roll
        a.Emit(0x41, 0x8B, 0x92); a.EmitI32(OffPendingThreshold);
        a.Emit(0x89, 0x50, 0x18);                // [rax+0x18] = threshold
        a.Emit(0x41, 0x8B, 0x92); a.EmitI32(OffPendingSliderPct);
        a.Emit(0x89, 0x50, 0x1C);                // [rax+0x1C] = sliderPct
        a.Jmp("ring_common_tail");

        a.Label("ring_unlatched_meta");
        a.Emit(0x44, 0x89, 0x48, 0x0C);          // [rax+0x0C] = r9d (nBefore/approx)
        a.Emit(0xC7, 0x40, 0x14); a.EmitU32(0);  // roll = 0
        a.Emit(0xC7, 0x40, 0x18); a.EmitU32(0);  // threshold = 0
        a.Emit(0x41, 0x8B, 0x94, 0x8A); a.EmitI32(OffSliderPct);
        a.Emit(0x89, 0x50, 0x1C);                // sliderPct

        a.Label("ring_common_tail");
        a.Emit(0x48, 0x89, 0x78, 0x20);          // [rax+0x20] = playerPtr (rdi)
        a.Emit(0x89, 0x58, 0x28);                // [rax+0x28] = isThreeOfficial (ebx)
        a.Emit(0x44, 0x89, 0x58, 0x2C);          // [rax+0x2C] = matchedPending (r11d)

        // Clear pending latch if matched (and always clear pendingWasBlocked on any user miss/make)
        a.Emit(0x41, 0xC7, 0x82); a.EmitI32(OffPendingWasBlocked); a.EmitU32(0);
        a.Emit(0x45, 0x85, 0xDB);
        a.Jz("ret_now");
        a.Emit(0x41, 0xC7, 0x82); a.EmitI32(OffPendingActive); a.EmitU32(0);

        a.Label("ret_now");
        a.Emit(0xC3);                            // ret
        return a.Build();
    }

    public static byte[] BuildOutcomeTrampoline(
        int caveOffset,
        bool playerRegIsR14,
        bool isMade,
        bool isThree,
        byte[] originalBytes,
        long caveBase,
        long returnAddr)
    {
        var a = new X64Assembler();

        a.Emit(0x9C);                   // pushfq
        a.Emit(0x50);                   // push rax
        a.Emit(0x53);                   // push rbx
        a.Emit(0x51);                   // push rcx
        a.Emit(0x52);                   // push rdx
        a.Emit(0x56);                   // push rsi
        a.Emit(0x57);                   // push rdi
        a.Emit(0x41, 0x50);             // push r8
        a.Emit(0x41, 0x51);             // push r9
        a.Emit(0x41, 0x52);             // push r10
        a.Emit(0x41, 0x53);             // push r11

        // rcx = Player* (r14 in MADE_2PM/MADE_3PM, rsi in MISSED_2PA/MISSED_3PA)
        if (playerRegIsR14)
            a.Emit(0x4C, 0x89, 0xF1);   // mov rcx, r14
        else
            a.Emit(0x48, 0x89, 0xF1);   // mov rcx, rsi

        // edx = isMade
        if (isMade) a.Emit(0xBA, 0x01, 0x00, 0x00, 0x00);
        else a.Emit(0x31, 0xD2);

        // r8d = isThree
        if (isThree) a.Emit(0x41, 0xB8, 0x01, 0x00, 0x00, 0x00);
        else a.Emit(0x45, 0x31, 0xC0);

        a.CallCaveOffset(caveOffset, CaveCommitOffset);

        a.Emit(0x41, 0x5B);             // pop r11
        a.Emit(0x41, 0x5A);             // pop r10
        a.Emit(0x41, 0x59);             // pop r9
        a.Emit(0x41, 0x58);             // pop r8
        a.Emit(0x5F);                   // pop rdi
        a.Emit(0x5E);                   // pop rsi
        a.Emit(0x5A);                   // pop rdx
        a.Emit(0x59);                   // pop rcx
        a.Emit(0x5B);                   // pop rbx
        a.Emit(0x58);                   // pop rax
        a.Emit(0x9D);                   // popfq

        if (returnAddr == 0)
        {
            // Self-test harness mode: skip original BoxScore memory increment so test doesn't need fake BoxScore ptr
            a.Emit(0xC3);
        }
        else
        {
            a.Emit(originalBytes);
            a.JmpAbsolute(caveBase + caveOffset, returnAddr);
        }

        return a.Build();
    }

    public static byte[] BuildBlockTrampoline(long caveBase, long returnAddr)
    {
        var a = new X64Assembler();

        a.Emit(0x9C);                   // pushfq
        a.Emit(0x41, 0x52);             // push r10

        a.LeaR10Rip(CaveBlockEvtOffset, 0);
        a.Emit(0x41, 0x81, 0xBA); a.EmitI32(OffPendingActive); a.EmitU32(1);
        a.Jne("blk_done");
        a.Emit(0x41, 0xC7, 0x82); a.EmitI32(OffPendingWasBlocked); a.EmitU32(1);

        a.Label("blk_done");
        a.Emit(0x41, 0x5A);             // pop r10
        a.Emit(0x9D);                   // popfq

        if (returnAddr == 0)
        {
            a.Emit(0xC3);
        }
        else
        {
            a.Emit(OrigBlockEvt);
            a.JmpAbsolute(caveBase + CaveBlockEvtOffset, returnAddr);
        }

        return a.Build();
    }

    public void SyncSettings(
        bool enabled,
        bool strictMode,
        DetectMode detectMode,
        ShotCategory manualCategory,
        int layupPct,
        int midPct,
        int threePct,
        bool layupEnabled,
        bool midEnabled,
        bool threeEnabled,
        AutoDetectConfig autoCfg)
    {
        if (!HooksInstalled) return;

        byte[] block = new byte[OffPrdN - OffEnabled];
        WriteU32(block, OffEnabled - OffEnabled, enabled ? 1u : 0u);
        WriteU32(block, OffStrictMode - OffEnabled, strictMode ? 1u : 0u);
        WriteU32(block, OffDetectMode - OffEnabled, (uint)detectMode);
        WriteU32(block, OffManualCategory - OffEnabled, (uint)manualCategory);
        WriteU32(block, OffAutoBaseReg - OffEnabled, (uint)autoCfg.BaseReg);
        WriteU32(block, OffAutoOffset - OffEnabled, (uint)autoCfg.Offset);
        WriteU32(block, OffAutoLayupId - OffEnabled, autoCfg.LayupId);
        WriteU32(block, OffAutoMidId - OffEnabled, autoCfg.MidId);
        WriteU32(block, OffAutoThreeId - OffEnabled, autoCfg.ThreeId);
        WriteF32(block, OffAutoLayupMaxDist - OffEnabled, autoCfg.LayupMaxDist);
        WriteF32(block, OffAutoThreeMinDist - OffEnabled, autoCfg.ThreeMinDist);

        int[] pcts = { layupPct, midPct, threePct };
        for (int i = 0; i < 3; i++)
        {
            int p = Math.Clamp(pcts[i], 0, 100);
            WriteU32(block, (OffSliderPct - OffEnabled) + i * 4, (uint)p);
            WriteU32(block, (OffPrdCScaled - OffEnabled) + i * 4, PrdMath.SolveCScaled(p));
        }

        WriteMemory(_caveAddr + OffEnabled, block);

        byte[] catEn = new byte[12];
        WriteU32(catEn, 0, layupEnabled ? 1u : 0u);
        WriteU32(catEn, 4, midEnabled ? 1u : 0u);
        WriteU32(catEn, 8, threeEnabled ? 1u : 0u);
        WriteMemory(_caveAddr + OffCategoryEnabled, catEn);
    }

    /// <summary>
    /// Clears a stale pending shot latch (e.g. after a shooting foul / reach-in foul where Box Score never records FGA/FGM).
    /// </summary>
    public void ClearPendingLatch()
    {
        if (!HooksInstalled) return;
        WriteU32Remote(_caveAddr + OffPendingActive, 0);
        WriteU32Remote(_caveAddr + OffPendingWasBlocked, 0);
    }

    public void ResetPrd(ShotCategory? category = null, bool resetStats = false)
    {
        if (!HooksInstalled) return;

        ClearPendingLatch();

        if (category.HasValue)
        {
            int idx = (int)category.Value;
            WriteU32Remote(_caveAddr + OffPrdN + idx * 4, 1);
            if (resetStats)
            {
                WriteU32Remote(_caveAddr + OffTotalShots + idx * 4, 0);
                WriteU32Remote(_caveAddr + OffTotalMakes + idx * 4, 0);
                WriteU32Remote(_caveAddr + OffForcedMakes + idx * 4, 0);
            }
        }
        else
        {
            byte[] ones = new byte[12];
            WriteU32(ones, 0, 1); WriteU32(ones, 4, 1); WriteU32(ones, 8, 1);
            WriteMemory(_caveAddr + OffPrdN, ones);
            if (resetStats)
            {
                byte[] zeros = new byte[36];
                WriteMemory(_caveAddr + OffTotalShots, zeros);
            }
        }
    }

    /// <summary>
    /// Resolves player's full name ("FirstName LastName") from Player* via [Player* + 0xAF0] -> PlayerBio*
    /// where UTF-16LE LastName sits at +0x00 and FirstName sits at +0x28.
    /// </summary>
    public string ReadPlayerName(ulong playerPtr)
    {
        if (playerPtr < 0x10000 || playerPtr > 0x7FFFFFFFFFFFUL)
            return "Unknown";

        if (_playerNameCache.TryGetValue(playerPtr, out string? cached))
            return cached;

        if (!IsAttached) return $"Player 0x{playerPtr:X}";

        byte[] ptrBuf = new byte[8];
        if (!ReadProcessMemory(_hProcess, new IntPtr((long)(playerPtr + PlayerBioOffset)), ptrBuf, 8, out int r1) || r1 < 8)
            return $"Player 0x{playerPtr:X}";

        ulong bioPtr = BinaryPrimitives.ReadUInt64LittleEndian(ptrBuf);
        if (bioPtr < 0x10000 || bioPtr > 0x7FFFFFFFFFFFUL)
            return $"Player 0x{playerPtr:X}";

        byte[] nameBuf = new byte[80]; // 40 bytes LastName (+0x00) + 40 bytes FirstName (+0x28)
        if (!ReadProcessMemory(_hProcess, new IntPtr((long)bioPtr), nameBuf, nameBuf.Length, out int r2) || r2 < 80)
            return $"Player 0x{playerPtr:X}";

        string last = ReadUtf16NullTerminated(nameBuf.AsSpan(BioLastNameOffset, 40));
        string first = ReadUtf16NullTerminated(nameBuf.AsSpan(BioFirstNameOffset, 40));
        string full = $"{first} {last}".Trim();

        if (string.IsNullOrWhiteSpace(full))
            return $"Player 0x{playerPtr:X}";

        if (_playerNameCache.Count > 256) _playerNameCache.Clear();
        _playerNameCache[playerPtr] = full;
        return full;
    }

    public static string ReadUtf16NullTerminated(ReadOnlySpan<byte> bytes)
    {
        int len = 0;
        for (int i = 0; i + 1 < bytes.Length; i += 2)
        {
            if (bytes[i] == 0 && bytes[i + 1] == 0) break;
            len += 2;
        }
        if (len == 0) return string.Empty;
        string s = Encoding.Unicode.GetString(bytes.Slice(0, len)).Trim();
        // Reject garbage if pointer was uninitialized
        foreach (char c in s)
        {
            if (char.IsControl(c)) return string.Empty;
        }
        return s;
    }

    public TelemetrySnapshot? ReadTelemetry()
    {
        if (!HooksInstalled) return null;

        byte[] raw = new byte[TelemetryReadSize];
        if (!ReadProcessMemory(_hProcess, new IntPtr(_caveAddr), raw, raw.Length, out int read) || read < TelemetryReadSize)
            return null;

        uint[] Read3(int off) => new[]
        {
            BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(off + 0, 4)),
            BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(off + 4, 4)),
            BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(off + 8, 4))
        };

        var ring = new ShotOutcomeEvent[RingSlotCount];
        for (int i = 0; i < RingSlotCount; i++)
        {
            int so = RingOffset + i * RingSlotSize;
            ring[i] = new ShotOutcomeEvent(
                Seq: BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(so + 0x00, 4)),
                Category: (ShotCategory)Math.Clamp(BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(so + 0x04, 4)), 0u, 2u),
                Outcome: (OutcomeKind)BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(so + 0x08, 4)),
                NBefore: BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(so + 0x0C, 4)),
                NAfter: BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(so + 0x10, 4)),
                Roll: BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(so + 0x14, 4)),
                Threshold: BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(so + 0x18, 4)),
                SliderPct: BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(so + 0x1C, 4)),
                PlayerPtr: BinaryPrimitives.ReadUInt64LittleEndian(raw.AsSpan(so + 0x20, 8)),
                IsThreeOfficial: BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(so + 0x28, 4)) != 0,
                MatchedPending: BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(so + 0x2C, 4)) != 0);
        }

        return new TelemetrySnapshot(
            Cqpd: BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(OffCqpd, 4)),
            Enabled: BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(OffEnabled, 4)),
            StrictMode: BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(OffStrictMode, 4)),
            DetectMode: (DetectMode)BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(OffDetectMode, 4)),
            ManualCategory: (ShotCategory)Math.Clamp(BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(OffManualCategory, 4)), 0u, 2u),
            SliderPct: Read3(OffSliderPct),
            PrdCScaled: Read3(OffPrdCScaled),
            PrdN: Read3(OffPrdN),
            OutcomeSeq: BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(OffOutcomeSeq, 4)),
            DecisionSeq: BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(OffDecisionSeq, 4)),
            LastCategory: (ShotCategory)Math.Clamp(BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(OffLastCategory, 4)), 0u, 2u),
            LastAutoRawVal: BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(OffLastAutoRawVal, 4)),
            LastRax: BinaryPrimitives.ReadUInt64LittleEndian(raw.AsSpan(OffLastRax, 8)),
            LastRdi: BinaryPrimitives.ReadUInt64LittleEndian(raw.AsSpan(OffLastRdi, 8)),
            TotalShots: Read3(OffTotalShots),
            TotalMakes: Read3(OffTotalMakes),
            ForcedMakes: Read3(OffForcedMakes),
            PendingActive: BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(OffPendingActive, 4)),
            PendingPlayer: BinaryPrimitives.ReadUInt64LittleEndian(raw.AsSpan(OffPendingPlayer, 8)),
            PendingWasBlocked: BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(OffPendingWasBlocked, 4)),
            RingEvents: ring);
    }

    public byte[]? SafeReadRemoteStruct(ulong address, int length)
    {
        if (!IsAttached || address < 0x10000 || address > 0x7FFFFFFFFFFFUL)
            return null;

        byte[] result = new byte[length];
        const int step = 256;
        int anyRead = 0;

        for (int off = 0; off < length; off += step)
        {
            int chunk = Math.Min(step, length - off);
            byte[] tmp = new byte[chunk];
            if (ReadProcessMemory(_hProcess, new IntPtr((long)(address + (ulong)off)), tmp, chunk, out int got) && got > 0)
            {
                Buffer.BlockCopy(tmp, 0, result, off, got);
                anyRead += got;
            }
        }

        return anyRead > 0 ? result : null;
    }

    private void WriteU32Remote(long addr, uint val)
    {
        byte[] b = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, val);
        WriteMemory(addr, b);
    }

    private bool WriteMemory(long addr, byte[] data) =>
        WriteProcessMemory(_hProcess, new IntPtr(addr), data, data.Length, out int written) && written == data.Length;

    private bool WriteProtectedBytes(long addr, byte[] data)
    {
        if (!VirtualProtectEx(_hProcess, new IntPtr(addr), (UIntPtr)data.Length, PageProtection.ExecuteReadWrite, out uint oldProtect))
            return false;
        try
        {
            bool ok = WriteMemory(addr, data);
            FlushInstructionCache(_hProcess, new IntPtr(addr), (UIntPtr)data.Length);
            return ok;
        }
        finally
        {
            VirtualProtectEx(_hProcess, new IntPtr(addr), (UIntPtr)data.Length, (PageProtection)oldProtect, out _);
        }
    }

    private static long AllocateNear(IntPtr hProcess, long anchor, int size, long hookMin, long hookMax)
    {
        const long maxDist = 0x7000_0000L;
        const long step = 0x10000L;

        long minAddr = Math.Max(0x10000L, hookMax - maxDist);
        long maxAddr = Math.Min(0x7FFF_0000_0000L, hookMin + maxDist);
        if (minAddr >= maxAddr) return 0;

        long start = Math.Clamp(anchor & ~(step - 1), minAddr, maxAddr);

        for (long delta = 0; delta < maxDist; delta += step)
        {
            long[] candidates = delta == 0 ? new[] { start } : new[] { start - delta, start + delta };
            foreach (long cand in candidates)
            {
                if (cand < minAddr || cand > maxAddr) continue;
                if (VirtualQueryEx(hProcess, new IntPtr(cand), out MEMORY_BASIC_INFORMATION mbi, (UIntPtr)Marshal.SizeOf<MEMORY_BASIC_INFORMATION>()) == UIntPtr.Zero)
                    continue;
                if (mbi.State != 0x10000) continue; // MEM_FREE

                long aligned = (cand + step - 1) & ~(step - 1);
                IntPtr alloc = VirtualAllocEx(
                    hProcess,
                    new IntPtr(aligned),
                    (UIntPtr)size,
                    MemAllocType.Commit | MemAllocType.Reserve,
                    PageProtection.ExecuteReadWrite);
                if (alloc != IntPtr.Zero)
                {
                    long addr = alloc.ToInt64();
                    if (Math.Abs(addr - hookMin) < 0x7FFF_0000L && Math.Abs(addr - hookMax) < 0x7FFF_0000L)
                        return addr;
                    VirtualFreeEx(hProcess, alloc, UIntPtr.Zero, MemFreeType.Release);
                }
            }
        }

        return 0;
    }

    private static void WriteU32(byte[] dst, int off, uint val) =>
        BinaryPrimitives.WriteUInt32LittleEndian(dst.AsSpan(off, 4), val);

    private static void WriteF32(byte[] dst, int off, float val) =>
        BinaryPrimitives.WriteSingleLittleEndian(dst.AsSpan(off, 4), val);

    public void Dispose() => Detach();

    #region Win32 P/Invoke

    [Flags]
    private enum ProcessAccessFlags : uint
    {
        VirtualMemoryOperation = 0x0008,
        VirtualMemoryRead = 0x0010,
        VirtualMemoryWrite = 0x0020,
        QueryInformation = 0x0400
    }

    [Flags]
    private enum MemAllocType : uint
    {
        Commit = 0x1000,
        Reserve = 0x2000
    }

    private enum MemFreeType : uint
    {
        Release = 0x8000
    }

    private enum PageProtection : uint
    {
        ExecuteReadWrite = 0x40
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORY_BASIC_INFORMATION
    {
        public IntPtr BaseAddress;
        public IntPtr AllocationBase;
        public uint AllocationProtect;
        public ushort PartitionId;
        public IntPtr RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(ProcessAccessFlags dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(IntPtr hProcess, out uint lpExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, [Out] byte[] lpBuffer, int dwSize, out int lpNumberOfBytesRead);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, int nSize, out int lpNumberOfBytesWritten);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualProtectEx(IntPtr hProcess, IntPtr lpAddress, UIntPtr dwSize, PageProtection flNewProtect, out uint lpflOldProtect);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr VirtualAllocEx(IntPtr hProcess, IntPtr lpAddress, UIntPtr dwSize, MemAllocType flAllocationType, PageProtection flProtect);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualFreeEx(IntPtr hProcess, IntPtr lpAddress, UIntPtr dwSize, MemFreeType dwFreeType);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern UIntPtr VirtualQueryEx(IntPtr hProcess, IntPtr lpAddress, out MEMORY_BASIC_INFORMATION lpBuffer, UIntPtr dwLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FlushInstructionCache(IntPtr hProcess, IntPtr lpBaseAddress, UIntPtr dwSize);

    #endregion
}

using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Text;

namespace NBA2K23ShotTrainer;

public enum SaveSourceKind
{
    LiveMemory,
    CreatedPlayers,
    Roster,
    DraftClass
}

public sealed record SaveSourceInfo(SaveSourceKind Kind, string DisplayLabel, string FilePath)
{
    public override string ToString() => DisplayLabel;
}

/// <summary>
/// Zero-dependency NBA 2K23 EBNH (Blowfish-ECB) + BNH#/BNDL (ZLib + salted CRC32 + self-describing
/// bit-tree schema) direct save-file reader &amp; writer. Enables loading and editing CreatedPlayers,
/// RosterNBA*, and DraftClass* directly from disk without entering MyLeague first.
/// </summary>
internal static class Blowfish2K
{
    private const string PreKeyedTableB64 =
        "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";

    private static readonly uint[] P = new uint[18];
    private static readonly uint[] S0 = new uint[256];
    private static readonly uint[] S1 = new uint[256];
    private static readonly uint[] S2 = new uint[256];
    private static readonly uint[] S3 = new uint[256];
    private static readonly uint[] CrcTable = BuildCrcTable();
    private static readonly byte[] BndlSalt = Encoding.ASCII.GetBytes("$!/UiZ133tHax0r@SRSLY!");

    static Blowfish2K()
    {
        byte[] comp = Convert.FromBase64String(PreKeyedTableB64);
        using var ms = new MemoryStream(comp);
        using var zs = new ZLibStream(ms, CompressionMode.Decompress);
        byte[] raw = new byte[4168];
        int total = 0;
        while (total < raw.Length)
        {
            int n = zs.Read(raw, total, raw.Length - total);
            if (n <= 0) break;
            total += n;
        }
        int off = 0;
        for (int i = 0; i < 18; i++, off += 4) P[i] = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(off, 4));
        for (int i = 0; i < 256; i++, off += 4) S0[i] = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(off, 4));
        for (int i = 0; i < 256; i++, off += 4) S1[i] = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(off, 4));
        for (int i = 0; i < 256; i++, off += 4) S2[i] = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(off, 4));
        for (int i = 0; i < 256; i++, off += 4) S3[i] = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(off, 4));
    }

    private static uint[] BuildCrcTable()
    {
        var t = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            uint c = i;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? (c >> 1) ^ 0xEDB88320u : (c >> 1);
            t[i] = c;
        }
        return t;
    }

    public static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint c = 0xFFFFFFFFu;
        for (int i = 0; i < data.Length; i++)
            c = (c >> 8) ^ CrcTable[(c ^ data[i]) & 0xFF];
        return ~c;
    }

    public static uint Crc32Ascii(string s) => Crc32(Encoding.ASCII.GetBytes(s));

    public static uint Crc32BndlStream(ReadOnlySpan<byte> stream)
    {
        uint c = 0xFFFFFFFFu;
        for (int i = 0; i < stream.Length; i++)
            c = (c >> 8) ^ CrcTable[(c ^ stream[i]) & 0xFF];
        for (int i = 0; i < BndlSalt.Length; i++)
            c = (c >> 8) ^ CrcTable[(c ^ BndlSalt[i]) & 0xFF];
        return ~c;
    }

    private static uint F(uint x)
    {
        uint a = (x >> 24) & 0xFF;
        uint b = (x >> 16) & 0xFF;
        uint c = (x >> 8) & 0xFF;
        uint d = x & 0xFF;
        return ((S0[a] + S1[b]) ^ S2[c]) + S3[d];
    }

    public static byte[] DecryptEbnh(byte[] fileBytes)
    {
        if (fileBytes.Length < 16 || fileBytes[0] != (byte)'E' || fileBytes[1] != (byte)'B' ||
            fileBytes[2] != (byte)'N' || fileBytes[3] != (byte)'H')
            throw new InvalidDataException("Bukan file save NBA 2K23 valid (header EBNH tidak ditemukan).");

        int bodyLen = (fileBytes.Length - 8) & ~7;
        byte[] dst = new byte[bodyLen];
        var p = P;
        for (int off = 0; off < bodyLen; off += 8)
        {
            uint L = BinaryPrimitives.ReadUInt32BigEndian(fileBytes.AsSpan(8 + off, 4));
            uint R = BinaryPrimitives.ReadUInt32BigEndian(fileBytes.AsSpan(12 + off, 4));
            for (int i = 17; i >= 2; i--)
            {
                L ^= p[i];
                R ^= F(L);
                (L, R) = (R, L);
            }
            (L, R) = (R, L);
            R ^= p[1];
            L ^= p[0];
            BinaryPrimitives.WriteUInt32BigEndian(dst.AsSpan(off, 4), L);
            BinaryPrimitives.WriteUInt32BigEndian(dst.AsSpan(off + 4, 4), R);
        }
        return dst;
    }

    public static byte[] EncryptEbnh(byte[] bnhPlain)
    {
        int padded = (bnhPlain.Length + 7) & ~7;
        byte[] src = new byte[padded];
        Buffer.BlockCopy(bnhPlain, 0, src, 0, bnhPlain.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(src.AsSpan(4, 4), (uint)(padded - 8));

        byte[] dst = new byte[8 + padded];
        dst[0] = (byte)'E'; dst[1] = (byte)'B'; dst[2] = (byte)'N'; dst[3] = (byte)'H';

        var p = P;
        for (int off = 0; off < padded; off += 8)
        {
            uint L = BinaryPrimitives.ReadUInt32BigEndian(src.AsSpan(off, 4));
            uint R = BinaryPrimitives.ReadUInt32BigEndian(src.AsSpan(off + 4, 4));
            for (int i = 0; i < 16; i++)
            {
                L ^= p[i];
                R ^= F(L);
                (L, R) = (R, L);
            }
            (L, R) = (R, L);
            R ^= p[16];
            L ^= p[17];
            BinaryPrimitives.WriteUInt32BigEndian(dst.AsSpan(8 + off, 4), L);
            BinaryPrimitives.WriteUInt32BigEndian(dst.AsSpan(12 + off, 4), R);
        }
        return dst;
    }
}

internal sealed class BndlChunk
{
    public byte[] Header { get; } = new byte[0x3C];
    public byte[] RawPayload { get; set; } = Array.Empty<byte>();
    public byte[]? U1 { get; set; }
    public byte[]? U2 { get; set; }
    public bool Dirty { get; set; }

    public uint TypeCrc => BinaryPrimitives.ReadUInt32LittleEndian(Header.AsSpan(0x08, 4));
    public int S2Off => (int)BinaryPrimitives.ReadUInt32LittleEndian(Header.AsSpan(0x0C, 4));
    public int S2Len => (int)BinaryPrimitives.ReadUInt32LittleEndian(Header.AsSpan(0x10, 4));
    public int S1Off => (int)BinaryPrimitives.ReadUInt32LittleEndian(Header.AsSpan(0x1C, 4));
    public int S1Len => (int)BinaryPrimitives.ReadUInt32LittleEndian(Header.AsSpan(0x20, 4));

    public byte[] EnsureU1()
    {
        if (U1 != null) return U1;
        U1 = S1Len > 0 ? InflateZlib(RawPayload, S1Off, S1Len) : Array.Empty<byte>();
        return U1;
    }

    public byte[] EnsureU2()
    {
        if (U2 != null) return U2;
        U2 = S2Len > 0 ? InflateZlib(RawPayload, S2Off, S2Len) : Array.Empty<byte>();
        return U2;
    }

    public void RepackIfDirty()
    {
        if (!Dirty || U1 == null) return;
        byte[] s1 = DeflateZlib(U1);
        byte[] s2 = S2Len > 0 ? RawPayload.AsSpan(S2Off, S2Len).ToArray() : Array.Empty<byte>();

        int s1Off = 0;
        int s2Off = s1.Length;
        int bodyLen = (s2Off + s2.Length + 3) & ~3;
        byte[] payload = new byte[bodyLen];
        Buffer.BlockCopy(s1, 0, payload, s1Off, s1.Length);
        if (s2.Length > 0) Buffer.BlockCopy(s2, 0, payload, s2Off, s2.Length);

        RawPayload = payload;
        BinaryPrimitives.WriteUInt32LittleEndian(Header.AsSpan(0x04, 4), (uint)bodyLen);
        BinaryPrimitives.WriteUInt32LittleEndian(Header.AsSpan(0x0C, 4), (uint)s2Off);
        BinaryPrimitives.WriteUInt32LittleEndian(Header.AsSpan(0x10, 4), (uint)s2.Length);
        if (s2.Length > 0)
            BinaryPrimitives.WriteUInt32LittleEndian(Header.AsSpan(0x18, 4), Blowfish2K.Crc32BndlStream(s2));
        BinaryPrimitives.WriteUInt32LittleEndian(Header.AsSpan(0x1C, 4), (uint)s1Off);
        BinaryPrimitives.WriteUInt32LittleEndian(Header.AsSpan(0x20, 4), (uint)s1.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(Header.AsSpan(0x24, 4), Blowfish2K.Crc32BndlStream(s1));
        Dirty = false;
    }

    private static byte[] InflateZlib(byte[] src, int off, int len)
    {
        using var ms = new MemoryStream(src, off, len, writable: false);
        using var zs = new ZLibStream(ms, CompressionMode.Decompress);
        using var outMs = new MemoryStream();
        zs.CopyTo(outMs);
        return outMs.ToArray();
    }

    private static byte[] DeflateZlib(byte[] plain)
    {
        using var outMs = new MemoryStream();
        using (var zs = new ZLibStream(outMs, CompressionLevel.Optimal, leaveOpen: true))
            zs.Write(plain, 0, plain.Length);
        return outMs.ToArray();
    }
}

internal sealed class BndlFile
{
    public byte[] BnhHeader { get; } = new byte[0x18];
    public List<BndlChunk> Chunks { get; } = new();

    public static BndlFile Load(string path)
    {
        byte[] enc = File.ReadAllBytes(path);
        byte[] dec = Blowfish2K.DecryptEbnh(enc);
        if (dec.Length < 0x18 || dec[0] != (byte)'B' || dec[1] != (byte)'N' || dec[2] != (byte)'H' || dec[3] != (byte)'#')
            throw new InvalidDataException("Container BNH# tidak valid.");

        var file = new BndlFile();
        Buffer.BlockCopy(dec, 0, file.BnhHeader, 0, 0x18);

        int payloadEnd = Math.Min(dec.Length, 8 + (int)BinaryPrimitives.ReadUInt32LittleEndian(dec.AsSpan(4, 4)));
        int pos = 0x18;
        while (pos + 0x3C <= payloadEnd &&
               dec[pos] == (byte)'B' && dec[pos + 1] == (byte)'N' && dec[pos + 2] == (byte)'D' && dec[pos + 3] == (byte)'L')
        {
            var chunk = new BndlChunk();
            Buffer.BlockCopy(dec, pos, chunk.Header, 0, 0x3C);
            int csz = (int)BinaryPrimitives.ReadUInt32LittleEndian(chunk.Header.AsSpan(4, 4));
            int avail = Math.Min(csz, payloadEnd - (pos + 0x3C));
            chunk.RawPayload = new byte[avail];
            Buffer.BlockCopy(dec, pos + 0x3C, chunk.RawPayload, 0, avail);
            file.Chunks.Add(chunk);
            pos += 0x3C + csz;
        }
        return file;
    }

    public void Save(string path, bool createBackup = true)
    {
        foreach (var c in Chunks) c.RepackIfDirty();

        // Ensure total BNH# length is 8-byte aligned by padding last chunk's RawPayload if needed
        int totalLen = 0x18;
        foreach (var c in Chunks) totalLen += 0x3C + c.RawPayload.Length;
        int rem = totalLen & 7;
        if (rem != 0 && Chunks.Count > 0)
        {
            int pad = 8 - rem;
            var last = Chunks[^1];
            byte[] grown = new byte[last.RawPayload.Length + pad];
            Buffer.BlockCopy(last.RawPayload, 0, grown, 0, last.RawPayload.Length);
            last.RawPayload = grown;
            BinaryPrimitives.WriteUInt32LittleEndian(last.Header.AsSpan(4, 4), (uint)grown.Length);
            totalLen += pad;
        }

        byte[] bnh = new byte[totalLen];
        Buffer.BlockCopy(BnhHeader, 0, bnh, 0, 0x18);
        BinaryPrimitives.WriteUInt32LittleEndian(bnh.AsSpan(4, 4), (uint)(totalLen - 8));
        int pos = 0x18;
        foreach (var c in Chunks)
        {
            Buffer.BlockCopy(c.Header, 0, bnh, pos, 0x3C);
            pos += 0x3C;
            Buffer.BlockCopy(c.RawPayload, 0, bnh, pos, c.RawPayload.Length);
            pos += c.RawPayload.Length;
        }

        byte[] enc = Blowfish2K.EncryptEbnh(bnh);

        if (createBackup && File.Exists(path))
        {
            string bak = path + ".bak";
            if (!File.Exists(bak))
                File.Copy(path, bak, overwrite: false);
        }

        string tmp = path + ".tmp";
        File.WriteAllBytes(tmp, enc);
        File.Move(tmp, path, overwrite: true);
    }
}

internal readonly record struct BndlNode(
    int Index, int BitOffset, int BitSize, uint Kind, uint TypeCrc, uint FieldCrc, int Parent, uint ArrayCount);

internal static class BndlBits
{
    public static List<BndlNode> ParseNodes(byte[] u2)
    {
        int count = u2.Length / 0x4C;
        var list = new List<BndlNode>(count);
        for (int i = 0; i < count; i++)
        {
            int o = i * 0x4C;
            int bo = (int)BinaryPrimitives.ReadUInt32BigEndian(u2.AsSpan(o, 4));
            int bs = (int)BinaryPrimitives.ReadUInt32BigEndian(u2.AsSpan(o + 4, 4));
            uint kind = BinaryPrimitives.ReadUInt32BigEndian(u2.AsSpan(o + 8, 4));
            uint tc = BinaryPrimitives.ReadUInt32BigEndian(u2.AsSpan(o + 12, 4));
            uint fc = BinaryPrimitives.ReadUInt32BigEndian(u2.AsSpan(o + 16, 4));
            int par = BinaryPrimitives.ReadInt32BigEndian(u2.AsSpan(o + 20, 4));
            uint ac = BinaryPrimitives.ReadUInt32BigEndian(u2.AsSpan(o + 0x3C, 4));
            list.Add(new BndlNode(i, bo, bs, kind, tc, fc, par, ac));
        }
        return list;
    }

    public static uint ReadUInt(byte[] buf, int bitPos, int nBits)
    {
        if (nBits <= 0 || bitPos < 0 || ((bitPos + nBits + 7) >> 3) > buf.Length) return 0;
        uint val = 0;
        for (int k = 0; k < nBits; k++)
        {
            int bp = bitPos + k;
            val = (val << 1) | (uint)((buf[bp >> 3] >> (7 - (bp & 7))) & 1);
        }
        return val;
    }

    public static void WriteUInt(byte[] buf, int bitPos, int nBits, uint value)
    {
        if (nBits <= 0 || bitPos < 0 || ((bitPos + nBits + 7) >> 3) > buf.Length) return;
        for (int k = 0; k < nBits; k++)
        {
            int bp = bitPos + k;
            int bit = (int)((value >> (nBits - 1 - k)) & 1);
            int shift = 7 - (bp & 7);
            if (bit != 0) buf[bp >> 3] |= (byte)(1 << shift);
            else buf[bp >> 3] &= (byte)~(1 << shift);
        }
    }

    public static string ReadUtf16Be(byte[] buf, int bitPos, int nBits)
    {
        int nChars = nBits / 16;
        var sb = new StringBuilder(nChars);
        for (int i = 0; i < nChars; i++)
        {
            ushort ch = (ushort)ReadUInt(buf, bitPos + i * 16, 16);
            if (ch == 0) break;
            if (!char.IsControl((char)ch)) sb.Append((char)ch);
        }
        return sb.ToString().Trim();
    }

    public static void WriteUtf16Be(byte[] buf, int bitPos, int nBits, string text)
    {
        int nChars = nBits / 16;
        string s = text ?? string.Empty;
        for (int i = 0; i < nChars; i++)
        {
            ushort ch = i < s.Length && i < nChars - 1 ? s[i] : (ushort)0;
            WriteUInt(buf, bitPos + i * 16, 16, ch);
        }
    }
}

/// <summary>
/// Auto-discovers NBA 2K23 save directories (CreatedPlayers, RosterNBA*, DraftClass*)
/// and resolves custom roster names from RosterDescriptions.
/// </summary>
internal static class SaveFileDiscovery
{
    public static string? FindSaveRemoteDirectory()
    {
        var candidates = new List<string>();
        try
        {
            var procs = Process.GetProcessesByName("NBA2K23");
            foreach (var p in procs)
            {
                try
                {
                    string? exeDir = Path.GetDirectoryName(p.MainModule?.FileName);
                    if (!string.IsNullOrEmpty(exeDir))
                        candidates.Add(Path.Combine(exeDir, "data", "steam", "steam_settings", "1919590", "remote"));
                }
                catch { }
                finally { p.Dispose(); }
            }
        }
        catch { }

        candidates.Add(@"D:\GAMES\OTHER GAME\NBA 2K23\data\steam\steam_settings\1919590\remote");

        string steamUserdata = @"C:\Program Files (x86)\Steam\userdata";
        if (Directory.Exists(steamUserdata))
        {
            foreach (string userDir in Directory.GetDirectories(steamUserdata))
                candidates.Add(Path.Combine(userDir, "1919590", "remote"));
        }

        string pubSteam = @"C:\Users\Public\Documents\Steam";
        if (Directory.Exists(pubSteam))
        {
            foreach (string emu in Directory.GetDirectories(pubSteam))
                candidates.Add(Path.Combine(emu, "1919590", "remote"));
        }

        candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Goldberg SteamEmu Saves", "1919590", "remote"));

        foreach (string dir in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (Directory.Exists(dir) &&
                (File.Exists(Path.Combine(dir, "CreatedPlayers")) ||
                 Directory.GetFiles(dir, "RosterNBA*").Length > 0))
                return dir;
        }
        return null;
    }

    public static List<SaveSourceInfo> DiscoverSources(bool includeCreatedAndDraft = true)
    {
        var list = new List<SaveSourceInfo>
        {
            new(SaveSourceKind.LiveMemory, "Live Memory (NBA2K23.exe)", string.Empty)
        };

        string? remote = FindSaveRemoteDirectory();
        if (string.IsNullOrEmpty(remote)) return list;

        var customNames = ReadRosterDescriptions(Path.Combine(remote, "RosterDescriptions"));

        if (includeCreatedAndDraft)
        {
            string cpPath = Path.Combine(remote, "CreatedPlayers");
            if (File.Exists(cpPath))
                list.Add(new SaveSourceInfo(SaveSourceKind.CreatedPlayers, "Created Players (File)", cpPath));

            foreach (string dc in Directory.GetFiles(remote, "DraftClass*").Where(f => !f.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) && !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f))
                list.Add(new SaveSourceInfo(SaveSourceKind.DraftClass, $"Draft Class: {Path.GetFileName(dc)}", dc));
        }

        var rosters = Directory.GetFiles(remote, "RosterNBA*")
            .Where(f => !f.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) && !f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))
            .Select(f =>
            {
                string fn = Path.GetFileName(f);
                string? custom = null;
                if (fn.StartsWith("RosterNBA", StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(fn.AsSpan(9), out int slot) &&
                    customNames.TryGetValue(slot, out string? desc))
                {
                    custom = desc;
                }
                string label = !string.IsNullOrWhiteSpace(custom)
                    ? $"Roster: {custom} ({fn})"
                    : $"Roster: {fn}";
                return (Path: f, Label: label, HasCustom: !string.IsNullOrWhiteSpace(custom), Name: fn);
            })
            .OrderByDescending(x => x.HasCustom)
            .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase);

        foreach (var r in rosters)
            list.Add(new SaveSourceInfo(SaveSourceKind.Roster, r.Label, r.Path));

        return list;
    }

    public static Dictionary<int, string> ReadRosterDescriptions(string path)
    {
        var map = new Dictionary<int, string>();
        if (!File.Exists(path)) return map;
        try
        {
            var bf = BndlFile.Load(path);
            if (bf.Chunks.Count == 0) return map;
            byte[] u1 = bf.Chunks[0].EnsureU1();
            // Layout verified from RosterDescriptions u2: base=32 bits, 100 slots * 1027 bits (Type:2b, Name:1024b UTF-16BE, Invalid:1b)
            for (int i = 0; i < 100; i++)
            {
                int b = 32 + i * 1027;
                uint invalid = BndlBits.ReadUInt(u1, b + 1026, 1);
                if (invalid != 0) continue;
                string name = BndlBits.ReadUtf16Be(u1, b + 2, 1024);
                if (!string.IsNullOrWhiteSpace(name))
                    map[i] = name;
            }
        }
        catch { }
        return map;
    }
}

/// <summary>
/// Opens any NBA 2K23 EBNH save file (CreatedPlayers, RosterNBA*, DraftClass*),
/// exposes players &amp; teams in the exact same RosterPlayerDetail format used by Live Memory,
/// and saves modified fields back to disk with exact BNDL bit packing &amp; salted CRC32.
/// </summary>
internal sealed class SaveFileSession
{
    private static readonly uint CrcPlayerData     = Blowfish2K.Crc32Ascii("PLAYERDATA");
    private static readonly uint CrcTeamData       = Blowfish2K.Crc32Ascii("TEAMDATA");
    private static readonly uint CrcAppearanceData = Blowfish2K.Crc32Ascii("APPEARANCEDATA");

    private static readonly string[] AttrReflectionNames =
    {
        "DrivingLayupAbilityRaw", "PostFadeawayAbilityRaw", "PostHookAbilityRaw", "PostControlAbilityRaw", "DrawFoulAbilityRaw",
        "ShotCloseAbilityRaw", "ShotMidrangeAbilityRaw", "ShotThreeAbilityRaw", "ShotFreeThrowAbilityRaw", "BallControlAbilityRaw",
        "PassIQAbilityRaw", "PassAccuracyAbilityRaw", "ReboundOffenseAbilityRaw", "ReboundDefenseAbilityRaw", "InteriorDefenseAbilityRaw",
        "PerimeterDefenseAbilityRaw", "LateralQuicknessAbilityRaw", "PassPerceptionAbilityRaw", "BlockAbilityRaw", "StealAbilityRaw",
        "DefensiveConsistencyAbilityRaw", "HelpDefenseIQAbilityRaw", "StandingDunkAbilityRaw", "DrivingDunkAbilityRaw", "SpeedAbilityRaw",
        "SpeedWithBallAbilityRaw", "QuicknessAbilityRaw", "VerticalAbilityRaw", "StrengthAbilityRaw", "StaminaAbilityRaw",
        "HustleAbilityRaw", "ShotIQAbilityRaw", "OffensiveConsistencyAbilityRaw", "IntangiblesRaw", "PotentialRaw",
        "DurabilityHeadAbilityRaw", "DurabilityNeckAbilityRaw", "DurabilityBackAbilityRaw", "DurabilityShoulderLeftAbilityRaw", "DurabilityShoulderRightAbilityRaw",
        "DurabilityElbowLeftAbilityRaw", "DurabilityElbowRightAbilityRaw", "DurabilityHipLeftAbilityRaw", "DurabilityHipRightAbilityRaw", "DurabilityKneeLeftAbilityRaw",
        "DurabilityKneeRightAbilityRaw", "DurabilityAnkleLeftAbilityRaw", "DurabilityAnkleRightAbilityRaw", "DurabilityFootLeftAbilityRaw", "DurabilityFootRightAbilityRaw",
        "DurabilityOtherAbilityRaw", "EmotionAbilityRaw", "PassVisionAbilityRaw", "PickAndRollDefenseIQAbilityRaw", "HandsAbilityRaw",
        "ShotContestAbilityRaw", "ReactionTimeAbilityRaw"
    };

    private static readonly string[] TendReflectionNames =
    {
        "ShotTendencyRaw", "DrivingLayupTendencyRaw", "StandingDunkTendencyRaw", "DrivingDunkTendencyRaw", "FlashyDunkTendencyRaw",
        "AlleyOopTendencyRaw", "PutbackTendencyRaw", "CrashTendencyRaw", "SpinLayupTendencyRaw", "HopstepLayupTendencyRaw",
        "EurostepLayupTendencyRaw", "FloaterTendencyRaw", "StepThroughShotTendencyRaw", "ShotAreaUnderTendencyRaw", "ShotCloseTendencyRaw",
        "ShotAreaCloseLeftTendencyRaw", "ShotAreaCloseCenterTendencyRaw", "ShotAreaCloseRightTendencyRaw", "ShotMidrangeTendencyRaw", "SpotupShotMidrangeTendencyRaw",
        "OffscreenShotMidrangeTendencyRaw", "ShotAreaMediumLeftTendencyRaw", "ShotAreaMediumLeftCenterTendencyRaw", "ShotAreaMediumCenterTendencyRaw", "ShotAreaMediumRightCenterTendencyRaw",
        "ShotAreaMediumRightTendencyRaw", "ShotThreeTendencyRaw", "SpotupShotThreeTendencyRaw", "OffscreenShotThreeTendencyRaw", "ShotAreaThreeLeftTendencyRaw",
        "ShotAreaThreeLeftCenterTendencyRaw", "ShotAreaThreeCenterTendencyRaw", "ShotAreaThreeRightCenterTendencyRaw", "ShotAreaThreeRightTendencyRaw", "ContestedJumperThreeTendencyRaw",
        "ContestedJumperMidrangeTendencyRaw", "StepbackJumperThreeTendencyRaw", "StepbackJumperMidrangeTendencyRaw", "SpinJumperTendencyRaw", "TransitionPullupThreeTendencyRaw",
        "DrivePullupThreeTendencyRaw", "DrivePullupMidrangeTendencyRaw", "UseGlassTendencyRaw", "DriveTendencyRaw", "SpotupDriveTendencyRaw",
        "OffscreenDriveTendencyRaw", "DriveRightTendencyRaw", "TripleThreatPumpFakeTendencyRaw", "TripleThreatJabStepTendencyRaw", "TripleThreatNothingTendencyRaw",
        "TripleThreatShootTendencyRaw", "SetupSizeupTendencyRaw", "SetupHesitationTendencyRaw", "SetupNothingTendencyRaw", "DribbleCrossoverTendencyRaw",
        "DribbleSpinTendencyRaw", "DribbleStepBackTendencyRaw", "DribbleHalfSpinTendencyRaw", "DribbleDoubleCrossTendencyRaw", "DribbleBehindBackTendencyRaw",
        "DribbleHesitationTendencyRaw", "DribbleInAndOutTendencyRaw", "DribbleNothingTendencyRaw", "FinishAttackTendencyRaw", "FindOpenManTendencyRaw",
        "TouchTendencyRaw", "PostUpTendencyRaw", "RollVsFadeTendencyRaw", "TransitionSpotupTendencyRaw", "IsoVsEliteTendencyRaw",
        "IsoVsGoodTendencyRaw", "IsoVsAverageTendencyRaw", "IsoVsPoorTendencyRaw", "PlayDisciplineTendencyRaw", "PostShimmyShotTendencyRaw",
        "PostFaceUpTendencyRaw", "PostBackDownTendencyRaw", "PostAggressiveBackDownTendencyRaw", "PostShootTendencyRaw", "PostHookLeftTendencyRaw",
        "PostHookRightTendencyRaw", "PostFadeLeftTendencyRaw", "PostFadeRightTendencyRaw", "PostUpAndUnderTendencyRaw", "PostHopShotTendencyRaw",
        "PostStepbackShotTendencyRaw", "PostDriveTendencyRaw", "PostSpinTendencyRaw", "PostDropStepOutsideTendencyRaw", "PostDropStepInsideTendencyRaw",
        "FlashyPassTendencyRaw", "AlleyOopPassTendencyRaw", "InterceptionTendencyRaw", "TakeChargeTendencyRaw", "OnBallStealTendencyRaw",
        "ContestShotTendencyRaw", "BlockShotTendencyRaw", "FoulTendencyRaw", "HardFoulTendencyRaw"
    };

    private static readonly string[] BadgeReflectionNames =
    {
        "AcrobatBadge", "AerialWizardBadge", "BackdownPunisherBadge", "BullyBadge", "DreamShakeBadge", "PostDropStepperBadge",
        "FastTwitchBadge", "FearlessFinisherBadge", "GiantSlayerBadge", "LimitlessTakeoffBadge", "MasherBadge", "PostSpinTechnicianBadge",
        "PosterizerBadge", "ProTouchBadge", "RiseUpBadge", "SlitheryBadge", "Agent3Badge", "AmpedBadge", "BlindersBadge",
        "CatchAndShootBadge", "ClaymoreBadge", "ClutchShooterBadge", "ComebackKidBadge", "CornerSpecialistBadge", "DeadeyeBadge",
        "GreenMachineBadge", "HandDownManDownBadge", "LimitlessRangeBadge", "MiddyMagicianBadge", "SlipperyOffballBadge", "SpaceCreatorBadge",
        "VolumeShooterBadge", "AnkleBreakerBadge", "BailOutBadge", "BreakStarterBadge", "ClampBreakerBadge", "KillerCombosBadge",
        "DimerBadge", "FloorGeneralBadge", "HandlesForDaysBadge", "HyperdriveBadge", "MismatchExpertBadge", "NeedleThreaderBadge",
        "PostPlaymakerBadge", "QuickFirstStepBadge", "SpecialDeliveryBadge", "UnpluckableBadge", "ViceGripBadge", "AnchorBadge",
        "AnkleBracesBadge", "ChallengerBadge", "ChasedownArtistBadge", "ClampsBadge", "GloveBadge", "InterceptorBadge", "MenaceBadge",
        "OffBallPestBadge", "PickDodgerBadge", "PostLockdownBadge", "PogostickBadge", "WorkHorseBadge", "BoxoutBeastBadge",
        "ReboundChaserBadge", "BrickWallBadge"
    };

    private static readonly (string Name, BitFieldDef Def)[] BitFieldBindings = BuildBitFieldBindings();
    private static readonly uint[] AttrCrcs = AttrReflectionNames.Select(Blowfish2K.Crc32Ascii).ToArray();
    private static readonly uint[] TendCrcs = TendReflectionNames.Select(Blowfish2K.Crc32Ascii).ToArray();
    private static readonly uint[] BadgeCrcs = BadgeReflectionNames.Select(Blowfish2K.Crc32Ascii).ToArray();
    private static readonly (uint Crc, BitFieldDef Def)[] BitFieldCrcBindings =
        BitFieldBindings.Select(x => (Blowfish2K.Crc32Ascii(x.Name), x.Def)).ToArray();

    private static readonly uint CrcLastName       = Blowfish2K.Crc32Ascii("UnlocalizedLastName");
    private static readonly uint CrcFirstName      = Blowfish2K.Crc32Ascii("UnlocalizedFirstName");
    private static readonly uint CrcNickName       = Blowfish2K.Crc32Ascii("NickName_Low");
    private static readonly uint CrcJerseyNick     = Blowfish2K.Crc32Ascii("JerseyNickName");
    private static readonly uint CrcWeight         = Blowfish2K.Crc32Ascii("Weight");
    private static readonly uint CrcOverall        = Blowfish2K.Crc32Ascii("PreviousOverallAbility");
    private static readonly uint CrcCurTeam        = Blowfish2K.Crc32Ascii("CurrentTeam_Internal");
    private static readonly uint CrcAppearancePtr  = Blowfish2K.Crc32Ascii("Appearance");
    private static readonly uint CrcCollegeId      = Blowfish2K.Crc32Ascii("CollegeCollegeId");
    private static readonly uint CrcDraftTeamId    = Blowfish2K.Crc32Ascii("DraftedTeamId");
    private static readonly uint CrcPortraitTeamId = Blowfish2K.Crc32Ascii("PortraitTeamId");
    private static readonly uint CrcActionShotId   = Blowfish2K.Crc32Ascii("ActionShotId");
    private static readonly uint CrcPhotoId        = Blowfish2K.Crc32Ascii("PhotoId");
    private static readonly uint CrcGraphicId      = Blowfish2K.Crc32Ascii("GraphicId");
    private static readonly uint CrcUniqueId       = Blowfish2K.Crc32Ascii("UniqueId");
    private static readonly uint[] WageCrcs =
    {
        Blowfish2K.Crc32Ascii("Wage"), Blowfish2K.Crc32Ascii("Wage2"), Blowfish2K.Crc32Ascii("Wage3"),
        Blowfish2K.Crc32Ascii("Wage4"), Blowfish2K.Crc32Ascii("Wage5"), Blowfish2K.Crc32Ascii("Wage6")
    };

    public string FilePath { get; }
    public SaveSourceKind SourceKind { get; }

    private readonly BndlFile _file;
    private readonly BndlChunk _playerChunk;
    private readonly byte[] _pU1;
    private readonly int _playerArrayBaseBits;
    private readonly int _playerElemStrideBits;
    private readonly int _playerCount;
    private readonly int _pdRelBits; // PLAYERDATA offset inside each element (0 for RosterNBA, 0 for CreatedPlayers)
    private readonly int _embeddedAppRelBits; // >=0 for CreatedPlayers/DraftClass, -1 for RosterNBA
    private readonly Dictionary<uint, BndlNode> _pdFields;

    // Optional separate AppearanceData chunk (RosterNBA*)
    private readonly BndlChunk? _appChunk;
    private readonly byte[]? _appU1;
    private readonly int _appBaseBits;
    private readonly int _appElemStrideBits;
    private readonly int _appCount;

    // Optional TeamData chunk (RosterNBA*)
    private readonly List<RosterTeamInfo> _teams = new();
    private readonly Dictionary<int, RosterTeamInfo> _teamByIndex = new();

    private SaveFileSession(
        string filePath, SaveSourceKind kind, BndlFile file, BndlChunk playerChunk,
        int arrBase, int elemStride, int count, int pdRel, int embeddedAppRel,
        Dictionary<uint, BndlNode> pdFields,
        BndlChunk? appChunk, int appBase, int appStride, int appCount)
    {
        FilePath = filePath;
        SourceKind = kind;
        _file = file;
        _playerChunk = playerChunk;
        _pU1 = playerChunk.EnsureU1();
        _playerArrayBaseBits = arrBase;
        _playerElemStrideBits = elemStride;
        _playerCount = count;
        _pdRelBits = pdRel;
        _embeddedAppRelBits = embeddedAppRel;
        _pdFields = pdFields;
        _appChunk = appChunk;
        _appU1 = appChunk?.EnsureU1();
        _appBaseBits = appBase;
        _appElemStrideBits = appStride;
        _appCount = appCount;
    }

    public static SaveFileSession Open(string filePath, SaveSourceKind kind)
    {
        var bf = BndlFile.Load(filePath);

        BndlChunk? playerChunk = null;
        int pArrBase = 0, pStride = 0, pCount = 0, pdRel = 0, embAppRel = -1;
        Dictionary<uint, BndlNode>? pdFields = null;

        BndlChunk? teamChunk = null;
        List<BndlNode>? teamNodes = null;

        BndlChunk? appChunk = null;
        int appBase = 0, appStride = 0, appCount = 0;

        foreach (var ch in bf.Chunks)
        {
            if (ch.S2Len == 0) continue;
            var nodes = BndlBits.ParseNodes(ch.EnsureU2());
            if (nodes.Count == 0) continue;

            // Case A: Direct PLAYERDATA array chunk (RosterNBA* BNDL[2], arr >= 100)
            if (playerChunk == null && nodes[0].TypeCrc == CrcPlayerData && nodes[0].ArrayCount >= 100 && nodes[0].ArrayCount < 100000)
            {
                playerChunk = ch;
                pArrBase = nodes[0].BitOffset;
                pCount = (int)nodes[0].ArrayCount;
                pStride = nodes[0].BitSize / pCount;
                pdRel = 0;
                embAppRel = -1;
                pdFields = nodes.Where(n => n.Parent == 0).GroupBy(n => n.FieldCrc).ToDictionary(g => g.Key, g => g.First());
                continue;
            }

            // Case B: Nested PLAYERDATA inside an element array (CreatedPlayers, DraftClass*)
            if (playerChunk == null)
            {
                var pdNode = nodes.FirstOrDefault(n => n.TypeCrc == CrcPlayerData && n.Parent >= 0);
                if (pdNode.TypeCrc == CrcPlayerData)
                {
                    var elemNode = nodes[pdNode.Parent];
                    if (elemNode.ArrayCount >= 1 && elemNode.ArrayCount < 10000)
                    {
                        playerChunk = ch;
                        pArrBase = elemNode.BitOffset;
                        pCount = (int)elemNode.ArrayCount;
                        pStride = elemNode.BitSize / pCount;
                        pdRel = pdNode.BitOffset;
                        var appSib = nodes.FirstOrDefault(n => n.TypeCrc == CrcAppearanceData && n.Parent == elemNode.Index);
                        embAppRel = appSib.TypeCrc == CrcAppearanceData ? appSib.BitOffset : -1;
                        pdFields = nodes.Where(n => n.Parent == pdNode.Index).GroupBy(n => n.FieldCrc).ToDictionary(g => g.Key, g => g.First());
                        continue;
                    }
                }
            }

            // TeamData chunk (RosterNBA*)
            if (teamChunk == null && nodes[0].TypeCrc == CrcTeamData && nodes[0].ArrayCount >= 30 && nodes[0].ArrayCount < 1000)
            {
                teamChunk = ch;
                teamNodes = nodes;
                continue;
            }

            // AppearanceData chunk (RosterNBA*)
            if (appChunk == null && nodes[0].TypeCrc == CrcAppearanceData && nodes[0].ArrayCount >= 100 && nodes[0].ArrayCount < 50000)
            {
                appChunk = ch;
                appBase = nodes[0].BitOffset;
                appCount = (int)nodes[0].ArrayCount;
                appStride = nodes[0].BitSize / appCount;
            }
        }

        if (playerChunk == null || pdFields == null || pCount == 0)
            throw new InvalidDataException($"File {Path.GetFileName(filePath)} tidak berisi tabel PLAYERDATA yang dikenali.");

        var session = new SaveFileSession(
            filePath, kind, bf, playerChunk, pArrBase, pStride, pCount, pdRel, embAppRel, pdFields,
            appChunk, appBase, appStride, appCount);

        if (teamChunk != null && teamNodes != null)
            session.ParseTeams(teamChunk, teamNodes);

        return session;
    }

    private void ParseTeams(BndlChunk ch, List<BndlNode> nodes)
    {
        byte[] tu1 = ch.EnsureU1();
        int count = (int)nodes[0].ArrayCount;
        int stride = nodes[0].BitSize / count;
        int baseBits = nodes[0].BitOffset;
        var children = nodes.Where(n => n.Parent == 0).GroupBy(n => n.FieldCrc).ToDictionary(g => g.Key, g => g.First());

        children.TryGetValue(Blowfish2K.Crc32Ascii("UnlocalizedTeamName"), out var nName);
        children.TryGetValue(Blowfish2K.Crc32Ascii("UnlocalizedCityName"), out var nCity);
        children.TryGetValue(Blowfish2K.Crc32Ascii("Id"), out var nId);

        for (int i = 0; i < count; i++)
        {
            int eb = baseBits + i * stride;
            string name = nName.BitSize > 0 ? BndlBits.ReadUtf16Be(tu1, eb + nName.BitOffset, nName.BitSize) : "";
            string city = nCity.BitSize > 0 ? BndlBits.ReadUtf16Be(tu1, eb + nCity.BitOffset, nCity.BitSize) : "";
            if (string.IsNullOrWhiteSpace(name)) continue;
            int tid = nId.BitSize > 0 ? (int)BndlBits.ReadUInt(tu1, eb + nId.BitOffset, nId.BitSize) : i;
            var info = new RosterTeamInfo(i, tid, city, name, i, 0);
            _teams.Add(info);
            _teamByIndex[i] = info;
        }
    }

    public (List<RosterPlayerSummary> Players, List<RosterTeamInfo> Teams) ReadAllSummaries()
    {
        var players = new List<RosterPlayerSummary>();
        var teamCounts = new Dictionary<int, int>();

        for (int i = 0; i < _playerCount; i++)
        {
            int pb = PlayerBaseBit(i);
            string last = ReadStr(pb, CrcLastName);
            string first = ReadStr(pb, CrcFirstName);
            if (string.IsNullOrWhiteSpace(last) && string.IsNullOrWhiteSpace(first))
                continue;

            int storedOvr = (int)ReadUInt(pb, CrcOverall);
            int ovr = storedOvr > 0 ? storedOvr : EstimateOvrFromU1(pb);
            int pos1 = Math.Clamp((int)ReadUInt(pb, Blowfish2K.Crc32Ascii("Position")), 0, 4);
            int pos2 = Math.Clamp((int)ReadUInt(pb, Blowfish2K.Crc32Ascii("SecondaryPosition")), 0, 5);
            int jersey = Math.Clamp((int)ReadUInt(pb, Blowfish2K.Crc32Ascii("JerseyNumber")), 0, 99);
            string nick = ReadStr(pb, CrcNickName);
            int photoId = (int)ReadUInt(pb, CrcPhotoId);
            int actionShotId = (int)ReadUInt(pb, CrcActionShotId);
            int graphicId = (int)ReadUInt(pb, CrcGraphicId);
            int uniqueId = (int)ReadUInt(pb, CrcUniqueId);
            bool isDraftProspect = ReadUInt(pb, Blowfish2K.Crc32Ascii("IsDraftProspect")) != 0;

            int teamIdx = -1;
            string teamName;
            RosterPlayerGroup group;

            if (SourceKind == SaveSourceKind.CreatedPlayers)
            {
                group = RosterPlayerGroup.Unassigned;
                teamName = "Created Player";
            }
            else if (SourceKind == SaveSourceKind.DraftClass || isDraftProspect)
            {
                group = RosterPlayerGroup.DraftClass;
                teamName = "Draft Class";
            }
            else
            {
                int curTeam = unchecked((int)ReadUInt(pb, CrcCurTeam));
                if (curTeam >= 0 && _teamByIndex.TryGetValue(curTeam, out var tInfo))
                {
                    teamIdx = tInfo.Index;
                    teamName = tInfo.FullName;
                    group = RosterPlayerGroup.Team;
                    teamCounts[teamIdx] = teamCounts.GetValueOrDefault(teamIdx) + 1;
                }
                else if (storedOvr > 0)
                {
                    group = RosterPlayerGroup.FreeAgency;
                    teamName = "Free Agency";
                }
                else
                {
                    group = RosterPlayerGroup.Unassigned;
                    teamName = "Unassigned";
                }
            }

            players.Add(new RosterPlayerSummary
            {
                Index = i,
                Address = i, // slot index inside BNDL file
                FirstName = first,
                LastName = last,
                Nickname = nick,
                Ovr = ovr,
                Pos1 = pos1,
                Pos2 = pos2,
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

        var outTeams = _teams.Select(t => t with { PlayerCount = teamCounts.GetValueOrDefault(t.Index, 0) }).ToList();
        return (players, outTeams);
    }

    public RosterPlayerDetail LoadPlayerDetail(RosterPlayerSummary summary)
    {
        int i = summary.Index;
        int pb = PlayerBaseBit(i);
        byte[] raw = new byte[RosterSchema.PlayerStride];

        RosterSchema.WriteUtf16(raw.AsSpan(RosterSchema.OffLastName, 40), ReadStr(pb, CrcLastName));
        RosterSchema.WriteUtf16(raw.AsSpan(RosterSchema.OffFirstName, 40), ReadStr(pb, CrcFirstName));
        RosterSchema.WriteUtf16(raw.AsSpan(RosterSchema.OffNickname, 32), ReadStr(pb, CrcNickName));
        RosterSchema.WriteUtf16(raw.AsSpan(RosterSchema.OffJerseyNickname, 32), ReadStr(pb, CrcJerseyNick));

        float wt = BitConverter.UInt32BitsToSingle(ReadUInt(pb, CrcWeight));
        if (float.IsNaN(wt) || wt < 100 || wt > 450) wt = 210f;
        BinaryPrimitives.WriteSingleLittleEndian(raw.AsSpan(RosterSchema.OffWeightLbs, 4), wt);

        raw[RosterSchema.OffOverall] = (byte)Math.Clamp((int)ReadUInt(pb, CrcOverall), 0, 99);
        BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(RosterSchema.OffCollegeId, 2), (ushort)ReadUInt(pb, CrcCollegeId));
        BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(RosterSchema.OffDraftedTeamId, 2), (ushort)ReadUInt(pb, CrcDraftTeamId));
        BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(RosterSchema.OffPortraitTeamId, 2), (ushort)ReadUInt(pb, CrcPortraitTeamId));
        BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(RosterSchema.OffActionShotId, 2), (ushort)ReadUInt(pb, CrcActionShotId));
        BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(RosterSchema.OffPhotoId, 2), (ushort)ReadUInt(pb, CrcPhotoId));
        BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(RosterSchema.OffGraphicId, 2), (ushort)ReadUInt(pb, CrcGraphicId));
        BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(RosterSchema.OffPlayerUniqueId, 2), (ushort)ReadUInt(pb, CrcUniqueId));

        for (int y = 0; y < RosterSchema.ContractYearCount; y++)
            RosterSchema.WriteContractWage(raw, y, (int)ReadUInt(pb, WageCrcs[y]));

        for (int k = 0; k < AttrCrcs.Length; k++)
            raw[RosterSchema.OffAttributes + k] = (byte)ReadUInt(pb, AttrCrcs[k]);

        for (int k = 0; k < TendCrcs.Length; k++)
            raw[RosterSchema.OffTendencies + k] = (byte)ReadUInt(pb, TendCrcs[k]);

        for (int k = 0; k < BadgeCrcs.Length; k++)
            RosterSchema.SetBadgeLevel(raw, k, (int)ReadUInt(pb, BadgeCrcs[k]));

        // Clear CachedOverallValid so NBA 2K23 recalculates true OVR from updated attributes on load
        RosterSchema.WriteBitField(raw, RosterSchema.FldCachedOverallValid, 0);

        foreach (var (crc, def) in BitFieldCrcBindings)
        {
            if (_pdFields.TryGetValue(crc, out var node))
            {
                int v = (int)BndlBits.ReadUInt(_pU1, pb + node.BitOffset, node.BitSize);
                RosterSchema.WriteBitField(raw, def, v);
            }
        }

        // Height & Wingspan (tenths of mm: 20828 -> 208.28 cm)
        double heightCm = 0, wingspanCm = 0;
        int appIdx = -1;
        if (_embeddedAppRelBits >= 0)
        {
            int ab = _playerArrayBaseBits + i * _playerElemStrideBits + _embeddedAppRelBits;
            heightCm = BndlBits.ReadUInt(_pU1, ab, 15) / 100.0;
            wingspanCm = BndlBits.ReadUInt(_pU1, ab + 15, 15) / 100.0;
        }
        else if (_appU1 != null)
        {
            appIdx = unchecked((int)ReadUInt(pb, CrcAppearancePtr));
            if (appIdx >= 0 && appIdx < _appCount)
            {
                int ab = _appBaseBits + appIdx * _appElemStrideBits;
                heightCm = BndlBits.ReadUInt(_appU1, ab, 15) / 100.0;
                wingspanCm = BndlBits.ReadUInt(_appU1, ab + 15, 15) / 100.0;
            }
        }

        return new RosterPlayerDetail
        {
            Summary = summary,
            RawBytes = raw,
            BodyAddress = appIdx,
            HeightCm = heightCm,
            WingspanCm = wingspanCm
        };
    }

    public (bool Success, string Message) SavePlayerDetail(RosterPlayerDetail detail, bool flushToDisk = true)
    {
        PatchPlayerInMemory(detail);
        if (!flushToDisk) return (true, "OK");
        return FlushToDisk($"Perubahan untuk {detail.Summary.FullName} disimpan ke {Path.GetFileName(FilePath)}.");
    }

    public (bool Success, string Message) SaveBatch(IReadOnlyList<RosterPlayerDetail> details)
    {
        foreach (var d in details) PatchPlayerInMemory(d);
        return FlushToDisk($"{details.Count} pemain disimpan ke {Path.GetFileName(FilePath)}.");
    }

    private void PatchPlayerInMemory(RosterPlayerDetail detail)
    {
        int i = detail.Summary.Index;
        int pb = PlayerBaseBit(i);
        byte[] raw = detail.RawBytes;

        WriteStr(pb, CrcLastName, RosterSchema.ReadUtf16(raw.AsSpan(RosterSchema.OffLastName, 40)));
        WriteStr(pb, CrcFirstName, RosterSchema.ReadUtf16(raw.AsSpan(RosterSchema.OffFirstName, 40)));
        WriteStr(pb, CrcNickName, RosterSchema.ReadUtf16(raw.AsSpan(RosterSchema.OffNickname, 32)));
        WriteStr(pb, CrcJerseyNick, RosterSchema.ReadUtf16(raw.AsSpan(RosterSchema.OffJerseyNickname, 32)));

        float wt = BinaryPrimitives.ReadSingleLittleEndian(raw.AsSpan(RosterSchema.OffWeightLbs, 4));
        WriteUInt(pb, CrcWeight, BitConverter.SingleToUInt32Bits(wt));

        WriteUInt(pb, CrcOverall, raw[RosterSchema.OffOverall]);
        WriteUInt(pb, CrcCollegeId, BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(RosterSchema.OffCollegeId, 2)));
        WriteUInt(pb, CrcDraftTeamId, BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(RosterSchema.OffDraftedTeamId, 2)));

        for (int y = 0; y < RosterSchema.ContractYearCount; y++)
            WriteUInt(pb, WageCrcs[y], (uint)RosterSchema.ReadContractWage(raw, y));

        for (int k = 0; k < AttrCrcs.Length; k++)
            WriteUInt(pb, AttrCrcs[k], raw[RosterSchema.OffAttributes + k]);

        for (int k = 0; k < TendCrcs.Length; k++)
            WriteUInt(pb, TendCrcs[k], raw[RosterSchema.OffTendencies + k]);

        for (int k = 0; k < BadgeCrcs.Length; k++)
            WriteUInt(pb, BadgeCrcs[k], (uint)RosterSchema.GetBadgeLevel(raw, k));

        // Clear CachedOverallValid so NBA 2K23 recalculates true OVR from updated attributes on load
        RosterSchema.WriteBitField(raw, RosterSchema.FldCachedOverallValid, 0);

        foreach (var (crc, def) in BitFieldCrcBindings)
        {
            if (_pdFields.TryGetValue(crc, out var node))
            {
                uint v = (uint)Math.Max(0, RosterSchema.ReadBitField(raw, def));
                BndlBits.WriteUInt(_pU1, pb + node.BitOffset, node.BitSize, v);
            }
        }
        _playerChunk.Dirty = true;

        // Height & Wingspan
        if (detail.HeightCm is >= 120 and <= 260)
        {
            uint ht = (uint)Math.Clamp((int)Math.Round(detail.HeightCm * 100.0), 12000, 26000);
            uint ws = (uint)Math.Clamp((int)Math.Round(detail.WingspanCm * 100.0), 12000, 28000);
            if (_embeddedAppRelBits >= 0)
            {
                int ab = _playerArrayBaseBits + i * _playerElemStrideBits + _embeddedAppRelBits;
                BndlBits.WriteUInt(_pU1, ab, 15, ht);
                BndlBits.WriteUInt(_pU1, ab + 15, 15, ws);
            }
            else if (_appU1 != null && _appChunk != null && detail.BodyAddress >= 0 && detail.BodyAddress < _appCount)
            {
                int ab = _appBaseBits + (int)detail.BodyAddress * _appElemStrideBits;
                BndlBits.WriteUInt(_appU1, ab, 15, ht);
                BndlBits.WriteUInt(_appU1, ab + 15, 15, ws);
                _appChunk.Dirty = true;
            }
        }

        // Sync summary
        detail.Summary.LastName = RosterSchema.ReadUtf16(raw.AsSpan(RosterSchema.OffLastName, 40));
        detail.Summary.FirstName = RosterSchema.ReadUtf16(raw.AsSpan(RosterSchema.OffFirstName, 40));
        detail.Summary.Nickname = RosterSchema.ReadUtf16(raw.AsSpan(RosterSchema.OffNickname, 32));
        detail.Summary.Ovr = RosterSchema.EstimateOvrIfZero(raw);
        detail.Summary.Pos1 = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldPos1), 0, 4);
        detail.Summary.Pos2 = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldPos2), 0, 5);
        detail.Summary.Jersey = RosterSchema.ReadBitField(raw, RosterSchema.FldJerseyNumber);
    }

    private (bool Success, string Message) FlushToDisk(string okMsg)
    {
        try
        {
            _file.Save(FilePath, createBackup: true);
            return (true, okMsg);
        }
        catch (Exception ex)
        {
            return (false, $"Gagal menyimpan {Path.GetFileName(FilePath)}: {ex.Message}");
        }
    }

    private int PlayerBaseBit(int idx) => _playerArrayBaseBits + idx * _playerElemStrideBits + _pdRelBits;

    private uint ReadUInt(int pb, uint fieldCrc) =>
        _pdFields.TryGetValue(fieldCrc, out var n) ? BndlBits.ReadUInt(_pU1, pb + n.BitOffset, n.BitSize) : 0u;

    private void WriteUInt(int pb, uint fieldCrc, uint val)
    {
        if (_pdFields.TryGetValue(fieldCrc, out var n))
            BndlBits.WriteUInt(_pU1, pb + n.BitOffset, n.BitSize, val);
    }

    private string ReadStr(int pb, uint fieldCrc) =>
        _pdFields.TryGetValue(fieldCrc, out var n) ? BndlBits.ReadUtf16Be(_pU1, pb + n.BitOffset, n.BitSize) : string.Empty;

    private void WriteStr(int pb, uint fieldCrc, string val)
    {
        if (_pdFields.TryGetValue(fieldCrc, out var n))
            BndlBits.WriteUtf16Be(_pU1, pb + n.BitOffset, n.BitSize, val);
    }

    private int EstimateOvrFromU1(int pb)
    {
        int[] core = { 0, 5, 6, 7, 9, 11, 13, 14, 15, 24, 29, 32, 34 };
        int sum = 0;
        foreach (int c in core)
            sum += RosterSchema.DecodeAttribute((byte)ReadUInt(pb, AttrCrcs[c]));
        return Math.Clamp((int)Math.Round(sum / (double)core.Length), 40, 99);
    }

    private static (string Name, BitFieldDef Def)[] BuildBitFieldBindings()
    {
        var list = new List<(string, BitFieldDef)>
        {
            // Vitals
            ("BirthYear", RosterSchema.FldBirthYear),
            ("BirthMonth", RosterSchema.FldBirthMonth),
            ("BirthDay", RosterSchema.FldBirthDay),
            ("Type", RosterSchema.FldPlayerType),
            ("IsActive", RosterSchema.FldIsActive),
            ("IsHidden", RosterSchema.FldIsHidden),
            ("IsGenerated", RosterSchema.FldIsGenerated),
            ("IsDraftProspect", RosterSchema.FldIsDraftProspect),
            ("WasDrafted", RosterSchema.FldWasDrafted),
            ("JerseyNumber", RosterSchema.FldJerseyNumber),
            ("PeakAge", RosterSchema.FldPeakStart),
            ("PeakEnd", RosterSchema.FldPeakEnd),
            ("IsDLeagueSendDown", RosterSchema.FldIsGLeagueSendDown),
            ("GLeagueTeam", RosterSchema.FldGLeagueTeam),
            ("Position", RosterSchema.FldPos1),
            ("SecondaryPosition", RosterSchema.FldPos2),
            ("TertiaryPosition", RosterSchema.FldPos3),
            ("BestHand", RosterSchema.FldDomHand),
            ("BestDunkHand", RosterSchema.FldDomDunkHand),
            ("PlayType1", RosterSchema.FldPlayType1),
            ("PlayType2", RosterSchema.FldPlayType2),
            ("PlayType3", RosterSchema.FldPlayType3),
            ("PlayType4", RosterSchema.FldPlayType4),
            ("IsPlayInitiator", RosterSchema.FldPlayInitiator),
            ("FlipFirstLastNames", RosterSchema.FldNameOrder),
            ("YearDrafted_Internal", RosterSchema.FldDraftYearRaw),
            ("CreatedNickname", RosterSchema.FldCreatedNickname),
            ("IsHistoric", RosterSchema.FldIsHistoric),
            ("IsDLeague", RosterSchema.FldIsGLeague),
            ("RecentDraftSigning", RosterSchema.FldRecentDraftSigning),
            ("QualifiesForWorldSquad", RosterSchema.FldQualifiesWorld),
            ("Loyalty", RosterSchema.FldLoyalty),
            ("PlayForWinner", RosterSchema.FldPlayForWinner),
            ("FinancialSecurity", RosterSchema.FldFinancialSec),
            ("ForceNonStarter", RosterSchema.FldForceNonStarter),
            ("DraftedPick", RosterSchema.FldDraftPick),
            ("DraftedRound", RosterSchema.FldDraftRound),
            ("CachedOverallValid", RosterSchema.FldCachedOverallValid),
            ("IsProtectedInDraft", RosterSchema.FldProtectedInDraft),
            ("MakeACoach", RosterSchema.FldBecomeCoach),
            ("RosterYear", RosterSchema.FldRosterYear),
            ("JerseyNameType", RosterSchema.FldNameShowcase),
            ("YearsPro", RosterSchema.FldYearsPro),
            ("MinPotential", RosterSchema.FldMinPotential),
            ("MaxPotential", RosterSchema.FldMaxPotential),
            ("BoomPercent", RosterSchema.FldBoomPercent),
            ("BustPercent", RosterSchema.FldBustPercent),
            ("MustRetireNextYear", RosterSchema.FldMustRetireNextYear),

            // Contract
            ("TwoWayNBADaysLeft", RosterSchema.FldTwoWayDaysLeft),
            ("ResignStatus", RosterSchema.FldContractThought),
            ("ContractOption", RosterSchema.FldContractOption),
            ("ExtNoTradeClause", RosterSchema.FldExtNoTrade),
            ("FreeAgencyType", RosterSchema.FldContractType),
            ("YearsLeft", RosterSchema.FldYearsLeft),
            ("ContractLength", RosterSchema.FldOrigContractYrs),
            ("ExtensionLength", RosterSchema.FldExtLength),
            ("ExtensionOption", RosterSchema.FldExtOption),
            ("NoTradeClause", RosterSchema.FldNoTrade),
            ("BirdYears", RosterSchema.FldBirdYears),
            ("EuroStashYearsLeft", RosterSchema.FldEuroStashYears),

            // Career Highs (14)
            ("CareerHighTotalPoints", RosterSchema.CareerHighFields[0]),
            ("CareerHighFieldGoalsMade", RosterSchema.CareerHighFields[1]),
            ("CareerHighFieldGoalsAttempted", RosterSchema.CareerHighFields[2]),
            ("CareerHighThreePointShotsMade", RosterSchema.CareerHighFields[3]),
            ("CareerHighThreePointShotsAttempted", RosterSchema.CareerHighFields[4]),
            ("CareerHighFreeThrowsMade", RosterSchema.CareerHighFields[5]),
            ("CareerHighFreeThrowsAttempted", RosterSchema.CareerHighFields[6]),
            ("CareerHighRebounds", RosterSchema.CareerHighFields[7]),
            ("CareerHighOffensiveRebounds", RosterSchema.CareerHighFields[8]),
            ("CareerHighDefensiveRebounds", RosterSchema.CareerHighFields[9]),
            ("CareerHighAssists", RosterSchema.CareerHighFields[10]),
            ("CareerHighSteals", RosterSchema.CareerHighFields[11]),
            ("CareerHighBlocks", RosterSchema.CareerHighFields[12]),
            ("CareerHighMinutesPlayed", RosterSchema.CareerHighFields[13]),

            // Season Highs (14)
            ("SeasonHighTotalPoints", RosterSchema.SeasonHighFields[0]),
            ("SeasonHighFieldGoalsMade", RosterSchema.SeasonHighFields[1]),
            ("SeasonHighFieldGoalsAttempted", RosterSchema.SeasonHighFields[2]),
            ("SeasonHighThreePointShotsMade", RosterSchema.SeasonHighFields[3]),
            ("SeasonHighThreePointShotsAttempted", RosterSchema.SeasonHighFields[4]),
            ("SeasonHighFreeThrowsMade", RosterSchema.SeasonHighFields[5]),
            ("SeasonHighFreeThrowsAttempted", RosterSchema.SeasonHighFields[6]),
            ("SeasonHighRebounds", RosterSchema.SeasonHighFields[7]),
            ("SeasonHighOffensiveRebounds", RosterSchema.SeasonHighFields[8]),
            ("SeasonHighDefensiveRebounds", RosterSchema.SeasonHighFields[9]),
            ("SeasonHighAssists", RosterSchema.SeasonHighFields[10]),
            ("SeasonHighSteals", RosterSchema.SeasonHighFields[11]),
            ("SeasonHighBlocks", RosterSchema.SeasonHighFields[12]),
            ("SeasonHighMinutesPlayed", RosterSchema.SeasonHighFields[13]),
        };

        // Hot Zones (14) & Signature Moves (42) — Keys match reflection names 1:1!
        foreach (var hz in RosterSchema.HotZones) list.Add((hz.Field.Key, hz.Field));
        foreach (var sig in RosterSchema.Signatures) list.Add((sig.Field.Key, sig.Field));

        return list.ToArray();
    }
}

using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace NBA2K23ShotTrainer;

internal sealed class ProfileImportOptions
{
    public bool ImportAttributes { get; set; } = true;
    public bool ImportTendencies { get; set; } = true;
    public bool ImportBadges { get; set; } = true;
    public bool ImportHotZones { get; set; } = true;
    public bool ImportSignatures { get; set; } = true;
    public bool ImportVitals { get; set; } = false; // Default OFF so Create-a-Player face/body/name stay safe
}

internal sealed class PlayerProfileData
{
    public string SourceName { get; set; } = string.Empty;
    public Dictionary<int, int> Attributes { get; } = new();      // attr index -> 25..99
    public Dictionary<int, int> Tendencies { get; } = new();      // tend index -> 0..99
    public Dictionary<int, int> Badges { get; } = new();          // badge index -> 0..4
    public Dictionary<int, int> HotZones { get; } = new();        // hotzone index -> 0..2
    public Dictionary<int, int> Signatures { get; } = new();      // sig index -> raw id
    public Dictionary<string, string> Vitals { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Warnings { get; } = new();
}

internal sealed record ProfileApplySummary(
    int Attributes,
    int Tendencies,
    int Badges,
    int HotZones,
    int Signatures,
    int Vitals,
    List<string> Warnings)
{
    public int Total => Attributes + Tendencies + Badges + HotZones + Signatures + Vitals;
}

/// <summary>
/// Structured JSON &amp; CSV player profile exporter/importer designed for building custom
/// rosters (e.g., 2026-27 draft prospects / created players like Cooper Flagg) without
/// manually clicking 200+ sliders, badges, hot zones, and signature moves.
/// </summary>
internal static class PlayerProfileIo
{
    private static readonly Dictionary<string, int> AttrLookup = BuildAttrLookup();
    private static readonly Dictionary<string, int> TendLookup = BuildTendLookup();
    private static readonly Dictionary<string, int> BadgeLookup = BuildBadgeLookup();
    private static readonly Dictionary<string, int> HotZoneLookup = BuildHotZoneLookup();
    private static readonly Dictionary<string, int> SigLookup = BuildSigLookup();

    // =========================================================================
    // EXPORT (JSON & CSV TEMPLATES FROM ANY LOADED PLAYER)
    // =========================================================================
    public static void ExportToJson(RosterPlayerDetail detail, string path)
    {
        using var stream = File.Create(path);
        using var w = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true });

        w.WriteStartObject();
        w.WriteString("format", "NBA2K23_PlayerProfile_v1");
        w.WriteString("playerName", detail.Summary.FullName);
        w.WriteString("exportedAt", DateTime.Now.ToString("yyyy-MM-dd HH:mm"));

        // Vitals (optional on import; default OFF so created player body/name are preserved)
        w.WriteStartObject("vitals");
        byte[] raw = detail.RawBytes;
        w.WriteNumber("Overall", detail.Summary.Ovr);
        w.WriteString("Position", RosterSchema.PositionNames[Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldPos1), 0, 4)]);
        w.WriteString("2nd Position", RosterSchema.PositionNames[Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldPos2), 0, 5)]);
        w.WriteString("3rd Position", RosterSchema.PositionNames[Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldPos3), 0, 5)]);
        w.WriteNumber("Number", RosterSchema.ReadBitField(raw, RosterSchema.FldJerseyNumber));
        w.WriteNumber("Birth Year", RosterSchema.ReadBitField(raw, RosterSchema.FldBirthYear));
        w.WriteNumber("Birth Month", RosterSchema.ReadBitField(raw, RosterSchema.FldBirthMonth));
        w.WriteNumber("Birth Day", RosterSchema.ReadBitField(raw, RosterSchema.FldBirthDay));
        int dYr = RosterSchema.ReadBitField(raw, RosterSchema.FldDraftYearRaw);
        w.WriteNumber("Draft Year", dYr > 0 ? 1900 + dYr : 0);
        w.WriteNumber("Draft Round", RosterSchema.ReadBitField(raw, RosterSchema.FldDraftRound));
        w.WriteNumber("Draft Pick", RosterSchema.ReadBitField(raw, RosterSchema.FldDraftPick));
        w.WriteNumber("Years Pro", RosterSchema.ReadBitField(raw, RosterSchema.FldYearsPro));
        w.WriteString("Dominant Hand", RosterSchema.HandNames[Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldDomHand), 0, 1)]);
        w.WriteNumber("Peak Start", RosterSchema.ReadBitField(raw, RosterSchema.FldPeakStart));
        w.WriteNumber("Peak End", RosterSchema.ReadBitField(raw, RosterSchema.FldPeakEnd));
        w.WriteNumber("Min Potential", RosterSchema.ReadBitField(raw, RosterSchema.FldMinPotential));
        w.WriteNumber("Max Potential", RosterSchema.ReadBitField(raw, RosterSchema.FldMaxPotential));
        w.WriteNumber("Boom %", RosterSchema.ReadBitField(raw, RosterSchema.FldBoomPercent));
        w.WriteNumber("Bust %", RosterSchema.ReadBitField(raw, RosterSchema.FldBustPercent));
        w.WriteNumber("Loyalty", RosterSchema.ReadBitField(raw, RosterSchema.FldLoyalty));
        w.WriteNumber("Play For Winner", RosterSchema.ReadBitField(raw, RosterSchema.FldPlayForWinner));
        w.WriteNumber("Financial Security", RosterSchema.ReadBitField(raw, RosterSchema.FldFinancialSec));
        w.WriteNumber("Weight (lbs)", Math.Round(BinaryPrimitives.ReadSingleLittleEndian(raw.AsSpan(RosterSchema.OffWeightLbs, 4)), 1));
        if (detail.HeightCm is >= 120 and <= 260) w.WriteNumber("Height (cm)", Math.Round(detail.HeightCm, 1));
        if (detail.WingspanCm is >= 120 and <= 280) w.WriteNumber("Wingspan (cm)", Math.Round(detail.WingspanCm, 1));
        w.WriteEndObject();

        // Attributes (57)
        w.WriteStartObject("attributes");
        for (int i = 0; i < RosterSchema.Attributes.Length; i++)
            w.WriteNumber(RosterSchema.Attributes[i].Name, RosterSchema.DecodeAttribute(raw[RosterSchema.OffAttributes + i]));
        w.WriteEndObject();

        // Tendencies (99)
        w.WriteStartObject("tendencies");
        for (int i = 0; i < RosterSchema.Tendencies.Length; i++)
            w.WriteNumber(RosterSchema.Tendencies[i].Name, Math.Clamp((int)raw[RosterSchema.OffTendencies + i], 0, 99));
        w.WriteEndObject();

        // Badges (64)
        w.WriteStartObject("badges");
        for (int i = 0; i < RosterSchema.Badges.Length; i++)
        {
            int lvl = Math.Clamp(RosterSchema.GetBadgeLevel(raw, i), 0, 4);
            w.WriteString(RosterSchema.Badges[i].Name, RosterSchema.BadgeLevelNames[lvl]);
        }
        w.WriteEndObject();

        // Hot Zones (14)
        w.WriteStartObject("hotZones");
        foreach (var hz in RosterSchema.HotZones)
        {
            int heat = Math.Clamp(RosterSchema.ReadBitField(raw, hz.Field), 0, 2);
            w.WriteString(hz.Field.Label, RosterSchema.HotZoneNames[heat]);
        }
        w.WriteEndObject();

        // Signature Moves (42)
        w.WriteStartObject("signatures");
        foreach (var sig in RosterSchema.Signatures)
        {
            int val = RosterSchema.ReadBitField(raw, sig.Field);
            if (sig.Field.Key == "ShotTiming" && val >= 0 && val < RosterSchema.ShotTimingNames.Length)
                w.WriteString(sig.Field.Label, RosterSchema.ShotTimingNames[val]);
            else
                w.WriteNumber(sig.Field.Label, val);
        }
        w.WriteEndObject();

        w.WriteEndObject();
    }

    public static void ExportToCsv(RosterPlayerDetail detail, string path)
    {
        var sb = new StringBuilder(8192);
        sb.AppendLine("Category,Field,Value");

        byte[] raw = detail.RawBytes;
        void Row(string cat, string field, string val) =>
            sb.Append(CsvEsc(cat)).Append(',').Append(CsvEsc(field)).Append(',').AppendLine(CsvEsc(val));

        Row("Meta", "PlayerName", detail.Summary.FullName);

        // Vitals
        Row("Vitals", "Overall", detail.Summary.Ovr.ToString(CultureInfo.InvariantCulture));
        Row("Vitals", "Position", RosterSchema.PositionNames[Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldPos1), 0, 4)]);
        Row("Vitals", "2nd Position", RosterSchema.PositionNames[Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldPos2), 0, 5)]);
        Row("Vitals", "3rd Position", RosterSchema.PositionNames[Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldPos3), 0, 5)]);
        Row("Vitals", "Number", RosterSchema.ReadBitField(raw, RosterSchema.FldJerseyNumber).ToString(CultureInfo.InvariantCulture));
        Row("Vitals", "Birth Year", RosterSchema.ReadBitField(raw, RosterSchema.FldBirthYear).ToString(CultureInfo.InvariantCulture));
        Row("Vitals", "Birth Month", RosterSchema.ReadBitField(raw, RosterSchema.FldBirthMonth).ToString(CultureInfo.InvariantCulture));
        Row("Vitals", "Birth Day", RosterSchema.ReadBitField(raw, RosterSchema.FldBirthDay).ToString(CultureInfo.InvariantCulture));
        int dYr = RosterSchema.ReadBitField(raw, RosterSchema.FldDraftYearRaw);
        Row("Vitals", "Draft Year", (dYr > 0 ? 1900 + dYr : 0).ToString(CultureInfo.InvariantCulture));
        Row("Vitals", "Draft Round", RosterSchema.ReadBitField(raw, RosterSchema.FldDraftRound).ToString(CultureInfo.InvariantCulture));
        Row("Vitals", "Draft Pick", RosterSchema.ReadBitField(raw, RosterSchema.FldDraftPick).ToString(CultureInfo.InvariantCulture));
        Row("Vitals", "Years Pro", RosterSchema.ReadBitField(raw, RosterSchema.FldYearsPro).ToString(CultureInfo.InvariantCulture));
        Row("Vitals", "Dominant Hand", RosterSchema.HandNames[Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldDomHand), 0, 1)]);
        Row("Vitals", "Peak Start", RosterSchema.ReadBitField(raw, RosterSchema.FldPeakStart).ToString(CultureInfo.InvariantCulture));
        Row("Vitals", "Peak End", RosterSchema.ReadBitField(raw, RosterSchema.FldPeakEnd).ToString(CultureInfo.InvariantCulture));
        Row("Vitals", "Min Potential", RosterSchema.ReadBitField(raw, RosterSchema.FldMinPotential).ToString(CultureInfo.InvariantCulture));
        Row("Vitals", "Max Potential", RosterSchema.ReadBitField(raw, RosterSchema.FldMaxPotential).ToString(CultureInfo.InvariantCulture));
        Row("Vitals", "Boom %", RosterSchema.ReadBitField(raw, RosterSchema.FldBoomPercent).ToString(CultureInfo.InvariantCulture));
        Row("Vitals", "Bust %", RosterSchema.ReadBitField(raw, RosterSchema.FldBustPercent).ToString(CultureInfo.InvariantCulture));
        Row("Vitals", "Loyalty", RosterSchema.ReadBitField(raw, RosterSchema.FldLoyalty).ToString(CultureInfo.InvariantCulture));
        Row("Vitals", "Play For Winner", RosterSchema.ReadBitField(raw, RosterSchema.FldPlayForWinner).ToString(CultureInfo.InvariantCulture));
        Row("Vitals", "Financial Security", RosterSchema.ReadBitField(raw, RosterSchema.FldFinancialSec).ToString(CultureInfo.InvariantCulture));
        Row("Vitals", "Weight (lbs)", Math.Round(BinaryPrimitives.ReadSingleLittleEndian(raw.AsSpan(RosterSchema.OffWeightLbs, 4)), 1).ToString(CultureInfo.InvariantCulture));
        if (detail.HeightCm is >= 120 and <= 260) Row("Vitals", "Height (cm)", Math.Round(detail.HeightCm, 1).ToString(CultureInfo.InvariantCulture));
        if (detail.WingspanCm is >= 120 and <= 280) Row("Vitals", "Wingspan (cm)", Math.Round(detail.WingspanCm, 1).ToString(CultureInfo.InvariantCulture));

        // Attributes
        for (int i = 0; i < RosterSchema.Attributes.Length; i++)
            Row("Attributes", RosterSchema.Attributes[i].Name, RosterSchema.DecodeAttribute(raw[RosterSchema.OffAttributes + i]).ToString(CultureInfo.InvariantCulture));

        // Tendencies
        for (int i = 0; i < RosterSchema.Tendencies.Length; i++)
            Row("Tendencies", RosterSchema.Tendencies[i].Name, Math.Clamp((int)raw[RosterSchema.OffTendencies + i], 0, 99).ToString(CultureInfo.InvariantCulture));

        // Badges
        for (int i = 0; i < RosterSchema.Badges.Length; i++)
        {
            int lvl = Math.Clamp(RosterSchema.GetBadgeLevel(raw, i), 0, 4);
            Row("Badges", RosterSchema.Badges[i].Name, RosterSchema.BadgeLevelNames[lvl]);
        }

        // Hot Zones
        foreach (var hz in RosterSchema.HotZones)
        {
            int heat = Math.Clamp(RosterSchema.ReadBitField(raw, hz.Field), 0, 2);
            Row("HotZones", hz.Field.Label, RosterSchema.HotZoneNames[heat]);
        }

        // Signatures
        foreach (var sig in RosterSchema.Signatures)
        {
            int val = RosterSchema.ReadBitField(raw, sig.Field);
            string sval = sig.Field.Key == "ShotTiming" && val >= 0 && val < RosterSchema.ShotTimingNames.Length
                ? RosterSchema.ShotTimingNames[val]
                : val.ToString(CultureInfo.InvariantCulture);
            Row("Signatures", sig.Field.Label, sval);
        }

        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    // =========================================================================
    // PARSE (AUTO-DETECT JSON OR CSV)
    // =========================================================================
    public static PlayerProfileData ParseFile(string path)
    {
        string text = File.ReadAllText(path, Encoding.UTF8).TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        if (text.StartsWith("{"))
            return ParseJson(text, Path.GetFileName(path));
        return ParseCsv(text, Path.GetFileName(path));
    }

    public static PlayerProfileData ParseJson(string json, string sourceName = "JSON")
    {
        var data = new PlayerProfileData { SourceName = sourceName };
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Root JSON harus berupa object { ... }.");

        foreach (var prop in root.EnumerateObject())
        {
            string sec = NormalizeKey(prop.Name);
            if (sec is "playername" or "name")
            {
                data.SourceName = prop.Value.ToString();
                continue;
            }
            if (sec is "format" or "exportedat" or "notes" or "comment")
                continue;

            if (prop.Value.ValueKind != JsonValueKind.Object) continue;

            foreach (var item in prop.Value.EnumerateObject())
            {
                string rawVal = item.Value.ValueKind == JsonValueKind.String
                    ? (item.Value.GetString() ?? "")
                    : item.Value.ToString();
                AddEntry(data, sec, item.Name, rawVal);
            }
        }
        return data;
    }

    public static PlayerProfileData ParseCsv(string csv, string sourceName = "CSV")
    {
        var data = new PlayerProfileData { SourceName = sourceName };
        using var sr = new StringReader(csv);
        string? line;
        bool firstNonEmpty = true;
        while ((line = sr.ReadLine()) != null)
        {
            if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith("#")) continue;
            var cols = SplitCsvLine(line);
            if (cols.Count < 2) continue;

            if (firstNonEmpty)
            {
                firstNonEmpty = false;
                string c0 = NormalizeKey(cols[0]);
                string c1 = NormalizeKey(cols[1]);
                if (c0 is "category" or "section" or "kategori" && c1 is "field" or "name" or "key" or "stat")
                    continue; // header row
            }

            if (cols.Count >= 3)
            {
                string cat = NormalizeKey(cols[0]);
                if (cat == "meta")
                {
                    if (NormalizeKey(cols[1]) is "playername" or "name") data.SourceName = cols[2].Trim();
                    continue;
                }
                AddEntry(data, cat, cols[1], cols[2]);
            }
            else
            {
                // 2-column fallback: Field,Value (auto-detect section)
                AddEntry(data, "auto", cols[0], cols[1]);
            }
        }
        return data;
    }

    // =========================================================================
    // APPLY TO LOADED PLAYER DETAIL (SAFE IN-MEMORY PATCH; USER CLICKS APPLY)
    // =========================================================================
    public static ProfileApplySummary ApplyToPlayer(RosterPlayerDetail detail, PlayerProfileData profile, ProfileImportOptions opt)
    {
        byte[] raw = detail.RawBytes;
        int aCnt = 0, tCnt = 0, bCnt = 0, hCnt = 0, sCnt = 0, vCnt = 0;
        var warns = new List<string>(profile.Warnings);

        if (opt.ImportAttributes)
        {
            foreach (var kv in profile.Attributes)
            {
                raw[RosterSchema.OffAttributes + kv.Key] = RosterSchema.EncodeAttribute(kv.Value);
                aCnt++;
            }
        }

        if (opt.ImportTendencies)
        {
            foreach (var kv in profile.Tendencies)
            {
                raw[RosterSchema.OffTendencies + kv.Key] = (byte)Math.Clamp(kv.Value, 0, 99);
                tCnt++;
            }
        }

        if (opt.ImportBadges)
        {
            foreach (var kv in profile.Badges)
            {
                RosterSchema.SetBadgeLevel(raw, kv.Key, Math.Clamp(kv.Value, 0, 4));
                bCnt++;
            }
        }

        if (opt.ImportHotZones)
        {
            foreach (var kv in profile.HotZones)
            {
                RosterSchema.WriteBitField(raw, RosterSchema.HotZones[kv.Key].Field, Math.Clamp(kv.Value, 0, 2));
                hCnt++;
            }
        }

        if (opt.ImportSignatures)
        {
            foreach (var kv in profile.Signatures)
            {
                var fld = RosterSchema.Signatures[kv.Key].Field;
                RosterSchema.WriteBitField(raw, fld, Math.Clamp(kv.Value, 0, fld.MaxValue));
                sCnt++;
            }
        }

        if (opt.ImportVitals)
        {
            foreach (var kv in profile.Vitals)
            {
                if (ApplyVital(detail, kv.Key, kv.Value)) vCnt++;
                else warns.Add($"Vitals tidak dikenali/invalid: {kv.Key} = {kv.Value}");
            }
        }

        return new ProfileApplySummary(aCnt, tCnt, bCnt, hCnt, sCnt, vCnt, warns);
    }

    /// <summary>Creates an in-memory profile snapshot from another loaded player (e.g. Copy From Player).</summary>
    public static PlayerProfileData ExtractFromPlayer(RosterPlayerDetail src)
    {
        var data = new PlayerProfileData { SourceName = src.Summary.FullName };
        byte[] raw = src.RawBytes;
        for (int i = 0; i < RosterSchema.Attributes.Length; i++)
            data.Attributes[i] = RosterSchema.DecodeAttribute(raw[RosterSchema.OffAttributes + i]);
        for (int i = 0; i < RosterSchema.Tendencies.Length; i++)
            data.Tendencies[i] = Math.Clamp((int)raw[RosterSchema.OffTendencies + i], 0, 99);
        for (int i = 0; i < RosterSchema.Badges.Length; i++)
            data.Badges[i] = Math.Clamp(RosterSchema.GetBadgeLevel(raw, i), 0, 4);
        for (int i = 0; i < RosterSchema.HotZones.Length; i++)
            data.HotZones[i] = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.HotZones[i].Field), 0, 2);
        for (int i = 0; i < RosterSchema.Signatures.Length; i++)
            data.Signatures[i] = RosterSchema.ReadBitField(raw, RosterSchema.Signatures[i].Field);
        return data;
    }

    // =========================================================================
    // PARSING & LOOKUP HELPERS
    // =========================================================================
    private static void AddEntry(PlayerProfileData data, string secNorm, string fieldName, string rawValue)
    {
        string key = NormalizeKey(fieldName);
        if (string.IsNullOrEmpty(key)) return;
        string val = rawValue.Trim();

        switch (secNorm)
        {
            case "attribute":
            case "attributes":
            case "attr":
            case "attrs":
            case "ratings":
                if (AttrLookup.TryGetValue(key, out int ai) && TryParseInt(val, out int av))
                    data.Attributes[ai] = Math.Clamp(av, 25, 99);
                else
                    data.Warnings.Add($"Attribute tidak dikenali: '{fieldName}' ({val})");
                return;

            case "tendency":
            case "tendencies":
            case "tend":
            case "tends":
                if (TendLookup.TryGetValue(key, out int ti) && TryParseInt(val, out int tv))
                    data.Tendencies[ti] = Math.Clamp(tv, 0, 99);
                else
                    data.Warnings.Add($"Tendency tidak dikenali: '{fieldName}' ({val})");
                return;

            case "badge":
            case "badges":
                if (BadgeLookup.TryGetValue(key, out int bi) && TryParseBadgeLevel(val, out int bv))
                    data.Badges[bi] = bv;
                else
                    data.Warnings.Add($"Badge tidak dikenali: '{fieldName}' ({val})");
                return;

            case "hotzone":
            case "hotzones":
            case "hz":
                if (HotZoneLookup.TryGetValue(key, out int hi) && TryParseHotZone(val, out int hv))
                    data.HotZones[hi] = hv;
                else
                    data.Warnings.Add($"HotZone tidak dikenali: '{fieldName}' ({val})");
                return;

            case "signature":
            case "signatures":
            case "signaturemoves":
            case "sig":
            case "sigs":
            case "animations":
                if (SigLookup.TryGetValue(key, out int si) && TryParseSignatureVal(si, val, out int sv))
                    data.Signatures[si] = sv;
                else
                    data.Warnings.Add($"Signature tidak dikenali: '{fieldName}' ({val})");
                return;

            case "vital":
            case "vitals":
            case "bio":
                data.Vitals[fieldName.Trim()] = val;
                return;

            default: // "auto" 2-column CSV
                if (AttrLookup.TryGetValue(key, out int a2) && TryParseInt(val, out int av2)) { data.Attributes[a2] = Math.Clamp(av2, 25, 99); return; }
                if (BadgeLookup.TryGetValue(key, out int b2) && TryParseBadgeLevel(val, out int bv2)) { data.Badges[b2] = bv2; return; }
                if (HotZoneLookup.TryGetValue(key, out int h2) && TryParseHotZone(val, out int hv2)) { data.HotZones[h2] = hv2; return; }
                if (SigLookup.TryGetValue(key, out int s2) && TryParseSignatureVal(s2, val, out int sv2)) { data.Signatures[s2] = sv2; return; }
                if (TendLookup.TryGetValue(key, out int t2) && TryParseInt(val, out int tv2)) { data.Tendencies[t2] = Math.Clamp(tv2, 0, 99); return; }
                data.Warnings.Add($"Field tidak dikenali: '{fieldName}' ({val})");
                return;
        }
    }

    private static bool ApplyVital(RosterPlayerDetail detail, string fieldName, string val)
    {
        byte[] raw = detail.RawBytes;
        string k = NormalizeKey(fieldName);
        switch (k)
        {
            case "overall":
            case "ovr":
                if (!TryParseInt(val, out int ovr)) return false;
                ovr = Math.Clamp(ovr, 25, 99);
                raw[RosterSchema.OffOverall] = (byte)ovr;
                detail.Summary.Ovr = ovr;
                return true;
            case "position":
            case "pos":
            case "primaryposition":
                if (!TryParsePos(val, false, out int p1)) return false;
                RosterSchema.WriteBitField(raw, RosterSchema.FldPos1, p1);
                detail.Summary.Pos1 = p1;
                return true;
            case "2ndposition":
            case "secondaryposition":
            case "pos2":
                if (!TryParsePos(val, true, out int p2)) return false;
                RosterSchema.WriteBitField(raw, RosterSchema.FldPos2, p2);
                detail.Summary.Pos2 = p2;
                return true;
            case "3rdposition":
            case "tertiaryposition":
            case "pos3":
                if (!TryParsePos(val, true, out int p3)) return false;
                RosterSchema.WriteBitField(raw, RosterSchema.FldPos3, p3);
                return true;
            case "number":
            case "jersey":
            case "jerseynumber":
                if (!TryParseInt(val, out int num)) return false;
                RosterSchema.WriteBitField(raw, RosterSchema.FldJerseyNumber, Math.Clamp(num, 0, 99));
                detail.Summary.Jersey = Math.Clamp(num, 0, 99);
                return true;
            case "birthyear": return WriteIntBit(raw, RosterSchema.FldBirthYear, val, 1900, 2099);
            case "birthmonth": return WriteIntBit(raw, RosterSchema.FldBirthMonth, val, 1, 12);
            case "birthday": return WriteIntBit(raw, RosterSchema.FldBirthDay, val, 1, 31);
            case "draftyear":
                if (!TryParseInt(val, out int dy)) return false;
                RosterSchema.WriteBitField(raw, RosterSchema.FldDraftYearRaw, dy >= 1900 ? Math.Clamp(dy - 1900, 0, 255) : 0);
                return true;
            case "draftround": return WriteIntBit(raw, RosterSchema.FldDraftRound, val, 0, 15);
            case "draftpick": return WriteIntBit(raw, RosterSchema.FldDraftPick, val, 0, 63);
            case "yearspro": return WriteIntBit(raw, RosterSchema.FldYearsPro, val, 0, 31);
            case "peakstart": return WriteIntBit(raw, RosterSchema.FldPeakStart, val, 18, 50);
            case "peakend": return WriteIntBit(raw, RosterSchema.FldPeakEnd, val, 18, 55);
            case "minpotential": return WriteIntBit(raw, RosterSchema.FldMinPotential, val, 25, 99);
            case "maxpotential": return WriteIntBit(raw, RosterSchema.FldMaxPotential, val, 25, 99);
            case "boom":
            case "boompercent": return WriteIntBit(raw, RosterSchema.FldBoomPercent, val, 0, 100);
            case "bust":
            case "bustpercent": return WriteIntBit(raw, RosterSchema.FldBustPercent, val, 0, 100);
            case "loyalty": return WriteIntBit(raw, RosterSchema.FldLoyalty, val, 0, 100);
            case "playforwinner": return WriteIntBit(raw, RosterSchema.FldPlayForWinner, val, 0, 100);
            case "financialsecurity": return WriteIntBit(raw, RosterSchema.FldFinancialSec, val, 0, 100);
            case "dominanthand":
            case "hand":
                string h = NormalizeKey(val);
                int hv = h is "1" or "left" or "l" ? 1 : (h is "0" or "right" or "r" ? 0 : -1);
                if (hv < 0) return false;
                RosterSchema.WriteBitField(raw, RosterSchema.FldDomHand, hv);
                return true;
            case "weight":
            case "weightlbs":
                if (!double.TryParse(val.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double wt)) return false;
                BinaryPrimitives.WriteSingleLittleEndian(raw.AsSpan(RosterSchema.OffWeightLbs, 4), (float)Math.Clamp(wt, 120, 400));
                return true;
            case "height":
            case "heightcm":
                if (!double.TryParse(val.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double ht)) return false;
                detail.HeightCm = Math.Clamp(ht, 150, 250);
                return true;
            case "wingspan":
            case "wingspancm":
                if (!double.TryParse(val.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double ws)) return false;
                detail.WingspanCm = Math.Clamp(ws, 150, 270);
                return true;
            default:
                return false;
        }
    }

    private static bool WriteIntBit(byte[] raw, BitFieldDef def, string val, int min, int max)
    {
        if (!TryParseInt(val, out int n)) return false;
        RosterSchema.WriteBitField(raw, def, Math.Clamp(n, min, max));
        return true;
    }

    private static bool TryParseInt(string s, out int value)
    {
        if (int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) return true;
        if (double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double d))
        {
            value = (int)Math.Round(d);
            return true;
        }
        value = 0;
        return false;
    }

    private static bool TryParseBadgeLevel(string s, out int level)
    {
        if (TryParseInt(s, out int n)) { level = Math.Clamp(n, 0, 4); return true; }
        switch (NormalizeKey(s))
        {
            case "none": case "0": case "-": case "": level = 0; return true;
            case "bronze": case "b": level = 1; return true;
            case "silver": case "s": level = 2; return true;
            case "gold": case "g": level = 3; return true;
            case "hof": case "halloffame": case "h": level = 4; return true;
            default: level = 0; return false;
        }
    }

    private static bool TryParseHotZone(string s, out int heat)
    {
        if (TryParseInt(s, out int n)) { heat = Math.Clamp(n, 0, 2); return true; }
        switch (NormalizeKey(s))
        {
            case "cold": case "c": case "blue": level_cold: heat = 0; return true;
            case "neutral": case "n": case "none": case "normal": heat = 1; return true;
            case "hot": case "h": case "red": heat = 2; return true;
            default:
                if (s.Equals("Cold", StringComparison.OrdinalIgnoreCase)) goto level_cold;
                heat = 1; return false;
        }
    }

    private static bool TryParseSignatureVal(int sigIdx, string s, out int value)
    {
        var fld = RosterSchema.Signatures[sigIdx].Field;
        if (fld.Key == "ShotTiming")
        {
            string k = NormalizeKey(s);
            switch (k)
            {
                case "veryslow": value = 0; return true;
                case "slow": value = 1; return true;
                case "normal": value = 2; return true;
                case "quick": value = 3; return true;
                case "veryquick": value = 4; return true;
            }
        }
        if (TryParseInt(s, out int n))
        {
            value = Math.Clamp(n, 0, fld.MaxValue);
            return true;
        }
        value = 0;
        return false;
    }

    private static bool TryParsePos(string s, bool allowNone, out int pos)
    {
        if (TryParseInt(s, out int n) && n >= 0 && n <= (allowNone ? 5 : 4)) { pos = n; return true; }
        switch (NormalizeKey(s))
        {
            case "pg": case "pointguard": pos = 0; return true;
            case "sg": case "shootingguard": pos = 1; return true;
            case "sf": case "smallforward": pos = 2; return true;
            case "pf": case "powerforward": pos = 3; return true;
            case "c": case "center": pos = 4; return true;
            case "none": case "-": case "": if (allowNone) { pos = 5; return true; } pos = 0; return false;
            default: pos = 0; return false;
        }
    }

    private static Dictionary<string, int> BuildAttrLookup()
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < RosterSchema.Attributes.Length; i++)
            map[NormalizeKey(RosterSchema.Attributes[i].Name)] = i;

        // Friendly 2KRatings aliases
        void Alias(string alias, string canonical)
        {
            if (map.TryGetValue(NormalizeKey(canonical), out int idx))
                map[NormalizeKey(alias)] = idx;
        }
        Alias("Close Shot", "Shot Close");
        Alias("Mid Range", "Mid-Range Shot");
        Alias("Midrange", "Mid-Range Shot");
        Alias("Three Point", "Three-Point Shot");
        Alias("3PT", "Three-Point Shot");
        Alias("3PT Shot", "Three-Point Shot");
        Alias("3pt Shot", "Three-Point Shot");
        Alias("Ball Handle", "Ball Control");
        Alias("Offensive Rebounding", "Offensive Rebound");
        Alias("Defensive Rebounding", "Defensive Rebound");
        Alias("Acceleration", "Quickness");
        Alias("Overall Durability", "Durability - Other");
        return map;
    }

    private static Dictionary<string, int> BuildTendLookup()
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < RosterSchema.Tendencies.Length; i++)
            map[NormalizeKey(RosterSchema.Tendencies[i].Name)] = i;
        return map;
    }

    private static Dictionary<string, int> BuildBadgeLookup()
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < RosterSchema.Badges.Length; i++)
            map[NormalizeKey(RosterSchema.Badges[i].Name)] = i;
        // Common spelling aliases
        if (map.TryGetValue(NormalizeKey("Chase Down Artist"), out int cd)) map["chasedownartist"] = cd;
        if (map.TryGetValue(NormalizeKey("Fast Twitch"), out int ft)) map["fasttwitch"] = ft;
        if (map.TryGetValue(NormalizeKey("Slithery"), out int sl)) map["slitheryfinisher"] = sl;
        if (map.TryGetValue(NormalizeKey("Agent 3"), out int a3)) map["agentthree"] = a3;
        if (map.TryGetValue(NormalizeKey("Boxout Beast"), out int bb)) map["boxout"] = bb;
        return map;
    }

    private static Dictionary<string, int> BuildHotZoneLookup()
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < RosterSchema.HotZones.Length; i++)
        {
            var f = RosterSchema.HotZones[i].Field;
            map[NormalizeKey(f.Label)] = i;
            map[NormalizeKey(f.Key)] = i;
        }
        // Friendly aliases
        map["attherim"] = 0; map["rim"] = 0; map["restrictedarea"] = 0;
        map["leftcorner3"] = 9; map["3ptleft"] = 9;
        map["leftwing3"] = 10; map["3ptleftcenter"] = 10;
        map["topkey3"] = 11; map["topofthekey3"] = 11; map["3ptcenter"] = 11;
        map["rightwing3"] = 12; map["3ptrightcenter"] = 12;
        map["rightcorner3"] = 13; map["3ptright"] = 13;
        return map;
    }

    private static Dictionary<string, int> BuildSigLookup()
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < RosterSchema.Signatures.Length; i++)
        {
            var f = RosterSchema.Signatures[i].Field;
            map[NormalizeKey(f.Label)] = i;
            map[NormalizeKey(f.Key)] = i;
        }
        // Friendly aliases
        map["jumpshot"] = 0; map["shotbase"] = 0; map["base"] = 0;
        map["release1"] = 1; map["upperrelease"] = 1;
        map["release2"] = 2;
        map["blend"] = 3; map["blending"] = 3; map["animationblending"] = 3;
        map["releasespeed"] = 4; map["shottiming"] = 4;
        map["layup"] = 26; map["layupstyle"] = 26;
        return map;
    }

    internal static string NormalizeKey(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char c in s)
            if (char.IsLetterOrDigit(c))
                sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    private static string CsvEsc(string s)
    {
        if (s.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0)
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        return s;
    }

    private static List<string> SplitCsvLine(string line)
    {
        var res = new List<string>();
        var cur = new StringBuilder();
        bool inQ = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (inQ)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i++; }
                else if (c == '"') inQ = false;
                else cur.Append(c);
            }
            else
            {
                if (c == '"') inQ = true;
                else if (c == ',') { res.Add(cur.ToString()); cur.Clear(); }
                else cur.Append(c);
            }
        }
        res.Add(cur.ToString());
        return res;
    }
}

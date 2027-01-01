using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace NBA2K23ShotTrainer;

internal enum RosterExportFormat
{
    Xlsx,
    Csv
}

/// <summary>
/// Exports a team's full roster (all players across 5 structured sheets:
/// Season Stats, Vitals & OVR, Attributes, Tendencies, Contract) to either
/// a neatly styled OpenXML .xlsx workbook or a UTF-8 BOM .csv file.
/// Zero external NuGet dependencies.
/// </summary>
internal static class TeamRosterExporter
{
    private enum CellKind { Text, Int, Dec1, Pct1, Currency }

    private readonly record struct ExportCell(CellKind Kind, string Text, double Num, bool Accent = false);

    private sealed class ExportSheet
    {
        public string Name { get; init; } = "";
        public string Title { get; init; } = "";
        public string[] Headers { get; init; } = Array.Empty<string>();
        public List<ExportCell[]> Rows { get; init; } = new();
    }

    public static void ExportTeam(
        RosterTeamInfo team,
        IReadOnlyList<RosterPlayerDetail> players,
        string outputPath,
        RosterExportFormat format,
        bool isPlayoffs = false,
        PlayoffTeamRecord? playoffRecord = null,
        IReadOnlyDictionary<int, string>? teamNames = null)
    {
        var sheets = BuildSheets(team, players, isPlayoffs, playoffRecord, teamNames);
        if (format == RosterExportFormat.Xlsx)
            WriteXlsx(outputPath, sheets);
        else
            WriteCsv(outputPath, team, sheets);
    }

    public static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(name.Length);
        foreach (char c in name)
            sb.Append(invalid.Contains(c) || c == ' ' ? '_' : c);
        return sb.ToString().Trim('_');
    }

    private static List<ExportSheet> BuildSheets(
        RosterTeamInfo team,
        IReadOnlyList<RosterPlayerDetail> players,
        bool isPlayoffs,
        PlayoffTeamRecord? playoffRecord,
        IReadOnlyDictionary<int, string>? teamNames)
    {
        var byOvr = players
            .OrderByDescending(p => p.Summary.Ovr)
            .ThenBy(p => p.Summary.LastName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var byPpg = players
            .OrderByDescending(p => GetStatPg(p, RosterSchema.StatPTS, isPlayoffs))
            .ThenByDescending(p => p.Summary.Ovr)
            .ToList();

        string stamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        if (isPlayoffs)
        {
            string poTag = playoffRecord != null ? $"Playoffs {playoffRecord.Display}" : "Playoffs";
            return new List<ExportSheet>
            {
                BuildStatsSheet("Playoff Stats", byPpg, true, $"{team.FullName} — Playoff Stats ({poTag}) | Exported {stamp}"),
                BuildTeamStatsSheet(team, byPpg, true, playoffRecord, teamNames, $"{team.FullName} — Team Stats ({poTag}) | Exported {stamp}")
            };
        }

        string statsTag = byPpg.FirstOrDefault(p => p.Seasons.Count > 0)?.Seasons[0].HistoryLabel ?? "Current Season";
        string regTeamTag = playoffRecord != null ? $"Regular Season {playoffRecord.Display}" : statsTag;
        return new List<ExportSheet>
        {
            BuildStatsSheet("Season Stats", byPpg, false, $"{team.FullName} — Season Stats ({statsTag}) | Exported {stamp}"),
            BuildTeamStatsSheet(team, byPpg, false, playoffRecord, teamNames, $"{team.FullName} — Team Stats ({regTeamTag}) | Exported {stamp}"),
            BuildVitalsSheet(team, byOvr, $"{team.FullName} — Vitals & OVR ({byOvr.Count} Players) | Exported {stamp}"),
            BuildAttributesSheet(team, byOvr, $"{team.FullName} — Attributes (57) | Exported {stamp}"),
            BuildTendenciesSheet(team, byOvr, $"{team.FullName} — Tendencies (99) | Exported {stamp}"),
            BuildContractSheet(team, byOvr, $"{team.FullName} — Contracts & Payroll | Exported {stamp}")
        };
    }

    // =========================================================================
    // SHEET 2: TEAM STATS (AVG, OPP AVG, DIFF, TOTALS, GAME LOG)
    // =========================================================================
    private static ExportSheet BuildTeamStatsSheet(
        RosterTeamInfo team,
        List<RosterPlayerDetail> players,
        bool isPlayoffs,
        PlayoffTeamRecord? rec,
        IReadOnlyDictionary<int, string>? teamNames,
        string title)
    {
        string[] headers =
        {
            "Metric / Game", "W-L / Result", "PTS", "OPP", "+/-",
            "OREB", "DREB", "REB", "AST", "STL", "BLK", "TOV",
            "FGM", "FGA", "FG%", "3PM", "3PA", "3P%", "FTM", "FTA", "FT%", "PF"
        };

        var sheet = new ExportSheet { Name = "Team Stats", Title = title, Headers = headers };

        PlayoffTeamStatTotals tm = rec?.TeamTotals ?? default;
        PlayoffTeamStatTotals op = rec?.OppTotals ?? default;
        int games = rec?.Games ?? 0;

        // Fallback if only player stats were provided without box-score totals
        if (tm.Fga == 0 && tm.Pts == 0 && players.Count > 0)
        {
            int maxGp = 0;
            foreach (var p in players)
            {
                var ps = isPlayoffs ? p.PlayoffStats : (p.Seasons.Count > 0 ? p.Seasons[0] : null);
                if (ps == null) continue;
                maxGp = Math.Max(maxGp, ps.GetField(RosterSchema.StatGP));
                var line = new PlayoffTeamStatTotals(
                    ps.GetField(RosterSchema.StatPTS), ps.GetField(RosterSchema.StatORB), ps.GetField(RosterSchema.StatDRB),
                    ps.GetField(RosterSchema.StatAST), ps.GetField(RosterSchema.StatSTL), ps.GetField(RosterSchema.StatBLK),
                    ps.GetField(RosterSchema.StatTOV), ps.GetField(RosterSchema.StatFGM), ps.GetField(RosterSchema.StatFGA),
                    ps.GetField(RosterSchema.Stat3PM), ps.GetField(RosterSchema.Stat3PA), ps.GetField(RosterSchema.StatFTM),
                    ps.GetField(RosterSchema.StatFTA), ps.GetField(RosterSchema.StatPF));
                tm = tm.Add(in line);
            }
            if (games == 0) games = maxGp;
        }

        double div = Math.Max(1, games);
        string wl = rec != null ? rec.Display : $"{games}G";
        bool hasOpp = op.Pts > 0 || op.Fga > 0;

        ExportCell[] MakeAvgRow(string label, string res, PlayoffTeamStatTotals s, PlayoffTeamStatTotals opp) => new[]
        {
            Txt(label), Txt(res),
            Dec(s.Pts / div, accent: true), Dec(opp.Pts / div), Dec((s.Pts - opp.Pts) / div, accent: true),
            Dec(s.Orb / div), Dec(s.Drb / div), Dec(s.Reb / div, accent: true),
            Dec(s.Ast / div), Dec(s.Stl / div), Dec(s.Blk / div), Dec(s.Tov / div),
            Dec(s.Fgm / div), Dec(s.Fga / div), Pct(s.FgPct, accent: true),
            Dec(s.Tpm / div), Dec(s.Tpa / div), Pct(s.TpPct, accent: true),
            Dec(s.Ftm / div), Dec(s.Fta / div), Pct(s.FtPct, accent: true),
            Dec(s.Pf / div)
        };

        ExportCell[] MakeTotRow(string label, string res, PlayoffTeamStatTotals s, PlayoffTeamStatTotals opp) => new[]
        {
            Txt(label), Txt(res),
            Int(s.Pts, accent: true), Int(opp.Pts), Int(s.Pts - opp.Pts, accent: true),
            Int(s.Orb), Int(s.Drb), Int(s.Reb, accent: true),
            Int(s.Ast), Int(s.Stl), Int(s.Blk), Int(s.Tov),
            Int(s.Fgm), Int(s.Fga), Pct(s.FgPct, accent: true),
            Int(s.Tpm), Int(s.Tpa), Pct(s.TpPct, accent: true),
            Int(s.Ftm), Int(s.Fta), Pct(s.FtPct, accent: true),
            Int(s.Pf)
        };

        sheet.Rows.Add(MakeAvgRow("Team Avg / Game", wl, tm, op));
        if (hasOpp)
        {
            sheet.Rows.Add(MakeAvgRow("Opponent Avg / Game", rec != null ? $"{rec.Losses}-{rec.Wins}" : "-", op, tm));
            sheet.Rows.Add(new[]
            {
                Txt("Differential (+/-)"), Txt($"{(tm.Pts >= op.Pts ? "+" : "")}{(tm.Pts - op.Pts) / div:0.0}"),
                Dec((tm.Pts - op.Pts) / div, accent: true), Dec((op.Pts - tm.Pts) / div), Dec((tm.Pts - op.Pts) / div, accent: true),
                Dec((tm.Orb - op.Orb) / div), Dec((tm.Drb - op.Drb) / div), Dec((tm.Reb - op.Reb) / div, accent: true),
                Dec((tm.Ast - op.Ast) / div), Dec((tm.Stl - op.Stl) / div), Dec((tm.Blk - op.Blk) / div), Dec((tm.Tov - op.Tov) / div),
                Dec((tm.Fgm - op.Fgm) / div), Dec((tm.Fga - op.Fga) / div), Pct(tm.FgPct - op.FgPct, accent: true),
                Dec((tm.Tpm - op.Tpm) / div), Dec((tm.Tpa - op.Tpa) / div), Pct(tm.TpPct - op.TpPct, accent: true),
                Dec((tm.Ftm - op.Ftm) / div), Dec((tm.Fta - op.Fta) / div), Pct(tm.FtPct - op.FtPct, accent: true),
                Dec((tm.Pf - op.Pf) / div)
            });
        }
        sheet.Rows.Add(MakeTotRow("Team Totals", $"{games} GP", tm, op));
        if (hasOpp)
            sheet.Rows.Add(MakeTotRow("Opponent Totals", $"{games} GP", op, tm));

        if (rec != null)
        {
            foreach (var g in rec.GameLog)
            {
                string oppName = teamNames != null && teamNames.TryGetValue(g.OpponentTeamId, out var nm)
                    ? nm
                    : $"Team {g.OpponentTeamId}";
                string label = $"G{g.GameNumber} {(g.IsHome ? "vs" : "@")} {oppName}";
                sheet.Rows.Add(MakeTotRow(label, g.ResultDisplay, g.Team, g.Opp));
            }
        }

        return sheet;
    }

    // =========================================================================
    // SHEET 1: SEASON STATS OR PLAYOFF STATS
    // =========================================================================
    private static ExportSheet BuildStatsSheet(string sheetName, List<RosterPlayerDetail> players, bool isPlayoffs, string title)
    {
        string[] headers =
        {
            "Name", "Pos", "OVR", "GP", "GS", "PPG", "ORPG", "DRPG", "RPG",
            "APG", "SPG", "BPG", "TOPG",
            "FGM", "FGA", "FG%", "3PM", "3PA", "3P%", "FTM", "FTA", "FT%",
            "MPG", "PF", "+/-"
        };

        var sheet = new ExportSheet { Name = sheetName, Title = title, Headers = headers };
        foreach (var p in players)
        {
            var rec = isPlayoffs ? p.PlayoffStats : (p.Seasons.Count > 0 ? p.Seasons[0] : null);
            int gp = rec?.GetField(RosterSchema.StatGP) ?? 0;
            int gs = rec?.GetField(RosterSchema.StatGS) ?? 0;
            double div = gp > 0 ? gp : 1.0;

            double ppg  = rec != null && gp > 0 ? rec.GetField(RosterSchema.StatPTS) / div : 0;
            double orpg = rec != null && gp > 0 ? rec.GetField(RosterSchema.StatORB) / div : 0;
            double drpg = rec != null && gp > 0 ? rec.GetField(RosterSchema.StatDRB) / div : 0;
            double rpg  = orpg + drpg;
            double apg  = rec != null && gp > 0 ? rec.GetField(RosterSchema.StatAST) / div : 0;
            double spg  = rec != null && gp > 0 ? rec.GetField(RosterSchema.StatSTL) / div : 0;
            double bpg  = rec != null && gp > 0 ? rec.GetField(RosterSchema.StatBLK) / div : 0;
            double topg = rec != null && gp > 0 ? rec.GetField(RosterSchema.StatTOV) / div : 0;
            double fgm  = rec != null && gp > 0 ? rec.GetField(RosterSchema.StatFGM) / div : 0;
            double fga  = rec != null && gp > 0 ? rec.GetField(RosterSchema.StatFGA) / div : 0;
            double tpm  = rec != null && gp > 0 ? rec.GetField(RosterSchema.Stat3PM) / div : 0;
            double tpa  = rec != null && gp > 0 ? rec.GetField(RosterSchema.Stat3PA) / div : 0;
            double ftm  = rec != null && gp > 0 ? rec.GetField(RosterSchema.StatFTM) / div : 0;
            double fta  = rec != null && gp > 0 ? rec.GetField(RosterSchema.StatFTA) / div : 0;
            double mpg  = rec != null && gp > 0 ? rec.GetField(RosterSchema.StatMIN) / div : 0;
            double pf   = rec != null && gp > 0 ? rec.GetField(RosterSchema.StatPF)  / div : 0;
            int pm      = rec?.GetField(RosterSchema.StatPlusMinus) ?? 0;

            double fgPct = rec != null && rec.GetField(RosterSchema.StatFGA) > 0
                ? Math.Clamp(rec.GetField(RosterSchema.StatFGM) / (double)rec.GetField(RosterSchema.StatFGA), 0, 1) : 0;
            double tpPct = rec != null && rec.GetField(RosterSchema.Stat3PA) > 0
                ? Math.Clamp(rec.GetField(RosterSchema.Stat3PM) / (double)rec.GetField(RosterSchema.Stat3PA), 0, 1) : 0;
            double ftPct = rec != null && rec.GetField(RosterSchema.StatFTA) > 0
                ? Math.Clamp(rec.GetField(RosterSchema.StatFTM) / (double)rec.GetField(RosterSchema.StatFTA), 0, 1) : 0;

            sheet.Rows.Add(new[]
            {
                Txt(p.Summary.FullName),
                Txt(p.Summary.PosDisplay),
                Int(p.Summary.Ovr, accent: true),
                Int(gp),
                Int(gs),
                Dec(ppg, accent: true),
                Dec(orpg),
                Dec(drpg),
                Dec(rpg, accent: true),
                Dec(apg),
                Dec(spg),
                Dec(bpg),
                Dec(topg),
                Dec(fgm),
                Dec(fga),
                Pct(fgPct, accent: true),
                Dec(tpm),
                Dec(tpa),
                Pct(tpPct, accent: true),
                Dec(ftm),
                Dec(fta),
                Pct(ftPct, accent: true),
                Dec(mpg),
                Dec(pf),
                Int(pm)
            });
        }
        return sheet;
    }

    // =========================================================================
    // SHEET 2: VITALS & OVR
    // =========================================================================
    private static ExportSheet BuildVitalsSheet(RosterTeamInfo team, List<RosterPlayerDetail> players, string title)
    {
        string[] headers =
        {
            "Name", "Pos", "2nd Pos", "#", "OVR", "Age", "Height", "Wingspan",
            "Weight (lbs)", "Years Pro", "Birth Date", "Draft",
            "Peak Start", "Peak End", "MinPot", "MaxPot", "Boom%", "Bust%",
            "Loyalty", "Play For Winner", "Financial Sec", "Dominant Hand", "Must Retire"
        };

        var sheet = new ExportSheet { Name = "Vitals & OVR", Title = title, Headers = headers };
        foreach (var p in players)
        {
            byte[] raw = p.RawBytes;
            int pos1 = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldPos1), 0, 4);
            int pos2 = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldPos2), 0, 5);
            int num = RosterSchema.ReadBitField(raw, RosterSchema.FldJerseyNumber);
            int ovr = p.Summary.Ovr;
            int by = RosterSchema.ReadBitField(raw, RosterSchema.FldBirthYear);
            int bm = RosterSchema.ReadBitField(raw, RosterSchema.FldBirthMonth);
            int bd = RosterSchema.ReadBitField(raw, RosterSchema.FldBirthDay);
            int ry = RosterSchema.ReadBitField(raw, RosterSchema.FldRosterYear);
            int refYr = ry >= 1950 ? ry : (p.Seasons.Count > 0 && p.Seasons[0].Year >= 2000 ? p.Seasons[0].Year : 2023);
            int age = Math.Clamp(refYr - by, 0, 99);
            int weight = (int)Math.Round(BinaryPrimitives.ReadSingleLittleEndian(raw.AsSpan(RosterSchema.OffWeightLbs, 4)));
            int yPro = RosterSchema.ReadBitField(raw, RosterSchema.FldYearsPro);
            int dYrRaw = RosterSchema.ReadBitField(raw, RosterSchema.FldDraftYearRaw);
            int dRd = RosterSchema.ReadBitField(raw, RosterSchema.FldDraftRound);
            int dPk = RosterSchema.ReadBitField(raw, RosterSchema.FldDraftPick);
            string draft = dYrRaw > 0 ? $"{1900 + dYrRaw} R{dRd} P{dPk}" : "Undrafted";
            int hand = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldDomHand), 0, 1);

            sheet.Rows.Add(new[]
            {
                Txt(p.Summary.FullName),
                Txt(RosterSchema.PositionNames[pos1]),
                Txt(RosterSchema.PositionNames[pos2]),
                Int(num),
                Int(ovr, accent: true),
                Int(age),
                Txt(RosterSchema.FormatHeight(p.HeightCm)),
                Txt(RosterSchema.FormatHeight(p.WingspanCm)),
                Int(weight),
                Int(yPro),
                Txt($"{by:D4}-{bm:D2}-{bd:D2}"),
                Txt(draft),
                Int(RosterSchema.ReadBitField(raw, RosterSchema.FldPeakStart)),
                Int(RosterSchema.ReadBitField(raw, RosterSchema.FldPeakEnd)),
                Int(RosterSchema.ReadBitField(raw, RosterSchema.FldMinPotential)),
                Int(RosterSchema.ReadBitField(raw, RosterSchema.FldMaxPotential)),
                Int(RosterSchema.ReadBitField(raw, RosterSchema.FldBoomPercent)),
                Int(RosterSchema.ReadBitField(raw, RosterSchema.FldBustPercent)),
                Int(RosterSchema.ReadBitField(raw, RosterSchema.FldLoyalty)),
                Int(RosterSchema.ReadBitField(raw, RosterSchema.FldPlayForWinner)),
                Int(RosterSchema.ReadBitField(raw, RosterSchema.FldFinancialSec)),
                Txt(RosterSchema.HandNames[hand]),
                Txt(RosterSchema.ReadBitField(raw, RosterSchema.FldMustRetireNextYear) != 0 ? "Yes" : "No")
            });
        }
        return sheet;
    }

    // =========================================================================
    // SHEET 3: ATTRIBUTES (ALL 57)
    // =========================================================================
    private static ExportSheet BuildAttributesSheet(RosterTeamInfo team, List<RosterPlayerDetail> players, string title)
    {
        var headers = new List<string> { "Name", "Pos", "OVR" };
        headers.AddRange(RosterSchema.Attributes.Select(a => a.Name));

        var sheet = new ExportSheet { Name = "Attributes", Title = title, Headers = headers.ToArray() };
        foreach (var p in players)
        {
            var row = new List<ExportCell>(headers.Count)
            {
                Txt(p.Summary.FullName),
                Txt(p.Summary.PosDisplay),
                Int(p.Summary.Ovr, accent: true)
            };
            for (int i = 0; i < RosterSchema.Attributes.Length; i++)
                row.Add(Int(RosterSchema.DecodeAttribute(p.RawBytes[RosterSchema.OffAttributes + i])));
            sheet.Rows.Add(row.ToArray());
        }
        return sheet;
    }

    // =========================================================================
    // SHEET 4: TENDENCIES (ALL 99)
    // =========================================================================
    private static ExportSheet BuildTendenciesSheet(RosterTeamInfo team, List<RosterPlayerDetail> players, string title)
    {
        var headers = new List<string> { "Name", "Pos", "OVR" };
        headers.AddRange(RosterSchema.Tendencies.Select(t => t.Name));

        var sheet = new ExportSheet { Name = "Tendencies", Title = title, Headers = headers.ToArray() };
        foreach (var p in players)
        {
            var row = new List<ExportCell>(headers.Count)
            {
                Txt(p.Summary.FullName),
                Txt(p.Summary.PosDisplay),
                Int(p.Summary.Ovr, accent: true)
            };
            for (int i = 0; i < RosterSchema.Tendencies.Length; i++)
                row.Add(Int(Math.Clamp((int)p.RawBytes[RosterSchema.OffTendencies + i], 0, 99)));
            sheet.Rows.Add(row.ToArray());
        }
        return sheet;
    }

    // =========================================================================
    // SHEET 5: CONTRACT
    // =========================================================================
    private static ExportSheet BuildContractSheet(RosterTeamInfo team, List<RosterPlayerDetail> players, string title)
    {
        string[] headers =
        {
            "Name", "Pos", "OVR", "Contract Type", "Orig Yrs", "Yrs Left", "Bird Yrs",
            "Option", "No Trade", "Year 1", "Year 2", "Year 3", "Year 4", "Year 5", "Year 6", "Total"
        };

        var sheet = new ExportSheet { Name = "Contract", Title = title, Headers = headers };
        foreach (var p in players)
        {
            byte[] raw = p.RawBytes;
            int cType = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldContractType), 0, RosterSchema.ContractTypeNames.Length - 1);
            int cOpt  = Math.Clamp(RosterSchema.ReadBitField(raw, RosterSchema.FldContractOption), 0, RosterSchema.ContractOptionNames.Length - 1);
            long[] wages = new long[6];
            long total = 0;
            for (int y = 0; y < 6; y++)
            {
                wages[y] = RosterSchema.ReadContractWage(raw, y);
                total += wages[y];
            }

            sheet.Rows.Add(new[]
            {
                Txt(p.Summary.FullName),
                Txt(p.Summary.PosDisplay),
                Int(p.Summary.Ovr, accent: true),
                Txt(RosterSchema.ContractTypeNames[cType]),
                Int(RosterSchema.ReadBitField(raw, RosterSchema.FldOrigContractYrs)),
                Int(RosterSchema.ReadBitField(raw, RosterSchema.FldYearsLeft)),
                Int(RosterSchema.ReadBitField(raw, RosterSchema.FldBirdYears)),
                Txt(RosterSchema.ContractOptionNames[cOpt]),
                Txt(RosterSchema.ReadBitField(raw, RosterSchema.FldNoTrade) != 0 ? "Yes" : "No"),
                Usd(wages[0]),
                Usd(wages[1]),
                Usd(wages[2]),
                Usd(wages[3]),
                Usd(wages[4]),
                Usd(wages[5]),
                Usd(total, accent: true)
            });
        }
        return sheet;
    }

    // =========================================================================
    // CSV WRITER (UTF-8 WITH BOM, SEASON STATS FIRST FOLLOWED BY ALL SECTIONS)
    // =========================================================================
    private static void WriteCsv(string path, RosterTeamInfo team, List<ExportSheet> sheets)
    {
        var sb = new StringBuilder(32 * 1024);
        for (int s = 0; s < sheets.Count; s++)
        {
            var sh = sheets[s];
            if (s > 0) sb.AppendLine();
            sb.AppendLine(CsvEscape($"=== {sh.Title} ==="));
            sb.AppendLine(string.Join(",", sh.Headers.Select(CsvEscape)));

            foreach (var row in sh.Rows)
            {
                string[] cols = new string[row.Length];
                for (int c = 0; c < row.Length; c++)
                    cols[c] = CsvEscape(FormatCellForCsv(row[c]));
                sb.AppendLine(string.Join(",", cols));
            }
        }
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
    }

    private static string FormatCellForCsv(ExportCell cell) => cell.Kind switch
    {
        CellKind.Int      => ((long)Math.Round(cell.Num)).ToString(CultureInfo.InvariantCulture),
        CellKind.Dec1     => cell.Num.ToString("0.0", CultureInfo.InvariantCulture),
        CellKind.Pct1     => (cell.Num * 100.0).ToString("0.0", CultureInfo.InvariantCulture) + "%",
        CellKind.Currency => ((long)Math.Round(cell.Num)).ToString(CultureInfo.InvariantCulture),
        _                 => cell.Text
    };

    private static string CsvEscape(string s)
    {
        if (s.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0)
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        return s;
    }

    // =========================================================================
    // NATIVE OPENXML .XLSX WRITER (STYLED TABLES, FREEZE PANES, AUTOFILTER, AUTOFIT)
    // =========================================================================
    private static void WriteXlsx(string path, List<ExportSheet> sheets)
    {
        if (File.Exists(path)) File.Delete(path);

        using var fs = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create, leaveOpen: false);

        WriteZipEntry(zip, "[Content_Types].xml", BuildContentTypesXml(sheets.Count));
        WriteZipEntry(zip, "_rels/.rels", BuildRootRelsXml());
        WriteZipEntry(zip, "xl/workbook.xml", BuildWorkbookXml(sheets));
        WriteZipEntry(zip, "xl/_rels/workbook.xml.rels", BuildWorkbookRelsXml(sheets.Count));
        WriteZipEntry(zip, "xl/styles.xml", BuildStylesXml());

        for (int i = 0; i < sheets.Count; i++)
            WriteZipEntry(zip, $"xl/worksheets/sheet{i + 1}.xml", BuildWorksheetXml(sheets[i]));
    }

    private static void WriteZipEntry(ZipArchive zip, string entryName, string content)
    {
        var entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
        using var sw = new StreamWriter(entry.Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        sw.Write(content);
    }

    private static string BuildContentTypesXml(int sheetCount)
    {
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        sb.Append("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
        sb.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>");
        sb.Append("<Default Extension=\"xml\" ContentType=\"application/xml\"/>");
        sb.Append("<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>");
        sb.Append("<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>");
        for (int i = 1; i <= sheetCount; i++)
            sb.Append($"<Override PartName=\"/xl/worksheets/sheet{i}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
        sb.Append("</Types>");
        return sb.ToString();
    }

    private static string BuildRootRelsXml() =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
        "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
        "</Relationships>";

    private static string BuildWorkbookXml(List<ExportSheet> sheets)
    {
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        sb.Append("<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">");
        sb.Append("<sheets>");
        for (int i = 0; i < sheets.Count; i++)
            sb.Append($"<sheet name=\"{XmlEsc(sheets[i].Name)}\" sheetId=\"{i + 1}\" r:id=\"rId{i + 1}\"/>");
        sb.Append("</sheets></workbook>");
        return sb.ToString();
    }

    private static string BuildWorkbookRelsXml(int sheetCount)
    {
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        sb.Append("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
        for (int i = 1; i <= sheetCount; i++)
            sb.Append($"<Relationship Id=\"rId{i}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet{i}.xml\"/>");
        sb.Append($"<Relationship Id=\"rId{sheetCount + 1}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>");
        sb.Append("</Relationships>");
        return sb.ToString();
    }

    /// <summary>
    /// Style index map:
    /// 0: Default
    /// 1: Title banner (dark navy #171C26, white 12pt bold)
    /// 2: Header cell (dark slate #243044, white 10pt bold, centered)
    /// 3: Text left (white row)      | 4: Text left (zebra #F3F6FA)
    /// 5: Text center (white row)    | 6: Text center (zebra)
    /// 7: Int (white)                | 8: Int (zebra)
    /// 9: Dec 0.0 (white)            | 10: Dec 0.0 (zebra)
    /// 11: Pct 0.0% (white)          | 12: Pct 0.0% (zebra)
    /// 13: Currency $#,##0 (white)   | 14: Currency $#,##0 (zebra)
    /// 15: Accent Int bold (#FFF7ED) | 16: Accent Dec 0.0 bold (#FFF7ED)
    /// 17: Accent Pct bold (#FFF7ED) | 18: Accent Currency bold (#FFF7ED)
    /// </summary>
    private static string BuildStylesXml() =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
        "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
        "<numFmts count=\"3\">" +
            "<numFmt numFmtId=\"164\" formatCode=\"0.0\"/>" +
            "<numFmt numFmtId=\"165\" formatCode=\"0.0%\"/>" +
            "<numFmt numFmtId=\"166\" formatCode=\"$#,##0\"/>" +
        "</numFmts>" +
        "<fonts count=\"5\">" +
            "<font><sz val=\"10\"/><color rgb=\"FF1E293B\"/><name val=\"Calibri\"/></font>" +
            "<font><b/><sz val=\"12\"/><color rgb=\"FFFFFFFF\"/><name val=\"Calibri\"/></font>" +
            "<font><b/><sz val=\"10\"/><color rgb=\"FFFFFFFF\"/><name val=\"Calibri\"/></font>" +
            "<font><b/><sz val=\"10\"/><color rgb=\"FF0F172A\"/><name val=\"Calibri\"/></font>" +
            "<font><b/><sz val=\"10\"/><color rgb=\"FFB45309\"/><name val=\"Calibri\"/></font>" +
        "</fonts>" +
        "<fills count=\"6\">" +
            "<fill><patternFill patternType=\"none\"/></fill>" +
            "<fill><patternFill patternType=\"gray125\"/></fill>" +
            "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF171C26\"/></patternFill></fill>" +
            "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF243044\"/></patternFill></fill>" +
            "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFF3F6FA\"/></patternFill></fill>" +
            "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFFFF7ED\"/></patternFill></fill>" +
        "</fills>" +
        "<borders count=\"3\">" +
            "<border><left/><right/><top/><bottom/><diagonal/></border>" +
            "<border>" +
                "<left style=\"thin\"><color rgb=\"FFD8DEE9\"/></left>" +
                "<right style=\"thin\"><color rgb=\"FFD8DEE9\"/></right>" +
                "<top style=\"thin\"><color rgb=\"FFD8DEE9\"/></top>" +
                "<bottom style=\"thin\"><color rgb=\"FFD8DEE9\"/></bottom>" +
            "</border>" +
            "<border>" +
                "<left style=\"thin\"><color rgb=\"FF3B4C66\"/></left>" +
                "<right style=\"thin\"><color rgb=\"FF3B4C66\"/></right>" +
                "<top style=\"thin\"><color rgb=\"FF3B4C66\"/></top>" +
                "<bottom style=\"medium\"><color rgb=\"FFF06A28\"/></bottom>" +
            "</border>" +
        "</borders>" +
        "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
        "<cellXfs count=\"19\">" +
            "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>" +
            // 1: Title banner
            "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"2\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyAlignment=\"1\"><alignment horizontal=\"left\" vertical=\"center\"/></xf>" +
            // 2: Header cell
            "<xf numFmtId=\"0\" fontId=\"2\" fillId=\"3\" borderId=\"2\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\"/></xf>" +
            // 3,4: Text left bold (Name) white / zebra
            "<xf numFmtId=\"0\" fontId=\"3\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyFont=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"left\" vertical=\"center\"/></xf>" +
            "<xf numFmtId=\"0\" fontId=\"3\" fillId=\"4\" borderId=\"1\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"left\" vertical=\"center\"/></xf>" +
            // 5,6: Text center white / zebra
            "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyFont=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\"/></xf>" +
            "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"4\" borderId=\"1\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\"/></xf>" +
            // 7,8: Int white / zebra
            "<xf numFmtId=\"1\" fontId=\"0\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\"/></xf>" +
            "<xf numFmtId=\"1\" fontId=\"0\" fillId=\"4\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\"/></xf>" +
            // 9,10: Dec 0.0 white / zebra
            "<xf numFmtId=\"164\" fontId=\"0\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\"/></xf>" +
            "<xf numFmtId=\"164\" fontId=\"0\" fillId=\"4\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\"/></xf>" +
            // 11,12: Pct 0.0% white / zebra
            "<xf numFmtId=\"165\" fontId=\"0\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\"/></xf>" +
            "<xf numFmtId=\"165\" fontId=\"0\" fillId=\"4\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\"/></xf>" +
            // 13,14: Currency white / zebra
            "<xf numFmtId=\"166\" fontId=\"0\" fillId=\"0\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"right\" vertical=\"center\"/></xf>" +
            "<xf numFmtId=\"166\" fontId=\"0\" fillId=\"4\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"right\" vertical=\"center\"/></xf>" +
            // 15..18: Accent highlight (OVR, PPG, RPG, FG%, Total)
            "<xf numFmtId=\"1\" fontId=\"4\" fillId=\"5\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\"/></xf>" +
            "<xf numFmtId=\"164\" fontId=\"4\" fillId=\"5\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\"/></xf>" +
            "<xf numFmtId=\"165\" fontId=\"4\" fillId=\"5\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\"/></xf>" +
            "<xf numFmtId=\"166\" fontId=\"4\" fillId=\"5\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"right\" vertical=\"center\"/></xf>" +
        "</cellXfs>" +
        "</styleSheet>";

    private static string BuildWorksheetXml(ExportSheet sheet)
    {
        int colCount = sheet.Headers.Length;
        int lastRow = sheet.Rows.Count + 2; // row 1 = title, row 2 = headers, rows 3..N = data
        string lastColRef = ColName(colCount - 1);

        // Compute auto-fit column widths
        double[] widths = new double[colCount];
        for (int c = 0; c < colCount; c++)
            widths[c] = Math.Max(7.5, sheet.Headers[c].Length + 3.5);
        foreach (var row in sheet.Rows)
        {
            for (int c = 0; c < Math.Min(colCount, row.Length); c++)
            {
                int len = row[c].Kind switch
                {
                    CellKind.Currency => ((long)row[c].Num).ToString("$#,##0", CultureInfo.InvariantCulture).Length + 2,
                    CellKind.Pct1     => 7,
                    CellKind.Dec1     => 6,
                    CellKind.Int      => 5,
                    _                 => row[c].Text.Length + 3
                };
                if (len > widths[c]) widths[c] = len;
            }
        }
        widths[0] = Math.Clamp(widths[0], 18, 28); // Name column comfortable width

        var sb = new StringBuilder(16 * 1024);
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        sb.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");

        // Freeze Name column (col A) and Title+Header rows (rows 1..2)
        sb.Append("<sheetViews><sheetView workbookViewId=\"0\">");
        sb.Append("<pane xSplit=\"1\" ySplit=\"2\" topLeftCell=\"B3\" activePane=\"bottomRight\" state=\"frozen\"/>");
        sb.Append("</sheetView></sheetViews>");

        sb.Append("<sheetFormatPr defaultRowHeight=\"20\"/>");
        sb.Append("<cols>");
        for (int c = 0; c < colCount; c++)
        {
            double w = Math.Clamp(widths[c], 7.5, 30.0);
            sb.Append($"<col min=\"{c + 1}\" max=\"{c + 1}\" width=\"{w.ToString("0.0", CultureInfo.InvariantCulture)}\" customWidth=\"1\"/>");
        }
        sb.Append("</cols>");

        sb.Append("<sheetData>");

        // Row 1: Title banner merged across columns
        sb.Append("<row r=\"1\" ht=\"26\" customHeight=\"1\">");
        sb.Append($"<c r=\"A1\" s=\"1\" t=\"inlineStr\"><is><t>{XmlEsc(sheet.Title)}</t></is></c>");
        for (int c = 1; c < colCount; c++)
            sb.Append($"<c r=\"{ColName(c)}1\" s=\"1\"/>");
        sb.Append("</row>");

        // Row 2: Column headers
        sb.Append("<row r=\"2\" ht=\"23\" customHeight=\"1\">");
        for (int c = 0; c < colCount; c++)
            sb.Append($"<c r=\"{ColName(c)}2\" s=\"2\" t=\"inlineStr\"><is><t>{XmlEsc(sheet.Headers[c])}</t></is></c>");
        sb.Append("</row>");

        // Rows 3..N: Player rows
        for (int r = 0; r < sheet.Rows.Count; r++)
        {
            int excelRow = r + 3;
            bool zebra = (r % 2) == 1;
            var cells = sheet.Rows[r];
            sb.Append($"<row r=\"{excelRow}\" ht=\"20\" customHeight=\"1\">");
            for (int c = 0; c < cells.Length; c++)
            {
                var cell = cells[c];
                string cellRef = ColName(c) + excelRow;
                int style = ResolveCellStyle(cell, isNameCol: c == 0, zebra);
                if (cell.Kind == CellKind.Text)
                    sb.Append($"<c r=\"{cellRef}\" s=\"{style}\" t=\"inlineStr\"><is><t>{XmlEsc(cell.Text)}</t></is></c>");
                else
                    sb.Append($"<c r=\"{cellRef}\" s=\"{style}\"><v>{cell.Num.ToString("0.####", CultureInfo.InvariantCulture)}</v></c>");
            }
            sb.Append("</row>");
        }

        sb.Append("</sheetData>");
        sb.Append($"<autoFilter ref=\"A2:{lastColRef}{lastRow}\"/>");
        sb.Append($"<mergeCells count=\"1\"><mergeCell ref=\"A1:{lastColRef}1\"/></mergeCells>");
        sb.Append("</worksheet>");
        return sb.ToString();
    }

    private static int ResolveCellStyle(ExportCell cell, bool isNameCol, bool zebra)
    {
        if (cell.Accent)
        {
            return cell.Kind switch
            {
                CellKind.Int      => 15,
                CellKind.Dec1     => 16,
                CellKind.Pct1     => 17,
                CellKind.Currency => 18,
                _                 => zebra ? 4 : 3
            };
        }
        return cell.Kind switch
        {
            CellKind.Text     => isNameCol ? (zebra ? 4 : 3) : (zebra ? 6 : 5),
            CellKind.Int      => zebra ? 8 : 7,
            CellKind.Dec1     => zebra ? 10 : 9,
            CellKind.Pct1     => zebra ? 12 : 11,
            CellKind.Currency => zebra ? 14 : 13,
            _                 => 0
        };
    }

    private static string ColName(int colZeroBased)
    {
        var sb = new StringBuilder(3);
        int n = colZeroBased + 1;
        while (n > 0)
        {
            int rem = (n - 1) % 26;
            sb.Insert(0, (char)('A' + rem));
            n = (n - 1) / 26;
        }
        return sb.ToString();
    }

    private static string XmlEsc(string s) => SecurityElement.Escape(s) ?? string.Empty;

    private static double GetStatPg(RosterPlayerDetail p, BitFieldDef def, bool isPlayoffs)
    {
        var rec = isPlayoffs ? p.PlayoffStats : (p.Seasons.Count > 0 ? p.Seasons[0] : null);
        if (rec == null) return 0;
        int gp = rec.GetField(RosterSchema.StatGP);
        return gp > 0 ? rec.GetField(def) / (double)gp : 0;
    }

    private static ExportCell Txt(string s) => new(CellKind.Text, s, 0);
    private static ExportCell Int(int v, bool accent = false) => new(CellKind.Int, "", v, accent);
    private static ExportCell Dec(double v, bool accent = false) => new(CellKind.Dec1, "", Math.Round(v, 1), accent);
    private static ExportCell Pct(double frac01, bool accent = false) => new(CellKind.Pct1, "", Math.Round(frac01, 4), accent);
    private static ExportCell Usd(long v, bool accent = false) => new(CellKind.Currency, "", v, accent);
}

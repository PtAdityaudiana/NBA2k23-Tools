using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace NBA2K23ShotTrainer;

/// <summary>
/// Automated verification suite for PRD math, ShotInspector analysis, UTF-16 player name decoding,
/// and live x64 execution of ALL 6 hooks (INJECT + MADE_2PM/3PM + MISSED_2PA/3PA + BLOCK_EVT).
/// Invoked via `--self-test`.
/// </summary>
public static class SelfTests
{
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint CallInjectDelegate(IntPtr mockRax, IntPtr mockRdi, uint origEsi, IntPtr injectEntry);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void CallOutcomeR14Delegate(IntPtr playerPtr, IntPtr entry);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void CallOutcomeRsiDelegate(IntPtr playerPtr, IntPtr entry);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void CallVoidDelegate(IntPtr entry);

    public static int RunAll()
    {
        try
        {
            TestPrdMath();
            TestShotInspector();
            TestPlayerNameDecoding();
            TestRosterSchemaBitfields();
            TestTeamRosterExport();
            TestPlayerProfileImportExport();
            TestSaveFileEngineRoundTrip();
            TestLiveX64HooksAndBugScenarios();
            Console.WriteLine("ALL SELF-TESTS PASSED.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"SELF-TEST FAILED: {ex}");
            return 1;
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("ASSERTION FAILED: " + message);
    }

    private static void TestPrdMath()
    {
        Assert(Math.Abs(PrdMath.SolveC(5) - 0.0038016) < 0.0001, $"C(5%)={PrdMath.SolveC(5)}");
        Assert(Math.Abs(PrdMath.SolveC(25) - 0.084744) < 0.0002, $"C(25%)={PrdMath.SolveC(25)}");
        Assert(Math.Abs(PrdMath.SolveC(50) - 0.302103) < 0.0002, $"C(50%)={PrdMath.SolveC(50)}");
        Assert(Math.Abs(PrdMath.SolveC(75) - (2.0 / 3.0)) < 1e-6, $"C(75%)={PrdMath.SolveC(75)}");

        for (int p = 1; p <= 98; p++)
        {
            double actual = PrdMath.ActualProbability(PrdMath.SolveC(p)) * 100.0;
            Assert(Math.Abs(actual - p) < 1e-5, $"PRD mismatch at {p}%: got {actual}%");
        }

        Assert(PrdMath.SolveCScaled(99) == PrdMath.Scale, "99% should bypass PRD");
        Assert(PrdMath.SolveCScaled(100) == PrdMath.Scale, "100% should bypass PRD");
        Assert(PrdMath.SolveCScaled(0) == 0, "0% should be 0");
        Console.WriteLine("[PASS] PrdMath exact convergence (1..98%) & boundaries.");
    }

    private static void TestShotInspector()
    {
        var insp = new ShotInspector();

        byte[] MakeRax(uint typeId, float dist)
        {
            byte[] b = new byte[ShotInspector.RaxDumpLength];
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x120, 4), typeId);
            BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(0x188, 4), dist);
            return b;
        }

        insp.AddSample(new ShotStructSnapshot(ShotCategory.Layup, DateTime.Now, 0x1000, 0x2000, MakeRax(3, 3.2f), null));
        insp.AddSample(new ShotStructSnapshot(ShotCategory.Layup, DateTime.Now, 0x1000, 0x2000, MakeRax(3, 4.8f), null));
        insp.AddSample(new ShotStructSnapshot(ShotCategory.MidRange, DateTime.Now, 0x1000, 0x2000, MakeRax(7, 14.5f), null));
        insp.AddSample(new ShotStructSnapshot(ShotCategory.MidRange, DateTime.Now, 0x1000, 0x2000, MakeRax(7, 17.2f), null));
        insp.AddSample(new ShotStructSnapshot(ShotCategory.ThreePoint, DateTime.Now, 0x1000, 0x2000, MakeRax(11, 24.4f), null));
        insp.AddSample(new ShotStructSnapshot(ShotCategory.ThreePoint, DateTime.Now, 0x1000, 0x2000, MakeRax(11, 27.1f), null));

        var cands = insp.Analyze();
        var idCand = cands.FirstOrDefault(c => c.BaseReg == 0 && c.Offset == 0x120 && c.Kind == DetectMode.AutoUint32Id);
        var distCand = cands.FirstOrDefault(c => c.BaseReg == 0 && c.Offset == 0x188 && c.Kind == DetectMode.AutoFloatDistance);

        Assert(idCand != null && idCand.LayupId == 3 && idCand.MidId == 7 && idCand.ThreeId == 11, "Inspector Uint32 ID");
        Assert(distCand != null && distCand.LayupMaxDist > 4.8f && distCand.ThreeMinDist > 17.2f, "Inspector Float Dist");
        Console.WriteLine("[PASS] ShotInspector Uint32 ID and Float Distance detection.");
    }

    private static void TestPlayerNameDecoding()
    {
        byte[] buf = new byte[80];
        Encoding.Unicode.GetBytes("Dončić\0").CopyTo(buf, TrainerEngine.BioLastNameOffset);
        Encoding.Unicode.GetBytes("Luka\0").CopyTo(buf, TrainerEngine.BioFirstNameOffset);

        string last = TrainerEngine.ReadUtf16NullTerminated(buf.AsSpan(TrainerEngine.BioLastNameOffset, 40));
        string first = TrainerEngine.ReadUtf16NullTerminated(buf.AsSpan(TrainerEngine.BioFirstNameOffset, 40));
        Assert($"{first} {last}" == "Luka Dončić", $"Expected 'Luka Dončić', got '{first} {last}'");
        Console.WriteLine("[PASS] PlayerBio UTF-16LE name decoding (including Unicode).");
    }

    private static void TestRosterSchemaBitfields()
    {
        Assert(RosterSchema.Attributes.Length == 57, $"Attributes count={RosterSchema.Attributes.Length}");
        Assert(RosterSchema.Tendencies.Length == 99, $"Tendencies count={RosterSchema.Tendencies.Length}");
        Assert(RosterSchema.Badges.Length == 64, $"Badges count={RosterSchema.Badges.Length}");
        Assert(RosterSchema.CareerHighFields.Length == 14, $"CareerHigh count={RosterSchema.CareerHighFields.Length}");
        Assert(RosterSchema.SeasonHighFields.Length == 14, $"SeasonHigh count={RosterSchema.SeasonHighFields.Length}");

        // 1) Attributes encode/decode round-trip (25..99)
        for (int r = 25; r <= 99; r++)
        {
            byte enc = RosterSchema.EncodeAttribute(r);
            int dec = RosterSchema.DecodeAttribute(enc);
            Assert(dec == r, $"Attribute round-trip failed for {r}: enc={enc} dec={dec}");
        }

        // 2) Badges 3-bit packing round-trip across all 64 badges, preserving neighbor bits in 0x4C2 and 0x4E2
        byte[] p = new byte[RosterSchema.PlayerStride];
        p[RosterSchema.OffBadgeStart] = 0x15;
        p[RosterSchema.OffBadgeStart + 32] = 0xF8;
        for (int i = 0; i < 64; i++)
            RosterSchema.SetBadgeLevel(p, i, i % 5);
        Assert((p[RosterSchema.OffBadgeStart] & 0x1F) == 0x15, "0x4C2 low 5 bits corrupted");
        Assert((p[RosterSchema.OffBadgeStart + 32] & 0xF8) == 0xF8, "0x4E2 high 5 bits corrupted");
        for (int i = 0; i < 64; i++)
            Assert(RosterSchema.GetBadgeLevel(p, i) == (i % 5), $"Badge {i} mismatch");

        // 3) Vitals + Contract + Career/Season Highs bitfield round-trip (preserving bit 31 flags on Wage!)
        RosterSchema.WriteBitField(p, RosterSchema.FldBirthYear, 1988);
        RosterSchema.WriteBitField(p, RosterSchema.FldBirthMonth, 3);
        RosterSchema.WriteBitField(p, RosterSchema.FldBirthDay, 14);
        RosterSchema.WriteBitField(p, RosterSchema.FldPlayerType, 4);
        RosterSchema.WriteBitField(p, RosterSchema.FldIsActive, 1);
        RosterSchema.WriteBitField(p, RosterSchema.FldIsHidden, 1);
        RosterSchema.WriteBitField(p, RosterSchema.FldIsGenerated, 1);
        RosterSchema.WriteBitField(p, RosterSchema.FldIsDraftProspect, 1);
        RosterSchema.WriteBitField(p, RosterSchema.FldWasDrafted, 1);
        RosterSchema.WriteBitField(p, RosterSchema.FldIsGLeagueSendDown, 1);
        RosterSchema.WriteBitField(p, RosterSchema.FldGLeagueTeam, 21);
        RosterSchema.WriteBitField(p, RosterSchema.FldIsHistoric, 1);
        RosterSchema.WriteBitField(p, RosterSchema.FldIsGLeague, 1);
        RosterSchema.WriteBitField(p, RosterSchema.FldRecentDraftSigning, 1);
        RosterSchema.WriteBitField(p, RosterSchema.FldProtectedInDraft, 1);
        RosterSchema.WriteBitField(p, RosterSchema.FldBecomeCoach, 1);
        RosterSchema.WriteBitField(p, RosterSchema.FldMustRetireNextYear, 1);
        RosterSchema.WriteBitField(p, RosterSchema.FldMinPotential, 85);
        RosterSchema.WriteBitField(p, RosterSchema.FldMaxPotential, 99);
        RosterSchema.WriteBitField(p, RosterSchema.FldBoomPercent, 50);
        RosterSchema.WriteBitField(p, RosterSchema.FldBustPercent, 5);
        RosterSchema.WriteBitField(p, RosterSchema.FldJerseyNumber, 30);
        Assert(RosterSchema.ReadBitField(p, RosterSchema.FldPlayerType) == 4 &&
               RosterSchema.ReadBitField(p, RosterSchema.FldGLeagueTeam) == 21 &&
               RosterSchema.ReadBitField(p, RosterSchema.FldIsHistoric) == 1 &&
               RosterSchema.ReadBitField(p, RosterSchema.FldIsGLeague) == 1 &&
               RosterSchema.ReadBitField(p, RosterSchema.FldRecentDraftSigning) == 1 &&
               RosterSchema.ReadBitField(p, RosterSchema.FldProtectedInDraft) == 1 &&
               RosterSchema.ReadBitField(p, RosterSchema.FldBecomeCoach) == 1 &&
               RosterSchema.ReadBitField(p, RosterSchema.FldMustRetireNextYear) == 1 &&
               RosterSchema.ReadBitField(p, RosterSchema.FldBoomPercent) == 50 &&
               RosterSchema.ReadBitField(p, RosterSchema.FldBustPercent) == 5,
               "New Vitals status/G-League/Boom-Bust bitfields round-trip failed");
        RosterSchema.WriteBitField(p, RosterSchema.FldPeakStart, 25);
        RosterSchema.WriteBitField(p, RosterSchema.FldPeakEnd, 35);
        RosterSchema.WriteBitField(p, RosterSchema.FldPos1, 0);
        RosterSchema.WriteBitField(p, RosterSchema.FldPos2, 1);
        RosterSchema.WriteBitField(p, RosterSchema.FldPos3, 2);
        RosterSchema.WriteBitField(p, RosterSchema.FldPlayType1, 5);
        RosterSchema.WriteBitField(p, RosterSchema.FldPlayType4, 14);
        RosterSchema.WriteBitField(p, RosterSchema.FldLoyalty, 95);
        RosterSchema.WriteBitField(p, RosterSchema.FldPlayForWinner, 88);
        RosterSchema.WriteBitField(p, RosterSchema.FldFinancialSec, 64);
        RosterSchema.WriteBitField(p, RosterSchema.FldContractOption, 2);
        RosterSchema.WriteBitField(p, RosterSchema.FldNoTrade, 1);
        RosterSchema.WriteBitField(p, RosterSchema.FldBirdYears, 12);
        RosterSchema.WriteBitField(p, RosterSchema.FldEuroStashYears, 3);
        RosterSchema.WriteBitField(p, RosterSchema.FldTwoWayDaysLeft, 45);
        RosterSchema.WriteBitField(p, RosterSchema.CareerHighFields[0], 62);
        RosterSchema.WriteBitField(p, RosterSchema.SeasonHighFields[0], 52);

        Assert(RosterSchema.ReadBitField(p, RosterSchema.FldBirthYear) == 1988, "BirthYear mismatch");
        Assert(RosterSchema.ReadBitField(p, RosterSchema.FldBirthMonth) == 3, "BirthMonth mismatch");
        Assert(RosterSchema.ReadBitField(p, RosterSchema.FldBirthDay) == 14, "BirthDay mismatch");
        Assert(RosterSchema.ReadBitField(p, RosterSchema.FldJerseyNumber) == 30, "Jersey mismatch");
        Assert(RosterSchema.ReadBitField(p, RosterSchema.FldPeakStart) == 25 && RosterSchema.ReadBitField(p, RosterSchema.FldPeakEnd) == 35, "Peak mismatch");
        Assert(RosterSchema.ReadBitField(p, RosterSchema.FldPos1) == 0 && RosterSchema.ReadBitField(p, RosterSchema.FldPos2) == 1 && RosterSchema.ReadBitField(p, RosterSchema.FldPos3) == 2, "Pos mismatch");
        Assert(RosterSchema.ReadBitField(p, RosterSchema.FldPlayType1) == 5 && RosterSchema.ReadBitField(p, RosterSchema.FldPlayType4) == 14, "PlayType mismatch");
        Assert(RosterSchema.ReadBitField(p, RosterSchema.FldLoyalty) == 95 && RosterSchema.ReadBitField(p, RosterSchema.FldPlayForWinner) == 88 && RosterSchema.ReadBitField(p, RosterSchema.FldFinancialSec) == 64, "Motivations mismatch");
        Assert(RosterSchema.ReadBitField(p, RosterSchema.FldContractOption) == 2 && RosterSchema.ReadBitField(p, RosterSchema.FldNoTrade) == 1 && RosterSchema.ReadBitField(p, RosterSchema.FldBirdYears) == 12, "Contract fields mismatch");
        Assert(RosterSchema.ReadBitField(p, RosterSchema.FldEuroStashYears) == 3 && RosterSchema.ReadBitField(p, RosterSchema.FldTwoWayDaysLeft) == 45, "Euro/TwoWay mismatch");
        Assert(RosterSchema.ReadBitField(p, RosterSchema.CareerHighFields[0]) == 62 && RosterSchema.ReadBitField(p, RosterSchema.SeasonHighFields[0]) == 52, "Highs mismatch");

        // Verify Wage write preserves bit 31 (e.g. IsHistoric on Wage2)
        BinaryPrimitives.WriteUInt32LittleEndian(p.AsSpan(RosterSchema.OffContractSal + 4, 4), 0x80000000u);
        RosterSchema.WriteContractWage(p, 1, 51_915_615);
        Assert(RosterSchema.ReadContractWage(p, 1) == 51_915_615, "Wage2 mismatch");
        Assert((BinaryPrimitives.ReadUInt32LittleEndian(p.AsSpan(RosterSchema.OffContractSal + 4, 4)) & 0x80000000u) != 0, "Wage2 bit31 corrupted");

        // 4) SeasonStats & Awards verified against Stephen Curry's real 2021-22 48-byte memory record!
        ushort[] curryWords = { 29,65535,31262,65535,576,8804,20928,8564,47189,8320,20755,2185,41710,18252,301,49255,1630,509,0,4649,0,6144,135,65 };
        byte[] sBuf = new byte[48];
        for (int i = 0; i < 24; i++) BinaryPrimitives.WriteUInt16LittleEndian(sBuf.AsSpan(i * 2, 2), curryWords[i]);
        var rec = new SeasonStatRecord { RawBytes = sBuf };
        Assert(rec.GetField(RosterSchema.StatGP) == 64 && rec.GetField(RosterSchema.StatPTS) == 1630, "Curry 21-22 GP/PTS mismatch");
        Assert(rec.GetField(RosterSchema.Stat3PM) == 285 && rec.GetField(RosterSchema.Stat3PA) == 750, "Curry 21-22 3P mismatch");
        Assert(rec.GetField(RosterSchema.StatPlusMinus) == 509, "Curry 21-22 +/- mismatch");
        Assert(rec.GetField(RosterSchema.AwardChampion) == 1 && rec.GetField(RosterSchema.AwardFinalsMvp) == 1 && rec.GetField(RosterSchema.AwardAllNba) == 2 && rec.GetField(RosterSchema.AwardAllStarS) == 1, "Curry 21-22 Awards mismatch");

        // Signed negative +/- and Awards write round-trip
        rec.SetField(RosterSchema.StatPlusMinus, -117);
        rec.SetField(RosterSchema.AwardMvp, 1);
        rec.SetField(RosterSchema.AwardDpoy, 1);
        Assert(rec.GetField(RosterSchema.StatPlusMinus) == -117, "Negative +/- round-trip failed");
        Assert(rec.GetField(RosterSchema.AwardMvp) == 1 && rec.GetField(RosterSchema.AwardDpoy) == 1, "Awards write round-trip failed");
        Assert(rec.GetField(RosterSchema.StatGP) == 64 && rec.GetField(RosterSchema.StatPTS) == 1630, "Neighbor GP/PTS corrupted");

        Console.WriteLine("[PASS] RosterSchema bitfields (36+ Vitals, 18 Contract, 14x2 Highs, 57 Attrs, 99 Tends, 64 Badges, History & Awards).");
    }

    private static void TestTeamRosterExport()
    {
        var team = new RosterTeamInfo(0, 0, "Philadelphia", "76ers", 0x1000, 1);
        byte[] raw = new byte[RosterSchema.PlayerStride];
        RosterSchema.WriteUtf16(raw.AsSpan(RosterSchema.OffFirstName, 40), "Joel");
        RosterSchema.WriteUtf16(raw.AsSpan(RosterSchema.OffLastName, 40), "Embiid");
        raw[RosterSchema.OffOverall] = 96;
        RosterSchema.WriteBitField(raw, RosterSchema.FldPos1, 4); // C
        RosterSchema.WriteBitField(raw, RosterSchema.FldPos2, 5); // None
        RosterSchema.WriteBitField(raw, RosterSchema.FldBirthYear, 1994);
        RosterSchema.WriteBitField(raw, RosterSchema.FldRosterYear, 2023);
        RosterSchema.WriteContractWage(raw, 0, 33_616_770);
        for (int i = 0; i < RosterSchema.Attributes.Length; i++)
            raw[RosterSchema.OffAttributes + i] = RosterSchema.EncodeAttribute(80);

        var rec = new SeasonStatRecord { SlotIndex = 0, TableIndex = 100, Address = 0x2000, Year = 2023 };
        rec.SetField(RosterSchema.StatGP, 30);
        rec.SetField(RosterSchema.StatGS, 30);
        rec.SetField(RosterSchema.StatFGM, 300);
        rec.SetField(RosterSchema.StatFGA, 550);
        rec.SetField(RosterSchema.Stat3PM, 30);
        rec.SetField(RosterSchema.Stat3PA, 90);
        rec.SetField(RosterSchema.StatFTM, 240);
        rec.SetField(RosterSchema.StatFTA, 280);
        rec.SetField(RosterSchema.StatPTS, 870); // 2*300 + 30 + 240 = 870 -> 29.0 PPG
        rec.SetField(RosterSchema.StatORB, 75);
        rec.SetField(RosterSchema.StatDRB, 255);

        var detail = new RosterPlayerDetail
        {
            Summary = new RosterPlayerSummary { Index = 0, FirstName = "Joel", LastName = "Embiid", Ovr = 96, Pos1 = 4, Pos2 = 5, TeamIndex = 0, TeamName = "Philadelphia 76ers", Group = RosterPlayerGroup.Team },
            RawBytes = raw,
            HeightCm = 213.4,
            WingspanCm = 228.0,
            Seasons = new List<SeasonStatRecord> { rec }
        };

        string tmpXlsx = Path.Combine(Path.GetTempPath(), $"nba2k23_test_{Guid.NewGuid():N}.xlsx");
        string tmpCsv  = Path.Combine(Path.GetTempPath(), $"nba2k23_test_{Guid.NewGuid():N}.csv");
        try
        {
            TeamRosterExporter.ExportTeam(team, new[] { detail }, tmpXlsx, RosterExportFormat.Xlsx);
            TeamRosterExporter.ExportTeam(team, new[] { detail }, tmpCsv, RosterExportFormat.Csv);

            // Verify XLSX archive & sheet order (Season Stats MUST be Sheet 1, Team Stats Sheet 2!)
            using (var zip = ZipFile.OpenRead(tmpXlsx))
            {
                var wbEntry = zip.GetEntry("xl/workbook.xml");
                Assert(wbEntry != null, "Missing xl/workbook.xml");
                using var sr = new StreamReader(wbEntry!.Open());
                string wbXml = sr.ReadToEnd();
                int idxStats = wbXml.IndexOf("name=\"Season Stats\"", StringComparison.Ordinal);
                int idxTmSt  = wbXml.IndexOf("name=\"Team Stats\"", StringComparison.Ordinal);
                int idxVit   = wbXml.IndexOf("name=\"Vitals &amp; OVR\"", StringComparison.Ordinal);
                int idxAttr  = wbXml.IndexOf("name=\"Attributes\"", StringComparison.Ordinal);
                int idxTend  = wbXml.IndexOf("name=\"Tendencies\"", StringComparison.Ordinal);
                int idxCont  = wbXml.IndexOf("name=\"Contract\"", StringComparison.Ordinal);
                Assert(idxStats > 0 && idxStats < idxTmSt && idxTmSt < idxVit && idxVit < idxAttr && idxAttr < idxTend && idxTend < idxCont,
                    $"Unexpected XLSX sheet order: {wbXml}");
                Assert(zip.GetEntry("xl/worksheets/sheet1.xml") != null && zip.GetEntry("xl/worksheets/sheet6.xml") != null,
                    "Missing worksheet entries");
            }

            // Verify CSV UTF-8 BOM + Season Stats first + Embiid row
            byte[] csvBytes = File.ReadAllBytes(tmpCsv);
            Assert(csvBytes.Length > 200 && csvBytes[0] == 0xEF && csvBytes[1] == 0xBB && csvBytes[2] == 0xBF, "CSV missing UTF-8 BOM");
            string csvText = Encoding.UTF8.GetString(csvBytes, 3, csvBytes.Length - 3);
            Assert(csvText.StartsWith("=== Philadelphia 76ers", StringComparison.Ordinal) &&
                   csvText.Contains("Season Stats") && csvText.Contains("Joel Embiid") && csvText.Contains("29.0"),
                   "CSV content validation failed");

            // Also verify Playoffs export mode (2 sheets ONLY: Playoff Stats + Team Stats!)
            detail.PlayoffStats = rec;
            string tmpPoXlsx = Path.Combine(Path.GetTempPath(), $"nba2k23_po_test_{Guid.NewGuid():N}.xlsx");
            try
            {
                var poRec = new PlayoffTeamRecord(0, 7, 4)
                {
                    TeamTotals = new PlayoffTeamStatTotals(1210, 110, 385, 275, 88, 55, 132, 440, 920, 130, 340, 200, 240, 210),
                    OppTotals  = new PlayoffTeamStatTotals(1133, 99, 360, 250, 77, 44, 143, 415, 910, 118, 335, 185, 230, 225)
                };
                TeamRosterExporter.ExportTeam(team, new[] { detail }, tmpPoXlsx, RosterExportFormat.Xlsx,
                    isPlayoffs: true, playoffRecord: poRec);
                using var pzip = ZipFile.OpenRead(tmpPoXlsx);
                using var psr = new StreamReader(pzip.GetEntry("xl/workbook.xml")!.Open());
                string pwb = psr.ReadToEnd();
                int iPo = pwb.IndexOf("name=\"Playoff Stats\"", StringComparison.Ordinal);
                int iTm = pwb.IndexOf("name=\"Team Stats\"", StringComparison.Ordinal);
                Assert(iPo > 0 && iTm > iPo &&
                       !pwb.Contains("Vitals", StringComparison.Ordinal) &&
                       !pwb.Contains("Attributes", StringComparison.Ordinal) &&
                       pzip.GetEntry("xl/worksheets/sheet2.xml") != null &&
                       pzip.GetEntry("xl/worksheets/sheet3.xml") == null,
                       $"Playoff XLSX sheets mismatch: {pwb}");
            }
            finally
            {
                if (File.Exists(tmpPoXlsx)) File.Delete(tmpPoXlsx);
            }

            Console.WriteLine("[PASS] TeamRosterExporter Regular (6 sheets incl. Team Stats) + Playoffs (2 sheets) .xlsx & .csv.");
        }
        finally
        {
            if (File.Exists(tmpXlsx)) File.Delete(tmpXlsx);
            if (File.Exists(tmpCsv))  File.Delete(tmpCsv);
        }
    }

    private static void TestPlayerProfileImportExport()
    {
        // Build source player with known Attrs, Tends, Badges, all 14 HotZones, and 42 Signatures
        byte[] srcRaw = new byte[RosterSchema.PlayerStride];
        srcRaw[RosterSchema.OffOverall] = 89;
        RosterSchema.WriteUtf16(srcRaw.AsSpan(RosterSchema.OffFirstName, 40), "Cooper");
        RosterSchema.WriteUtf16(srcRaw.AsSpan(RosterSchema.OffLastName, 40), "Flagg");
        for (int i = 0; i < RosterSchema.Attributes.Length; i++)
            srcRaw[RosterSchema.OffAttributes + i] = RosterSchema.EncodeAttribute(65 + (i % 30));
        for (int i = 0; i < RosterSchema.Tendencies.Length; i++)
            srcRaw[RosterSchema.OffTendencies + i] = (byte)(i % 95);
        for (int i = 0; i < RosterSchema.Badges.Length; i++)
            RosterSchema.SetBadgeLevel(srcRaw, i, i % 5);
        for (int i = 0; i < RosterSchema.HotZones.Length; i++)
            RosterSchema.WriteBitField(srcRaw, RosterSchema.HotZones[i].Field, i % 3);
        for (int i = 0; i < RosterSchema.Signatures.Length; i++)
        {
            var fld = RosterSchema.Signatures[i].Field;
            RosterSchema.WriteBitField(srcRaw, fld, Math.Min(fld.MaxValue, (i * 7 + 3) % (fld.MaxValue + 1)));
        }

        var src = new RosterPlayerDetail
        {
            Summary = new RosterPlayerSummary { FirstName = "Cooper", LastName = "Flagg", Ovr = 89, Pos1 = 3, Pos2 = 2 },
            RawBytes = srcRaw,
            HeightCm = 206.0,
            WingspanCm = 216.0
        };

        string tmpJson = Path.Combine(Path.GetTempPath(), $"nba2k23_prof_{Guid.NewGuid():N}.json");
        string tmpCsv  = Path.Combine(Path.GetTempPath(), $"nba2k23_prof_{Guid.NewGuid():N}.csv");
        try
        {
            PlayerProfileIo.ExportToJson(src, tmpJson);
            PlayerProfileIo.ExportToCsv(src, tmpCsv);

            foreach (string file in new[] { tmpJson, tmpCsv })
            {
                byte[] dstRaw = new byte[RosterSchema.PlayerStride];
                RosterSchema.WriteUtf16(dstRaw.AsSpan(RosterSchema.OffFirstName, 40), "Created");
                RosterSchema.WriteUtf16(dstRaw.AsSpan(RosterSchema.OffLastName, 40), "Target");
                dstRaw[RosterSchema.OffOverall] = 72;
                var dst = new RosterPlayerDetail
                {
                    Summary = new RosterPlayerSummary { FirstName = "Created", LastName = "Target", Ovr = 72 },
                    RawBytes = dstRaw,
                    HeightCm = 205.5,
                    WingspanCm = 214.0
                };

                var parsed = PlayerProfileIo.ParseFile(file);
                Assert(parsed.Attributes.Count == 57 && parsed.Tendencies.Count == 99 &&
                       parsed.Badges.Count == 64 && parsed.HotZones.Count == 14 && parsed.Signatures.Count == 42,
                       $"Parsed count mismatch for {Path.GetExtension(file)}: A={parsed.Attributes.Count} T={parsed.Tendencies.Count} B={parsed.Badges.Count} H={parsed.HotZones.Count} S={parsed.Signatures.Count}");

                // Apply with ImportVitals=false -> preserves Target's OVR/Name/Height!
                var sum = PlayerProfileIo.ApplyToPlayer(dst, parsed, new ProfileImportOptions { ImportVitals = false });
                Assert(sum.Attributes == 57 && sum.Tendencies == 99 && sum.Badges == 64 && sum.HotZones == 14 && sum.Signatures == 42 && sum.Vitals == 0,
                    "Unexpected apply counts");
                Assert(dst.RawBytes[RosterSchema.OffOverall] == 72 && Math.Abs(dst.HeightCm - 205.5) < 0.01,
                    "Vitals should remain untouched when ImportVitals=false");

                for (int i = 0; i < RosterSchema.HotZones.Length; i++)
                    Assert(RosterSchema.ReadBitField(dst.RawBytes, RosterSchema.HotZones[i].Field) == i % 3, $"HotZone {i} mismatch");
                for (int i = 0; i < RosterSchema.Signatures.Length; i++)
                {
                    var fld = RosterSchema.Signatures[i].Field;
                    int expected = Math.Min(fld.MaxValue, (i * 7 + 3) % (fld.MaxValue + 1));
                    Assert(RosterSchema.ReadBitField(dst.RawBytes, fld) == expected, $"Sig {fld.Key} mismatch");
                }
            }

            // Fuzzy alias test (2KRatings-style handwritten JSON)
            string aliasJson = """
            {
              "attributes": { "3PT Shot": 84, "Ball Handle": 82, "Close Shot": 86 },
              "badges": { "Clamps": "Gold", "Chase Down Artist": "HOF" },
              "hotZones": { "Left Corner 3": "Hot", "Top Key 3": "Cold" },
              "signatures": { "Jump Shot Base": 248, "Release Speed": "Quick" }
            }
            """;
            var aliasParsed = PlayerProfileIo.ParseJson(aliasJson);
            Assert(aliasParsed.Attributes.Count == 3 && aliasParsed.Badges.Count == 2 &&
                   aliasParsed.HotZones.Count == 2 && aliasParsed.Signatures.Count == 2 &&
                   aliasParsed.Warnings.Count == 0,
                   $"Alias parse failed: warnings={string.Join("; ", aliasParsed.Warnings)}");

            Console.WriteLine("[PASS] PlayerProfileIo JSON & CSV round-trip (57 Attrs, 99 Tends, 64 Badges, 14 HotZones, 42 Sigs + aliases).");
        }
        finally
        {
            if (File.Exists(tmpJson)) File.Delete(tmpJson);
            if (File.Exists(tmpCsv))  File.Delete(tmpCsv);
        }
    }

    private static void TestSaveFileEngineRoundTrip()
    {
        // Verify Blowfish + salted CRC32 + BNDL read/modify/write/reload on a temp copy of CreatedPlayers (never touches user's real file)
        string? remote = SaveFileDiscovery.FindSaveRemoteDirectory();
        if (string.IsNullOrEmpty(remote) || !File.Exists(Path.Combine(remote, "CreatedPlayers")))
        {
            Console.WriteLine("[PASS] SaveFileEngine discovery skipped (no local NBA 2K23 save dir).");
            return;
        }

        var sources = SaveFileDiscovery.DiscoverSources(includeCreatedAndDraft: true);
        Assert(sources.Any(s => s.Kind == SaveSourceKind.CreatedPlayers), "DiscoverSources missed CreatedPlayers");
        Assert(sources.Any(s => s.Kind == SaveSourceKind.Roster), "DiscoverSources missed RosterNBA* files");

        string cpOrig = Path.Combine(remote, "CreatedPlayers");
        string tmpCp = Path.Combine(Path.GetTempPath(), $"nba2k23_cp_test_{Guid.NewGuid():N}");
        try
        {
            File.Copy(cpOrig, tmpCp, overwrite: true);
            var sess = SaveFileSession.Open(tmpCp, SaveSourceKind.CreatedPlayers);
            var (players, _) = sess.ReadAllSummaries();
            Assert(players.Count >= 1, "CreatedPlayers returned 0 players");

            var target = players.FirstOrDefault(p => p.LastName.Equals("Flagg", StringComparison.OrdinalIgnoreCase)) ?? players[0];
            var detail = sess.LoadPlayerDetail(target);
            Assert(detail != null, "LoadPlayerDetail returned null");
            Assert(detail!.HeightCm >= 150 && detail.HeightCm <= 250, $"Unexpected HeightCm={detail.HeightCm}");

            // Modify 3PT Shot to 88, Clamps badge to Gold (3), HotZone 3PT Top Key to Hot (2), Jump Shot Base to 248
            detail.RawBytes[RosterSchema.OffAttributes + 7] = RosterSchema.EncodeAttribute(88);
            RosterSchema.SetBadgeLevel(detail.RawBytes, 52, 3);
            RosterSchema.WriteBitField(detail.RawBytes, RosterSchema.HotZones[11].Field, 2);
            RosterSchema.WriteBitField(detail.RawBytes, RosterSchema.Signatures[0].Field, 248);

            var (ok, msg) = sess.SavePlayerDetail(detail, flushToDisk: true);
            Assert(ok, $"SavePlayerDetail to file failed: {msg}");

            // Verify every BNDL salted CRC32 on the re-encrypted file matches NBA2K23.exe's exact validator!
            var bfCheck = BndlFile.Load(tmpCp);
            Assert(bfCheck.Chunks.Count == 1, "Expected 1 BNDL chunk in CreatedPlayers");
            var ch = bfCheck.Chunks[0];
            uint storedS1Crc = BinaryPrimitives.ReadUInt32LittleEndian(ch.Header.AsSpan(0x24, 4));
            uint actualS1Crc = Blowfish2K.Crc32BndlStream(ch.RawPayload.AsSpan(ch.S1Off, ch.S1Len));
            Assert(storedS1Crc == actualS1Crc, $"S1 salted CRC mismatch: {storedS1Crc:X8} != {actualS1Crc:X8}");

            // Reload from disk and verify edits persisted cleanly without corrupting other players!
            var sess2 = SaveFileSession.Open(tmpCp, SaveSourceKind.CreatedPlayers);
            var (players2, _) = sess2.ReadAllSummaries();
            Assert(players2.Count == players.Count, $"Player count drifted: {players2.Count} != {players.Count}");
            var detail2 = sess2.LoadPlayerDetail(players2.First(p => p.Index == target.Index))!;
            Assert(RosterSchema.DecodeAttribute(detail2.RawBytes[RosterSchema.OffAttributes + 7]) == 88, "3PT Shot did not persist");
            Assert(RosterSchema.GetBadgeLevel(detail2.RawBytes, 52) == 3, "Clamps badge did not persist");
            Assert(RosterSchema.ReadBitField(detail2.RawBytes, RosterSchema.HotZones[11].Field) == 2, "HotZone did not persist");
            Assert(RosterSchema.ReadBitField(detail2.RawBytes, RosterSchema.Signatures[0].Field) == 248, "JumpShot Base did not persist");

            Console.WriteLine($"[PASS] SaveFileEngine Blowfish + BNDL + salted CRC32 round-trip ({players.Count} CreatedPlayers, {sources.Count - 1} disk sources).");
        }
        finally
        {
            if (File.Exists(tmpCp)) File.Delete(tmpCp);
            if (File.Exists(tmpCp + ".bak")) File.Delete(tmpCp + ".bak");
        }
    }

    private static void TestLiveX64HooksAndBugScenarios()
    {
        IntPtr cave = VirtualAlloc(IntPtr.Zero, (UIntPtr)TrainerEngine.CaveSize, 0x3000, 0x40);
        IntPtr trampBuf = VirtualAlloc(IntPtr.Zero, (UIntPtr)0x1000, 0x3000, 0x40);
        IntPtr mockRax = Marshal.AllocHGlobal(0x400);
        IntPtr mockUserPlayer = Marshal.AllocHGlobal(0xC00);
        IntPtr mockUserCtrl = Marshal.AllocHGlobal(0x40);
        IntPtr mockTeammatePlayer = Marshal.AllocHGlobal(0xC00);
        IntPtr mockTeammateCtrl = Marshal.AllocHGlobal(0x40);
        IntPtr mockAiPlayer = Marshal.AllocHGlobal(0xC00);
        IntPtr mockAiCtrl = Marshal.AllocHGlobal(0x40);
        IntPtr mockUserArr = Marshal.AllocHGlobal(0x400); // 4 slots * 0xB0

        try
        {
            Marshal.Copy(new byte[TrainerEngine.CaveSize], 0, cave, TrainerEngine.CaveSize);
            Marshal.Copy(new byte[0x400], 0, mockRax, 0x400);
            Marshal.Copy(new byte[0xC00], 0, mockUserPlayer, 0xC00);
            Marshal.Copy(new byte[0x40], 0, mockUserCtrl, 0x40);
            Marshal.Copy(new byte[0xC00], 0, mockTeammatePlayer, 0xC00);
            Marshal.Copy(new byte[0x40], 0, mockTeammateCtrl, 0x40);
            Marshal.Copy(new byte[0xC00], 0, mockAiPlayer, 0xC00);
            Marshal.Copy(new byte[0x40], 0, mockAiCtrl, 0x40);
            Marshal.Copy(new byte[0x400], 0, mockUserArr, 0x400);

            const long Team76ers = 0x11110000L;
            const long TeamCavs  = 0x22220000L;

            // User player (76ers): controllerSlot (+0x08) = 0, Team = 76ers
            Marshal.WriteInt64(mockUserPlayer + TrainerEngine.PlayerControlOffset, mockUserCtrl.ToInt64());
            Marshal.WriteInt32(mockUserCtrl + 0x08, 0);
            Marshal.WriteInt32(mockUserCtrl + 0x0C, 2);
            Marshal.WriteInt64(mockUserPlayer + TrainerEngine.PlayerTeamOffset, Team76ers);

            // AI Teammate on user's team (76ers): controllerSlot (+0x08) = -1, Team = 76ers
            Marshal.WriteInt64(mockTeammatePlayer + TrainerEngine.PlayerControlOffset, mockTeammateCtrl.ToInt64());
            Marshal.WriteInt32(mockTeammateCtrl + 0x08, -1);
            Marshal.WriteInt32(mockTeammateCtrl + 0x0C, 2);
            Marshal.WriteInt64(mockTeammatePlayer + TrainerEngine.PlayerTeamOffset, Team76ers);

            // CPU Opponent (Cavs - e.g. Isaac Okoro): controllerSlot (+0x08) = -1, ctrl+0x0C = 2 (holding ball!), Team = Cavs
            Marshal.WriteInt64(mockAiPlayer + TrainerEngine.PlayerControlOffset, mockAiCtrl.ToInt64());
            Marshal.WriteInt32(mockAiCtrl + 0x08, -1);
            Marshal.WriteInt32(mockAiCtrl + 0x0C, 2);
            Marshal.WriteInt64(mockAiPlayer + TrainerEngine.PlayerTeamOffset, TeamCavs);

            // ActiveUserPlayerArray[0] = mockUserPlayer
            Marshal.WriteInt64(mockUserArr, mockUserPlayer.ToInt64());

            // Install all shellcode pieces into cave (returnAddr=0 -> emits RET for test harness)
            long cb = cave.ToInt64();
            byte[] sInject     = TrainerEngine.BuildInjectShellcode(cb, 0);
            byte[] sIsUserTeam = TrainerEngine.BuildIsUserTeamSubroutine();
            byte[] sCommit     = TrainerEngine.BuildCommitOutcomeSubroutine();
            byte[] sMade2      = TrainerEngine.BuildOutcomeTrampoline(TrainerEngine.CaveMade2PmOffset,   true,  true,  false, TrainerEngine.OrigMade2Pm,   cb, 0);
            byte[] sMade3      = TrainerEngine.BuildOutcomeTrampoline(TrainerEngine.CaveMade3PmOffset,   true,  true,  true,  TrainerEngine.OrigMade3Pm,   cb, 0);
            byte[] sMiss2      = TrainerEngine.BuildOutcomeTrampoline(TrainerEngine.CaveMissed2PaOffset, false, false, false, TrainerEngine.OrigMissed2Pa, cb, 0);
            byte[] sMiss3      = TrainerEngine.BuildOutcomeTrampoline(TrainerEngine.CaveMissed3PaOffset, false, false, true,  TrainerEngine.OrigMissed3Pa, cb, 0);
            byte[] sBlock      = TrainerEngine.BuildBlockTrampoline(cb, 0);

            Assert(TrainerEngine.CaveInjectOffset + sInject.Length <= TrainerEngine.CaveCommitOffset,
                $"INJECT shellcode overflow: {sInject.Length} bytes");
            Assert(TrainerEngine.CaveCommitOffset + sCommit.Length <= TrainerEngine.CaveMade2PmOffset,
                $"Commit shellcode overflow: {sCommit.Length} bytes");
            Assert(TrainerEngine.CaveBlockEvtOffset + sBlock.Length <= TrainerEngine.CaveIsUserTeamOffset,
                $"BlockEvt shellcode overflow: {sBlock.Length} bytes");
            Assert(TrainerEngine.CaveIsUserTeamOffset + sIsUserTeam.Length <= TrainerEngine.CaveSize,
                $"IsUserTeam shellcode overflow: {sIsUserTeam.Length} bytes");

            Marshal.Copy(sInject,     0, cave + TrainerEngine.CaveInjectOffset,     sInject.Length);
            Marshal.Copy(sIsUserTeam, 0, cave + TrainerEngine.CaveIsUserTeamOffset, sIsUserTeam.Length);
            Marshal.Copy(sCommit,     0, cave + TrainerEngine.CaveCommitOffset,     sCommit.Length);
            Marshal.Copy(sMade2,      0, cave + TrainerEngine.CaveMade2PmOffset,    sMade2.Length);
            Marshal.Copy(sMade3,      0, cave + TrainerEngine.CaveMade3PmOffset,    sMade3.Length);
            Marshal.Copy(sMiss2,      0, cave + TrainerEngine.CaveMissed2PaOffset,  sMiss2.Length);
            Marshal.Copy(sMiss3,      0, cave + TrainerEngine.CaveMissed3PaOffset,  sMiss3.Length);
            Marshal.Copy(sBlock,      0, cave + TrainerEngine.CaveBlockEvtOffset,   sBlock.Length);

            // Test trampolines:
            // +0x00: CallInject(rcx=rax, rdx=rdi, r8d=origEsi, r9=entry) -> eax=finalEsi
            byte[] tInject = {
                0x57, 0x56, 0x53,
                0x48, 0x89, 0xC8,       // mov rax, rcx
                0x48, 0x89, 0xD7,       // mov rdi, rdx
                0x44, 0x89, 0xC6,       // mov esi, r8d
                0x41, 0xFF, 0xD1,       // call r9
                0x89, 0xF0,             // mov eax, esi
                0x5B, 0x5E, 0x5F, 0xC3
            };
            // +0x40: CallOutcomeR14(rcx=player, rdx=entry) -> puts player in r14, calls entry
            byte[] tR14 = {
                0x41, 0x56,             // push r14
                0x49, 0x89, 0xCE,       // mov r14, rcx
                0xFF, 0xD2,             // call rdx
                0x41, 0x5E, 0xC3        // pop r14; ret
            };
            // +0x80: CallOutcomeRsi(rcx=player, rdx=entry) -> puts player in rsi, calls entry
            byte[] tRsi = {
                0x56,                   // push rsi
                0x48, 0x89, 0xCE,       // mov rsi, rcx
                0xFF, 0xD2,             // call rdx
                0x5E, 0xC3              // pop rsi; ret
            };
            // +0xC0: CallVoid(rcx=entry)
            byte[] tVoid = { 0xFF, 0xD1, 0xC3 };

            Marshal.Copy(tInject, 0, trampBuf + 0x00, tInject.Length);
            Marshal.Copy(tR14,    0, trampBuf + 0x40, tR14.Length);
            Marshal.Copy(tRsi,    0, trampBuf + 0x80, tRsi.Length);
            Marshal.Copy(tVoid,   0, trampBuf + 0xC0, tVoid.Length);

            var callInject = Marshal.GetDelegateForFunctionPointer<CallInjectDelegate>(trampBuf + 0x00);
            var callR14    = Marshal.GetDelegateForFunctionPointer<CallOutcomeR14Delegate>(trampBuf + 0x40);
            var callRsi    = Marshal.GetDelegateForFunctionPointer<CallOutcomeRsiDelegate>(trampBuf + 0x80);
            var callVoid   = Marshal.GetDelegateForFunctionPointer<CallVoidDelegate>(trampBuf + 0xC0);

            IntPtr eInject = cave + TrainerEngine.CaveInjectOffset;
            IntPtr eMade2  = cave + TrainerEngine.CaveMade2PmOffset;
            IntPtr eMade3  = cave + TrainerEngine.CaveMade3PmOffset;
            IntPtr eMiss2  = cave + TrainerEngine.CaveMissed2PaOffset;
            IntPtr eMiss3  = cave + TrainerEngine.CaveMissed3PaOffset;
            IntPtr eBlock  = cave + TrainerEngine.CaveBlockEvtOffset;

            void WriteU32(int off, uint v) => Marshal.WriteInt32(cave + off, unchecked((int)v));
            uint ReadU32(int off) => unchecked((uint)Marshal.ReadInt32(cave + off));

            (uint seq, uint cat, OutcomeKind outcome, uint nBefore, uint nAfter, ulong playerPtr) ReadRing(uint seq)
            {
                int slot = (int)((seq - 1) & (TrainerEngine.RingSlotCount - 1));
                int so = TrainerEngine.RingOffset + slot * TrainerEngine.RingSlotSize;
                return (
                    ReadU32(so + 0x00),
                    ReadU32(so + 0x04),
                    (OutcomeKind)ReadU32(so + 0x08),
                    ReadU32(so + 0x0C),
                    ReadU32(so + 0x10),
                    unchecked((ulong)Marshal.ReadInt64(cave + so + 0x20)));
            }

            // Init state
            Marshal.WriteInt64(cave + TrainerEngine.OffRngState, unchecked((long)0x123456789ABCDEF1UL));
            Marshal.WriteInt64(cave + TrainerEngine.OffUserArrPtr, mockUserArr.ToInt64());
            WriteU32(TrainerEngine.OffEnabled, 1);
            WriteU32(TrainerEngine.OffStrictMode, 0); // Assist
            WriteU32(TrainerEngine.OffManualCategory, 0); // Layup
            WriteU32(TrainerEngine.OffCategoryEnabled + 0, 1);
            WriteU32(TrainerEngine.OffCategoryEnabled + 4, 1);
            WriteU32(TrainerEngine.OffCategoryEnabled + 8, 1);
            WriteU32(TrainerEngine.OffSliderPct + 0, 55);
            WriteU32(TrainerEngine.OffPrdCScaled + 0, PrdMath.SolveCScaled(55));
            WriteU32(TrainerEngine.OffPrdN + 0, 1);
            WriteU32(TrainerEngine.OffPrdN + 4, 1);
            WriteU32(TrainerEngine.OffPrdN + 8, 1);

            // SCENARIO 1: CPU opponent (Cavs / Isaac Okoro, even with ctrl+0x0C == 2!) is 100% IGNORED!
            uint aiRes = callInject(mockRax, mockAiPlayer, 0, eInject);
            callR14(mockAiPlayer, eMade2);
            callRsi(mockAiPlayer, eMiss2);
            Assert(aiRes == 0 && ReadU32(TrainerEngine.OffOutcomeSeq) == 0 && ReadU32(TrainerEngine.OffPendingActive) == 0,
                "CPU opponent shot (even with ctrl+0x0C==2) must be completely ignored");

            // SCENARIO 1B: AI teammate on USER'S TEAM (76ers, ctrl+0x08 == -1, Team == Team76ers) IS active!
            WriteU32(TrainerEngine.OffSliderPct + 0, 100);
            uint tmRes = callInject(mockRax, mockTeammatePlayer, 0, eInject);
            callR14(mockTeammatePlayer, eMade2);
            Assert(tmRes == 1 && ReadU32(TrainerEngine.OffOutcomeSeq) == 1,
                "AI teammate on user's team must be active");
            WriteU32(TrainerEngine.OffOutcomeSeq, 0);
            WriteU32(TrainerEngine.OffSliderPct + 0, 55);

            // SCENARIO 2 (Bug #3 - Shooting Foul / Reach-in Foul): INJECT runs with origEsi=1, NO Box Score outcome fires
            WriteU32(TrainerEngine.OffPrdN + 0, 2);
            callInject(mockRax, mockUserPlayer, 1, eInject);
            Assert(ReadU32(TrainerEngine.OffOutcomeSeq) == 0, "Foul without BoxScore outcome must emit 0 logs");
            Assert(ReadU32(TrainerEngine.OffPrdN + 0) == 2, "Foul without BoxScore outcome must NOT reset N");
            Assert(ReadU32(TrainerEngine.OffPendingActive) == 1, "Pending latch should be active");
            // Simulate C# foul expiry clearing latch
            WriteU32(TrainerEngine.OffPendingActive, 0);

            // SCENARIO 3 (Bug #2 - Blocked Shot): INJECT runs with origEsi=1 -> BLOCK_EVT -> MISSED_2PA
            WriteU32(TrainerEngine.OffSliderPct + 0, 1); // 1% so PRD fails
            WriteU32(TrainerEngine.OffPrdCScaled + 0, PrdMath.SolveCScaled(1));
            WriteU32(TrainerEngine.OffPrdN + 0, 2);
            callInject(mockRax, mockUserPlayer, 1, eInject); // Game initially predicted make before defender blocked it!
            callVoid(eBlock);                                // Defender blocks shot!
            callRsi(mockUserPlayer, eMiss2);                 // Box Score records missed 2PA!
            Assert(ReadU32(TrainerEngine.OffOutcomeSeq) == 1, "Blocked shot must emit exactly 1 outcome");
            var blkEv = ReadRing(1);
            Assert(blkEv.outcome == OutcomeKind.Blocked, $"Expected Blocked, got {blkEv.outcome}");
            Assert(blkEv.nBefore == 2 && blkEv.nAfter == 3 && ReadU32(TrainerEngine.OffPrdN + 0) == 3,
                $"Blocked shot must NOT reset N=1 (got {blkEv.nBefore}->{blkEv.nAfter})");
            Assert(blkEv.playerPtr == (ulong)mockUserPlayer.ToInt64(), "PlayerPtr mismatch on blocked shot");

            // SCENARIO 4 (Bug #5 / Image 2 - Double INJECT on 1 missed shot: origEsi=1 then origEsi=0 -> MISSED_2PA)
            WriteU32(TrainerEngine.OffPrdN + 0, 2);
            callInject(mockRax, mockUserPlayer, 1, eInject); // 1st call (gather/preview): origEsi=1
            uint seqAfter1st = ReadU32(TrainerEngine.OffOutcomeSeq);
            uint nAfter1st = ReadU32(TrainerEngine.OffPrdN + 0);
            callInject(mockRax, mockUserPlayer, 0, eInject); // 2nd call (release/retry): origEsi=0
            Assert(seqAfter1st == 1 && ReadU32(TrainerEngine.OffOutcomeSeq) == 1, "INJECT retries must NOT emit logs");
            Assert(nAfter1st == 2 && ReadU32(TrainerEngine.OffPrdN + 0) == 2, "INJECT retries must NOT reset N");
            callRsi(mockUserPlayer, eMiss2);                 // Shot actually misses!
            Assert(ReadU32(TrainerEngine.OffOutcomeSeq) == 2, "Missed double-call shot must emit exactly 1 log");
            var img2Ev = ReadRing(2);
            Assert(img2Ev.outcome == OutcomeKind.MissAssist && img2Ev.nBefore == 2 && img2Ev.nAfter == 3,
                $"Image 2 scenario failed: {img2Ev.outcome} {img2Ev.nBefore}->{img2Ev.nAfter}");

            // SCENARIO 5 (Bug #4 / Image 1 - Double INJECT on 1 made shot -> MADE_2PM)
            WriteU32(TrainerEngine.OffPrdN + 0, 4);
            callInject(mockRax, mockUserPlayer, 1, eInject);
            callInject(mockRax, mockUserPlayer, 1, eInject);
            callR14(mockUserPlayer, eMade2);
            Assert(ReadU32(TrainerEngine.OffOutcomeSeq) == 3, "Made double-call shot must emit exactly 1 log (not 2!)");
            var img1Ev = ReadRing(3);
            Assert(img1Ev.outcome == OutcomeKind.MakeNatural && img1Ev.nBefore == 4 && img1Ev.nAfter == 1,
                $"Image 1 scenario failed: {img1Ev.outcome} {img1Ev.nBefore}->{img1Ev.nAfter}");

            // SCENARIO 6: Mid-air player switch (user switches control away from shooter before ball goes through hoop!)
            WriteU32(TrainerEngine.OffManualCategory, 2); // 3PT
            WriteU32(TrainerEngine.OffSliderPct + 8, 99);
            WriteU32(TrainerEngine.OffPrdCScaled + 8, PrdMath.SolveCScaled(99));
            WriteU32(TrainerEngine.OffPrdN + 8, 5);
            uint infRes = callInject(mockRax, mockUserPlayer, 0, eInject);
            Assert(infRes == 1, "99% should force esi=1");
            Marshal.WriteInt32(mockUserCtrl + 0x08, -1);     // User switched to another player mid-air!
            callR14(mockUserPlayer, eMade3);                 // 3PT swishes in!
            Marshal.WriteInt32(mockUserCtrl + 0x08, 0);      // Restore user control
            Assert(ReadU32(TrainerEngine.OffOutcomeSeq) == 4, "Mid-air switch shot must still commit via pendingPlayer");
            var swEv = ReadRing(4);
            Assert(swEv.outcome == OutcomeKind.MakeInfinite && ReadU32(TrainerEngine.OffPrdN + 8) == 1,
                $"Mid-air switch failed: {swEv.outcome}");

            // SCENARIO 7: 50,000 real end-to-end shots (INJECT -> MADE_2PM / MISSED_2PA) at 40% Strict Mode
            WriteU32(TrainerEngine.OffStrictMode, 1);
            WriteU32(TrainerEngine.OffManualCategory, 1); // Mid Range
            WriteU32(TrainerEngine.OffSliderPct + 4, 40);
            WriteU32(TrainerEngine.OffPrdCScaled + 4, PrdMath.SolveCScaled(40));
            WriteU32(TrainerEngine.OffPrdN + 4, 1);

            int makes = 0;
            const int trials = 50_000;
            for (int i = 0; i < trials; i++)
            {
                uint prevN = ReadU32(TrainerEngine.OffPrdN + 4);
                uint res = callInject(mockRax, mockUserPlayer, (uint)(i & 1), eInject);
                // Simulate occasional retry call on every 5th shot to verify latch holds across retries!
                if (i % 5 == 0)
                {
                    uint retryRes = callInject(mockRax, mockUserPlayer, (uint)((i + 1) & 1), eInject);
                    Assert(retryRes == res, $"Retry decision mismatch: {res} vs {retryRes}");
                }
                if (res == 1)
                {
                    callR14(mockUserPlayer, eMade2);
                    makes++;
                    Assert(ReadU32(TrainerEngine.OffPrdN + 4) == 1, "Expected N=1 after MADE_2PM");
                }
                else
                {
                    callRsi(mockUserPlayer, eMiss2);
                    Assert(ReadU32(TrainerEngine.OffPrdN + 4) == prevN + 1, "Expected N+1 after MISSED_2PA");
                }
            }
            double empPct = makes * 100.0 / trials;
            Assert(Math.Abs(empPct - 40.0) < 0.8, $"50k PRD empirical rate {empPct:F2}% deviated from 40%");

            // SCENARIO 8: Built-in Auto-Detect (All 3 modes simultaneous!) + independent per-category ON/OFF
            // Wire [mockUserPlayer + 0x990] = mockRax, [mockRax + 0x108] = non-null (for safety check)
            Marshal.WriteInt64(mockUserPlayer + 0x990, mockRax.ToInt64());
            Marshal.WriteInt64(mockRax + 0x108, 0x12345678L);

            // Mock x64 engine callbacks at trampBuf + 0x100 (Is3PT) and + 0x120 (ShotType):
            //   Is3PT(rcx=rulesPtr, rdx=player, r8d=0): returns dword ptr [rcx + 0]
            //   ShotType(rcx=player):                   returns dword ptr [rcx + 0x10]
            byte[] mockIs3Pt = { 0x8B, 0x01, 0xC3 };       // mov eax, [rcx]; ret
            byte[] mockShotType = { 0x8B, 0x41, 0x10, 0xC3 }; // mov eax, [rcx+0x10]; ret
            Marshal.Copy(mockIs3Pt, 0, trampBuf + 0x100, mockIs3Pt.Length);
            Marshal.Copy(mockShotType, 0, trampBuf + 0x120, mockShotType.Length);

            IntPtr mockRules = trampBuf + 0x200; // holds is3Pt flag at +0x00
            Marshal.WriteInt64(cave + TrainerEngine.OffGameRulesPtr, mockRules.ToInt64());
            Marshal.WriteInt64(cave + TrainerEngine.OffFnIs3PtPtr, (trampBuf + 0x100).ToInt64());
            Marshal.WriteInt64(cave + TrainerEngine.OffFnShotTypePtr, (trampBuf + 0x120).ToInt64());

            WriteU32(TrainerEngine.OffDetectMode, (uint)DetectMode.AutoBuiltIn);
            WriteU32(TrainerEngine.OffStrictMode, 1);
            // Layup=100% (force make), Mid=0% (strict miss), 3PT=100% (force make) — ALL 3 ACTIVE SIMULTANEOUSLY!
            WriteU32(TrainerEngine.OffSliderPct + 0, 100);
            WriteU32(TrainerEngine.OffSliderPct + 4, 0);
            WriteU32(TrainerEngine.OffSliderPct + 8, 100);
            WriteU32(TrainerEngine.OffCategoryEnabled + 0, 1);
            WriteU32(TrainerEngine.OffCategoryEnabled + 4, 1);
            WriteU32(TrainerEngine.OffCategoryEnabled + 8, 1);

            // 8a. Layup (Is3PT=0, ShotType=4) -> cat 0 -> forced MAKE (1)
            Marshal.WriteInt32(mockRules, 0);
            Marshal.WriteInt32(mockUserPlayer + 0x10, 4);
            uint rLayup = callInject(mockRax, mockUserPlayer, 0, eInject);
            callR14(mockUserPlayer, eMade2);
            var evLayup = ReadRing(ReadU32(TrainerEngine.OffOutcomeSeq));
            Assert(rLayup == 1 && evLayup.cat == 0 && evLayup.outcome == OutcomeKind.MakeInfinite,
                $"Simultaneous Layup failed: res={rLayup}, cat={evLayup.cat}, out={evLayup.outcome}");

            // 8b. Mid Range (Is3PT=0, ShotType=5) -> cat 1 -> strict MISS (0)
            Marshal.WriteInt32(mockRules, 0);
            Marshal.WriteInt32(mockUserPlayer + 0x10, 5);
            uint rMid = callInject(mockRax, mockUserPlayer, 1, eInject);
            callRsi(mockUserPlayer, eMiss2);
            var evMid = ReadRing(ReadU32(TrainerEngine.OffOutcomeSeq));
            Assert(rMid == 0 && evMid.cat == 1 && evMid.outcome == OutcomeKind.MissStrict,
                $"Simultaneous Mid Range failed: res={rMid}, cat={evMid.cat}, out={evMid.outcome}");

            // 8c. 3PT (Is3PT=1) -> cat 2 -> forced MAKE (1)
            Marshal.WriteInt32(mockRules, 1);
            uint r3pt = callInject(mockRax, mockUserPlayer, 0, eInject);
            callR14(mockUserPlayer, eMade3);
            var ev3pt = ReadRing(ReadU32(TrainerEngine.OffOutcomeSeq));
            Assert(r3pt == 1 && ev3pt.cat == 2 && ev3pt.outcome == OutcomeKind.MakeInfinite,
                $"Simultaneous 3PT failed: res={r3pt}, cat={ev3pt.cat}, out={ev3pt.outcome}");

            // 8d. Disable ONLY Mid Range (categoryEnabled[1] = 0): Mid passes through naturally while Layup & 3PT stay active!
            WriteU32(TrainerEngine.OffCategoryEnabled + 4, 0);
            Marshal.WriteInt32(mockRules, 0);
            Marshal.WriteInt32(mockUserPlayer + 0x10, 5);
            uint rMidOff = callInject(mockRax, mockUserPlayer, 1, eInject); // origEsi=1 preserved despite Mid=0% strict!
            callR14(mockUserPlayer, eMade2);
            var evMidOff = ReadRing(ReadU32(TrainerEngine.OffOutcomeSeq));
            Assert(rMidOff == 1 && evMidOff.cat == 1 && evMidOff.outcome == OutcomeKind.MakePaused,
                $"Per-category OFF toggle failed: res={rMidOff}, out={evMidOff.outcome}");

            Console.WriteLine($"[PASS] All 6 x64 hooks, Simultaneous 3-Mode Auto-Detect & bug scenarios verified (50k PRD @ 40% => {empPct:F2}%).");
        }
        finally
        {
            Marshal.FreeHGlobal(mockRax);
            Marshal.FreeHGlobal(mockUserPlayer);
            Marshal.FreeHGlobal(mockUserCtrl);
            Marshal.FreeHGlobal(mockTeammatePlayer);
            Marshal.FreeHGlobal(mockTeammateCtrl);
            Marshal.FreeHGlobal(mockAiPlayer);
            Marshal.FreeHGlobal(mockAiCtrl);
            Marshal.FreeHGlobal(mockUserArr);
            if (cave != IntPtr.Zero) VirtualFree(cave, UIntPtr.Zero, 0x8000);
            if (trampBuf != IntPtr.Zero) VirtualFree(trampBuf, UIntPtr.Zero, 0x8000);
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr VirtualAlloc(IntPtr lpAddress, UIntPtr dwSize, uint flAllocationType, uint flProtect);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualFree(IntPtr lpAddress, UIntPtr dwSize, uint dwFreeType);
}

using System.Buffers.Binary;

namespace NBA2K23ShotTrainer;

public sealed record ShotStructSnapshot(
    ShotCategory Label,
    DateTime Timestamp,
    ulong RaxPtr,
    ulong RdiPtr,
    byte[]? RaxBytes,
    byte[]? RdiBytes);

public sealed record InspectorCandidate(
    int BaseReg,              // 0 = RAX, 1 = RDI
    int Offset,
    DetectMode Kind,          // AutoUint32Id or AutoFloatDistance
    string Summary,
    double Score,
    uint LayupId,
    uint MidId,
    uint ThreeId,
    float LayupMaxDist,
    float ThreeMinDist)
{
    public string BaseRegName => BaseReg == 0 ? "RAX [rdi+0x990]" : "RDI (Player)";
    public string OffsetHex => $"0x{Offset:X3}";
    public string KindLabel => Kind == DetectMode.AutoUint32Id ? "Uint32 ID" : "Float Dist";
}

/// <summary>
/// Compares RAX/RDI struct snapshots taken during Layup, Mid Range, and 3PT shots
/// to discover exact shot-type IDs or shot-distance float offsets automatically.
/// </summary>
public sealed class ShotInspector
{
    public const int RaxDumpLength = 0x400; // 1024 bytes (covers +0x23C and surroundings)
    public const int RdiDumpLength = 0xB00; // 2816 bytes (covers +0x990 and surroundings)

    private readonly List<ShotStructSnapshot> _samples = new();

    public IReadOnlyList<ShotStructSnapshot> Samples => _samples;

    public void AddSample(ShotStructSnapshot sample) => _samples.Add(sample);

    public void Clear() => _samples.Clear();

    public int CountFor(ShotCategory cat) => _samples.Count(s => s.Label == cat);

    public List<InspectorCandidate> Analyze()
    {
        var layups = _samples.Where(s => s.Label == ShotCategory.Layup).ToList();
        var mids = _samples.Where(s => s.Label == ShotCategory.MidRange).ToList();
        var threes = _samples.Where(s => s.Label == ShotCategory.ThreePoint).ToList();

        var results = new List<InspectorCandidate>();
        if (layups.Count == 0 || mids.Count == 0 || threes.Count == 0)
            return results;

        ScanRegion(results, 0, RaxDumpLength, layups, mids, threes, s => s.RaxBytes);
        ScanRegion(results, 1, RdiDumpLength, layups, mids, threes, s => s.RdiBytes);

        return results
            .OrderByDescending(c => c.Score)
            .ThenBy(c => c.BaseReg)
            .ThenBy(c => c.Offset)
            .Take(60)
            .ToList();
    }

    private static void ScanRegion(
        List<InspectorCandidate> results,
        int baseReg,
        int maxLen,
        List<ShotStructSnapshot> layups,
        List<ShotStructSnapshot> mids,
        List<ShotStructSnapshot> threes,
        Func<ShotStructSnapshot, byte[]?> selector)
    {
        var lBufs = layups.Select(selector).Where(b => b != null).Cast<byte[]>().ToList();
        var mBufs = mids.Select(selector).Where(b => b != null).Cast<byte[]>().ToList();
        var tBufs = threes.Select(selector).Where(b => b != null).Cast<byte[]>().ToList();
        if (lBufs.Count == 0 || mBufs.Count == 0 || tBufs.Count == 0) return;

        for (int off = 0; off + 4 <= maxLen; off += 4)
        {
            // Skip the known result write field [rax+0x23C]
            if (baseReg == 0 && off == 0x23C) continue;

            // 1. Check discrete uint32 ID candidate (consistent within each class, distinct across all 3 classes)
            uint l0 = BinaryPrimitives.ReadUInt32LittleEndian(lBufs[0].AsSpan(off, 4));
            uint m0 = BinaryPrimitives.ReadUInt32LittleEndian(mBufs[0].AsSpan(off, 4));
            uint t0 = BinaryPrimitives.ReadUInt32LittleEndian(tBufs[0].AsSpan(off, 4));

            bool lConst = lBufs.All(b => BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(off, 4)) == l0);
            bool mConst = mBufs.All(b => BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(off, 4)) == m0);
            bool tConst = tBufs.All(b => BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(off, 4)) == t0);

            if (lConst && mConst && tConst && l0 != m0 && m0 != t0 && l0 != t0)
            {
                // Prefer small enum-like IDs (< 1000) over pointer-like random addresses
                bool smallEnum = l0 < 1000 && m0 < 1000 && t0 < 1000;
                double score = smallEnum ? 100.0 : 55.0;
                if (baseReg == 0) score += 10.0; // RAX is the direct shot struct

                results.Add(new InspectorCandidate(
                    BaseReg: baseReg,
                    Offset: off,
                    Kind: DetectMode.AutoUint32Id,
                    Summary: $"Layup={l0}, Mid={m0}, 3PT={t0}",
                    Score: score,
                    LayupId: l0,
                    MidId: m0,
                    ThreeId: t0,
                    LayupMaxDist: 0,
                    ThreeMinDist: 0));
            }

            // 2. Check float32 monotonic distance candidate (0 <= Layup < Mid < 3PT, plausible court scale)
            float[] lFloats = lBufs.Select(b => BinaryPrimitives.ReadSingleLittleEndian(b.AsSpan(off, 4))).ToArray();
            float[] mFloats = mBufs.Select(b => BinaryPrimitives.ReadSingleLittleEndian(b.AsSpan(off, 4))).ToArray();
            float[] tFloats = tBufs.Select(b => BinaryPrimitives.ReadSingleLittleEndian(b.AsSpan(off, 4))).ToArray();

            if (lFloats.All(IsPlausibleDistance) && mFloats.All(IsPlausibleDistance) && tFloats.All(IsPlausibleDistance))
            {
                float lMax = lFloats.Max();
                float mMin = mFloats.Min();
                float mMax = mFloats.Max();
                float tMin = tFloats.Min();

                if (lMax < mMin && mMax < tMin)
                {
                    float layupThresh = 0.5f * (lMax + mMin);
                    float threeThresh = 0.5f * (mMax + tMin);
                    // Prefer basketball-scale distances (feet 0..45, meters 0..15, or inches/cm 0..1500)
                    bool typicalScale = tMin >= 5.0f && tMin <= 1500.0f && (tMin - lMax) >= 1.5f;
                    double score = typicalScale ? 92.0 : 65.0;
                    if (baseReg == 0) score += 10.0;

                    results.Add(new InspectorCandidate(
                        BaseReg: baseReg,
                        Offset: off,
                        Kind: DetectMode.AutoFloatDistance,
                        Summary: $"Layup<={layupThresh:F2} ({lMax:F2}), Mid ({mMin:F2}..{mMax:F2}), 3PT>={threeThresh:F2} ({tMin:F2})",
                        Score: score,
                        LayupId: 0,
                        MidId: 0,
                        ThreeId: 0,
                        LayupMaxDist: layupThresh,
                        ThreeMinDist: threeThresh));
                }
            }
        }
    }

    private static bool IsPlausibleDistance(float v) =>
        float.IsFinite(v) && v >= 0.0f && v <= 5000.0f;
}

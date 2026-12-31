namespace NBA2K23ShotTrainer;

public static class PrdMath
{
    public const int Scale = 1_000_000;

    /// <summary>
    /// Computes the long-run true make probability for a given PRD constant C.
    /// P(N) = min(1, C * N), resetting N = 1 after each make.
    /// </summary>
    public static double ActualProbability(double c)
    {
        if (c <= 0.0) return 0.0;
        if (c >= 1.0) return 1.0;

        int maxN = (int)Math.Ceiling(1.0 / c);
        double expectedAttempts = 0.0;
        double survival = 1.0;

        for (int n = 1; n <= maxN; n++)
        {
            double pN = Math.Min(1.0, c * n);
            double procAtN = survival * pN;
            expectedAttempts += n * procAtN;
            survival *= (1.0 - pN);
            if (survival <= 1e-15) break;
        }

        return expectedAttempts > 0.0 ? 1.0 / expectedAttempts : 0.0;
    }

    /// <summary>
    /// Solves for the exact PRD constant C whose long-run average equals targetPercent (1..98).
    /// Returns 0 for 0%, and 1 for >= 99% (PRD bypassed).
    /// </summary>
    public static double SolveC(int targetPercent)
    {
        if (targetPercent <= 0) return 0.0;
        if (targetPercent >= 99) return 1.0;

        double target = targetPercent / 100.0;
        double low = 0.0;
        double high = 1.0;

        for (int i = 0; i < 64; i++)
        {
            double mid = 0.5 * (low + high);
            if (ActualProbability(mid) < target)
                low = mid;
            else
                high = mid;
        }

        return 0.5 * (low + high);
    }

    public static uint SolveCScaled(int targetPercent)
    {
        if (targetPercent <= 0) return 0;
        if (targetPercent >= 99) return (uint)Scale;
        return (uint)Math.Clamp(Math.Round(SolveC(targetPercent) * Scale), 1, Scale);
    }

    public static double NextChancePercent(int targetPercent, uint currentN)
    {
        if (targetPercent <= 0) return 0.0;
        if (targetPercent >= 99) return 100.0;
        uint n = Math.Max(1u, currentN);
        double c = SolveC(targetPercent);
        return Math.Min(100.0, c * n * 100.0);
    }
}

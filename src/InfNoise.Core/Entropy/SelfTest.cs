using System.Diagnostics;
using System.Numerics;
using System.Text;

namespace InfNoise.Core.Entropy;

public sealed record SelfTestResult(bool Passed, string Report);

public static class SelfTest
{
    public static SelfTestResult Run(NoiseSession s, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var report = new StringBuilder();
        bool passed = true;
        void Line(string text) => report.AppendLine(text);
        void Judge(bool ok, string text) { passed &= ok; Line($"[{(ok ? "PASS" : "FAIL")}] {text}"); }

        Line("Infinite Noise Numbers self-test");
        Line($"Source: {s.Name}");
        Line($"OS: {Environment.OSVersion.VersionString}");
        if (s.IsDemo) Line("DEMO MODE: this says nothing about real hardware.");
        Line("");

        if (!s.IsDemo)
        {
            progress?.Report("Timing USB transfers…");
            Line("USB block time by latency timer setting (target: under 5 ms):");
            foreach (byte latency in new byte[] { 16, 4, 2, 1 })
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    double[] t = s.TimeBlocks(latency, 100);
                    Array.Sort(t);
                    Line($"  {latency,2} ms timer: median {t[50]:F2} ms, 95% {t[95]:F2} ms, over 5 ms: {t.Count(x => x > 5)}%");
                }
                catch (Device.NoiseException e) when (latency == 1)
                {
                    Line($"  1 ms timer: not accepted ({e.Message}); staying at 2 ms");
                }
            }
            Line($"Time limit in use: {s.LimitMs:F0} ms{(s.TimingRelaxed ? " (relaxed: this PC can't reliably meet 5 ms)" : "")}");
            Line("");
        }

        progress?.Report("Measuring entropy…");
        const int blocks = 2000;
        long rejectedBefore = s.RejectedBlocks;
        var raw = new byte[64];
        var watch = Stopwatch.StartNew();
        for (int i = 0; i < blocks; i++) s.NextRaw(raw, ct);
        double seconds = watch.Elapsed.TotalSeconds;
        long rejected = s.RejectedBlocks - rejectedBefore;
        var h = s.Health;
        Judge(h.OkToUseData, $"Entropy per raw bit: {h.EntropyPerBit:F4} (expected {h.ExpectedEntropyPerBit:F4}, within 3%)");
        Line($"       Estimated gain K: {h.EstimatedK:F3} (design {HealthCheck.DesignK})");
        Judge(h.OnesFraction is > 0.4 and < 0.6, $"Raw ones: {h.OnesFraction:P2}");
        Line($"       Misfires: even {h.EvenMisfireRate:P3}, odd {h.OddMisfireRate:P3}");
        Judge(rejected < blocks / 4, $"Rejected blocks: {rejected} of {blocks + rejected}");
        if (!s.IsDemo) Line($"       Raw speed: {blocks * 512 / seconds:N0} bits/s; entropy: {s.EntropyBitsPerSecond:N0} bits/s");

        progress?.Report("Checking whitened output…");
        var data = new byte[65536];
        s.True.Fill(data, ct);
        double z = ChiSquareZ(data);
        Judge(Math.Abs(z) < 5, $"Byte frequencies: z = {z:F2} (should be within ±5)");
        long ones = data.Sum(b => (long)BitOperations.PopCount(b));
        double n = data.Length * 8.0, bitZ = (ones - n / 2) / Math.Sqrt(n / 4);
        Judge(Math.Abs(bitZ) < 5, $"Bit balance: {ones / n:P3} ones, z = {bitZ:F2}");
        Line("");
        Line(passed ? "RESULT: PASS" : "RESULT: FAIL");
        return new SelfTestResult(passed, report.ToString());
    }

    /// <summary>Chi-square statistic of byte counts, as an approximate z-score.</summary>
    public static double ChiSquareZ(ReadOnlySpan<byte> data)
    {
        var counts = new long[256];
        foreach (byte b in data) counts[b]++;
        double expected = data.Length / 256.0;
        return (counts.Sum(c => (c - expected) * (c - expected) / expected) - 255) / Math.Sqrt(510);
    }
}

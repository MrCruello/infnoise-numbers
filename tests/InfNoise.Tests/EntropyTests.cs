using System.Security.Cryptography;
using InfNoise.Core.Device;
using InfNoise.Core.Entropy;

namespace InfNoise.Tests;

public class EntropyTests
{
    private static string[] Reference(char kind) =>
        [.. File.ReadLines(Path.Combine(AppContext.BaseDirectory, "upstream.txt")).Where(l => l[0] == kind).Select(l => l[2..])];

    [Fact]
    public void Keccak_matches_upstream_c()
    {
        var k = new Keccak1600();
        string[] expected = Reference('K');
        Assert.Equal(5, expected.Length);
        for (int r = 0; r < 5; r++)
        {
            k.Absorb([.. Enumerable.Range(0, 64).Select(i => (byte)(r * 71 + i * 13))]);
            var o = new byte[136];
            k.Extract(o);
            Assert.Equal(expected[r], Convert.ToHexStringLower(o));
        }
    }

    [Theory]
    [InlineData("", "a7ffc6f8bf1ed76651c14756a061d662f580ff4de43b49fa82d80a4b80f8434a")]
    [InlineData("abc", "3a985da74fe225b2045c172d6bd390bd855f086e3e9d525b46bfe24511431532")]
    public void Keccak_gives_published_sha3_256_values(string message, string digest)
    {
        var block = new byte[136];
        System.Text.Encoding.ASCII.GetBytes(message).CopyTo(block, 0);
        block[message.Length] ^= 0x06;
        block[135] ^= 0x80;
        var k = new Keccak1600();
        k.Absorb(block);
        var o = new byte[32];
        k.Extract(o);
        Assert.Equal(digest, Convert.ToHexStringLower(o));
    }

    [Fact]
    public void Health_check_matches_upstream_c()
    {
        ulong seed = 12345;
        double Noise()
        {
            seed = unchecked(seed * 6364136223846793005UL + 1442695040888963407UL);
            return (seed >> 40) / 16777216.0 - 0.5;
        }
        var h = new HealthCheck();
        var actual = new List<string>();
        double a = 0.3;
        bool even = false, odd = false;
        int fails = 0;
        for (int block = 1; block <= 6000; block++)
        {
            h.ClearEntropyLevel();
            for (int i = 0; i < 512; i++)
            {
                a = Math.Clamp(a + Noise() / 1024, 0, 1);
                bool bit = a > 0.5;
                a = bit ? 1.84 * a - 0.84 : 1.84 * a;
                if (block == 5000 && i < 100) bit = true;
                if ((i & 1) == 1) even = bit; else odd = bit;
                if (!h.AddBit(even, odd, (i & 1) == 1)) fails++;
            }
            if (block % 50 == 0 || block == 157)
                actual.Add($"{block} {h.EntropyLevel} {h.Counters.Entropy} {h.Counters.Sampled} {(h.OkToUseData ? 1 : 0)} {(h.EntropyOnTarget(h.EntropyLevel, 512) ? 1 : 0)} {fails}");
        }
        Assert.True(fails > 0);
        Assert.Equal(Reference('H'), actual);
    }

    [Fact]
    public void Demo_session_yields_balanced_bytes_and_never_exceeds_measured_entropy()
    {
        using var s = NoiseSession.OpenDemo(1);
        Assert.True(s.IsDemo && s.True.IsDemo && s.True.IsTrueEntropy && !s.Fast.IsTrueEntropy);
        var b = new byte[1 << 18];
        s.True.Fill(b);
        Assert.InRange(SelfTest.ChiSquareZ(b), -5, 5);
        s.Fast.Fill(b);
        Assert.InRange(SelfTest.ChiSquareZ(b), -5, 5);
        Assert.InRange(s.Health.EntropyPerBit, 0.855, 0.905);
    }

    [Fact]
    public void Self_test_passes_on_simulation_and_says_demo()
    {
        using var s = NoiseSession.OpenDemo(2);
        var r = SelfTest.Run(s);
        Assert.True(r.Passed, r.Report);
        Assert.Contains("DEMO", r.Report);
    }

    private static FakeD2xx Stick() => new();

    [Fact]
    public void Stick_is_configured_like_upstream()
    {
        var f = Stick();
        using (var s = NoiseSession.OpenStick(driver: f))
        {
            Assert.False(s.IsDemo);
            Assert.False(s.TimingRelaxed);
            s.True.Fill(new byte[1000]);
        }
        Assert.Equal(30000u, f.Baud);
        Assert.Equal((byte)0xED, f.Mask);
        Assert.Equal((byte)4, f.Mode);
        Assert.Equal(1, f.Latency);
        Assert.Equal(new byte[] { 4, 1, 4, 1 }, f.LastWrite[..4]);
        Assert.False(f.IsOpen);
    }

    [Fact]
    public void Latency_falls_back_to_2ms()
    {
        var f = Stick();
        f.MinLatency = 2;
        using var s = NoiseSession.OpenStick(driver: f);
        Assert.Equal(2, f.Latency);
    }

    [Fact]
    public void Self_test_runs_on_stick()
    {
        using var s = NoiseSession.OpenStick(driver: Stick());
        var r = SelfTest.Run(s);
        Assert.True(r.Passed, r.Report);
        Assert.Contains("latency timer", r.Report);
    }

    [Fact]
    public void Unplugging_stops_generation_for_good()
    {
        var f = Stick();
        using var s = NoiseSession.OpenStick(driver: f);
        f.Unplugged = true;
        Assert.Contains("unplugged", Assert.Throws<NoiseException>(() => s.True.Fill(new byte[1000])).Message);
        f.Unplugged = false;
        Assert.Throws<NoiseException>(() => s.True.Fill(new byte[1000]));
    }

    [Fact]
    public void Short_read_is_an_error()
    {
        var f = Stick();
        using var s = NoiseSession.OpenStick(driver: f);
        f.ShortRead = true;
        Assert.Contains("100 of 512", Assert.Throws<NoiseException>(() => s.True.Fill(new byte[1000])).Message);
    }

    [Fact]
    public void Stuck_bits_fail_the_health_check()
    {
        var f = Stick();
        using var s = NoiseSession.OpenStick(driver: f);
        f.Stuck = true;
        Assert.Contains("Health check failed", Assert.Throws<NoiseException>(() => s.True.Fill(new byte[1000])).Message);
        Assert.Contains("stuck", Assert.Throws<NoiseException>(() => NoiseSession.OpenStick(driver: f)).Message);
        Assert.False(f.IsOpen);
    }

    [Fact]
    public void Predictable_bits_never_pass_warm_up()
    {
        var f = Stick();
        f.Alternating = true;
        Assert.Contains("expected entropy", Assert.Throws<NoiseException>(() => NoiseSession.OpenStick(driver: f)).Message);
    }

    [Fact]
    public void Slow_usb_relaxes_the_limit_visibly()
    {
        var f = Stick();
        f.DelayMs = 8;
        using var s = NoiseSession.OpenStick(driver: f);
        Assert.True(s.TimingRelaxed);
        s.True.Fill(new byte[200]);
    }

    [Fact]
    public void Missing_driver_is_explained()
    {
        var f = Stick();
        f.Missing = true;
        Assert.Contains("ftdichip.com", Assert.Throws<NoiseException>(() => NoiseSession.OpenStick(driver: f)).Message);
        // The native binding on this (non-Windows) machine, or on a PC without the driver.
        if (!OperatingSystem.IsWindows()) Assert.Throws<NoiseException>(() => UsbStick.List(new NativeD2xx()));
    }

    [Fact]
    public void Unidentified_devices_must_be_chosen_explicitly()
    {
        var f = Stick();
        f.Devices = [new(0, 0, 0x04036015, "DX1", "FT230X Basic UART"), new(1, 0, 0x04036001, "OTHER", "FT232R")];
        Assert.Single(UsbStick.List(f));
        Assert.Contains("does not identify", Assert.Throws<NoiseException>(() => UsbStick.Open(f)).Message);
        using (UsbStick.Open(f, "DX1")) { }
        using (UsbStick.Open(f, "#0")) { }
        Assert.Throws<NoiseException>(() => UsbStick.Open(f, "OTHER"));
        f.Devices = [];
        Assert.Contains("Plug it in", Assert.Throws<NoiseException>(() => UsbStick.Open(f)).Message);
        f.Devices = [new(0, 1, 0, "", "")];
        Assert.Contains("in use", Assert.Throws<NoiseException>(() => UsbStick.Open(f)).Message);
    }

    [Fact]
    public void Cancellation_is_honoured()
    {
        using var s = NoiseSession.OpenDemo(3);
        using var c = new CancellationTokenSource();
        c.Cancel();
        Assert.Throws<OperationCanceledException>(() => s.True.Fill(new byte[1000], c.Token));
        s.True.Fill(new byte[1000]);
    }
}

/// <summary>Plays the part of ftd2xx.dll with a simulated multiplier behind it.</summary>
internal sealed class FakeD2xx : ID2xx
{
    private readonly SimulatedMultiplier _sim = new(7);
    public IReadOnlyList<FtdiNode> Devices = [new(0, 0, 0x04036015, "ABC123", "Infinite Noise TRNG")];
    public bool Unplugged, ShortRead, Stuck, Alternating, Missing, IsOpen;
    public int DelayMs;
    public byte MinLatency = 1, Latency, Mask, Mode;
    public uint Baud;
    public byte[] LastWrite = [];

    public uint List(out IReadOnlyList<FtdiNode> d) { if (Missing) throw new DllNotFoundException(); d = Devices; return 0; }
    public uint Open(uint i, out nint h) { h = 1; IsOpen = true; return 0; }
    public uint Close(nint h) { IsOpen = false; return 0; }
    public uint ResetDevice(nint h) => 0;
    public uint Purge(nint h) => 0;
    public uint SetTimeouts(nint h, uint r, uint w) => 0;
    public uint SetLatencyTimer(nint h, byte ms) { if (ms < MinLatency) return 6; Latency = ms; return 0; }
    public uint SetBaudRate(nint h, uint b) { Baud = b; return 0; }
    public uint SetBitMode(nint h, byte mask, byte mode) { if (mode != 0) (Mask, Mode) = (mask, mode); return 0; }
    public uint Write(nint h, byte[] d, out uint n) { LastWrite = d; n = Unplugged ? 0u : (uint)d.Length; return Unplugged ? 4u : 0; }
    public uint Read(nint h, byte[] d, out uint n)
    {
        if (DelayMs > 0) Thread.Sleep(DelayMs);
        _sim.Sample(d);
        if (Stuck) Array.Clear(d);
        if (Alternating) for (int i = 0; i < d.Length; i++) d[i] = 1 << Pins.Comp1;
        n = ShortRead ? 100u : (uint)d.Length;
        return 0;
    }
}

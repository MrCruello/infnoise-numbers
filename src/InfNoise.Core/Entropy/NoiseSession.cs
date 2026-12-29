using System.Diagnostics;
using System.Security.Cryptography;
using InfNoise.Core.Device;

namespace InfNoise.Core.Entropy;

public interface IRandomSource
{
    bool IsDemo { get; }
    /// <summary>True only if every output bit is backed by measured entropy.</summary>
    bool IsTrueEntropy { get; }
    void Fill(Span<byte> buffer, CancellationToken ct = default);
}

/// <summary>
/// Turns a multiplier into random bytes: samples, health check, Keccak whitening.
/// Use from one thread at a time.
/// </summary>
public sealed class NoiseSession : IDisposable
{
    public const double StrictLimitMs = 5, RelaxedLimitMs = 40;
    private const int BlockBytes = Pins.BlockBits / 8, MaxWarmupBlocks = 5000, MaxWarmupFaults = 50, MaxRejectedInARow = 1000;
    private const int FastChunks = 16, FastChunkBytes = 128;

    private readonly IMultiplier _multiplier;
    private readonly HealthCheck _health = new();
    private readonly Keccak1600 _keccak = new();
    private readonly byte[] _pins = new byte[Pins.BlockBits];
    private readonly byte[] _raw = new byte[BlockBytes];
    private readonly Stopwatch _active = new();
    private long _lastSample;
    private ulong _entropyBits;
    private bool _failed;

    public NoiseSession(IMultiplier multiplier, CancellationToken ct = default)
    {
        _multiplier = multiplier;
        True = new Source(this, fast: false);
        Fast = new Source(this, fast: true);
        try { WarmUp(ct); }
        catch { Dispose(); throw; }
    }

    public static NoiseSession OpenStick(string? selector = null, ID2xx? driver = null, CancellationToken ct = default) =>
        new(UsbStick.Open(driver ?? new NativeD2xx(), selector), ct);

    public static NoiseSession OpenDemo(int? seed = null) => new(new SimulatedMultiplier(seed));

    /// <summary>Emits no more bits than the measured entropy.</summary>
    public IRandomSource True { get; }
    /// <summary>Hardware-seeded: stretches each block with Keccak. Faster, but not true random.</summary>
    public IRandomSource Fast { get; }

    public string Name => _multiplier.Name;
    public bool IsDemo => _multiplier.IsDemo;
    public HealthCheck Health => _health;
    /// <summary>Longest USB transfer accepted. Relaxed only when this PC can't meet the 5 ms target.</summary>
    public double LimitMs { get; private set; } = StrictLimitMs;
    public bool TimingRelaxed => LimitMs > StrictLimitMs;
    /// <summary>Blocks thrown away after warm-up for being slow or below the entropy target.</summary>
    public long RejectedBlocks { get; private set; }
    public double EntropyBitsPerSecond => _active.Elapsed.TotalSeconds < 0.02 ? 0 : _entropyBits / _active.Elapsed.TotalSeconds;

    private void WarmUp(CancellationToken ct)
    {
        int faults = 0, slow = 0;
        for (int block = 1; !_health.OkToUseData; block++)
        {
            ct.ThrowIfCancellationRequested();
            if (block > MaxWarmupBlocks)
                throw Fail($"The stick never reached its expected entropy (measured {_health.EntropyPerBit:F3} bits per bit, expected about {_health.ExpectedEntropyPerBit:F2}). It may be faulty, or not an Infinite Noise stick.");
            if (Sample() > LimitMs)
            {
                // Upstream's own Windows driver has this limit disabled. Prefer it, but if the PC
                // mostly can't meet it, relax it and rely on the health check, and say so.
                if (++slow >= 32 && slow * 2 > block && !TimingRelaxed) LimitMs = RelaxedLimitMs;
                continue;
            }
            if (!Extract() && ++faults >= MaxWarmupFaults)
                throw Fail("The stick's output is stuck (long runs of identical bits). It may be faulty, or not an Infinite Noise stick.");
        }
    }

    private double Sample()
    {
        // The multiplier holds its state on capacitors, which drift while the clock is stopped.
        // Discard the first block after a pause.
        if (_lastSample != 0 && Stopwatch.GetElapsedTime(_lastSample).TotalMilliseconds > RelaxedLimitMs) _multiplier.Sample(_pins);
        double ms = _multiplier.Sample(_pins).TotalMilliseconds;
        _lastSample = Stopwatch.GetTimestamp();
        return ms;
    }

    private bool Extract()
    {
        _health.ClearEntropyLevel();
        for (int i = 0; i < BlockBytes; i++)
        {
            int value = 0;
            for (int j = 0; j < 8; j++)
            {
                byte pins = _pins[i * 8 + j];
                bool evenBit = ((pins >> Pins.Comp2) & 1) != 0, oddBit = ((pins >> Pins.Comp1) & 1) != 0, even = (j & 1) != 0;
                value = (value << 1) | ((even ? evenBit : oddBit) ? 1 : 0);
                if (!_health.AddBit(evenBit, oddBit, even)) return false;
            }
            _raw[i] = (byte)value;
        }
        return true;
    }

    /// <summary>Gets one good block into <see cref="_raw"/> and returns its usable entropy in bits.</summary>
    private uint NextBlock(CancellationToken ct)
    {
        if (_failed) throw new NoiseException("The noise source stopped after an earlier failure. Reconnect it.");
        for (int tries = 0, slow = 0; tries < MaxRejectedInARow; tries++)
        {
            ct.ThrowIfCancellationRequested();
            double ms;
            try { ms = Sample(); }
            catch (NoiseException) { _failed = true; throw; }
            if (ms > LimitMs)
            {
                RejectedBlocks++;
                if (++slow >= 100 && !TimingRelaxed) LimitMs = RelaxedLimitMs;
                continue;
            }
            if (!Extract()) throw Fail("Health check failed: the stick produced more than 20 identical bits in a row. Generation was stopped.");
            uint entropy = _health.EntropyLevel;
            if (!_health.OkToUseData || !_health.EntropyOnTarget(entropy, Pins.BlockBits)) { RejectedBlocks++; continue; }
            uint cap = (uint)(_health.ExpectedEntropyPerBit * Pins.BlockBits / HealthCheck.Accuracy);
            return Math.Min(entropy, cap);
        }
        throw Fail("Health check failed: the stick's entropy is off target, or USB transfers are too slow. Generation was stopped.");
    }

    private NoiseException Fail(string message)
    {
        _failed = true;
        return new NoiseException(message);
    }

    /// <summary>Raw health-checked bits, before whitening. For the self-test only.</summary>
    internal void NextRaw(Span<byte> block, CancellationToken ct)
    {
        _active.Start();
        try { _entropyBits += NextBlock(ct); _raw.CopyTo(block); }
        finally { _active.Stop(); }
    }

    internal double[] TimeBlocks(byte latencyMs, int count)
    {
        _multiplier.SetLatency(latencyMs);
        var times = new double[count];
        for (int i = 0; i < count; i++) times[i] = Sample();
        return times;
    }

    private byte[] Squeeze(bool fast, CancellationToken ct)
    {
        _active.Start();
        try
        {
            uint entropy = NextBlock(ct);
            _entropyBits += entropy;
            _keccak.Absorb(_raw);
            if (!fast)
            {
                var exact = new byte[entropy / 8];
                _keccak.Extract(exact);
                return exact;
            }
            var many = new byte[FastChunks * FastChunkBytes];
            for (int i = 0; i < FastChunks; i++)
            {
                _keccak.Extract(many.AsSpan(i * FastChunkBytes, FastChunkBytes));
                _keccak.Permute();
            }
            return many;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(_raw);
            _active.Stop();
        }
    }

    public void Dispose()
    {
        _failed = true;
        _keccak.Clear();
        ((Source)True).Clear();
        ((Source)Fast).Clear();
        _multiplier.Dispose();
    }

    private sealed class Source(NoiseSession session, bool fast) : IRandomSource
    {
        private byte[] _buffer = [];
        private int _used;

        public bool IsDemo => session.IsDemo;
        public bool IsTrueEntropy => !fast;

        public void Fill(Span<byte> buffer, CancellationToken ct = default)
        {
            while (buffer.Length > 0)
            {
                if (_used == _buffer.Length) { _buffer = session.Squeeze(fast, ct); _used = 0; }
                int n = Math.Min(buffer.Length, _buffer.Length - _used);
                var chunk = _buffer.AsSpan(_used, n);
                chunk.CopyTo(buffer);
                CryptographicOperations.ZeroMemory(chunk);   // never hand out, or keep, the same byte twice
                _used += n;
                buffer = buffer[n..];
            }
        }

        public void Clear()
        {
            CryptographicOperations.ZeroMemory(_buffer);
            _buffer = [];
            _used = 0;
        }
    }
}

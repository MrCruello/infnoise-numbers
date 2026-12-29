using System.Diagnostics;

namespace InfNoise.Core.Device;

/// <summary>Any failure to get trustworthy random data. The message is written for the user.</summary>
public sealed class NoiseException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>An entropy multiplier: clocks out one block and returns the pin samples.</summary>
public interface IMultiplier : IDisposable
{
    string Name { get; }
    bool IsDemo { get; }
    /// <summary>Fills 512 pin samples and returns how long the transfer took.</summary>
    TimeSpan Sample(byte[] pins);
    void SetLatency(byte ms);
}

public static class Pins
{
    public const int BlockBits = 512;
    public const int Comp1 = 1, Comp2 = 4, SwEn1 = 2, SwEn2 = 0;
    public const byte OutputMask = 0xFF & ~(1 << Comp1) & ~(1 << Comp2);
    public const byte SyncBitBang = 0x4;
}

/// <summary>An FTDI 0403:6015 device found on USB.</summary>
public sealed record StickInfo(uint Index, string Serial, string Description, bool InUse)
{
    /// <summary>True when the USB description names an Infinite Noise stick.
    /// Many unrelated gadgets share the same USB ID.</summary>
    public bool IsIdentified => Description.Contains("Infinite Noise", StringComparison.OrdinalIgnoreCase)
                             || Description.Contains("infnoise", StringComparison.OrdinalIgnoreCase);

    public override string ToString() => InUse
        ? $"#{Index}  FTDI device in use by another program"
        : $"#{Index}  {(Description.Length > 0 ? Description : "(no description)")}  serial {(Serial.Length > 0 ? Serial : "(none)")}"
          + (IsIdentified ? "" : "  [not identified as an Infinite Noise stick]");
}

/// <summary>The real USB stick, driven through D2XX in synchronous bit-bang mode.</summary>
public sealed class UsbStick : IMultiplier
{
    private const uint UsbId = 0x04036015;
    private readonly ID2xx _ft;
    private readonly byte[] _clock = new byte[Pins.BlockBits];
    private nint _handle;

    public string Name { get; }
    public bool IsDemo => false;

    private UsbStick(ID2xx ft, nint handle, StickInfo info)
    {
        _ft = ft;
        _handle = handle;
        Name = $"{info.Description} ({(info.Serial.Length > 0 ? info.Serial : "no serial")})";
        for (int i = 0; i < _clock.Length; i += 2)
        {
            _clock[i] = 1 << Pins.SwEn1;
            _clock[i + 1] = 1 << Pins.SwEn2;
        }
    }

    public static IReadOnlyList<StickInfo> List(ID2xx ft)
    {
        try
        {
            uint status = ft.List(out var nodes);
            if (status != 0) throw new NoiseException($"The FTDI driver could not list USB devices ({StatusText(status)}).");
            // While another program holds a device, D2XX reports a zero ID and empty names.
            return nodes.Where(n => n.Id == UsbId || (n.Flags & 1) != 0)
                        .Select(n => new StickInfo(n.Index, n.Serial, n.Description, (n.Flags & 1) != 0)).ToList();
        }
        catch (Exception e) when (e is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            throw new NoiseException("The FTDI D2XX driver (ftd2xx.dll) was not found. Plug in the stick and let Windows Update "
                + "install it, or download it from https://ftdichip.com/drivers/d2xx-drivers/", e);
        }
    }

    /// <param name="ft">Driver binding.</param>
    /// <param name="selector">Serial number, or "#index"; null picks the first identified stick.</param>
    public static UsbStick Open(ID2xx ft, string? selector = null)
    {
        var all = List(ft);
        StickInfo? pick;
        if (!string.IsNullOrWhiteSpace(selector))
        {
            pick = all.FirstOrDefault(d => selector.StartsWith('#') ? $"#{d.Index}" == selector : d.Serial == selector)
                ?? throw new NoiseException($"No FTDI device matches \"{selector}\".");
            if (pick.InUse) throw new NoiseException("That device is in use by another program.");
        }
        else
        {
            pick = all.FirstOrDefault(d => d.IsIdentified && !d.InUse);
            if (pick is null && all.Any(d => d.InUse))
                throw new NoiseException("The Infinite Noise stick was not found, but an FTDI device is in use by another program. Close that program and try again.");
            if (pick is null && all.Count > 0)
                throw new NoiseException("An FTDI device is connected but does not identify itself as an Infinite Noise stick. If it is yours, select it by serial number.");
            if (pick is null) throw new NoiseException("No Infinite Noise stick was found. Plug it in and try again.");
        }

        // The first attempt sometimes fails; upstream retries once too.
        try { return OpenOnce(ft, pick); }
        catch (NoiseException) { return OpenOnce(ft, pick); }
    }

    private static UsbStick OpenOnce(ID2xx ft, StickInfo info)
    {
        Check(ft.Open(info.Index, out nint handle), "open the stick (is another program, or a COM port, using it?)");
        try
        {
            Check(ft.ResetDevice(handle), "reset the stick");
            Check(ft.SetTimeouts(handle, 1000, 1000), "set USB timeouts");
            // Windows' default of 16 ms would stall every block; 1 ms is refused by some driver versions.
            if (ft.SetLatencyTimer(handle, 1) != 0) Check(ft.SetLatencyTimer(handle, 2), "set the USB latency timer");
            Check(ft.SetBaudRate(handle, 30000), "set the clock rate");
            Check(ft.SetBitMode(handle, Pins.OutputMask, Pins.SyncBitBang), "enable bit-bang mode");
            Check(ft.Purge(handle), "clear the USB buffers");
            byte[] probe = new byte[64];
            Transfer(ft, handle, probe, probe);
            return new UsbStick(ft, handle, info);
        }
        catch
        {
            ft.Close(handle);
            throw;
        }
    }

    public void SetLatency(byte ms) => Check(_ft.SetLatencyTimer(_handle, ms), "set the USB latency timer");

    public TimeSpan Sample(byte[] pins)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        long start = Stopwatch.GetTimestamp();
        Transfer(_ft, _handle, _clock, pins);
        return Stopwatch.GetElapsedTime(start);
    }

    private static void Transfer(ID2xx ft, nint handle, byte[] send, byte[] receive)
    {
        uint status = ft.Write(handle, send, out uint written);
        if (status != 0 || written != send.Length)
            throw new NoiseException($"USB write failed ({StatusText(status)}, {written} of {send.Length} bytes). Was the stick unplugged?");
        status = ft.Read(handle, receive, out uint read);
        if (status != 0 || read != receive.Length)
            throw new NoiseException($"USB read failed ({StatusText(status)}, {read} of {receive.Length} bytes). Was the stick unplugged?");
    }

    private static void Check(uint status, string action)
    {
        if (status != 0) throw new NoiseException($"Could not {action}: {StatusText(status)}.");
    }

    private static string StatusText(uint status) => status switch
    {
        0 => "FT_OK", 1 => "invalid handle", 2 => "device not found", 3 => "device not opened", 4 => "I/O error",
        5 => "insufficient resources", 6 => "invalid parameter", 7 => "invalid baud rate", _ => $"FTDI status {status}",
    };

    public void Dispose()
    {
        if (_handle == 0) return;
        nint h = _handle;
        _handle = 0;
        _ft.SetBitMode(h, 0, 0);
        _ft.Close(h);
    }
}

/// <summary>Software model of the multiplier for demo mode. NOT a source of real randomness.</summary>
public sealed class SimulatedMultiplier(int? seed = null) : IMultiplier
{
    private const double K = 1.84;
    private readonly Random _noise = seed is int s ? new Random(s) : new Random();
    private double _a = 0.3;
    private bool _comp1, _comp2;

    public string Name => "DEMO (software simulation)";
    public bool IsDemo => true;
    public void SetLatency(byte ms) { }

    public TimeSpan Sample(byte[] pins)
    {
        for (int i = 0; i < pins.Length; i++)
        {
            bool bit = Step();
            if ((i & 1) == 1) _comp2 = bit; else _comp1 = bit;
            pins[i] = (byte)((_comp1 ? 1 << Pins.Comp1 : 0) | (_comp2 ? 1 << Pins.Comp2 : 0));
        }
        return TimeSpan.FromMilliseconds(1);
    }

    private bool Step()
    {
        _a = Math.Clamp(_a + (_noise.NextDouble() - 0.5) / 1024, 0, 1);
        bool bit = _a > 0.5;
        _a = bit ? K * _a - (K - 1) : K * _a;
        return bit;
    }

    public void Dispose() { }
}

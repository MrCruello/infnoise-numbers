using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace InfNoise.Core.Device;

public sealed record FtdiNode(uint Index, uint Flags, uint Id, string Serial, string Description);

/// <summary>The few FTDI D2XX calls the app needs. Status 0 is FT_OK. Faked in tests.</summary>
public interface ID2xx
{
    uint List(out IReadOnlyList<FtdiNode> devices);
    uint Open(uint index, out nint handle);
    uint Close(nint handle);
    uint ResetDevice(nint handle);
    uint Purge(nint handle);
    uint SetTimeouts(nint handle, uint readMs, uint writeMs);
    uint SetLatencyTimer(nint handle, byte ms);
    uint SetBaudRate(nint handle, uint baud);
    uint SetBitMode(nint handle, byte mask, byte mode);
    uint Write(nint handle, byte[] data, out uint written);
    uint Read(nint handle, byte[] data, out uint read);
}

/// <summary>P/Invoke binding to ftd2xx.dll, which FTDI's Windows driver installs.</summary>
public sealed class NativeD2xx : ID2xx
{
    private const string Dll = "ftd2xx";

    static NativeD2xx() => NativeLibrary.SetDllImportResolver(typeof(NativeD2xx).Assembly, Resolve);

    // System32 first, then beside the .exe. Never the current directory or PATH, so a
    // planted DLL in some other folder can't be picked up.
    private static nint Resolve(string name, Assembly assembly, DllImportSearchPath? path)
    {
        if (name != Dll || !OperatingSystem.IsWindows()) return 0;
        foreach (string dir in new[] { Environment.SystemDirectory, AppContext.BaseDirectory })
            if (NativeLibrary.TryLoad(Path.Combine(dir, "ftd2xx.dll"), out nint h)) return h;
        return 0;
    }

    public uint List(out IReadOnlyList<FtdiNode> devices)
    {
        var list = new List<FtdiNode>();
        devices = list;
        uint status = FT_CreateDeviceInfoList(out uint count);
        if (status != 0) return status;
        for (uint i = 0; i < count; i++)
        {
            byte[] serial = new byte[64], description = new byte[128];
            if (FT_GetDeviceInfoDetail(i, out uint flags, out _, out uint id, out _, serial, description, out _) == 0)
                list.Add(new FtdiNode(i, flags, id, Text(serial), Text(description)));
        }
        return 0;
    }

    private static string Text(byte[] raw)
    {
        int end = Array.IndexOf(raw, (byte)0);
        return Encoding.ASCII.GetString(raw, 0, end < 0 ? raw.Length : end);
    }

    public uint Open(uint index, out nint handle) => FT_Open(index, out handle);
    public uint Close(nint handle) => FT_Close(handle);
    public uint ResetDevice(nint handle) => FT_ResetDevice(handle);
    public uint Purge(nint handle) => FT_Purge(handle, 3);
    public uint SetTimeouts(nint handle, uint readMs, uint writeMs) => FT_SetTimeouts(handle, readMs, writeMs);
    public uint SetLatencyTimer(nint handle, byte ms) => FT_SetLatencyTimer(handle, ms);
    public uint SetBaudRate(nint handle, uint baud) => FT_SetBaudRate(handle, baud);
    public uint SetBitMode(nint handle, byte mask, byte mode) => FT_SetBitMode(handle, mask, mode);
    public uint Write(nint handle, byte[] data, out uint written) => FT_Write(handle, data, (uint)data.Length, out written);
    public uint Read(nint handle, byte[] data, out uint read) => FT_Read(handle, data, (uint)data.Length, out read);

    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)] private static extern uint FT_CreateDeviceInfoList(out uint count);
    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)]
    private static extern uint FT_GetDeviceInfoDetail(uint index, out uint flags, out uint type, out uint id, out uint locId,
        [Out] byte[] serial, [Out] byte[] description, out nint handle);
    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)] private static extern uint FT_Open(uint index, out nint handle);
    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)] private static extern uint FT_Close(nint handle);
    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)] private static extern uint FT_ResetDevice(nint handle);
    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)] private static extern uint FT_Purge(nint handle, uint mask);
    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)] private static extern uint FT_SetTimeouts(nint handle, uint read, uint write);
    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)] private static extern uint FT_SetLatencyTimer(nint handle, byte ms);
    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)] private static extern uint FT_SetBaudRate(nint handle, uint baud);
    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)] private static extern uint FT_SetBitMode(nint handle, byte mask, byte mode);
    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)] private static extern uint FT_Write(nint handle, byte[] data, uint length, out uint written);
    [DllImport(Dll, CallingConvention = CallingConvention.Winapi)] private static extern uint FT_Read(nint handle, [Out] byte[] data, uint length, out uint read);
}

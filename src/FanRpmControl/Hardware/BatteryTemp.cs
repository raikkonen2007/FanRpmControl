using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace FanRpmControl;

/// <summary>
/// Windows 배터리 드라이버(IOCTL_BATTERY_QUERY_INFORMATION / BatteryTemperature)로 배터리 온도를 읽습니다.
/// 드라이버가 온도를 제공하지 않는 노트북도 많으며, 그 경우 Supported=false.
/// </summary>
internal sealed class BatteryTemp
{
    static readonly Guid GUID_DEVCLASS_BATTERY = new("72631e54-78a4-11d0-bcf7-00aa00b7b32a");
    const uint DIGCF_PRESENT = 0x2, DIGCF_DEVICEINTERFACE = 0x10;
    const uint IOCTL_BATTERY_QUERY_TAG = 0x294040, IOCTL_BATTERY_QUERY_INFORMATION = 0x294044;
    const int BatteryTemperatureLevel = 2;

    readonly string? _devicePath;
    public bool Supported { get; private set; }

    public BatteryTemp()
    {
        try
        {
            _devicePath = FindBatteryPath();
            Supported = _devicePath != null && Read() != null;
        }
        catch
        {
            Supported = false;
        }
    }

    /// <summary>℃ (소수 1자리). 읽을 수 없으면 null.</summary>
    public double? Read()
    {
        if (_devicePath == null) return null;
        try
        {
            using var h = CreateFile(_devicePath, 0xC0000000 /* GENERIC_READ|WRITE */, 3, IntPtr.Zero, 3 /* OPEN_EXISTING */, 0x80, IntPtr.Zero);
            if (h.IsInvalid) return null;

            uint wait = 0, tag = 0;
            if (!DeviceIoControl(h, IOCTL_BATTERY_QUERY_TAG, ref wait, 4, out tag, 4, out _, IntPtr.Zero) || tag == 0)
                return null;

            var q = new BATTERY_QUERY_INFORMATION { BatteryTag = tag, InformationLevel = BatteryTemperatureLevel };
            if (!DeviceIoControl(h, IOCTL_BATTERY_QUERY_INFORMATION, ref q, (uint)Marshal.SizeOf(q), out uint tenthsKelvin, 4, out _, IntPtr.Zero))
                return null;
            if (tenthsKelvin == 0) return null;
            double c = tenthsKelvin / 10.0 - 273.15;
            return c is > -40 and < 120 ? Math.Round(c, 1) : null;
        }
        catch
        {
            return null;
        }
    }

    static string? FindBatteryPath()
    {
        var guid = GUID_DEVCLASS_BATTERY;
        IntPtr set = SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (set == new IntPtr(-1)) return null;
        try
        {
            var did = new SP_DEVICE_INTERFACE_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>() };
            if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, 0, ref did)) return null;
            SetupDiGetDeviceInterfaceDetail(set, ref did, IntPtr.Zero, 0, out uint size, IntPtr.Zero);
            if (size == 0) return null;
            IntPtr buf = Marshal.AllocHGlobal((int)size);
            try
            {
                Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6); // SP_DEVICE_INTERFACE_DETAIL_DATA_W.cbSize
                if (!SetupDiGetDeviceInterfaceDetail(set, ref did, buf, size, out _, IntPtr.Zero)) return null;
                return Marshal.PtrToStringUni(buf + 4);
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SP_DEVICE_INTERFACE_DATA { public uint cbSize; public Guid InterfaceClassGuid; public uint Flags; public IntPtr Reserved; }

    [StructLayout(LayoutKind.Sequential)]
    struct BATTERY_QUERY_INFORMATION { public uint BatteryTag; public int InformationLevel; public int AtRate; }

    [DllImport("setupapi.dll", SetLastError = true)]
    static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, uint flags);
    [DllImport("setupapi.dll", SetLastError = true)]
    static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr devInfo, ref Guid guid, uint index, ref SP_DEVICE_INTERFACE_DATA data);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA data, IntPtr detail, uint detailSize, out uint requiredSize, IntPtr devInfo);
    [DllImport("setupapi.dll")]
    static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sa, uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(SafeFileHandle h, uint code, ref uint inBuf, uint inSize, out uint outBuf, uint outSize, out uint returned, IntPtr ov);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(SafeFileHandle h, uint code, ref BATTERY_QUERY_INFORMATION inBuf, uint inSize, out uint outBuf, uint outSize, out uint returned, IntPtr ov);
}

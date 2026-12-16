using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace FanRpmControl;

/// <summary>
/// ASUS ATKACPI 드라이버(\\.\ATKACPI) 읽기 전용 접근 — 진단용.
/// ASUS 노트북의 ACPI 펌웨어에 팬 RPM / CPU 온도 등을 직접 묻습니다.
/// </summary>
internal static class AtkAcpi
{
    const uint IOCTL = 0x0022240C;
    const uint DSTS = 0x53545344; // "DSTS" = 장치 상태 읽기

    public static readonly (uint id, string name)[] Probes =
    [
        (0x00110013, "CPU 팬 (×100 = RPM)"),
        (0x00110014, "GPU 팬 (×100 = RPM)"),
        (0x00120094, "CPU 온도"),
        (0x00110018, "팬 부스트 모드"),
        (0x00120075, "성능 모드(쓰로틀 정책)"),
        (0x00110024, "CPU 팬 커브 지원"),
        (0x00110025, "GPU 팬 커브 지원"),
    ];

    public static bool TryGet(uint deviceId, out int value, out string error)
    {
        value = 0;
        error = "";
        using var h = CreateFile(@"\\.\ATKACPI", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (h.IsInvalid)
        {
            error = $"ATKACPI 열기 실패 (오류 {Marshal.GetLastWin32Error()})";
            return false;
        }
        var input = new byte[16];
        BitConverter.GetBytes(DSTS).CopyTo(input, 0);
        BitConverter.GetBytes(8u).CopyTo(input, 4);
        BitConverter.GetBytes(deviceId).CopyTo(input, 8);
        var output = new byte[16];
        if (!DeviceIoControl(h, IOCTL, input, (uint)input.Length, output, (uint)output.Length, out _, IntPtr.Zero))
        {
            error = $"호출 실패 (오류 {Marshal.GetLastWin32Error()})";
            return false;
        }
        value = BitConverter.ToInt32(output, 0);
        return true;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sa, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] inBuf, uint inSize, byte[] outBuf, uint outSize, out uint returned, IntPtr ov);
}

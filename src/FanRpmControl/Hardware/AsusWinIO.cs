using System.Runtime.InteropServices;

namespace FanRpmControl;

/// <summary>
/// ASUS System Control Interface 드라이버에 포함된 AsusWinIO64.dll 래퍼.
/// 팬 PWM 듀티(0~255) 설정, 팬 RPM 읽기, CPU 온도 읽기를 제공합니다.
/// </summary>
internal sealed class AsusWinIO : IFanHardware
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void VoidFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int IntFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void ByteFn(byte v);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void ShortFn(short v);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate ulong ULongFn();

    const string DllName = "AsusWinIO64.dll";

    readonly IntPtr _lib;
    readonly VoidFn _init, _shutdown;
    readonly IntFn _fanCount, _fanRpm;
    readonly ByteFn _setFanIndex, _setTestMode;
    readonly ShortFn _setPwmDuty;
    readonly ULongFn _cpuTemp;
    readonly object _lock = new();
    bool _disposed;

    public string DllPath { get; }

    public AsusWinIO()
    {
        DllPath = FindDll() ?? throw new FileNotFoundException(
            $"{DllName}을(를) 찾지 못했습니다.\n\n" +
            "ASUS System Control Interface 드라이버(MyASUS/Armoury Crate와 함께 설치됨)가 필요합니다.\n" +
            "또는 이 exe와 같은 폴더에 AsusWinIO64.dll을 두세요.");

        // 같은 폴더의 의존 DLL을 찾을 수 있도록 검색 경로에 추가
        SetDllDirectory(Path.GetDirectoryName(DllPath));
        _lib = NativeLibrary.Load(DllPath);

        _init = Get<VoidFn>("InitializeWinIo");
        _shutdown = Get<VoidFn>("ShutdownWinIo");
        _fanCount = Get<IntFn>("HealthyTable_FanCounts");
        _setFanIndex = Get<ByteFn>("HealthyTable_SetFanIndex");
        _setTestMode = Get<ByteFn>("HealthyTable_SetFanTestMode");
        _setPwmDuty = Get<ShortFn>("HealthyTable_SetFanPwmDuty");
        _fanRpm = Get<IntFn>("HealthyTable_FanRPM");
        _cpuTemp = Get<ULongFn>("Thermal_Read_Cpu_Temperature");

        _init();
    }

    T Get<T>(string name) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(_lib, name));

    static string? FindDll()
    {
        var local = Path.Combine(AppContext.BaseDirectory, DllName);
        if (File.Exists(local)) return local;

        var repo = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "System32", "DriverStore", "FileRepository");
        try
        {
            // 일반적인 위치: asussci2.inf_amd64_*\ASUSSystemAnalysis\AsusWinIO64.dll
            // 여러 버전이 있으면 가장 최근 것을 사용
            foreach (var dir in Directory.EnumerateDirectories(repo, "asussci*.inf_amd64_*")
                         .OrderByDescending(Directory.GetLastWriteTimeUtc))
            {
                var hit = Directory.EnumerateFiles(dir, DllName, SearchOption.AllDirectories).FirstOrDefault();
                if (hit != null) return hit;
            }
            foreach (var dir in Directory.EnumerateDirectories(repo, "asus*.inf_amd64_*"))
            {
                var hit = Directory.EnumerateFiles(dir, DllName, SearchOption.AllDirectories).FirstOrDefault();
                if (hit != null) return hit;
            }
        }
        catch
        {
            // 접근 불가 폴더 등은 무시
        }
        return null;
    }

    public void Reinitialize()
    {
        lock (_lock)
        {
            try { _shutdown(); } catch { }
            _init();
        }
    }

    public int FanCount
    {
        get { lock (_lock) { int n = _fanCount(); return n is > 0 and <= 4 ? n : 1; } }
    }

    /// <summary>진단용: DLL이 보고한 팬 개수 원본 값.</summary>
    public int RawFanCount
    {
        get { lock (_lock) { return _disposed ? -1 : _fanCount(); } }
    }

    /// <summary>진단용: CPU 온도 원본 값.</summary>
    public ulong RawCpuTemp
    {
        get { lock (_lock) { return _disposed ? 0 : _cpuTemp(); } }
    }

    public int GetRpm(int fan)
    {
        lock (_lock)
        {
            if (_disposed) return 0;
            _setFanIndex((byte)fan);
            return Math.Max(0, _fanRpm());
        }
    }

    /// <summary>수동 듀티 적용 (0~255). 테스트 모드를 켜야 EC 자동 제어를 덮어씁니다.</summary>
    public void SetDuty(int fan, int duty)
    {
        lock (_lock)
        {
            if (_disposed) return;
            _setFanIndex((byte)fan);
            _setPwmDuty((short)Math.Clamp(duty, 1, 255));
            _setTestMode(1);
        }
    }

    /// <summary>테스트 모드를 끄고 EC 자동 팬 제어로 되돌립니다.</summary>
    public void SetAuto(int fan)
    {
        lock (_lock)
        {
            if (_disposed) return;
            _setFanIndex((byte)fan);
            _setPwmDuty(0);
            _setTestMode(0);
        }
    }

    public int CpuTempC
    {
        get { lock (_lock) { return _disposed ? 0 : (int)_cpuTemp(); } }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            try { _shutdown(); } catch { }
            NativeLibrary.Free(_lib);
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetDllDirectory(string? path);
}

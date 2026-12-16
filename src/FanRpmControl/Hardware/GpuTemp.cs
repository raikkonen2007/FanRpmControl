using System.Runtime.InteropServices;

namespace FanRpmControl;

/// <summary>NVIDIA 드라이버의 nvml.dll로 GPU 온도를 읽습니다. 실패하면 Available=false.</summary>
internal sealed class GpuTemp : IDisposable
{
    IntPtr _device;
    public bool Available { get; }

    public GpuTemp()
    {
        try
        {
            if (nvmlInit_v2() != 0) return;
            if (nvmlDeviceGetHandleByIndex_v2(0, out _device) != 0) { nvmlShutdown(); return; }
            Available = true;
        }
        catch
        {
            Available = false; // nvml.dll 없음 (NVIDIA 드라이버 미설치 등)
        }
    }

    public int? Read()
    {
        if (!Available) return null;
        try
        {
            return nvmlDeviceGetTemperature(_device, 0 /* NVML_TEMPERATURE_GPU */, out uint t) == 0
                ? (int)t
                : null;
        }
        catch
        {
            return null;
        }
    }

    public void Dispose()
    {
        if (Available) try { nvmlShutdown(); } catch { }
    }

    [DllImport("nvml.dll")] static extern int nvmlInit_v2();
    [DllImport("nvml.dll")] static extern int nvmlShutdown();
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr device, int sensor, out uint temp);
}

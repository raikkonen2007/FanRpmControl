using System.Diagnostics;
using System.Text;

namespace FanRpmControl;

/// <summary>문제 원인 파악용 진단 정보 수집.</summary>
internal static class Diagnostics
{
    public static string Collect(IFanHardware io, FanController ctl)
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== FanRpmControl 진단 정보 ===");
        sb.AppendLine($"버전: {typeof(Diagnostics).Assembly.GetName().Version}");
        sb.AppendLine($"Windows: {Environment.OSVersion.VersionString}");
        sb.AppendLine($"모드: {ctl.Mode} {ctl.FaultReason}");
        sb.AppendLine();

        sb.AppendLine("[AsusWinIO64.dll]");
        sb.AppendLine($"경로: {io.DllPath}");
        try
        {
            var ver = File.Exists(io.DllPath) ? FileVersionInfo.GetVersionInfo(io.DllPath).FileVersion : "-";
            sb.AppendLine($"파일 버전: {ver}");
        }
        catch { }
        if (io is AsusWinIO w)
        {
            Try(sb, "팬 개수(원본)", () => w.RawFanCount.ToString());
            Try(sb, "CPU 온도(원본)", () => w.RawCpuTemp.ToString());
            for (int i = 0; i < 2; i++)
            {
                int fan = i;
                Try(sb, $"팬 {fan} RPM(원본)", () => w.GetRpm(fan).ToString());
            }
        }
        sb.AppendLine();

        sb.AppendLine("[ATKACPI]");
        foreach (var (id, name) in AtkAcpi.Probes)
        {
            if (AtkAcpi.TryGet(id, out int v, out string err))
                sb.AppendLine($"0x{id:X8} {name}: 0x{v:X8} ({v}, 하위16비트 {v & 0xFFFF})");
            else
            {
                sb.AppendLine($"0x{id:X8} {name}: {err}");
                if (err.StartsWith("ATKACPI 열기")) break;
            }
        }
        sb.AppendLine();

        sb.AppendLine("[ASUS 관련 서비스]");
        try
        {
            var psi = new ProcessStartInfo("sc.exe", "query state= all")
            {
                CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true,
            };
            using var p = Process.Start(psi)!;
            string all = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            string? name = null;
            foreach (var line in all.Split('\n'))
            {
                var t = line.Trim();
                if (t.StartsWith("SERVICE_NAME:")) name = t[13..].Trim();
                else if (t.StartsWith("STATE") && name != null &&
                         (name.Contains("asus", StringComparison.OrdinalIgnoreCase) ||
                          name.Contains("atk", StringComparison.OrdinalIgnoreCase) ||
                          name.Contains("armoury", StringComparison.OrdinalIgnoreCase)))
                    sb.AppendLine($"{name}: {t[(t.IndexOf(':') + 1)..].Trim()}");
            }
        }
        catch (Exception ex)
        {
            sb.AppendLine("서비스 조회 실패: " + ex.Message);
        }
        return sb.ToString();
    }

    static void Try(StringBuilder sb, string label, Func<string> f)
    {
        try { sb.AppendLine($"{label}: {f()}"); }
        catch (Exception ex) { sb.AppendLine($"{label}: 오류 {ex.GetType().Name} {ex.Message}"); }
    }
}

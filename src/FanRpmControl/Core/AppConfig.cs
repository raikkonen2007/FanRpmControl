using System.Text.Json;

namespace FanRpmControl;

/// <summary>캘리브레이션 측정점: PWM 듀티(0~255)에서 각 팬의 RPM.</summary>
internal sealed class CalPoint
{
    public int Duty { get; set; }
    public int[] Rpm { get; set; } = [];
}

internal sealed class AppConfig
{
    /// <summary>목표 RPM (두 팬 공통).</summary>
    public int TargetRpm { get; set; } = 3000;

    /// <summary>true = 목표 RPM 고정 모드, false = EC 자동 모드.</summary>
    public bool ManualEnabled { get; set; } = false;

    /// <summary>한 번 조작할 때 바뀌는 RPM.</summary>
    public int StepRpm { get; set; } = 100;

    /// <summary>이 온도(℃) 이상이면 수동 제어를 풀고 EC 자동 모드로 넘깁니다.</summary>
    public int HighTempC { get; set; } = 90;

    /// <summary>과열 후 이 온도(℃) 미만으로 내려오면 목표 RPM으로 복귀합니다.</summary>
    public int ResumeTempC { get; set; } = 80;

    /// <summary>NVIDIA GPU 온도도 감시할지 여부 (NVML 사용).</summary>
    public bool MonitorGpuTemp { get; set; } = true;

    /// <summary>캘리브레이션 결과 (듀티 → RPM 표).</summary>
    public List<CalPoint> Calibration { get; set; } = [];

    static string Dir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FanRpmControl");

    /// <summary>데모 모드는 실제 설정(캘리브레이션 포함)을 덮어쓰지 않도록 별도 파일 사용.</summary>
    public static bool Demo { get; set; }

    public static string FilePath => Path.Combine(Dir, Demo ? "config-demo.json" : "config.json");

    static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public static AppConfig Load()
    {
        AppConfig cfg;
        try
        {
            cfg = File.Exists(FilePath)
                ? JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(FilePath)) ?? new()
                : new();
        }
        catch
        {
            cfg = new();
        }
        cfg.Sanitize();
        return cfg;
    }

    void Sanitize()
    {
        if (StepRpm < 10) StepRpm = 100;
        HighTempC = Math.Clamp(HighTempC, 60, 100);
        if (ResumeTempC >= HighTempC) ResumeTempC = HighTempC - 10;
        Calibration ??= [];
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOpts));
        }
        catch
        {
            // 설정 저장 실패는 동작에 치명적이지 않으므로 무시
        }
    }
}

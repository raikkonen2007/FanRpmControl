namespace FanRpmControl;

internal enum FanMode { Auto, Manual, Overheat, Calibrating, SensorFault }

/// <summary>
/// 목표 RPM을 맞추기 위한 피드백 제어 + 과열 안전장치.
/// 모든 공개 메서드는 UI 스레드에서 호출된다고 가정합니다.
/// </summary>
internal sealed class FanController
{
    const int DefaultMaxRpm = 5500;     // 캘리브레이션 전 추정치
    const int DefaultMinRpm = 1500;
    const int Deadband = 50;            // ±50RPM 이내면 보정하지 않음
    const int MaxDutyStep = 8;          // 한 번에 바꾸는 듀티 최대치

    readonly IFanHardware _io;
    readonly GpuTemp? _gpu;
    readonly BatteryTemp? _battery;
    readonly AppConfig _cfg;
    int _tick;
    int _noRpmTicks;

    public int FanCount { get; }
    public int[] Rpm { get; }
    public int[] Duty { get; }
    public int CpuTempC { get; private set; }
    public int? GpuTempC { get; private set; }
    /// <summary>배터리 온도 (표시 전용, 안전장치에는 사용하지 않음).</summary>
    public double? BatteryTempC { get; private set; }
    public bool BatteryTempSupported => _battery?.Supported == true;
    public FanMode Mode { get; private set; }
    public int MinTarget { get; private set; }
    public int MaxTarget { get; private set; }
    public bool IsCalibrated => _cfg.Calibration.Count >= 3;
    public int TargetRpm => _cfg.TargetRpm;
    public bool ManualEnabled => _cfg.ManualEnabled;
    public AppConfig Config => _cfg;

    /// <summary>(제목, 내용, 경고 여부)</summary>
    public event Action<string, string, bool>? Notify;

    public FanController(IFanHardware io, GpuTemp? gpu, BatteryTemp? battery, AppConfig cfg)
    {
        _io = io;
        _gpu = gpu;
        _battery = battery;
        _cfg = cfg;
        FanCount = io.FanCount;
        Rpm = new int[FanCount];
        Duty = new int[FanCount];
        ComputeBounds();
        _cfg.TargetRpm = ClampTarget(_cfg.TargetRpm);

        Mode = _cfg.ManualEnabled ? FanMode.Manual : FanMode.Auto;
        if (Mode == FanMode.Manual) ResetDutyFromModel();
        else SetAllAuto();
    }

    // ───────────────────────── 사용자 조작 ─────────────────────────

    public void ChangeTarget(int steps) => SetTarget(_cfg.TargetRpm + steps * _cfg.StepRpm);

    public void SetTarget(int rpm)
    {
        int t = ClampTarget(rpm);
        if (t == _cfg.TargetRpm && _cfg.ManualEnabled) return;
        _cfg.TargetRpm = t;
        // 목표를 바꾸면 수동 모드를 켭니다 (조작했다는 건 고정하고 싶다는 뜻)
        _cfg.ManualEnabled = true;
        _cfg.Save();
        if (Mode == FanMode.Auto) Mode = FanMode.Manual;
        if (Mode == FanMode.Manual) { ResetDutyFromModel(); ApplyManual(); }
    }

    public void SetManual(bool on)
    {
        _cfg.ManualEnabled = on;
        _cfg.Save();
        if (Mode == FanMode.SensorFault)
        {
            // 사용자가 다시 시도하면 오류 상태를 풀고 한 번 더 확인 (온도를 못 읽으면 다음 틱에 다시 막힘)
            _rpmFault = false;
            _noRpmTicks = 0;
            FaultReason = null;
            Mode = FanMode.Auto;
            if (!on || !TempValid) { SetAllAuto(); return; }
        }
        if (Mode is FanMode.Overheat or FanMode.Calibrating) return; // 복귀 시점에 반영
        if (on)
        {
            Mode = FanMode.Manual;
            ResetDutyFromModel();
            ApplyManual();
        }
        else
        {
            Mode = FanMode.Auto;
            SetAllAuto();
        }
    }

    // ───────────────────────── 주기 처리 (1초) ─────────────────────────

    public void Tick()
    {
        _tick++;
        ReadSensors();

        if (Mode == FanMode.Calibrating) return;

        // ── 센서 고장 감시: 온도를 못 읽으면 과열 보호가 불가능하므로 수동 제어 금지 ──
        if (!TempValid)
        {
            if (Mode is FanMode.Manual or FanMode.Overheat)
                EnterSensorFault("CPU 온도를 읽을 수 없어(0℃) 과열 보호가 불가능합니다. 자동 모드로 되돌렸습니다.");
            return;
        }
        if (Mode == FanMode.SensorFault)
        {
            if (!_rpmFault) RestoreAfterOverheat();
            return;
        }

        int hot = HottestC;
        if (Mode == FanMode.Overheat)
        {
            if (hot < _cfg.ResumeTempC)
            {
                RestoreAfterOverheat();
                Notify?.Invoke("온도 정상",
                    _cfg.ManualEnabled ? $"목표 {_cfg.TargetRpm} RPM으로 복귀합니다." : "자동 모드를 유지합니다.", false);
            }
            return;
        }

        if (hot >= _cfg.HighTempC && Mode == FanMode.Manual)
        {
            Mode = FanMode.Overheat;
            SetAllAuto();
            Notify?.Invoke("과열 보호",
                $"{hot}℃ 도달 — 자동 팬 제어로 전환했습니다. {_cfg.ResumeTempC}℃ 미만이 되면 복귀합니다.", true);
            return;
        }

        if (Mode == FanMode.Manual)
        {
            // 출력을 높였는데도 RPM이 계속 0이면 RPM 읽기가 안 되는 것 → 피드백 제어 불가
            bool allZero = Rpm.All(r => r == 0) && Duty.Max() >= 100;
            _noRpmTicks = allZero ? _noRpmTicks + 1 : 0;
            if (_noRpmTicks >= 10)
            {
                _rpmFault = true;
                EnterSensorFault("팬 RPM을 읽을 수 없어 목표 RPM을 맞출 수 없습니다. 자동 모드로 되돌렸습니다.");
                return;
            }
            if (_tick % 2 == 0) Correct(); // 팬 반응이 느리므로 2초마다 보정
            ApplyManual();                  // 매 틱 재적용 (EC가 값을 덮어쓰는 경우 대비)
        }
    }

    int HottestC => Math.Max(CpuTempC, GpuTempC ?? 0);

    /// <summary>CPU 온도가 그럴듯한 값인지 (0℃ 등은 드라이버 응답 없음으로 간주).</summary>
    public bool TempValid => CpuTempC is > 5 and < 125;

    bool _rpmFault;
    public string? FaultReason { get; private set; }

    void EnterSensorFault(string reason)
    {
        Mode = FanMode.SensorFault;
        FaultReason = reason;
        SetAllAuto();
        Notify?.Invoke("센서 오류", reason, true);
    }

    void ReadSensors()
    {
        for (int i = 0; i < FanCount; i++)
            Rpm[i] = _io.GetRpm(i);
        CpuTempC = _io.CpuTempC;
        if (_gpu is { Available: true } && _cfg.MonitorGpuTemp && _tick % 2 == 0)
            GpuTempC = _gpu.Read();
        else if (!_cfg.MonitorGpuTemp)
            GpuTempC = null;
        if (BatteryTempSupported && (_tick % 5 == 1 || BatteryTempC == null))
            BatteryTempC = _battery!.Read();
    }

    void RestoreAfterOverheat()
    {
        if (_cfg.ManualEnabled)
        {
            Mode = FanMode.Manual;
            ResetDutyFromModel();
            ApplyManual();
        }
        else
        {
            Mode = FanMode.Auto;
            SetAllAuto();
        }
    }

    void Correct()
    {
        for (int i = 0; i < FanCount; i++)
        {
            int err = _cfg.TargetRpm - Rpm[i];
            if (Math.Abs(err) < Deadband) continue;
            double delta = err * DutyPerRpm(i, _cfg.TargetRpm) * 0.6;
            int step = (int)Math.Round(Math.Clamp(delta, -MaxDutyStep, MaxDutyStep));
            if (step == 0) step = Math.Sign(err);
            Duty[i] = Math.Clamp(Duty[i] + step, 1, 255);
        }
    }

    void ApplyManual()
    {
        for (int i = 0; i < FanCount; i++)
            _io.SetDuty(i, Duty[i]);
    }

    public void SetAllAuto()
    {
        for (int i = 0; i < FanCount; i++)
            _io.SetAuto(i);
    }

    /// <summary>절전 복귀 후 드라이버 재초기화 및 현재 모드 재적용.</summary>
    public void OnResume()
    {
        _io.Reinitialize();
        if (Mode == FanMode.Manual) { ResetDutyFromModel(); ApplyManual(); }
        else SetAllAuto();
    }

    // ───────────────────────── 듀티 ↔ RPM 모델 ─────────────────────────

    void ResetDutyFromModel()
    {
        for (int i = 0; i < FanCount; i++)
            Duty[i] = Math.Clamp((int)Math.Round(DutyForRpm(i, _cfg.TargetRpm)), 1, 255);
    }

    List<(int duty, int rpm)> Curve(int fan) =>
        _cfg.Calibration
            .Where(p => p.Rpm.Length > fan)
            .Select(p => (p.Duty, p.Rpm[fan]))
            .OrderBy(p => p.Duty)
            .ToList();

    /// <summary>캘리브레이션 표를 선형 보간해 목표 RPM에 필요한 듀티를 추정.</summary>
    double DutyForRpm(int fan, int rpm)
    {
        var c = Curve(fan);
        if (c.Count < 2) return rpm * 255.0 / DefaultMaxRpm;
        for (int k = 1; k < c.Count; k++)
        {
            var (d0, r0) = c[k - 1];
            var (d1, r1) = c[k];
            if (rpm <= r1 && r1 > r0)
                return d0 + (double)(rpm - r0) * (d1 - d0) / (r1 - r0);
        }
        return 255;
    }

    /// <summary>목표 RPM 부근의 기울기(듀티/RPM). 피드백 보정 게인에 사용.</summary>
    double DutyPerRpm(int fan, int rpm)
    {
        const double fallback = 255.0 / DefaultMaxRpm;
        var c = Curve(fan);
        for (int k = 1; k < c.Count; k++)
        {
            var (d0, r0) = c[k - 1];
            var (d1, r1) = c[k];
            if (rpm <= r1 || k == c.Count - 1)
                return r1 - r0 > 50 ? Math.Clamp((double)(d1 - d0) / (r1 - r0), fallback / 4, fallback * 4) : fallback;
        }
        return fallback;
    }

    void ComputeBounds()
    {
        int step = _cfg.StepRpm;
        if (!IsCalibrated)
        {
            MinTarget = DefaultMinRpm;
            MaxTarget = DefaultMaxRpm;
            return;
        }
        int min = 0, max = int.MaxValue;
        for (int i = 0; i < FanCount; i++)
        {
            var c = Curve(i);
            var spinning = c.Where(p => p.rpm > 300).ToList();
            if (spinning.Count == 0) continue;
            min = Math.Max(min, spinning.First().rpm);   // 두 팬 모두 돌 수 있는 최저값
            max = Math.Min(max, c.Max(p => p.rpm));        // 두 팬 모두 도달 가능한 최고값
        }
        if (max == int.MaxValue || max <= min) { MinTarget = DefaultMinRpm; MaxTarget = DefaultMaxRpm; return; }
        MinTarget = (min + step - 1) / step * step;
        MaxTarget = max / step * step;
    }

    int ClampTarget(int rpm)
    {
        int step = _cfg.StepRpm;
        rpm = (int)Math.Round(rpm / (double)step) * step;
        return Math.Clamp(rpm, MinTarget, MaxTarget);
    }

    // ───────────────────────── 캘리브레이션 ─────────────────────────

    /// <summary>듀티를 단계별로 올리며 각 팬의 RPM을 측정합니다 (약 1분).</summary>
    public async Task<bool> CalibrateAsync(IProgress<string> progress, CancellationToken ct)
    {
        if (Mode == FanMode.Calibrating) return false;
        if (!TempValid || Mode == FanMode.SensorFault)
        {
            Notify?.Invoke("캘리브레이션 불가", "센서를 읽을 수 없습니다. '진단 정보 복사'로 상태를 확인하세요.", true);
            return false;
        }
        Mode = FanMode.Calibrating;
        int[] duties = [13, 26, 38, 51, 64, 77, 102, 128, 153, 179, 204, 230, 255];
        var points = new List<CalPoint>();
        try
        {
            for (int s = 0; s < duties.Length; s++)
            {
                int d = duties[s];
                progress.Report($"캘리브레이션 {s + 1}/{duties.Length} (듀티 {d * 100 / 255}%)");
                for (int i = 0; i < FanCount; i++) _io.SetDuty(i, d);
                await Task.Delay(s == 0 ? 7000 : 4500, ct);

                if (HottestC >= _cfg.HighTempC)
                {
                    Mode = FanMode.Overheat;
                    SetAllAuto();
                    Notify?.Invoke("캘리브레이션 중단", $"{HottestC}℃ 도달 — 열이 식은 뒤 다시 실행하세요.", true);
                    return false;
                }

                var sum = new int[FanCount];
                for (int r = 0; r < 3; r++)
                {
                    for (int i = 0; i < FanCount; i++) sum[i] += _io.GetRpm(i);
                    await Task.Delay(400, ct);
                }
                points.Add(new CalPoint { Duty = d, Rpm = sum.Select(x => x / 3).ToArray() });
            }

            _cfg.Calibration = points;
            ComputeBounds();
            _cfg.TargetRpm = ClampTarget(_cfg.TargetRpm);
            _cfg.Save();
            Notify?.Invoke("캘리브레이션 완료", $"조절 범위: {MinTarget} ~ {MaxTarget} RPM", false);
            RestoreAfterOverheat(); // 원래 모드로 복귀
            return true;
        }
        catch (OperationCanceledException)
        {
            RestoreAfterOverheat();
            return false;
        }
        catch
        {
            Mode = FanMode.Auto;
            SetAllAuto();
            throw;
        }
    }
}

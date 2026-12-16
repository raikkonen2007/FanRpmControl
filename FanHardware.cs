namespace FanRpmControl;

/// <summary>팬 하드웨어 추상화. 실제(AsusWinIO)와 데모(SimulatedFan) 구현이 있습니다.</summary>
internal interface IFanHardware : IDisposable
{
    string DllPath { get; }
    int FanCount { get; }
    int CpuTempC { get; }
    int GetRpm(int fan);
    void SetDuty(int fan, int duty);
    void SetAuto(int fan);
    void Reinitialize();
}

/// <summary>
/// 하드웨어 없이 UI를 확인하기 위한 가상 팬 (실행 인자 --demo).
/// 듀티에 비례한 RPM으로 서서히 수렴하고, 팬마다 특성이 조금 다릅니다.
/// </summary>
internal sealed class SimulatedFan : IFanHardware
{
    readonly double[] _rpm = [2600, 2750];
    readonly int[] _duty = [0, 0];
    readonly double[] _maxRpm = [5600, 5300];
    readonly Random _rnd = new(1);

    public string DllPath => "(demo)";
    public int FanCount => 2;
    public int CpuTempC => 52 + (int)(_rnd.NextDouble() * 4);

    public int GetRpm(int fan)
    {
        // 자동 모드면 2,600 근처, 수동이면 듀티 비례 (저속 구간은 비선형)
        double goal = _duty[fan] == 0 ? 2600 + fan * 150
                    : _duty[fan] < 20 ? 0
                    : _maxRpm[fan] * Math.Pow(_duty[fan] / 255.0, 0.8);
        _rpm[fan] += (goal - _rpm[fan]) * 0.25;
        return (int)(_rpm[fan] + _rnd.Next(-15, 16));
    }

    public void SetDuty(int fan, int duty) => _duty[fan] = Math.Clamp(duty, 1, 255);
    public void SetAuto(int fan) => _duty[fan] = 0;
    public void Reinitialize() { }
    public void Dispose() { }
}

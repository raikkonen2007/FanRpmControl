using System.Diagnostics;
using Microsoft.Win32;

namespace FanRpmControl;

internal sealed class TrayApp : ApplicationContext
{
    const int HK_UP = 1, HK_DOWN = 2, HK_TOGGLE = 3;
    const string TaskName = "FanRpmControl";

    readonly IFanHardware _io;
    readonly MainForm _form;
    readonly GpuTemp _gpu;
    readonly FanController _ctl;
    readonly NotifyIcon _tray;
    readonly System.Windows.Forms.Timer _timer;
    readonly HotkeyWindow _hotkeys;
    readonly TrayWheelHook _wheel;
    readonly SynchronizationContext _ui;

    readonly ToolStripMenuItem _miStatus, _miManual, _miStartup, _miCalibrate;
    CancellationTokenSource? _calCts;
    string? _calStatus;
    Icon? _currentIcon;
    DateTime _showTargetUntil;
    int _lastShownTarget = -1;
    bool _shuttingDown;

    public TrayApp(bool demo, bool startMinimized)
    {
        _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        AppConfig.Demo = demo;
        var cfg = AppConfig.Load();
        _io = demo ? new SimulatedFan() : new AsusWinIO();
        _gpu = new GpuTemp();
        _ctl = new FanController(_io, _gpu, new BatteryTemp(), cfg);
        _ctl.Notify += (title, text, warn) =>
            _tray?.ShowBalloonTip(3000, title, text, warn ? ToolTipIcon.Warning : ToolTipIcon.Info);

        // ── 메뉴 ──
        var menu = new ContextMenuStrip();
        _miStatus = new ToolStripMenuItem { Enabled = false };
        var miOpen = new ToolStripMenuItem("창 열기", null, (_, _) => _form!.ShowAndActivate())
            { Font = new Font(menu.Font, FontStyle.Bold) };
        _miManual = new ToolStripMenuItem("목표 RPM 고정 (Ctrl+Alt+A)", null, (_, _) => ToggleManual());
        var miUp = new ToolStripMenuItem($"+{cfg.StepRpm} RPM (Ctrl+Alt+↑)", null, (_, _) => Step(+1));
        var miDown = new ToolStripMenuItem($"-{cfg.StepRpm} RPM (Ctrl+Alt+↓)", null, (_, _) => Step(-1));
        var miSet = new ToolStripMenuItem("목표 RPM 직접 입력...", null, (_, _) => PromptTarget());
        _miCalibrate = new ToolStripMenuItem("캘리브레이션 실행 (약 1분)", null, (_, _) => ToggleCalibration());
        _miStartup = new ToolStripMenuItem("Windows 시작 시 실행", null, (_, _) => ToggleStartup());
        var miExit = new ToolStripMenuItem("종료 (자동 모드로 복원)", null, (_, _) => ExitThread());
        menu.Items.AddRange([
            miOpen, _miStatus, new ToolStripSeparator(),
            _miManual, miUp, miDown, miSet, new ToolStripSeparator(),
            _miCalibrate, _miStartup, new ToolStripSeparator(),
            miExit,
        ]);
        menu.Opening += (_, _) => RefreshMenu();

        _tray = new NotifyIcon { ContextMenuStrip = menu, Visible = true, Text = "FanRpmControl" };
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) _form!.ShowAndActivate(); };

        // ── 입력 ──
        _hotkeys = new HotkeyWindow();
        bool hkOk = _hotkeys.Register(HK_UP, HotkeyWindow.MOD_CONTROL | HotkeyWindow.MOD_ALT, Keys.Up)
                  & _hotkeys.Register(HK_DOWN, HotkeyWindow.MOD_CONTROL | HotkeyWindow.MOD_ALT, Keys.Down)
                  & _hotkeys.Register(HK_TOGGLE,
                        HotkeyWindow.MOD_CONTROL | HotkeyWindow.MOD_ALT | HotkeyWindow.MOD_NOREPEAT, Keys.A);
        _hotkeys.HotkeyPressed += id =>
        {
            if (id == HK_UP) Step(+1);
            else if (id == HK_DOWN) Step(-1);
            else if (id == HK_TOGGLE) ToggleManual();
        };

        _wheel = new TrayWheelHook(_tray);
        _wheel.Wheel += dir => Step(dir);

        // ── 절전/세션 ──
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionEnding += OnSessionEnding;

        // ── 메인 창 ──
        _form = new MainForm(_ctl, this, IconRenderer.Render("F", Color.SteelBlue));
        if (demo) _form.Text += "  [데모 모드 — 실제 팬 제어 안 함]";

        // ── 주기 처리 ──
        _timer = new System.Windows.Forms.Timer { Interval = 1000 };
        _timer.Tick += (_, _) => OnTick();
        _timer.Start();
        OnTick();

        var notes = new List<string>();
        if (!hkOk) notes.Add("일부 단축키 등록 실패 (다른 프로그램이 사용 중)");
        if (!_wheel.Active) notes.Add("트레이 휠 조작을 사용할 수 없음");
        if (!_ctl.IsCalibrated) notes.Add("메뉴에서 '캘리브레이션 실행'을 한 번 해 주세요");
        if (!startMinimized) _form.Show();
        if (notes.Count > 0)
            _tray.ShowBalloonTip(5000, "FanRpmControl", string.Join("\n", notes), ToolTipIcon.Info);
    }

    // ───────────────────────── 조작 ─────────────────────────

    public void OnUserChanged()
    {
        _showTargetUntil = _ctl.ManualEnabled ? DateTime.UtcNow.AddSeconds(1.5) : default;
        UpdateUi();
    }

    public void ShowDiagnostics()
    {
        string text = Diagnostics.Collect(_io, _ctl);
        try { Clipboard.SetText(text); } catch { }
        MessageBox.Show(text + "\n(클립보드에 복사되었습니다. 채팅에 붙여넣어 주세요.)",
            "진단 정보", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    public void ShowHint(string title, string text) =>
        _tray.ShowBalloonTip(3000, title, text, ToolTipIcon.Info);

    void Step(int dir)
    {
        if (_ctl.Mode == FanMode.Calibrating) return;
        _ctl.ChangeTarget(dir);
        _showTargetUntil = DateTime.UtcNow.AddSeconds(1.5);
        UpdateUi();
    }

    void ToggleManual()
    {
        if (_ctl.Mode == FanMode.Calibrating) return;
        _ctl.SetManual(!_ctl.ManualEnabled);
        _showTargetUntil = _ctl.ManualEnabled ? DateTime.UtcNow.AddSeconds(1.5) : default;
        _tray.ShowBalloonTip(1500, "FanRpmControl",
            _ctl.ManualEnabled ? $"목표 {_ctl.TargetRpm} RPM 고정" : "자동 모드 (EC 제어)", ToolTipIcon.None);
        UpdateUi();
    }

    void PromptTarget()
    {
        using var dlg = new TargetDialog(_ctl.TargetRpm, _ctl.MinTarget, _ctl.MaxTarget, _ctl.Config.StepRpm);
        if (dlg.ShowDialog() == DialogResult.OK)
        {
            _ctl.SetTarget(dlg.Value);
            _showTargetUntil = DateTime.UtcNow.AddSeconds(1.5);
            UpdateUi();
        }
    }

    public async void ToggleCalibration()
    {
        if (_calCts != null) { _calCts.Cancel(); return; }
        var ok = MessageBox.Show(
            "약 1분 동안 팬 속도를 낮은 단계부터 최대까지 바꾸며 측정합니다.\n" +
            "정확도를 위해 무거운 작업은 잠시 멈춰 주세요.\n\n시작할까요?",
            "캘리브레이션", MessageBoxButtons.OKCancel, MessageBoxIcon.Information);
        if (ok != DialogResult.OK) return;

        _calCts = new CancellationTokenSource();
        try
        {
            await _ctl.CalibrateAsync(new Progress<string>(s => { _calStatus = s; UpdateUi(); }), _calCts.Token);
        }
        catch (Exception ex)
        {
            MessageBox.Show("캘리브레이션 오류: " + ex.Message, "FanRpmControl",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _calCts.Dispose();
            _calCts = null;
            _calStatus = null;
            UpdateUi();
        }
    }

    void ToggleStartup() => SetStartup(!IsStartupRegistered());

    public void SetStartup(bool enable)
    {
        try
        {
            if (!enable)
            {
                RunSchtasks($"/Delete /TN \"{TaskName}\" /F");
            }
            else
            {
                // 관리자 권한 앱은 시작프로그램(Run 키)에서 UAC에 막히므로 작업 스케줄러 사용
                string exe = Environment.ProcessPath!;
                RunSchtasks($"/Create /TN \"{TaskName}\" /TR \"\\\"{exe}\\\" --minimized\" /SC ONLOGON /RL HIGHEST /DELAY 0000:10 /F");
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show("시작 프로그램 설정 실패: " + ex.Message, "FanRpmControl",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    public static bool IsStartupRegistered() => RunSchtasks($"/Query /TN \"{TaskName}\"", throwOnError: false) == 0;

    static int RunSchtasks(string args, bool throwOnError = true)
    {
        using var p = Process.Start(new ProcessStartInfo("schtasks.exe", args)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        })!;
        string err = p.StandardError.ReadToEnd();
        p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        if (throwOnError && p.ExitCode != 0) throw new InvalidOperationException(err.Trim());
        return p.ExitCode;
    }

    // ───────────────────────── 이벤트 ─────────────────────────

    void OnTick()
    {
        try
        {
            _ctl.Tick();
        }
        catch (Exception ex)
        {
            EmergencyAuto();
            _timer.Stop();
            MessageBox.Show("팬 제어 중 오류가 발생해 자동 모드로 되돌리고 종료합니다.\n\n" + ex.Message,
                "FanRpmControl", MessageBoxButtons.OK, MessageBoxIcon.Error);
            ExitThread();
            return;
        }
        UpdateUi();
    }

    void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        _ui.Post(_ =>
        {
            if (_shuttingDown) return;
            try
            {
                if (e.Mode == PowerModes.Suspend) { _timer.Stop(); _ctl.SetAllAuto(); }
                else if (e.Mode == PowerModes.Resume) { _ctl.OnResume(); _timer.Start(); }
            }
            catch { /* 다음 틱에서 재시도 */ _timer.Start(); }
        }, null);
    }

    void OnSessionEnding(object? sender, SessionEndingEventArgs e) => EmergencyAuto();

    // ───────────────────────── 표시 ─────────────────────────

    void UpdateUi()
    {
        var mode = _ctl.Mode;
        bool showTarget = DateTime.UtcNow < _showTargetUntil && mode == FanMode.Manual;
        int avgRpm = _ctl.Rpm.Length > 0 ? (int)_ctl.Rpm.Average() : 0;
        int shown = showTarget ? _ctl.TargetRpm : avgRpm;
        Color color = showTarget ? Color.Gold : mode switch
        {
            FanMode.Manual => Color.White,
            FanMode.Overheat or FanMode.SensorFault => Color.OrangeRed,
            FanMode.Calibrating => Color.MediumPurple,
            _ => Color.LightSkyBlue,
        };
        int key = shown / 100 * 10 + (int)mode + (showTarget ? 100000 : 0);
        if (key != _lastShownTarget)
        {
            _lastShownTarget = key;
            var old = _currentIcon;
            _currentIcon = IconRenderer.Render((shown / 100).ToString(), color);
            _tray.Icon = _currentIcon;
            old?.Dispose();
        }

        string modeText = mode switch
        {
            FanMode.Manual => $"고정 {_ctl.TargetRpm}",
            FanMode.Overheat => "과열보호(자동)",
            FanMode.Calibrating => "캘리브레이션 중",
            FanMode.SensorFault => "센서 오류(자동)",
            _ => "자동",
        };
        string fans = string.Join(" / ", _ctl.Rpm);
        string temps = $"CPU {_ctl.CpuTempC}℃" + (_ctl.GpuTempC is int g ? $" GPU {g}℃" : "") + (_ctl.BatteryTempC is double b ? $" 배터리 {b:0}℃" : "");
        string tip = $"팬: {modeText}\n실제 RPM: {fans}\n{temps}";
        if (_calStatus != null) tip = _calStatus + "\n" + tip;
        _tray.Text = tip.Length > 127 ? tip[..127] : tip;
        if (_form is { Visible: true }) _form.RefreshView(_calStatus);
    }

    void RefreshMenu()
    {
        _miStatus.Text = $"목표 {_ctl.TargetRpm} RPM · 실제 {string.Join(" / ", _ctl.Rpm)} · " +
                         $"범위 {_ctl.MinTarget}~{_ctl.MaxTarget}" + (_ctl.IsCalibrated ? "" : " (미보정)");
        _miManual.Checked = _ctl.ManualEnabled;
        _miCalibrate.Text = _calCts != null ? "캘리브레이션 취소" : "캘리브레이션 실행 (약 1분)";
        _miStartup.Checked = IsStartupRegistered();
    }

    // ───────────────────────── 종료 ─────────────────────────

    /// <summary>어떤 경로로 종료되든 팬을 EC 자동 제어로 되돌립니다.</summary>
    public void EmergencyAuto()
    {
        try { _ctl.SetAllAuto(); } catch { }
    }

    protected override void ExitThreadCore()
    {
        if (!_shuttingDown)
        {
            _shuttingDown = true;
            _calCts?.Cancel();
            _timer.Stop();
            EmergencyAuto();
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            SystemEvents.SessionEnding -= OnSessionEnding;
            _wheel.Dispose();
            _form.CloseForExit();
            _form.Dispose();
            _hotkeys.Dispose();
            _tray.Visible = false;
            _tray.Dispose();
            _currentIcon?.Dispose();
            _gpu.Dispose();
            _io.Dispose();
        }
        base.ExitThreadCore();
    }
}

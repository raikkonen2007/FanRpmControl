namespace FanRpmControl;

/// <summary>
/// 메인 창: 왼쪽 = 팬 상태와 제어, 오른쪽 = 센서와 설정.
/// 닫기(X)를 누르면 숨기고 트레이에서 계속 실행합니다.
/// </summary>
internal sealed class MainForm : Form
{
    readonly FanController _ctl;
    readonly TrayApp _app;

    readonly Label[] _fanRpm;
    readonly ProgressBar[] _fanBar;
    readonly RadioButton _rbAuto, _rbCustom;
    readonly NumericUpDown _numTarget;
    readonly TrackBar _track;
    readonly Button _btnMinus, _btnPlus;
    readonly Label _lblRange, _lblState;
    readonly ListView _sensors;
    readonly NumericUpDown _numHigh, _numResume;
    readonly CheckBox _chkGpu, _chkStartup;
    readonly Button _btnCalibrate;
    readonly Label _lblStatus;

    bool _updating;
    bool _allowClose;
    bool _hideHintShown;

    public MainForm(FanController ctl, TrayApp app, Icon appIcon)
    {
        _ctl = ctl;
        _app = app;

        Text = "FanRpmControl — ASUS TUF 팬 제어";
        Icon = appIcon;
        // 96 DPI 기준으로 배치하고, 화면 배율(125%, 150% 등)에 맞춰 자동 확대
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        // 한국어 Windows에서는 '맑은 고딕'이 됩니다
        Font = new Font(SystemFonts.MessageBoxFont?.FontFamily ?? FontFamily.GenericSansSerif, 9f);
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(720, 440);
        MinimumSize = new Size(680, 440);
        Padding = new Padding(10);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(root);

        // ───────── 왼쪽: 팬 ─────────
        var gbFans = new GroupBox { Text = "팬", Dock = DockStyle.Fill, Padding = new Padding(10) };
        var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1 };
        left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        gbFans.Controls.Add(left);
        root.Controls.Add(gbFans, 0, 0);

        _fanRpm = new Label[ctl.FanCount];
        _fanBar = new ProgressBar[ctl.FanCount];
        for (int i = 0; i < ctl.FanCount; i++)
        {
            var row = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Top, AutoSize = true, Margin = new Padding(0, 0, 0, 6) };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.Controls.Add(new Label
            {
                Text = $"팬 {i + 1}",
                Font = new Font(Font, FontStyle.Bold),
                AutoSize = true,
                Anchor = AnchorStyles.Left | AnchorStyles.Bottom,
            }, 0, 0);
            _fanRpm[i] = new Label
            {
                Text = "— RPM",
                Font = new Font(Font.FontFamily, 15f, FontStyle.Bold),
                AutoSize = true,
                Anchor = AnchorStyles.Right,
            };
            row.Controls.Add(_fanRpm[i], 1, 0);
            _fanBar[i] = new ProgressBar { Dock = DockStyle.Fill, Height = 10, Maximum = 1000, Style = ProgressBarStyle.Continuous };
            row.Controls.Add(_fanBar[i], 0, 1);
            row.SetColumnSpan(_fanBar[i], 2);
            left.Controls.Add(row);
        }

        left.Controls.Add(new Label { Height = 1, Dock = DockStyle.Top, BorderStyle = BorderStyle.Fixed3D, Margin = new Padding(0, 6, 0, 8) });
        left.Controls.Add(new Label { Text = "제어 방식 (두 팬 공통)", AutoSize = true, Font = new Font(Font, FontStyle.Bold) });

        _rbAuto = new RadioButton { Text = "자동 — 노트북 기본 제어", AutoSize = true };
        _rbCustom = new RadioButton { Text = "고정 RPM", AutoSize = true };
        _rbAuto.CheckedChanged += (_, _) => { if (!_updating && _rbAuto.Checked) { _ctl.SetManual(false); Changed(); } };
        _rbCustom.CheckedChanged += (_, _) => { if (!_updating && _rbCustom.Checked) { _ctl.SetManual(true); Changed(); } };
        left.Controls.Add(_rbAuto);
        left.Controls.Add(_rbCustom);

        var ctrlRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(18, 2, 0, 0) };
        _btnMinus = new Button { Text = $"−{ctl.Config.StepRpm}", AutoSize = true };
        _btnPlus = new Button { Text = $"+{ctl.Config.StepRpm}", AutoSize = true };
        _numTarget = new NumericUpDown { Width = 90, Increment = ctl.Config.StepRpm, TextAlign = HorizontalAlignment.Right };
        _btnMinus.Click += (_, _) => { _ctl.ChangeTarget(-1); Changed(); };
        _btnPlus.Click += (_, _) => { _ctl.ChangeTarget(+1); Changed(); };
        _numTarget.ValueChanged += (_, _) => { if (!_updating) { _ctl.SetTarget((int)_numTarget.Value); Changed(); } };
        ctrlRow.Controls.AddRange([
            _btnMinus, _numTarget,
            new Label { Text = "RPM", AutoSize = true, Anchor = AnchorStyles.Left, Padding = new Padding(0, 6, 0, 0) },
            _btnPlus,
        ]);
        left.Controls.Add(ctrlRow);

        _track = new TrackBar { Dock = DockStyle.Top, TickStyle = TickStyle.BottomRight, Margin = new Padding(14, 0, 0, 0) };
        _track.ValueChanged += (_, _) => { if (!_updating) { _ctl.SetTarget(_track.Value * _ctl.Config.StepRpm); Changed(); } };
        left.Controls.Add(_track);

        _lblRange = new Label { AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(18, 0, 0, 4) };
        left.Controls.Add(_lblRange);
        _lblState = new Label { AutoSize = true, ForeColor = Color.Firebrick, Font = new Font(Font, FontStyle.Bold) };
        left.Controls.Add(_lblState);

        // ───────── 오른쪽: 센서 + 설정 ─────────
        var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(right, 1, 0);

        var gbSensors = new GroupBox { Text = "센서", Dock = DockStyle.Fill, Padding = new Padding(8) };
        _sensors = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            BorderStyle = BorderStyle.None,
        };
        _sensors.Columns.Add("항목", 170);
        _sensors.Columns.Add("값", 100, HorizontalAlignment.Right);
        _sensors.Items.Add(new ListViewItem(["CPU 온도", "—"]));
        _sensors.Items.Add(new ListViewItem(["그래픽카드(GPU) 온도", "—"]));
        _sensors.Items.Add(new ListViewItem(["배터리 온도", "—"]));
        for (int i = 0; i < ctl.FanCount; i++)
            _sensors.Items.Add(new ListViewItem([$"팬 {i + 1} 출력(듀티)", "—"]));
        gbSensors.Controls.Add(_sensors);
        right.Controls.Add(gbSensors, 0, 0);

        var gbSettings = new GroupBox { Text = "설정", Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(8) };
        var settings = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true };
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        settings.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _numHigh = new NumericUpDown { Minimum = 60, Maximum = 100, Width = 60 };
        _numResume = new NumericUpDown { Minimum = 40, Maximum = 95, Width = 60 };
        _numHigh.ValueChanged += (_, _) => ApplyTempSettings();
        _numResume.ValueChanged += (_, _) => ApplyTempSettings();
        settings.Controls.Add(new Label { Text = "과열 보호 시작 (℃)", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        settings.Controls.Add(_numHigh, 1, 0);
        settings.Controls.Add(new Label { Text = "고정 RPM 복귀 (℃ 미만)", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        settings.Controls.Add(_numResume, 1, 1);

        _chkGpu = new CheckBox { Text = "GPU 온도 감시 (배터리 소모 ↑)", AutoSize = true };
        _chkGpu.CheckedChanged += (_, _) =>
        {
            if (_updating) return;
            _ctl.Config.MonitorGpuTemp = _chkGpu.Checked;
            _ctl.Config.Save();
        };
        settings.Controls.Add(_chkGpu, 0, 2);
        settings.SetColumnSpan(_chkGpu, 2);

        _chkStartup = new CheckBox { Text = "Windows 시작 시 실행 (트레이로)", AutoSize = true };
        _chkStartup.CheckedChanged += (_, _) =>
        {
            if (_updating) return;
            _app.SetStartup(_chkStartup.Checked);
            _updating = true;
            _chkStartup.Checked = TrayApp.IsStartupRegistered();
            _updating = false;
        };
        settings.Controls.Add(_chkStartup, 0, 3);
        settings.SetColumnSpan(_chkStartup, 2);

        _btnCalibrate = new Button { AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
        _btnCalibrate.Click += (_, _) => _app.ToggleCalibration();
        var btnDiag = new Button { Text = "진단 정보 복사", AutoSize = true, Margin = new Padding(6, 6, 0, 0) };
        btnDiag.Click += (_, _) => _app.ShowDiagnostics();
        var btnRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        btnRow.Controls.AddRange([_btnCalibrate, btnDiag]);
        settings.Controls.Add(btnRow, 0, 4);
        settings.SetColumnSpan(btnRow, 2);

        gbSettings.Controls.Add(settings);
        right.Controls.Add(gbSettings, 0, 1);

        // ───────── 하단 상태줄 ─────────
        _lblStatus = new Label { AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(3, 6, 3, 0) };
        root.Controls.Add(_lblStatus, 0, 1);
        root.SetColumnSpan(_lblStatus, 2);

        LoadSettingsIntoControls();
        RefreshView(null);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        // ListView 열 너비는 자동 확대되지 않으므로 배율에 맞춰 직접 조정
        _sensors.AutoResizeColumn(0, ColumnHeaderAutoResizeStyle.ColumnContent);
        _sensors.Columns[0].Width += LogicalToDeviceUnits(16);
        _sensors.Columns[1].Width = LogicalToDeviceUnits(100);
    }

    void LoadSettingsIntoControls()
    {
        _updating = true;
        _numHigh.Value = Math.Clamp(_ctl.Config.HighTempC, 60, 100);
        _numResume.Value = Math.Clamp(_ctl.Config.ResumeTempC, 40, 95);
        _chkGpu.Checked = _ctl.Config.MonitorGpuTemp;
        _chkStartup.Checked = TrayApp.IsStartupRegistered();
        _updating = false;
    }

    void ApplyTempSettings()
    {
        if (_updating) return;
        int high = (int)_numHigh.Value;
        int resume = (int)_numResume.Value;
        if (resume > high - 5)
        {
            // 복귀 온도는 시작 온도보다 최소 5℃ 낮게 유지 (경계에서 깜빡임 방지)
            resume = high - 5;
            _updating = true;
            _numResume.Value = Math.Clamp(resume, 40, 95);
            _updating = false;
        }
        _ctl.Config.HighTempC = high;
        _ctl.Config.ResumeTempC = resume;
        _ctl.Config.Save();
    }

    void Changed() => _app.OnUserChanged();

    /// <summary>센서 값과 컨트롤 상태 갱신. TrayApp이 매 초 호출합니다.</summary>
    public void RefreshView(string? calStatus)
    {
        if (IsDisposed) return;
        _updating = true;
        try
        {
            var mode = _ctl.Mode;
            int step = _ctl.Config.StepRpm;
            int barMax = Math.Max(_ctl.MaxTarget, 1000);
            for (int i = 0; i < _ctl.FanCount; i++)
            {
                _fanRpm[i].Text = $"{_ctl.Rpm[i]:N0} RPM";
                _fanBar[i].Value = Math.Clamp(_ctl.Rpm[i] * 1000 / barMax, 0, 1000);
            }

            bool busy = mode == FanMode.Calibrating;
            _rbAuto.Checked = !_ctl.ManualEnabled;
            _rbCustom.Checked = _ctl.ManualEnabled;
            _rbAuto.Enabled = _rbCustom.Enabled = !busy;
            bool editable = !busy;
            _numTarget.Enabled = _track.Enabled = _btnMinus.Enabled = _btnPlus.Enabled = editable;

            _numTarget.Minimum = _ctl.MinTarget;
            _numTarget.Maximum = _ctl.MaxTarget;
            _numTarget.Value = Math.Clamp(_ctl.TargetRpm, _ctl.MinTarget, _ctl.MaxTarget);
            _track.Minimum = _ctl.MinTarget / step;
            _track.Maximum = _ctl.MaxTarget / step;
            _track.TickFrequency = 5;
            _track.LargeChange = 5;
            _track.SmallChange = 1;
            if (!_track.Capture) _track.Value = Math.Clamp(_ctl.TargetRpm / step, _track.Minimum, _track.Maximum);

            _lblRange.Text = $"조절 범위 {_ctl.MinTarget:N0} ~ {_ctl.MaxTarget:N0} RPM" +
                             (_ctl.IsCalibrated ? "" : " (추정, 캘리브레이션 권장)");

            _lblState.Text = mode switch
            {
                FanMode.Overheat => $"⚠ 과열 보호 중 — {_ctl.Config.ResumeTempC}℃ 미만이 되면 고정 RPM으로 복귀",
                FanMode.Calibrating => calStatus ?? "캘리브레이션 중...",
                FanMode.SensorFault => "⚠ " + (_ctl.FaultReason ?? "센서 오류"),
                _ => "",
            };
            _lblState.MaximumSize = new Size(_lblRange.Parent!.ClientSize.Width - 10, 0);
            _lblState.ForeColor = mode is FanMode.Overheat or FanMode.SensorFault ? Color.Firebrick : Color.MediumPurple;

            _sensors.BeginUpdate();
            _sensors.Items[0].SubItems[1].Text = $"{_ctl.CpuTempC} ℃";
            _sensors.Items[1].SubItems[1].Text = _ctl.GpuTempC is int g ? $"{g} ℃"
                                                 : _ctl.Config.MonitorGpuTemp ? "읽을 수 없음" : "감시 꺼짐";
            _sensors.Items[2].SubItems[1].Text = _ctl.BatteryTempC is double b ? $"{b:0.0} ℃"
                                                 : _ctl.BatteryTempSupported ? "—" : "지원 안 됨";
            for (int i = 0; i < _ctl.FanCount; i++)
                _sensors.Items[3 + i].SubItems[1].Text = mode == FanMode.Manual || mode == FanMode.Calibrating
                    ? $"{_ctl.Duty[i] * 100 / 255}%"
                    : "자동";
            _sensors.EndUpdate();

            _btnCalibrate.Text = busy ? "캘리브레이션 취소" : "캘리브레이션 실행 (약 1분)";

            string modeText = mode switch
            {
                FanMode.Manual => $"고정 {_ctl.TargetRpm:N0} RPM",
                FanMode.Overheat => "과열 보호 (자동)",
                FanMode.Calibrating => "캘리브레이션 중",
                FanMode.SensorFault => "센서 오류 (자동)",
                _ => "자동",
            };
            _lblStatus.Text = $"상태: {modeText}   ·   단축키 Ctrl+Alt+↑/↓ (±{step}), Ctrl+Alt+A (자동/고정)   ·   창을 닫아도 트레이에서 계속 실행";
        }
        finally
        {
            _updating = false;
        }
    }

    public void ShowAndActivate()
    {
        if (!Visible) Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        LoadSettingsIntoControls();
        Activate();
    }

    public void CloseForExit()
    {
        _allowClose = true;
        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_allowClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            if (!_hideHintShown)
            {
                _hideHintShown = true;
                _app.ShowHint("FanRpmControl", "트레이에서 계속 실행 중입니다. 완전히 끄려면 트레이 아이콘 → 종료.");
            }
            return;
        }
        base.OnFormClosing(e);
    }
}

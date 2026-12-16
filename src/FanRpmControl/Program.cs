namespace FanRpmControl;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        using var mutex = new Mutex(true, @"Local\FanRpmControl_SingleInstance", out bool created);
        if (!created)
        {
            MessageBox.Show("FanRpmControl이 이미 실행 중입니다 (트레이 확인).", "FanRpmControl");
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

        TrayApp app;
        try
        {
            app = new TrayApp(
                demo: args.Contains("--demo", StringComparer.OrdinalIgnoreCase),
                startMinimized: args.Contains("--minimized", StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception ex)
        {
            MessageBox.Show("시작할 수 없습니다.\n\n" + ex.Message, "FanRpmControl",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        // 어떤 식으로 끝나든 팬을 자동 모드로 되돌림
        Application.ThreadException += (_, e) =>
        {
            app.EmergencyAuto();
            MessageBox.Show("예기치 않은 오류로 종료합니다. 팬은 자동 모드로 되돌렸습니다.\n\n" + e.Exception.Message,
                "FanRpmControl", MessageBoxButtons.OK, MessageBoxIcon.Error);
            app.ExitThread();
        };
        AppDomain.CurrentDomain.UnhandledException += (_, _) => app.EmergencyAuto();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => app.EmergencyAuto();

        Application.Run(app);
    }
}

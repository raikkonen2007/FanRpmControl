using System.Reflection;
using System.Runtime.InteropServices;

namespace FanRpmControl;

/// <summary>전역 단축키를 받기 위한 숨은 창.</summary>
internal sealed class HotkeyWindow : NativeWindow, IDisposable
{
    const int WM_HOTKEY = 0x0312;
    public const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_NOREPEAT = 0x4000;
    readonly List<int> _ids = [];

    public event Action<int>? HotkeyPressed;

    public HotkeyWindow() => CreateHandle(new CreateParams());

    public bool Register(int id, uint modifiers, Keys key)
    {
        if (!RegisterHotKey(Handle, id, modifiers, (uint)key)) return false;
        _ids.Add(id);
        return true;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_HOTKEY) HotkeyPressed?.Invoke((int)m.WParam);
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        foreach (var id in _ids) UnregisterHotKey(Handle, id);
        DestroyHandle();
    }

    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}

/// <summary>
/// 트레이 아이콘 위에서 굴린 마우스 휠을 잡기 위한 저수준 마우스 훅.
/// (Windows는 트레이 아이콘에 휠 메시지를 보내지 않으므로 훅으로 직접 감지)
/// </summary>
internal sealed class TrayWheelHook : IDisposable
{
    const int WH_MOUSE_LL = 14, WM_MOUSEWHEEL = 0x020A;

    delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

    readonly LowLevelMouseProc _proc; // GC 방지용 참조 유지
    readonly IntPtr _hook;
    readonly IntPtr _iconHwnd;
    readonly uint _iconId;
    int _accum;

    /// <summary>+1 = 위로 한 칸, -1 = 아래로 한 칸</summary>
    public event Action<int>? Wheel;

    public bool Active => _hook != IntPtr.Zero;

    public TrayWheelHook(NotifyIcon icon)
    {
        _proc = HookProc;
        if (!TryGetIconIdentity(icon, out _iconHwnd, out _iconId)) return;
        _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(null), 0);
    }

    /// <summary>WinForms NotifyIcon 내부의 창 핸들과 아이콘 ID를 리플렉션으로 꺼냅니다.</summary>
    static bool TryGetIconIdentity(NotifyIcon icon, out IntPtr hwnd, out uint id)
    {
        hwnd = IntPtr.Zero; id = 0;
        const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;
        var t = typeof(NotifyIcon);
        var winField = t.GetField("_window", F) ?? t.GetField("window", F);
        var idField = t.GetField("_id", F) ?? t.GetField("id", F);
        if (winField?.GetValue(icon) is not NativeWindow w || idField?.GetValue(icon) is not { } idObj) return false;
        hwnd = w.Handle;
        id = Convert.ToUInt32(idObj);
        return hwnd != IntPtr.Zero;
    }

    IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && wParam == WM_MOUSEWHEEL)
        {
            var info = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
            var nid = new NOTIFYICONIDENTIFIER
            {
                cbSize = (uint)Marshal.SizeOf<NOTIFYICONIDENTIFIER>(),
                hWnd = _iconHwnd,
                uID = _iconId,
            };
            if (Shell_NotifyIconGetRect(ref nid, out var rc) == 0 &&
                info.pt.X >= rc.Left && info.pt.X < rc.Right &&
                info.pt.Y >= rc.Top && info.pt.Y < rc.Bottom)
            {
                _accum += (short)((info.mouseData >> 16) & 0xFFFF);
                while (Math.Abs(_accum) >= 120)
                {
                    int dir = Math.Sign(_accum);
                    _accum -= dir * 120;
                    Wheel?.Invoke(dir);
                }
                return 1; // 휠 이벤트를 다른 창으로 넘기지 않음
            }
            _accum = 0;
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook);
    }

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData, flags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    struct NOTIFYICONIDENTIFIER { public uint cbSize; public IntPtr hWnd; public uint uID; public Guid guidItem; }

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hhk);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string? name);
    [DllImport("shell32.dll")] static extern int Shell_NotifyIconGetRect(ref NOTIFYICONIDENTIFIER identifier, out RECT iconLocation);
}

/// <summary>숫자를 그린 트레이 아이콘 생성.</summary>
internal static class IconRenderer
{
    public static Icon Render(string text, Color color)
    {
        int size = Math.Max(16, SystemInformation.SmallIconSize.Width);
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            float em = size * (text.Length <= 2 ? 0.78f : 0.58f);
            SizeF sz;
            Font font;
            while (true)
            {
                font = new Font("Segoe UI", em, FontStyle.Bold, GraphicsUnit.Pixel);
                sz = g.MeasureString(text, font, PointF.Empty, StringFormat.GenericTypographic);
                if (sz.Width <= size || em < 6) break;
                font.Dispose();
                em -= 1;
            }
            using (font)
            using (var brush = new SolidBrush(color))
            {
                g.DrawString(text, font, brush,
                    (size - sz.Width) / 2f, (size - sz.Height) / 2f, StringFormat.GenericTypographic);
            }
        }
        IntPtr h = bmp.GetHicon();
        try { return (Icon)Icon.FromHandle(h).Clone(); }
        finally { DestroyIcon(h); }
    }

    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
}

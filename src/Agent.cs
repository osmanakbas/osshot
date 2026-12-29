using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace osshot;

/// <summary>Talks to the resident native part (agent/agent.cpp). Constants and layout must match it.</summary>
public static class Agent
{
    const int Keys = 0x8002, Cmd = 0x8003, Ready = 0x8004, RecentClosedMsg = 0x8005;
    const string RegKey = @"Software\osshot";
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string? cls, string? title);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
    static IntPtr Window => FindWindow("osshot.Agent", null);

    public static void RequestCapture() { Native.AllowSetForegroundWindow(-1); PostMessage(Window, Cmd, 1, 0); }
    public static void RecentClosed() => PostMessage(Window, RecentClosedMsg, 0, 0);
    public static void SuspendKeys() => SendMessage(Window, Keys, 1, 0);
    /// <summary>Re-reads and registers the hotkeys; bit 0: capture is taken, bit 1: recent is taken.</summary>
    public static int ReloadKeys() => (int)SendMessage(Window, Keys, 0, 0);

    public static Hotkey ReadKey(string name, Key fallback)
    {
        using var k = Registry.CurrentUser.OpenSubKey(RegKey);
        return k?.GetValue(name) is int v
            ? new Hotkey((ModifierKeys)(v >> 16), KeyInterop.KeyFromVirtualKey(v & 0xFFFF))
            : new Hotkey(ModifierKeys.Control | ModifierKeys.Alt, fallback);
    }

    public static void WriteKey(string name, Hotkey h)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RegKey);
        k.SetValue(name, (int)h.Modifiers << 16 | KeyInterop.VirtualKeyFromKey(h.Key), RegistryValueKind.DWord);
    }

    /// <summary>The screen as the agent froze it at the key press, plus whatever the mouse did since.</summary>
    public sealed class Frame : IDisposable
    {
        readonly MemoryMappedFile _map = MemoryMappedFile.OpenExisting(@"Local\osshot.Frame", MemoryMappedFileRights.Read);
        readonly MemoryMappedViewAccessor _view;
        public Frame() => _view = _map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
        int At(int i) => _view.ReadInt32(i * 4);
        public Rect Screen => new(At(0), At(1), At(2), At(3));
        public bool Cancelled => At(6) != 0;

        public BitmapSource Image()
        {
            int w = At(2), h = At(3);
            var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, _view.SafeMemoryMappedViewHandle.DangerousGetHandle() + 64, w * h * 4, w * 4);
            b.Freeze();
            return b;
        }

        /// <summary>The selection the agent is drawing right now, so the first UI frame can match it.</summary>
        public (Point A, Point B)? Early => At(4) == 0 ? null : (new Point(At(7), At(8)), new Point(At(9), At(10)));

        /// <summary>Removes the agent's dimming and returns the drag it saw: start, and end if already released.</summary>
        public (Point Start, Point? End)? TakeOver()
        {
            SendMessage(Window, Ready, 0, 0);
            if (At(4) == 0) return null;
            var start = new Point(At(7), At(8));
            if (At(5) != 0) return (start, new Point(At(9), At(10)));
            bool held = (GetAsyncKeyState(1) & 0x8000) != 0;
            var s = Screen;
            return (start, held ? null : Native.Cursor() - new Vector(s.X, s.Y));
        }

        public void Dispose() { _view.Dispose(); _map.Dispose(); }
    }
}

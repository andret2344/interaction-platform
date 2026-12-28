#if WINDOWS
using System.ComponentModel;
using System.Runtime.InteropServices;
using Avalonia.Threading;
using Forms = System.Windows.Forms;

namespace YoursRemotely.Desktop.Platform;

/// <summary>One opt-in Windows hotkey. The message-only window receives no keyboard input.</summary>
internal sealed class WindowsStopShortcut(Action stop) : Forms.NativeWindow, IDisposable
{
    private const uint Modifiers = 1 | 2 | 4; // Alt, Ctrl, Shift
    private const uint NoRepeat = 0x4000;
    private const int HotkeyMessage = 0x0312;
    private const int FirstId = 0x4950;
    private uint _key;
    public string Current => _key switch { 0x77 => "F8", 0x78 => "F9", 0x79 => "F10", _ => "off" };

    public bool TrySet(string shortcut)
    {
        if (shortcut == Current) return true;
        if (shortcut == "off")
        {
            Dispose();
            return true;
        }
        uint key = shortcut switch { "F8" => 0x77, "F9" => 0x78, "F10" => 0x79, _ => 0 };
        if (key == 0) return false;
        if (Handle == 0)
        {
            try
            {
                CreateHandle(new Forms.CreateParams { Parent = new nint(-3), Caption = Brand.Name + " Emergency" });
            }
            catch (Win32Exception) { return false; }
        }
        // Keep the old binding if another program has already registered the new combination.
        if (!RegisterHotKey(Handle, FirstId + (int)key, Modifiers | NoRepeat, key)) return false;
        if (_key != 0 && !UnregisterHotKey(Handle, FirstId + (int)_key))
        {
            UnregisterHotKey(Handle, FirstId + (int)key);
            return false;
        }
        _key = key;
        return true;
    }

    protected override void WndProc(ref Forms.Message message)
    {
        if (message.Msg == HotkeyMessage && _key != 0 && message.WParam == FirstId + (int)_key &&
            (message.LParam & ~(nint)NoRepeat) == (nint)((_key << 16) | Modifiers))
        {
            Dispatcher.UIThread.Post(stop, DispatcherPriority.Send);
            return;
        }
        base.WndProc(ref message);
    }

    public void Dispose()
    {
        if (Handle == 0) return;
        if (_key != 0) UnregisterHotKey(Handle, FirstId + (int)_key);
        _key = 0;
        DestroyHandle();
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool UnregisterHotKey(nint window, int id);
}
#endif

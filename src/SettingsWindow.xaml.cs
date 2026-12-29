using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace osshot;

public partial class SettingsWindow : Window
{
    readonly App _app;

    public SettingsWindow(App app)
    {
        InitializeComponent();
        _app = app;
        var s = app.Settings;
        SourceInitialized += (_, _) => Native.DarkRounded(this, false);
        Bind(CaptureKey, "CaptureKey", Key.S);
        Bind(RecentKey, "RecentKey", Key.D);
        Autostart.IsChecked = s.Autostart;
        Menu.IsChecked = s.ContextMenu;
        Autostart.Click += (_, _) => { s.Autostart = Autostart.IsChecked == true; Apply(); };
        Menu.Click += (_, _) => { s.ContextMenu = Menu.IsChecked == true; Apply(); };
        FolderText.Text = Paths.Shots;
        Folder.Click += (_, _) => app.OpenShotsFolder();
        ShowError(Reload());
    }

    void Apply() { _app.Settings.Save(); Integration.Apply(_app.Settings); }

    void ShowError(string? text)
    {
        KeyError.Text = text ?? "";
        KeyError.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Has the agent register both hotkeys. Returns a message if one is taken.</summary>
    static string? Reload()
    {
        int f = Agent.ReloadKeys();
        if (f == 0) return null;
        var key = (f & 1) != 0 ? Agent.ReadKey("CaptureKey", Key.S) : Agent.ReadKey("RecentKey", Key.D);
        return $"{key} başka bir program tarafından kullanılıyor. Farklı bir kısayol seç.";
    }

    void Bind(TextBox box, string name, Key fallback)
    {
        Hotkey get() => Agent.ReadKey(name, fallback);
        void set(Hotkey h) => Agent.WriteKey(name, h);
        box.Text = get().ToString();
        // Release our own hotkeys while listening, otherwise pressing one would trigger it.
        box.GotKeyboardFocus += (_, _) => { Agent.SuspendKeys(); box.Text = "Tuşlara bas…"; };
        box.LostKeyboardFocus += (_, _) => { box.Text = get().ToString(); ShowError(Reload()); };
        box.PreviewKeyDown += (_, e) =>
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            var mods = Keyboard.Modifiers;
            if (key == Key.Tab && mods is ModifierKeys.None or ModifierKeys.Shift) return;
            e.Handled = true;
            if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
            if (key == Key.Escape) { Keyboard.ClearFocus(); return; }
            if ((mods & ~ModifierKeys.Shift) == 0 && key is < Key.F1 or > Key.F24)
            {
                ShowError("Kısayolda Ctrl, Alt veya Win olmalı.");
                return;
            }
            var old = get();
            set(new Hotkey(mods, key));
            var error = Reload();
            if (error != null) set(old);
            Keyboard.ClearFocus(); // LostKeyboardFocus registers again and refreshes the text
            if (error != null) ShowError(error);
        };
    }
}

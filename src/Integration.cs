using Microsoft.Win32;

namespace osshot;

/// <summary>Per-user Windows integration: start with Windows and the folder/desktop background menu entry.</summary>
public static class Integration
{
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    // Directory\Background also covers the desktop; registering DesktopBackground too would show the entry twice.
    const string Menu = @"Software\Classes\Directory\Background\shell\osshot";

    public static void Apply(Settings s)
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "osshot.exe"); // the resident part
        if (!File.Exists(exe)) return; // development build

        using (var run = Registry.CurrentUser.CreateSubKey(Run))
        {
            if (s.Autostart) run.SetValue("osshot", $"\"{exe}\" --background");
            else run.DeleteValue("osshot", false);
        }

        if (!s.ContextMenu) { Registry.CurrentUser.DeleteSubKeyTree(Menu, false); return; }
        using var menu = Registry.CurrentUser.CreateSubKey(Menu);
        menu.SetValue("MUIVerb", T("Ekran görüntüsü al", "Take a screenshot"));
        menu.SetValue("Icon", $"\"{exe}\"");
        using var cmd = menu.CreateSubKey("command");
        cmd.SetValue("", $"\"{exe}\" --capture --from-menu");
    }
}

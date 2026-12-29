using System.Runtime.InteropServices;
using System.Windows.Markup;
using Microsoft.Win32;

namespace osshot;

/// <summary>Turkish or English. Both texts sit side by side where they are used: T("Kaydet", "Save"). agent.cpp follows the same rule and registry value.</summary>
public static class Lang
{
    const string RegKey = @"Software\osshot", RegName = "Language"; // 1: Turkish, 2: English, missing: follow Windows
    [DllImport("kernel32.dll")] static extern ushort GetUserDefaultUILanguage();

    public static bool Turkish { get; set; } = Load();

    public static string T(string tr, string en) => Turkish ? tr : en;

    /// <summary>Turkish only if Windows itself is displayed in Turkish.</summary>
    public static bool IsTurkish(ushort langId) => (langId & 0x3FF) == 0x1F;

    static bool Load()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RegKey);
        return k?.GetValue(RegName) is int v and (1 or 2) ? v == 1 : IsTurkish(GetUserDefaultUILanguage());
    }

    public static void Choose(bool turkish)
    {
        Turkish = turkish;
        using var k = Registry.CurrentUser.CreateSubKey(RegKey);
        k.SetValue(RegName, turkish ? 1 : 2, RegistryValueKind.DWord);
    }
}

/// <summary>The same for XAML: {local:T 'Kaydet', 'Save'}</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TExtension(string tr, string en) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider _) => Lang.T(tr, en);
}

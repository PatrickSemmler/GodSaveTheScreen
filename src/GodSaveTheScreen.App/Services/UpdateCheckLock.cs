using System.IO;
using GodSaveTheScreen.Core.Updates;
using Microsoft.Win32;

namespace GodSaveTheScreen.App.Services;

/// <summary>Liest einen Wert der Registry (austauschbar für Tests).</summary>
public interface IPolicyValueReader
{
    /// <summary>Wert oder <c>null</c>, wenn Schlüssel oder Wert fehlen.</summary>
    object? Read(RegistryHive hive, string subKey, string name);
}

/// <summary>Liest die echte Registry (64-Bit-Ansicht; Fehler wie fehlende Rechte zählen als „nicht gesetzt“).</summary>
public sealed class RegistryPolicyValueReader : IPolicyValueReader
{
    public object? Read(RegistryHive hive, string subKey, string name)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var key = root.OpenSubKey(subKey, writable: false);
            return key?.GetValue(name);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException or ArgumentException)
        {
            return null;
        }
    }
}

/// <summary>
/// Sperre der Update-Prüfung: Wert <c>DisableUpdateCheck</c> = 1 unter <c>Software\Policies\GodSaveTheScreen</c> (Gruppenrichtlinie)
/// oder <c>Software\GodSaveTheScreen\Installer</c> (Installer, <c>DISABLEUPDATECHECK=1</c>), je in <c>HKLM</c> und <c>HKCU</c>.
/// Jeder dieser vier Orte genügt. Die Sperre wird bei jeder Abfrage neu gelesen.
/// </summary>
public sealed class UpdateCheckLock : IUpdateCheckLock
{
    public const string ValueName = "DisableUpdateCheck";

    public static readonly string[] SubKeys = [@"Software\Policies\GodSaveTheScreen", @"Software\GodSaveTheScreen\Installer"];

    private readonly IPolicyValueReader _reader;

    public UpdateCheckLock(IPolicyValueReader reader) => _reader = reader;

    public bool IsLocked
    {
        get
        {
            foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            {
                foreach (var subKey in SubKeys)
                {
                    if (IsOne(_reader.Read(hive, subKey, ValueName)))
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }

    private static bool IsOne(object? value) => value switch
    {
        int number => number == 1,
        long number => number == 1,
        string text => text.Trim() == "1",
        _ => false,
    };
}

using System.Reflection;
using PrintDev.Core.Configuration;

namespace PrintDev.Tests.Hotkeys;

/// <summary>
/// Todos os atalhos das configurações, descobertos no próprio tipo. Teste com a lista
/// escrita à mão continua passando quando um atalho novo fica de fora dela.
/// </summary>
internal static class HotkeySettingsProperties
{
    public static IReadOnlyList<PropertyInfo> All { get; } =
        [.. typeof(HotkeySettings).GetProperties().Where(p => p.PropertyType == typeof(string) && p.CanWrite)];

    /// <summary>Nenhum atalho: ninguém registra nada de verdade no Windows.</summary>
    public static HotkeySettings Blank()
    {
        var blank = new HotkeySettings();

        foreach (PropertyInfo hotkey in All)
        {
            hotkey.SetValue(blank, string.Empty);
        }

        return blank;
    }
}

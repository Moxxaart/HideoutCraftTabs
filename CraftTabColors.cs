#nullable disable
using System;
using UnityEngine;

namespace HideoutCraftTabs;

internal sealed class CraftTabColors
{
    private const string LegacyDefault = "#343F49";
    private const float MaxBackgroundLuminance = 0.145f;
    private static readonly string[] BuiltIn = CraftSettings.DefaultTabPalette.Split(',');
    internal static int PaletteSize => BuiltIn.Length;
    private readonly string[] _options = new string[BuiltIn.Length + 1];
    internal int Count => _options.Length;
    internal Color Default { get; }
    internal Color Active { get; }

    internal CraftTabColors()
    {
        Default = ReadColor(CraftSettings.DefaultTabColor.Value, CraftSettings.DefaultTabBackground);
        Active = ReadColor(CraftSettings.ActiveTabColor.Value, CraftSettings.ActiveTabBackground);

        var custom = CraftSettings.TabPalette.Value.Split(',');
        for (int i = 0; i < BuiltIn.Length; i++)
        {
            Color parsed = ReadPaletteColor(custom, i, out string option);
            // Preserve an explicitly chosen color that matches the old default.
            _options[i + 1] = string.Equals(option, LegacyDefault, StringComparison.OrdinalIgnoreCase)
                ? "#" + ColorUtility.ToHtmlStringRGBA(parsed)
                : option;
        }
    }

    internal static Color ReadPaletteColor(string[] entries, int index, out string option)
    {
        option = index < entries.Length ? entries[index].Trim() : "";
        if (!ColorUtility.TryParseHtmlString(option, out var color))
        {
            option = BuiltIn[index].Trim();
            ColorUtility.TryParseHtmlString(option, out color);
        }
        return color;
    }

    internal string Option(int index) => _options[index];

    internal static string StoredOption(CraftTab tab)
    {
        string value = tab?.Color;
        return string.IsNullOrWhiteSpace(value) || string.Equals(value, LegacyDefault, StringComparison.OrdinalIgnoreCase)
            ? null
            : value;
    }

    internal Color Resolve(string option, bool selected)
    {
        if (option == null || !ColorUtility.TryParseHtmlString(option, out var color))
        {
            return selected ? Active : Default;
        }

        color = LimitBrightness(color);
        return selected ? Color.Lerp(color, Active, 0.25f) : color;
    }

    private static Color ReadColor(string value, string fallback)
    {
        if (!ColorUtility.TryParseHtmlString(value.Trim(), out var color))
        {
            ColorUtility.TryParseHtmlString(fallback, out color);
        }

        return LimitBrightness(color);
    }

    private static Color LimitBrightness(Color color)
    {
        var linear = color.linear;
        float luminance = linear.r * 0.2126f + linear.g * 0.7152f + linear.b * 0.0722f;
        if (luminance <= MaxBackgroundLuminance)
        {
            color.a = 1f;
            return color;
        }

        float scale = MaxBackgroundLuminance / luminance;
        return new Color(linear.r * scale, linear.g * scale, linear.b * scale, 1f).gamma;
    }
}

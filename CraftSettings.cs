using BepInEx.Configuration;
using UnityEngine;

namespace HideoutCraftTabs;

internal static class CraftSettings
{
    internal const string DefaultTabBackground = "#141B20";
    internal const string ActiveTabBackground = "#24323A";
    internal const string DefaultTabPalette =
        "#225981, #17766F, #337344, #986821, #984C2E, #9B3849, #173F71, #347391, #337D65, #62712A, " +
        "#A9792E, #B65068, #734CA4, #394853, #385D9D, #50738D, #6E6730, #855343, #874578, #554476";
    private const string GridColor = "#040608";
    private static ConfigFile config = null!;
    private static SettingsColorPicker picker = null!;
    internal static int Revision { get; private set; }
    internal static ConfigEntry<bool> AutoFitColumns = null!;
    internal static ConfigEntry<int> ColumnCount = null!;
    internal static ConfigEntry<bool> DimUnfulfilled = null!;
    internal static ConfigEntry<string> DefaultTabColor = null!;
    internal static ConfigEntry<string> ActiveTabColor = null!;
    internal static ConfigEntry<string> TabPalette = null!;
    internal static ConfigEntry<Color> TabLabelOutlineColor = null!;
    internal static ConfigEntry<float> TabLabelOutlineWidth = null!;
    private static ConfigEntry<string> gridBackgroundColor = null!;
    private static ConfigEntry<float> gridBackgroundOpacity = null!;
    internal static ConfigEntry<float> TabBarBackgroundOpacity = null!;
    internal static ConfigEntry<Color> FulfilledBorderColor = null!;
    internal static ConfigEntry<Color> SelectedBorderColor = null!;
    internal static ConfigEntry<Color> FinishedColor = null!;
    internal static ConfigEntry<bool> UseItemBackground = null!;

    internal static void Bind(ConfigFile file)
    {
        config = file;
        picker = new SettingsColorPicker();
        AutoFitColumns = Setting("CraftPanel", "AutoFitColumns", true, "grid", "auto_columns");
        ColumnCount = Setting("CraftPanel", "ColumnCount", 8, "grid", "column_count", new AcceptableValueRange<int>(4, 10));
        DimUnfulfilled = Setting("CraftPanel", "DimUnfulfilled", true, "grid", "dim_unfulfilled");
        DefaultTabColor = Setting("Appearance", "DefaultTabColor", DefaultTabBackground, "colors", "default_tab",
            drawer: picker.DrawOpaque);
        ActiveTabColor = Setting("Appearance", "ActiveTabColor", ActiveTabBackground, "colors", "active_tab",
            drawer: picker.DrawOpaque);
        TabPalette = Setting("Appearance", "TabPalette", DefaultTabPalette, "colors", "tab_palette", drawer: picker.DrawPalette);
        TabLabelOutlineColor = Setting("Appearance", "TabLabelOutlineColor", new Color(0, 0, 0, .85f),
            "colors", "outline_color", drawer: picker.DrawWithAlpha);
        TabLabelOutlineWidth = Setting("Appearance", "TabLabelOutlineWidth", 1f, "colors", "outline_width",
            new AcceptableValueRange<float>(0, 3));
        gridBackgroundColor = Setting("Appearance", "GridBackgroundColor", GridColor, "colors", "grid_color",
            drawer: picker.DrawOpaque);
        gridBackgroundOpacity = Setting("Appearance", "GridBackgroundOpacity", .96f, "colors", "grid_opacity",
            new AcceptableValueRange<float>(0, 1));
        TabBarBackgroundOpacity = Setting("Appearance", "TabBarBackgroundOpacity", .97f, "colors", "bar_opacity",
            new AcceptableValueRange<float>(0, 1));
        FulfilledBorderColor = Setting("CraftPanel", "FulfilledBorderColor", new Color(1, 1, 1, .6f),
            "colors", "available_color", drawer: picker.DrawWithAlpha);
        SelectedBorderColor = Setting("CraftPanel", "SelectedBorderColor", new Color(1, 1, .3f, .75f),
            "colors", "selected_color", drawer: picker.DrawWithAlpha);
        FinishedColor = Setting("CraftPanel", "FinishedColor", new Color(.65f, 1, 0, .3f),
            "colors", "finished_color", drawer: picker.DrawWithAlpha);
        UseItemBackground = Setting("Compatibility", "UseItemBackground", true, "compatibility", "item_background");
        file.SettingChanged += OnSettingChanged;
    }

    internal static Color GridBackground()
    {
        if (!ColorUtility.TryParseHtmlString(gridBackgroundColor.Value.Trim(), out var color))
            ColorUtility.TryParseHtmlString(GridColor, out color);
        color.a = gridBackgroundOpacity.Value;
        return color;
    }

    internal static string Text(string key) => ModLocale.Get(key);

    private static ConfigEntry<T> Setting<T>(string section, string name, T value, string group, string key,
        AcceptableValueBase? range = null, Action<ConfigEntryBase>? drawer = null)
    {
        var localized = ModLocale.Describe("settings_group_" + group, "setting_" + key, "setting_" + key + "_help",
            drawer, hideDefaultButton: false);
        return config.Bind(section, name, value, new ConfigDescription(localized.Description, range, localized.Tags));
    }

    private static void OnSettingChanged(object? sender, SettingChangedEventArgs args) => Revision++;

    internal static void Dispose()
    {
        config.SettingChanged -= OnSettingChanged;
        picker.Dispose();
    }
}

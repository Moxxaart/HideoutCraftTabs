using System;
using System.Collections.Generic;
using System.IO;
using BepInEx.Configuration;
using EFT;
using UnityEngine;

namespace HideoutCraftTabs;

internal static class CraftSettings
{
    internal const string DefaultTabBackground = "#141B20";
    internal const string ActiveTabBackground = "#24323A";
    internal const string DefaultTabPalette =
        "#225981, #17766F, #337344, #986821, #984C2E, #9B3849, #173F71, #347391, #337D65, #62712A, " +
        "#A9792E, #B65068, #734CA4, #394853, #385D9D, #50738D, #6E6730, #855343, #874578, #554476";
    private const string GridColorDefault = "#040608";
    private const string PreviousGridColorDefault = "#070A0D";
    private static readonly SettingsColorPicker Picker = new();
    private static readonly List<(string Group, string Caption, ConfigurationManagerAttributes Attributes)> Labels = new();
    private static string? shownLanguage;
    private static ConfigFile config = null!;
    private static CraftLocale locale = null!;

    internal static ConfigEntry<bool> EnableGrid = null!;
    internal static ConfigEntry<bool> OpenWithoutZoom = null!;
    internal static ConfigEntry<bool> AutoFitColumns = null!;
    internal static ConfigEntry<int> ColumnCount = null!;
    internal static ConfigEntry<int> RowCount = null!;
    internal static ConfigEntry<int> BatchSize = null!;
    internal static ConfigEntry<bool> DimUnfulfilled = null!;
    internal static ConfigEntry<bool> DynamicTabWidth = null!;
    internal static ConfigEntry<int> FixedTabWidth = null!;
    internal static ConfigEntry<string> DefaultTabColor = null!;
    internal static ConfigEntry<string> ActiveTabColor = null!;
    internal static ConfigEntry<string> TabPalette = null!;
    internal static ConfigEntry<Color> TabLabelOutlineColor = null!;
    internal static ConfigEntry<float> TabLabelOutlineWidth = null!;
    internal static ConfigEntry<string> GridBackgroundColor = null!;
    internal static ConfigEntry<float> GridBackgroundOpacity = null!;
    internal static ConfigEntry<float> TabBarBackgroundOpacity = null!;
    internal static ConfigEntry<Color> FulfilledBorderColor = null!;
    internal static ConfigEntry<Color> SelectedBorderColor = null!;
    internal static ConfigEntry<Color> FinishedColor = null!;
    internal static ConfigEntry<bool> RecipeTooltip = null!;
    internal static ConfigEntry<bool> StationTooltip = null!;
    internal static ConfigEntry<float> TooltipDelay = null!;
    internal static ConfigEntry<float> TooltipOpacity = null!;
    internal static ConfigEntry<int> TooltipIconSize = null!;
    internal static ConfigEntry<int> TooltipFontSize = null!;
    internal static ConfigEntry<bool> ShowResultPrice = null!;
    internal static ConfigEntry<bool> UseItemBackground = null!;

    internal static void Bind(ConfigFile file, string pluginPath)
    {
        string pluginFolder = Path.GetDirectoryName(pluginPath) ?? Path.Combine(BepInEx.Paths.PluginPath, "HideoutCraftTabs");
        locale = new CraftLocale(Path.Combine(pluginFolder, "locales"));
        config = file;
        var prototype = Path.Combine(BepInEx.Paths.ConfigPath, "com.moxxaart.workbenchrecipefiltersprototype.cfg");
        bool gridEnabled = true;
        if (File.Exists(prototype))
        {
            var previous = new ConfigFile(prototype, false) { SaveOnConfigSet = false };
            gridEnabled = previous.Bind("Hideout", "EnableRecipeGrid", true).Value;
        }
        EnableGrid = Setting("Interface", "EnableRecipeGrid", gridEnabled, "hideout", "enable_grid", 110);
        OpenWithoutZoom = Setting("Interface", "OpenStationMenuWithoutZoom", false, "hideout", "no_zoom", 100);

        AutoFitColumns = Setting("CraftPanel", "AutoFitColumns", true, "grid", "auto_columns", 100);
        ColumnCount = Setting("CraftPanel", "ColumnCount", 8, "grid", "column_count", 90, new AcceptableValueRange<int>(4, 10));
        RowCount = Setting("CraftPanel", "RowCount", 4, "grid", "row_count", 80, new AcceptableValueRange<int>(2, 8));
        DimUnfulfilled = Setting("CraftPanel", "DimUnfulfilled", true, "grid", "dim_unfulfilled", 70);
        BatchSize = Setting("CraftPanel", "BatchSize", 16, "performance", "batch_size", 100, new AcceptableValueRange<int>(1, 64));

        DynamicTabWidth = Setting("Appearance", "DynamicTabWidth", true, "tabs", "dynamic_width", 110);
        FixedTabWidth = Setting("Appearance", "FixedTabWidth", 108, "tabs", "fixed_width", 100, new AcceptableValueRange<int>(54, 180));
        DefaultTabColor = Setting("Appearance", "DefaultTabColor", DefaultTabBackground, "colors", "default_tab", 120, drawer: Picker.DrawOpaque);
        ActiveTabColor = Setting("Appearance", "ActiveTabColor", ActiveTabBackground, "colors", "active_tab", 110, drawer: Picker.DrawOpaque);
        TabPalette = Setting("Appearance", "TabPalette", DefaultTabPalette, "colors", "tab_palette", 100, drawer: Picker.DrawPalette);
        TabLabelOutlineColor = Setting("Appearance", "TabLabelOutlineColor", new Color(0f, 0f, 0f, 0.85f),
            "colors", "outline_color", 90, drawer: Picker.DrawWithAlpha);
        TabLabelOutlineWidth = Setting("Appearance", "TabLabelOutlineWidth", 1f, "colors", "outline_width", 80, new AcceptableValueRange<float>(0f, 3f));
        GridBackgroundColor = Setting("Appearance", "GridBackgroundColor", GridColorDefault, "colors", "grid_color", 76, drawer: Picker.DrawOpaque);
        if (string.Equals(GridBackgroundColor.Value, PreviousGridColorDefault, StringComparison.OrdinalIgnoreCase))
            GridBackgroundColor.Value = GridColorDefault;
        GridBackgroundOpacity = Setting("Appearance", "GridBackgroundOpacity", 0.96f, "colors", "grid_opacity", 70, new AcceptableValueRange<float>(0f, 1f));
        TabBarBackgroundOpacity = Setting("Appearance", "TabBarBackgroundOpacity", 0.97f, "colors", "bar_opacity", 60, new AcceptableValueRange<float>(0f, 1f));
        FulfilledBorderColor = Setting("CraftPanel", "FulfilledBorderColor", new Color(1f, 1f, 1f, 0.6f), "colors", "available_color", 50, drawer: Picker.DrawWithAlpha);
        SelectedBorderColor = Setting("CraftPanel", "SelectedBorderColor", new Color(1f, 1f, 0.3f, 0.75f), "colors", "selected_color", 40, drawer: Picker.DrawWithAlpha);
        FinishedColor = Setting("CraftPanel", "FinishedColor", new Color(0.65f, 1f, 0f, 0.3f), "colors", "finished_color", 30, drawer: Picker.DrawWithAlpha);

        RecipeTooltip = Setting("Tooltips", "RecipeTooltip", true, "tooltips", "recipe_tooltip", 100);
        StationTooltip = Setting("Tooltips", "StationTooltip", true, "tooltips", "station_tooltip", 90);
        TooltipDelay = Setting("Tooltips", "Delay", 0.18f, "tooltips", "tooltip_delay", 80, new AcceptableValueRange<float>(0f, 0.75f));
        TooltipOpacity = Setting("Tooltips", "Opacity", 0.96f, "tooltips", "tooltip_opacity", 70, new AcceptableValueRange<float>(0.5f, 1f));
        TooltipIconSize = Setting("Tooltips", "IconSize", 54, "tooltips", "tooltip_icon", 60, new AcceptableValueRange<int>(36, 80));
        TooltipFontSize = Setting("Tooltips", "FontSize", 20, "tooltips", "tooltip_font", 50, new AcceptableValueRange<int>(14, 30));
        ShowResultPrice = Setting("Compatibility", "ShowResultPrice", true, "compatibility", "result_price", 100);
        UseItemBackground = Setting("Compatibility", "UseItemBackground", true, "compatibility", "item_background", 90);
    }

    internal static Color GridBackground()
    {
        if (!ColorUtility.TryParseHtmlString(GridBackgroundColor.Value, out var color))
            ColorUtility.TryParseHtmlString(GridColorDefault, out color);
        color.a = GridBackgroundOpacity.Value;
        return color;
    }

    internal static string Text(string key) => locale.Text(LocalizationManager._instance?.Culture, key);

    internal static void RefreshLabels()
    {
        var language = LocalizationManager._instance?.Culture ?? "en";
        if (shownLanguage == language)
            return;
        shownLanguage = language;
        foreach (var row in Labels)
            SetLabels(row.Group, row.Caption, row.Attributes);
    }

    internal static void Dispose() => Picker.Dispose();

    private static ConfigEntry<T> Setting<T>(string section, string key, T value, string group, string caption,
        int order, AcceptableValueBase? range = null, Action<ConfigEntryBase>? drawer = null)
    {
        var attributes = new ConfigurationManagerAttributes { Order = order, CustomDrawer = drawer };
        SetLabels(group, caption, attributes);
        Labels.Add((group, caption, attributes));
        return config.Bind(section, key, value, new ConfigDescription(attributes.Description, range, attributes));
    }

    private static void SetLabels(string group, string caption, ConfigurationManagerAttributes attributes)
    {
        attributes.Category = Text("settings_group_" + group);
        attributes.DispName = Text("setting_" + caption);
        attributes.Description = Text("setting_" + caption + "_help");
    }

    private sealed class ConfigurationManagerAttributes
    {
        public int? Order;
        public string Category = string.Empty;
        public string DispName = string.Empty;
        public string Description = string.Empty;
        public Action<ConfigEntryBase>? CustomDrawer;
    }
}

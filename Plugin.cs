using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using EFT.Hideout;
using EFT.InputSystem;
using EFT.UI;
using HarmonyLib;
using UnityEngine;
using NativeTask = Il2CppSystem.Threading.Tasks.Task;
using ShowTask = Il2CppSystem.Threading.Tasks.Task<bool>;

namespace HideoutCraftTabs;

[BepInPlugin(Id, "Hideout Craft Tabs", Version)]
[BepInDependency(CraftPrices.PluginId, BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin : BasePlugin
{
    public const string Id = "com.moxxaart.hideoutcrafttabs";
    public const string Version = "1.0.1";

    private static Plugin instance = null!;
    private readonly Dictionary<IntPtr, CraftGrid> grids = [];
    private readonly List<CraftGrid> activeGrids = [];
    private readonly RecipeIcons icons = new();
    private readonly CraftStationLayout stationLayout = new();
    private readonly Func<CraftPurchaseOrigin, bool> restorePurchase;
    private Harmony? patches;
    private bool restoringStock;
    private ConfigEntry<bool> enableGrid = null!;
    private ConfigEntry<bool> openWithoutZoom = null!;
    private ConfigEntry<int> rowCount = null!;
    private ConfigEntry<int> batchSize = null!;
    private ConfigEntry<bool> dynamicTabWidth = null!;
    private ConfigEntry<int> fixedTabWidth = null!;
    private ConfigEntry<bool> showResultPrice = null!;
    private CraftPrices? prices;
    private CraftTooltip tooltip = null!;
    internal static bool DynamicTabWidth => instance.dynamicTabWidth.Value;
    internal static int FixedTabWidth => instance.fixedTabWidth.Value;
    internal static CraftTooltip Tooltip => instance.tooltip;
    internal static CraftPrices? Prices => instance.prices;
    internal static bool ShowResultPrice => instance.showResultPrice.Value;

    public Plugin() => restorePurchase = RestorePurchase;

    public override void Load()
    {
        instance = this;
        ModLocale.Initialize(Report);
        CraftSettings.Bind(Config);
        enableGrid = Config.Bind("Interface", "EnableRecipeGrid", true,
            ModLocale.Describe("settings_group_hideout", "setting_enable_grid", "setting_enable_grid_help"));
        openWithoutZoom = Config.Bind("Interface", "OpenStationMenuWithoutZoom", false,
            ModLocale.Describe("settings_group_hideout", "setting_no_zoom", "setting_no_zoom_help"));
        rowCount = Config.Bind("CraftPanel", "RowCount", 4,
            NumberSetting("setting_row_count", 2, 8));
        batchSize = Config.Bind("CraftPanel", "BatchSize", 16,
            NumberSetting("setting_batch_size", 1, 64));
        dynamicTabWidth = Config.Bind("Appearance", "DynamicTabWidth", true,
            ModLocale.Describe("settings_group_tabs", "setting_dynamic_width", "setting_dynamic_width_help"));
        fixedTabWidth = Config.Bind("Appearance", "FixedTabWidth", 108,
            NumberSetting("setting_fixed_width", 54, 180, "settings_group_tabs"));
        showResultPrice = Config.Bind("Compatibility", "ShowResultPrice", true,
            ModLocale.Describe("settings_group_compatibility", "setting_result_price", "setting_result_price_help"));
        tooltip = new CraftTooltip(icons, Config);

        var harmony = new Harmony(Id);
        try
        {
            harmony.PatchAll(typeof(Plugin).Assembly);
            AddComponent<HideoutDriver>();
            patches = harmony;
            prices = CraftPrices.Connect();
            Log.LogInfo("Ready for SPT 5.0 crafting stations.");
        }
        catch (Exception error)
        {
            harmony.UnpatchSelf();
            Report(error);
        }
    }

    public override bool Unload()
    {
        foreach (var panel in grids.Keys.ToArray())
            CloseGrid(panel);
        stationLayout.Dispose();
        tooltip.Dispose();
        CraftSettings.Dispose();
        CraftPurchase.Clear();
        prices?.Dispose();
        prices = null;
        icons.Clear();
        patches?.UnpatchSelf();
        patches = null;
        return true;
    }

    private static ConfigDescription NumberSetting(string key, int minimum, int maximum, string group = "settings_group_grid")
    {
        var description = ModLocale.Describe(group, key, key + "_help");
        return new ConfigDescription(description.Description, new AcceptableValueRange<int>(minimum, maximum),
            description.Tags);
    }

    internal static void Report(Exception error) => instance.Log.LogError(error);
    internal static void Warn(string message) => instance.Log.LogWarning(message);

    internal static void Tick()
    {
        ModLocale.Tick();
        if (instance == null || instance.patches == null)
            return;
        var plugin = instance;
        plugin.icons.BeginFrame();
        plugin.stationLayout.Tick();
        plugin.activeGrids.AddRange(plugin.grids.Values);
        foreach (var grid in plugin.activeGrids)
        {
            try
            {
                if (grid.IsVisible)
                    grid.Tick(plugin.batchSize.Value);
                else
                    plugin.CloseGrid(grid.PanelId);
            }
            catch (Exception error)
            {
                Report(error);
                plugin.CloseGrid(grid.PanelId);
                plugin.restoringStock = true;
                try { grid.RestoreStockView(); }
                catch (Exception fallbackError) { Report(fallbackError); }
                finally { plugin.restoringStock = false; }
            }
        }
        plugin.activeGrids.Clear();
        try { CraftPurchase.Tick(plugin.restorePurchase); }
        catch (Exception error)
        {
            CraftPurchase.Clear();
            Report(error);
        }
        try { plugin.tooltip.Tick(); }
        catch (Exception error)
        {
            Report(error);
            plugin.tooltip.Dispose();
        }
    }

    internal static CraftPurchaseOrigin? PurchaseOrigin(ProduceView detail)
    {
        var panel = detail.GetComponentInParent<ProductionPanel>();
        return panel != null && instance.grids.TryGetValue(panel.Pointer, out var grid)
            ? grid.PurchaseOrigin(detail) : null;
    }

    private bool RestorePurchase(CraftPurchaseOrigin origin)
    {
        foreach (var grid in grids.Values)
            if (grid.RestorePurchase(origin))
                return true;
        return false;
    }

    private void CloseGrid(IntPtr panel)
    {
        if (!grids.Remove(panel, out var grid))
            return;
        try { grid.Dispose(); }
        catch (Exception error) { Report(error); }
    }

    [HarmonyPatch(typeof(ProductionPanel), nameof(ProductionPanel.ShowProduceView))]
    private static class OpenGrid
    {
        private static bool Prefix(ProductionPanel __instance, ItemUiContext __0, ProduceView __1,
            bool __2, ItemsProducerBase __3, ref ShowTask __result)
        {
            var plugin = instance;
            if (plugin.restoringStock || !plugin.enableGrid.Value || __1 == null || __1 != __instance._produceViewTemplate ||
                __0 == null || __3 == null || !__instance.isActiveAndEnabled)
                return true;

            var id = __instance.Pointer;
            plugin.CloseGrid(id);
            try
            {
                var handled = NativeTask.FromResult(true);
                var grid = CraftGrid.TryCreate(__instance, __0, __1, __2, __3, plugin.icons, plugin.rowCount.Value);
                if (grid == null)
                    return true;
                plugin.grids.Add(id, grid);
                grid.AttachViews();
                __result = handled;
                return false;
            }
            catch (Exception error)
            {
                Report(error);
                plugin.CloseGrid(id);
                return true;
            }
        }
    }

    [HarmonyPatch(typeof(ProductionPanel), nameof(ProductionPanel.Close))]
    private static class ClosePatch
    {
        private static void Prefix(ProductionPanel __instance) => instance.CloseGrid(__instance.Pointer);
    }

    [HarmonyPatch(typeof(ProductionPanel), nameof(ProductionPanel.Search))]
    private static class SearchPatch
    {
        private static bool Prefix(ProductionPanel __instance, string __0)
        {
            if (!instance.grids.TryGetValue(__instance.Pointer, out var grid))
                return true;

            grid.Search(__0);
            return false;
        }
    }

    [HarmonyPatch(typeof(AreaWorldPanel), nameof(AreaWorldPanel.PointerEnterHandler), new Type[] { })]
    private static class StationTooltipEnterPatch
    {
        private static void Postfix(AreaWorldPanel __instance)
        {
            try { Tooltip.Station(__instance); }
            catch (Exception error) { Report(error); }
        }
    }

    [HarmonyPatch(typeof(AreaWorldPanel), nameof(AreaWorldPanel.PointerExitHandler), new Type[] { })]
    private static class StationTooltipExitPatch
    {
        private static void Postfix(AreaWorldPanel __instance) => Tooltip.Leave(__instance);
    }

    [HarmonyPatch(typeof(HideoutScreenOverlay), nameof(HideoutScreenOverlay.AreaSelected))]
    private static class StationNavigationPatch
    {
        private static bool Prefix(HideoutScreenOverlay __instance, AreaData __0, bool __1, ref NativeTask __result)
        {
            if (!instance.openWithoutZoom.Value || !__1 || __0?.Template == null ||
                !__instance.isActiveAndEnabled || !__instance._canSelectArea)
                return true;

            var rear = __instance._hideoutRear;
            var substrate = __instance._areaSubstrate;
            if (rear == null || rear.Closed || rear.FirstPerson || substrate == null)
                return true;

            substrate.SelectArea(__0);
            __result = NativeTask.CompletedTask;
            return false;
        }
    }

    [HarmonyPatch(typeof(HideoutCameraController), nameof(HideoutCameraController.SwitchCamera))]
    private static class CameraInputPatch
    {
        private static bool Prefix() => !instance.grids.Values.Any(grid => grid.IsEditing);
    }

    [HarmonyPatch(typeof(HideoutScreenOverlay), nameof(HideoutScreenOverlay.TranslateCommand))]
    private static class PopupInputPatch
    {
        private static bool Prefix(ECommand __0, ref InputNode.ETranslateResult __result)
        {
            if (__0 is not (ECommand.Enter or ECommand.Escape))
                return true;

            foreach (var grid in instance.grids.Values)
            {
                if (!grid.TryHandlePopupCommand(__0))
                    continue;

                __result = InputNode.ETranslateResult.Block;
                return false;
            }
            return true;
        }
    }

    [HarmonyPatch(typeof(FreeSpaceCameraMover), nameof(FreeSpaceCameraMover.Rotate))]
    private static class CameraRotationPatch
    {
        private static bool Prefix() => !instance.grids.Values.Any(grid => grid.IsEditing);
    }
}

public sealed class HideoutDriver(IntPtr pointer) : MonoBehaviour(pointer)
{
    private void LateUpdate() => Plugin.Tick();
}

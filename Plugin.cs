using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using EFT.Hideout;
using EFT.UI;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HideoutCraftTabs
{
    [BepInPlugin(Id, "Hideout Craft Tabs", "0.4.19")]
    [BepInDependency("com.fums.priceindex", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class Plugin : BaseUnityPlugin
    {
        private const string Id = "com.moxxaart.hideoutcrafttabs";
        internal static BepInEx.Logging.ManualLogSource Log { get; private set; } = null!;
        private Harmony? patches;
        private ConfigFile? priceSettings;

        private void Awake()
        {
            Log = Logger;
            CraftSettings.Bind(Config, Info.Location);
            var harmony = new Harmony(Id);
            try
            {
                harmony.PatchAll(typeof(Plugin).Assembly);
                patches = harmony;
                if (Chainloader.PluginInfos.TryGetValue("com.fums.priceindex", out var priceIndex) && priceIndex.Instance != null)
                {
                    priceSettings = priceIndex.Instance.Config;
                    priceSettings.SettingChanged += PriceSettingsChanged;
                    CraftPricing.Connect(priceIndex.Instance.GetType().Assembly);
                }
            }
            catch (Exception exception)
            {
                harmony.UnpatchSelf();
                Logger.LogError(exception);
            }
        }

        private void Update()
        {
            CraftSettings.RefreshLabels();
            CraftTooltip.Tick();
        }

        private void OnDestroy()
        {
            if (priceSettings != null)
                priceSettings.SettingChanged -= PriceSettingsChanged;
            CraftPopup.Close();
            CraftDrag.Reset();
            CraftTooltip.Reset();
            RecipeTile.ClearPool();
            RecipeOutput.Clear();
            CraftPricing.Disconnect();
            CraftSettings.Dispose();
            patches?.UnpatchSelf();
        }

        private static void PriceSettingsChanged(object sender, SettingChangedEventArgs e) => RecipeOutput.ClearAppearance();
    }

    [HarmonyPatch(typeof(ProductionPanel), nameof(ProductionPanel.ShowProduceView))]
    internal static class ShowRecipeGrid
    {
        private static bool Prefix(ProductionPanel __instance, ItemUiContext __0, ProduceView __1,
            bool __2, ItemsProducerBase __3, ProduceView ____produceViewTemplate, RectTransform ____container,
            TextMeshProUGUI ____header, ValidationInputField ____searchInputField,
            ref Dictionary<BaseHideoutScheme, IProduceView> ____views,
            ref AsyncViewList<ProductionScheme, ProduceView>? ____viewList, ref Task<bool> __result)
        {
            // Special providers have their own screens or use a dedicated production template.
            if (!CraftSettings.EnableGrid.Value || __1 != ____produceViewTemplate ||
                !__instance.isActiveAndEnabled || ____container == null || ____header == null)
                return true;

            var grid = __instance.GetComponent<CraftGrid>();
            if (grid == null)
                grid = __instance.gameObject.AddComponent<CraftGrid>();

            if (!grid.Attach(__instance, ____container, ____searchInputField, ____header, __0, __1, __3, __2))
                return true;

            ____views = grid.Details;
            ____viewList = null;
            __result = Task.FromResult(true);
            return false;
        }
    }

    [HarmonyPatch(typeof(ProductionPanel), nameof(ProductionPanel.UpdateOrder))]
    internal static class SyncRecipeOrder
    {
        private static void Postfix(ProductionPanel __instance) =>
            __instance.GetComponent<CraftGrid>()?.RefreshOrder();
    }

    [HarmonyPatch(typeof(ProductionPanel), nameof(ProductionPanel.UpdateViews))]
    internal static class UpdateRecipeState
    {
        private static void Postfix(ProductionPanel __instance) =>
            __instance.GetComponent<CraftGrid>()?.InvalidateAvailability();
    }

    [HarmonyPatch(typeof(ProductionPanel), nameof(ProductionPanel.Close))]
    internal static class CloseRecipeGrid
    {
        private static void Prefix(ProductionPanel __instance) =>
            __instance.GetComponent<CraftGrid>()?.Detach();
    }

    [HarmonyPatch(typeof(ProductionPanel), nameof(ProductionPanel.Search))]
    internal static class SearchRecipes
    {
        private static bool Prefix(ProductionPanel __instance, string __0) =>
            __instance.GetComponent<CraftGrid>()?.ApplySearch(__0) != true;
    }

    [HarmonyPatch(typeof(AreaWorldPanel), nameof(AreaWorldPanel.PointerEnterHandler))]
    internal static class ShowStationTooltip
    {
        private static void Postfix(AreaWorldPanel __instance) => CraftTooltip.Station(__instance);
    }

    [HarmonyPatch(typeof(AreaWorldPanel), nameof(AreaWorldPanel.PointerExitHandler))]
    internal static class HideStationTooltip
    {
        private static void Postfix(AreaWorldPanel __instance) => CraftTooltip.Leave(__instance);
    }

    [HarmonyPatch(typeof(HideoutCameraController), nameof(HideoutCameraController.SwitchCamera))]
    internal static class ProtectTextInput
    {
        private static bool Prefix() => !CraftTextInput.IsEditing && !CraftGrid.SearchIsFocused;
    }

    [HarmonyPatch(typeof(FreeSpaceCameraMover), nameof(FreeSpaceCameraMover.Rotate))]
    internal static class ProtectTextInputInFreeCamera
    {
        private static bool Prefix() => !CraftTextInput.IsEditing && !CraftGrid.SearchIsFocused;
    }
}

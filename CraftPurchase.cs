using Comfort.Common;
using EFT.Hideout;
using EFT.UI;
using EFT.UI.Ragfair;
using EFT.UI.Screens;
using HarmonyLib;
using UnityEngine;

namespace HideoutCraftTabs;

internal sealed record CraftPurchaseOrigin(AreaData Area, IntPtr Session, string RecipeId, CraftListView View, CraftTab? Tab);

internal static class CraftPurchase
{
    private static CraftPurchaseOrigin? visiting;
    private static IntPtr marketId;
    private static int closedFrame;
    private static float deadline;
    private static bool stationRequested;
    private static bool marketWasActive;

    internal static CraftPurchaseOrigin? ReturningTo(AreaData area, IntPtr session) =>
        closedFrame != 0 && Time.unscaledTime < deadline && visiting is { } origin &&
        origin.Session == session && origin.Area.Pointer == area.Pointer ? origin : null;

    internal static void Tick(Func<CraftPurchaseOrigin, bool> restoreOpenGrid)
    {
        if (visiting == null)
            return;
        if (Time.unscaledTime >= deadline)
        {
            Clear();
            return;
        }
        var current = EftScreenManager.Instance?.CurrentBaseScreenController?.ScreenType;
        if (closedFrame == 0)
        {
            if (current == EEftScreenType.FleaMarket && (marketId != IntPtr.Zero ||
                EftScreenManager.Instance?.CurrentBaseScreenController?.TryCast<TradingScreen.RagfairScreenController>()
                    ?.RagfairSearch?.Type == EFilterType.BuildItems))
            {
                marketWasActive = true;
                deadline = float.PositiveInfinity;
            }
            else if (marketWasActive && current == EEftScreenType.Hideout)
                BeginReturn();
        }
        if (closedFrame == 0 || Time.frameCount <= closedFrame || current != EEftScreenType.Hideout ||
            !MonoBehaviourSingleton<CommonUI>.Instantiated)
            return;

        var overlay = MonoBehaviourSingleton<CommonUI>.Instance.HideoutScreenOverlay;
        if (overlay == null || !overlay.isActiveAndEnabled || overlay._session?.Pointer != visiting.Session)
            return;

        if (restoreOpenGrid(visiting))
        {
            Clear();
            return;
        }
        var substrate = overlay._areaSubstrate;
        if (!stationRequested && substrate != null &&
            (!substrate.isActiveAndEnabled || overlay._areaScreenSuspended || !substrate.IsShowing(visiting.Area)))
        {
            stationRequested = true;
            substrate.SelectArea(visiting.Area);
        }
    }

    internal static void Clear()
    {
        visiting = null;
        marketId = IntPtr.Zero;
        closedFrame = 0;
        stationRequested = false;
        marketWasActive = false;
    }

    private static void BeginReturn()
    {
        marketId = IntPtr.Zero;
        closedFrame = Time.frameCount;
        deadline = Time.unscaledTime + 3;
    }

    [HarmonyPatch(typeof(ProduceView), nameof(ProduceView.BuyMaterials))]
    private static class TrackBuy
    {
        private static void Prefix(ProduceView __instance)
        {
            var origin = Plugin.PurchaseOrigin(__instance);
            if (origin == null)
                return;
            Clear();
            // The game opens the bulk search inside the asynchronous BuyMaterials operation.
            visiting = origin;
            deadline = Time.unscaledTime + 12;
        }
    }

    [HarmonyPatch(typeof(RagfairScreen), nameof(RagfairScreen.Show))]
    private static class TrackMarket
    {
        private static void Postfix(RagfairScreen __instance, RagfairSearch __5)
        {
            if (visiting == null || closedFrame != 0)
                return;
            if (__5?.Type != EFilterType.BuildItems && !__instance.BuildFilterActive)
                return;
            marketId = __instance.Pointer;
            deadline = float.PositiveInfinity;
        }
    }

    [HarmonyPatch(typeof(RagfairScreen), nameof(RagfairScreen.Close))]
    private static class TrackMarketClose
    {
        private static void Postfix(RagfairScreen __instance)
        {
            if (marketId == __instance.Pointer)
                BeginReturn();
        }
    }
}

using System.Threading.Tasks;
using EFT.Hideout;
using HarmonyLib;

namespace HideoutCraftTabs
{
    [HarmonyPatch(typeof(HideoutScreenOverlay), nameof(HideoutScreenOverlay.AreaSelected))]
    internal static class HideoutNavigation
    {
        private static bool Prefix(HideoutScreenOverlay __instance, AreaData __0, bool __1,
            bool ____canSelectArea, HideoutScreenRear ____hideoutRear, AreaScreenSubstrate ____areaSubstrate,
            ref Task __result)
        {
            if (!CraftSettings.OpenWithoutZoom.Value || !__1 || __0?.Template == null ||
                !__instance.isActiveAndEnabled || !____canSelectArea || ____hideoutRear == null ||
                ____hideoutRear.Closed || ____hideoutRear.FirstPerson || ____areaSubstrate == null)
                return true;

            ____areaSubstrate.SelectArea(__0);
            __result = Task.CompletedTask;
            return false;
        }
    }
}

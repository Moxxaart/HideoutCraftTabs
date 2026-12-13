using System;
using System.Reflection;
using BepInEx.Configuration;
using EFT.InventoryLogic;
using UnityEngine;

namespace HideoutCraftTabs;

internal sealed class CraftPricing
{
    private const BindingFlags Static = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    private readonly ConfigEntryBase iconMode;
    private readonly ConfigEntryBase iconLocation;
    private readonly ConfigEntryBase colorLocation;
    private readonly MethodInfo shows;
    private readonly MethodInfo forIcon;
    private readonly MethodInfo? withNotification;
    private readonly MethodInfo needsFlea;
    private readonly MethodInfo text;
    private readonly MethodInfo colorsBackground;
    private readonly MethodInfo colorsPrice;
    private readonly MethodInfo forItem;
    private readonly MethodInfo panel;
    private readonly FieldInfo loading;
    private readonly Color32 normalColor;
    private readonly Color32 lockedColor;

    internal static CraftPricing? Instance { get; private set; }

    private CraftPricing(Assembly assembly)
    {
        var settings = assembly.GetType("PriceIndex.Plugin", true)!;
        var info = assembly.GetType("PriceIndex.PriceInfo", true)!;
        var icons = assembly.GetType("PriceIndex.IconPatches", true)!;
        var tiers = assembly.GetType("PriceIndex.Tiers", true)!;
        var location = assembly.GetType("PriceIndex.ShowIn", true)!;
        iconMode = (ConfigEntryBase)RequireField(settings, "IconPrice").GetValue(null)!;
        iconLocation = (ConfigEntryBase)RequireField(settings, "IconIn").GetValue(null)!;
        colorLocation = (ConfigEntryBase)RequireField(settings, "ColoursIn").GetValue(null)!;
        normalColor = (Color32)RequireField(icons, "TextColour").GetValue(null)!;
        lockedColor = (Color32)RequireField(icons, "LockedColour").GetValue(null)!;
        loading = info.GetField("Loading", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new MissingFieldException(info.FullName, "Loading");
        shows = RequireMethod(info, "Shows", typeof(Item), location);
        forIcon = RequireMethod(info, "ForIcon", typeof(Item), typeof(bool), typeof(bool));
        withNotification = info.GetMethod("For", Static, null,
            new[] { typeof(Item), typeof(Action), typeof(bool), typeof(bool), typeof(bool) }, null);
        needsFlea = RequireMethod(icons, "NeedsFlea", typeof(bool), typeof(bool), typeof(bool));
        text = RequireMethod(icons, "Text", info, typeof(bool).MakeByRefType(), typeof(Color32?).MakeByRefType());
        colorsBackground = RequireMethod(tiers, "get_ItemBackgroundOn");
        colorsPrice = RequireMethod(tiers, "get_PricesOn");
        forItem = RequireMethod(tiers, "ForItem", info);
        panel = RequireMethod(tiers, "Panel", typeof(Color32));
    }

    internal static void Connect(Assembly assembly)
    {
        try
        {
            Instance = new CraftPricing(assembly);
        }
        catch (Exception error)
        {
            Plugin.Log.LogWarning($"Price Index integration is unavailable: {error.Message}");
        }
    }

    internal static void Disconnect() => Instance = null;

    internal void Refresh(RecipeOutput output, bool requestPrice, bool requestColor)
    {
        try
        {
            var item = output.GetItem();
            if (item == null)
            {
                output.PriceComplete |= requestPrice;
                output.ColorComplete |= requestColor;
                return;
            }

            bool tagged = requestPrice && Convert.ToInt32(iconMode.BoxedValue) != 0 &&
                (bool)shows.Invoke(null, new[] { item, iconLocation.BoxedValue })!;
            bool backed = requestColor && (bool)colorsBackground.Invoke(null, null)! &&
                (bool)shows.Invoke(null, new[] { item, colorLocation.BoxedValue })!;
            output.PriceComplete |= requestPrice && !tagged;
            output.ColorComplete |= requestColor && !backed;
            if (!tagged && !backed)
                return;

            var flea = (bool)needsFlea.Invoke(null, new object[] { tagged, false, backed })!;
            var info = withNotification != null
                ? withNotification.Invoke(null, new object[] { item, output.OnQuoteReady, false, flea, false })
                : forIcon.Invoke(null, new object[] { item, flea, false });
            if (info == null)
                return;
            bool pending = (bool)loading.GetValue(info)!;
            if (tagged)
            {
                var args = new object?[] { info, false, null };
                if (text.Invoke(null, args) is string label && !string.IsNullOrWhiteSpace(label))
                {
                    output.Price = label;
                    output.PriceColor = (bool)colorsPrice.Invoke(null, null)! && args[2] is Color32 tier
                        ? tier : (bool)args[1]! ? lockedColor : normalColor;
                }
                output.PriceComplete = !pending;
            }
            if (backed)
            {
                if (!pending && forItem.Invoke(null, new[] { info }) is Color32 tier &&
                    panel.Invoke(null, new object[] { tier }) is Color32 color)
                    output.Background = color;
                output.ColorComplete = !pending;
            }
        }
        catch (Exception error)
        {
            Disconnect();
            Plugin.Log.LogWarning($"Price Index integration stopped: {error.GetBaseException().Message}");
        }
    }

    private static FieldInfo RequireField(Type type, string name) =>
        type.GetField(name, Static) ?? throw new MissingFieldException(type.FullName, name);

    private static MethodInfo RequireMethod(Type type, string name, params Type[] arguments) =>
        type.GetMethod(name, Static, null, arguments, null) ?? throw new MissingMethodException(type.FullName, name);
}

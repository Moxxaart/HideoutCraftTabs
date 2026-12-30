using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using EFT.InventoryLogic;
using UnityEngine;

namespace HideoutCraftTabs;

internal sealed record CraftPriceTag(string Text, Color32 Color);

internal sealed class CraftPrices : IDisposable
{
    internal const string PluginId = "com.fums.priceindex";
    private const BindingFlags Static = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    private readonly ConfigFile config;
    private readonly ConfigEntryBase iconMode;
    private readonly ConfigEntryBase iconLocation;
    private readonly ConfigEntryBase colorLocation;
    private readonly ConfigEntry<int> refreshSeconds;
    private readonly MethodInfo shows;
    private readonly MethodInfo quoteFor;
    private readonly MethodInfo needsFlea;
    private readonly MethodInfo text;
    private readonly MethodInfo colorsPrice;
    private readonly Func<bool> colorsBackground;
    private readonly MethodInfo forItem;
    private readonly MethodInfo panelColor;
    private readonly FieldInfo loading;
    private readonly Color32 normalColor;
    private readonly Color32 lockedColor;
    private bool failed;
    private bool wantsPrice;
    private bool wantsBackground;
    private int revision;

    private CraftPrices(BasePlugin plugin)
    {
        var assembly = plugin.GetType().Assembly;
        var settings = assembly.GetType("PriceIndex.Plugin", true)!;
        var info = assembly.GetType("PriceIndex.PriceInfo", true)!;
        var icons = assembly.GetType("PriceIndex.IconPatches", true)!;
        var tiers = assembly.GetType("PriceIndex.Tiers", true)!;
        var location = assembly.GetType("PriceIndex.ShowIn", true)!;

        iconMode = (ConfigEntryBase)Value(settings, "IconPrice");
        iconLocation = (ConfigEntryBase)Value(settings, "IconIn");
        colorLocation = (ConfigEntryBase)Value(settings, "ColoursIn");
        refreshSeconds = (ConfigEntry<int>)Value(settings, "RefreshSeconds");
        normalColor = (Color32)Value(icons, "TextColour");
        lockedColor = (Color32)Value(icons, "LockedColour");
        loading = info.GetField("Loading", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new MissingFieldException(info.FullName, "Loading");
        shows = Method(info, "Shows", typeof(Item), location);
        quoteFor = Method(info, "For", typeof(Item), typeof(Action), typeof(bool), typeof(bool), typeof(bool));
        needsFlea = Method(icons, "NeedsFlea", typeof(bool), typeof(bool), typeof(bool));
        text = Method(icons, "Text", info, typeof(bool).MakeByRefType(), typeof(Color32?).MakeByRefType());
        colorsPrice = Method(tiers, "get_PricesOn");
        colorsBackground = Method(tiers, "get_ItemBackgroundOn").CreateDelegate<Func<bool>>();
        forItem = Method(tiers, "ForItem", info);
        panelColor = Method(tiers, "Panel", typeof(Color32));
        config = plugin.Config;
        config.SettingChanged += SettingsChanged;
    }

    internal static CraftPrices? Connect()
    {
        if (IL2CPPChainloader.Instance?.Plugins.TryGetValue(PluginId, out var info) != true ||
            info?.Instance is not BasePlugin plugin)
            return null;
        try { return new CraftPrices(plugin); }
        catch (Exception error)
        {
            Plugin.Warn($"Price Index integration is unavailable: {error.GetBaseException().Message}");
            return null;
        }
    }

    internal bool Enabled
    {
        get
        {
            if (failed)
                return false;
            bool price = Plugin.ShowResultPrice && Convert.ToInt32(iconMode.BoxedValue) != 0;
            bool background = CraftSettings.UseItemBackground.Value && colorsBackground();
            if (price != wantsPrice || background != wantsBackground)
            {
                wantsPrice = price;
                wantsBackground = background;
                revision++;
            }
            return price || background;
        }
    }

    internal bool TryRefresh(RecipeArtwork artwork, float now)
    {
        if (artwork.QuoteRevision != revision)
        {
            artwork.QuoteRevision = revision;
            artwork.Price = null;
            artwork.PriceBackground = null;
            artwork.QuoteReadyAt = 0;
        }
        if (!artwork.Requested || now < artwork.QuoteReadyAt)
            return false;

        artwork.QuoteReadyAt = now + Math.Max(5, refreshSeconds.Value);
        try
        {
            var item = artwork.Sample;
            if (item == null)
                return true;

            bool tagged = wantsPrice && (bool)shows.Invoke(null, new[] { item, iconLocation.BoxedValue })!;
            bool backed = wantsBackground && (bool)shows.Invoke(null, new[] { item, colorLocation.BoxedValue })!;
            if (!tagged && !backed)
                return true;
            bool flea = (bool)needsFlea.Invoke(null, new object[] { tagged, false, backed })!;
            artwork.QuoteReadyAt = now + .85f;
            var quote = quoteFor.Invoke(null, new object[] { item, artwork.QuoteReady, false, flea, false });
            if (quote == null)
                return true;

            bool pending = (bool)loading.GetValue(quote)!;
            if (tagged)
            {
                var args = new object?[] { quote, false, null };
                string? label = text.Invoke(null, args) as string;
                artwork.Price = string.IsNullOrWhiteSpace(label) ? null : new CraftPriceTag(label,
                    (bool)colorsPrice.Invoke(null, null)! && args[2] is Color32 tier ? tier :
                        (bool)args[1]! ? lockedColor : normalColor);
            }
            if (!pending && backed)
                artwork.PriceBackground = forItem.Invoke(null, new[] { quote }) is Color32 tier &&
                    panelColor.Invoke(null, new object[] { tier }) is Color32 color ? color : null;
            if (!pending)
                artwork.QuoteReadyAt = now + Math.Max(5, refreshSeconds.Value);
            return true;
        }
        catch (Exception error)
        {
            failed = true;
            Plugin.Warn($"Price Index integration stopped: {error.GetBaseException().Message}");
            return true;
        }
    }

    internal CraftPriceTag? PriceOf(RecipeArtwork artwork) =>
        wantsPrice && !failed && artwork.QuoteRevision == revision ? artwork.Price : null;

    internal Color? BackgroundOf(RecipeArtwork artwork) =>
        wantsBackground && !failed && artwork.QuoteRevision == revision ? artwork.PriceBackground : null;

    private static object Value(Type type, string name) =>
        type.GetField(name, Static)?.GetValue(null) ?? throw new MissingFieldException(type.FullName, name);

    private static MethodInfo Method(Type type, string name, params Type[] arguments) =>
        type.GetMethod(name, Static, null, arguments, null) ?? throw new MissingMethodException(type.FullName, name);

    private void SettingsChanged(object? sender, SettingChangedEventArgs args) => revision++;

    public void Dispose() => config.SettingChanged -= SettingsChanged;
}

using System.Diagnostics;
using Comfort.Common;
using EFT;
using EFT.Hideout;
using EFT.InventoryLogic;
using EFT.UI.DragAndDrop;
using UnityEngine;

namespace HideoutCraftTabs;

internal sealed class RecipeIcons
{
    private static readonly long FrameBudget = (long)(Stopwatch.Frequency * .00125);
    private readonly Dictionary<string, RecipeArtwork> artwork = new(StringComparer.Ordinal);
    private IntPtr sessionId;
    private string? profileId;
    private long elapsedThisFrame;

    internal void BeginFrame() => elapsedThisFrame = 0;

    internal bool TryRequest(RecipeArtwork item)
    {
        if (item.Requested)
            return true;
        if (elapsedThisFrame >= FrameBudget)
            return false;

        long started = Stopwatch.GetTimestamp();
        try { item.Request(); }
        finally { elapsedThisFrame += Stopwatch.GetTimestamp() - started; }
        return true;
    }

    internal void BeginStation()
    {
        var session = Singleton<HideoutRepresentation>.Instance?._session;
        var currentSession = session?.Pointer ?? IntPtr.Zero;
        string? currentProfile = session?.Profile?.Id;
        if (sessionId != currentSession || profileId != currentProfile)
        {
            Clear();
            sessionId = currentSession;
            profileId = currentProfile;
        }
    }

    internal RecipeArtwork ForProduct(MongoID id)
    {
        string key = id.ToString();
        if (!artwork.TryGetValue(key, out var art))
            artwork.Add(key, art = new RecipeArtwork(id));
        return art;
    }

    internal void Clear()
    {
        artwork.Clear();
        sessionId = IntPtr.Zero;
        profileId = null;
    }
}

internal sealed class RecipeArtwork(MongoID id)
{
    internal static readonly Color Neutral = new Color32(21, 29, 34, 255);
    private ItemIcon? icon;
    private string? name;
    private string? shortName;
    internal bool Requested { get; private set; }
    internal Item? Sample { get; private set; }
    internal int QuoteRevision { get; set; } = -1;
    internal volatile float QuoteReadyAt;
    private Action? quoteReady;
    internal Action QuoteReady => quoteReady ??= () => QuoteReadyAt = 0;
    internal CraftPriceTag? Price { get; set; }
    internal Color? PriceBackground { get; set; }
    internal Sprite? Sprite => icon?.Sprite;
    internal bool IsReady => Requested && (icon == null || Sprite != null);
    internal Color Color { get; private set; } = Neutral;
    internal int CategoryMask { get; set; } = -1;
    internal string Name => name ??= id.LocalizedName();
    internal string ShortName => shortName ??= ResolveShortName();

    internal void Request()
    {
        if (Requested)
            return;
        Requested = true;

        try
        {
            var factory = Singleton<ItemFactory>.Instance;
            if (factory == null || !factory.ItemTemplates.TryGetValue(id, out var template) || template == null)
                return;

            var shade = JsonType.TaxonomyColorExtension.ToColor(template.BackgroundColor);
            shade.a = 1;
            Color = UnityEngine.Color.Lerp(Neutral, shade, .70f);
            var item = factory.CreateItem(MongoID.Generate(), id, null);
            if (item == null)
                return;
            item.StackObjectsCount = 1;
            if (Plugin.Prices != null)
                Sample = item;
            icon = ItemViewFactory.LoadItemIcon(item);
        }
        catch (Exception error)
        {
            Plugin.Report(new InvalidOperationException($"Could not load the crafting icon for {id}.", error));
        }
    }

    private string ResolveShortName()
    {
        string label = id.LocalizedShortName();
        return string.IsNullOrWhiteSpace(label) || label.StartsWith(id.ToString(), StringComparison.Ordinal)
            ? Name : label;
    }
}

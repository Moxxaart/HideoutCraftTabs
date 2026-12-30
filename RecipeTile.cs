using EFT.Hideout;
using Il2CppInterop.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HideoutCraftTabs;

internal sealed class RecipeTile
{
    private static readonly Color FrameColor = new Color32(63, 70, 73, 255);
    private static Sprite? tintGradient;
    private readonly RectTransform rect;
    private readonly CanvasGroup visibility;
    private readonly Image frame;
    private readonly Image background;
    private readonly Image icon;
    private readonly TMP_Text name;
    private readonly TMP_Text count;
    private readonly RectTransform fill;
    private TMP_Text? priceText;
    private RectTransform? pricePlate;
    private CraftPriceTag? displayedPrice;
    private Sprite? displayedSprite;
    private Color displayedBackground = RecipeArtwork.Neutral;
    private Color displayedBorder = FrameColor;
    private float displayedIconOpacity = 1;
    private bool complete;
    private bool producing;
    private int styleRevision = -1;
    private Recipe? dragEntry;
    private int revision;

    internal RecipeTile(RectTransform parent, TMP_FontAsset font, CraftTabs tabs, Action<Recipe> select)
    {
        rect = CraftUi.Rect(parent, "Recipe cell");
        rect.pivot = Vector2.up;
        rect.anchorMin = rect.anchorMax = Vector2.up;
        rect.sizeDelta = Vector2.one * CraftGrid.CellSize;
        visibility = rect.gameObject.AddComponent<CanvasGroup>();
        frame = CraftUi.Image(rect, FrameColor, true);
        CraftUi.UseCellBorder(frame);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = frame;
        UnityEngine.Events.UnityAction click = new Action(() =>
        {
            if (Entry is { } recipe)
                select(recipe);
        });
        button.onClick.AddListener(click);
        var gestures = new CraftPointer(rect);
        gestures.Enter = () =>
        {
            if (Entry is { } recipe)
                Plugin.Tooltip.Recipe(rect, recipe.Scheme);
        };
        gestures.Exit = () => Plugin.Tooltip.Leave(rect);
        gestures.RightClick = data =>
        {
            if (Entry is { } recipe)
                tabs.RecipeMenu(recipe, data.position);
        };
        gestures.BeginDrag = data =>
        {
            if (Entry is not { } recipe)
                return;
            dragEntry = recipe;
            tabs.BeginRecipeDrag(recipe, recipe.Artwork.Sprite, data);
        };
        gestures.Drag = data =>
        {
            if (dragEntry != null)
                tabs.MoveDrag(data);
        };
        gestures.EndDrag = () =>
        {
            if (dragEntry == null)
                return;
            dragEntry = null;
            tabs.EndDrag();
        };

        fill = CraftUi.Rect(rect, "Item background");
        CraftUi.Stretch(fill, Vector2.one, -Vector2.one);
        CraftUi.Image(fill, new Color32(8, 10, 12, 255));
        var tint = CraftUi.Rect(fill, "Item rarity background");
        CraftUi.Stretch(tint, Vector2.zero, Vector2.zero);
        background = CraftUi.Image(tint, RecipeArtwork.Neutral);
        background.sprite = TintGradient();
        var art = CraftUi.Rect(fill, "Item icon");
        CraftUi.Stretch(art, new Vector2(2, 8), new Vector2(-2, -12));
        icon = CraftUi.Image(art, Color.white);
        icon.preserveAspect = true;
        icon.enabled = false;

        name = CraftUi.Label(fill, "Item name", font, 11);
        name.alignment = TextAlignmentOptions.TopRight;
        CraftUi.Stretch(name.rectTransform, new Vector2(2, 0), new Vector2(-2, -1));
        count = CraftUi.Label(fill, "Craft result status", font, 11);
        count.alignment = TextAlignmentOptions.MidlineRight;
        count.enableAutoSizing = true;
        count.fontSizeMin = 7;
        count.fontSizeMax = 11;
        CraftUi.Box(count.rectTransform, new Vector2(.5f, 0), Vector2.right, new Vector2(1, 2), new Vector2(-2, 15));
    }

    internal Recipe? Entry { get; private set; }

    internal void Bind(Recipe recipe)
    {
        Entry = recipe;
        revision = -1;
        name.text = recipe.Artwork.ShortName;
        count.text = "";
        rect.gameObject.SetActive(true);
    }

    internal void Place(Vector2 position, float side, float alpha)
    {
        if (rect.anchoredPosition != position)
            rect.anchoredPosition = position;
        if (rect.sizeDelta.x != side)
            rect.sizeDelta = Vector2.one * side;
        visibility.alpha = alpha;
    }

    internal void Refresh(bool selected, ItemsProducerBase producer, int statusRevision, CraftPrices? pricing,
        bool? available, bool dimUnfulfilled)
    {
        if (Entry is not { } recipe)
            return;

        if (revision != statusRevision || styleRevision != CraftSettings.Revision)
        {
            revision = statusRevision;
            styleRevision = CraftSettings.Revision;
            complete = producer.CompleteItemsStorage?.GetItemsCount(recipe.Id) > 0;
            producing = producer.ProducingItems?.ContainsKey(recipe.Id) == true;
            count.text = complete ? "✓" : producing ? "◷" : recipe.Count > 1 ? $"×{recipe.Count}" : "";
            var readyColor = CraftSettings.FinishedColor.Value;
            count.color = complete ? new Color(readyColor.r, readyColor.g, readyColor.b, 1) : Color.white;
        }
        Color border = selected ? CraftSettings.SelectedBorderColor.Value :
            complete ? CraftSettings.FinishedColor.Value :
            available == true ? CraftSettings.FulfilledBorderColor.Value : FrameColor;
        if (displayedBorder != border)
        {
            displayedBorder = border;
            frame.color = border;
        }
        float opacity = dimUnfulfilled && available == false && !complete && !producing ? .58f : 1;
        if (displayedIconOpacity != opacity)
        {
            displayedIconOpacity = opacity;
            icon.color = new Color(1, 1, 1, opacity);
        }
        var sprite = recipe.Artwork.Sprite;
        if (displayedSprite != sprite)
        {
            displayedSprite = sprite;
            icon.sprite = sprite;
            icon.enabled = sprite != null;
        }
        Color tint = RecipeArtwork.Neutral;
        if (CraftSettings.UseItemBackground.Value)
        {
            if (pricing?.BackgroundOf(recipe.Artwork) is { } priceTint)
            {
                priceTint.a = 1;
                tint = Color.Lerp(RecipeArtwork.Neutral, priceTint, .70f);
            }
            else
                tint = recipe.Artwork.Color;
        }
        if (displayedBackground != tint)
        {
            displayedBackground = tint;
            background.color = displayedBackground;
        }
        ShowPrice(pricing?.PriceOf(recipe.Artwork));

    }

    private void ShowPrice(CraftPriceTag? price)
    {
        if (price == displayedPrice)
            return;
        displayedPrice = price;
        if (price == null)
        {
            if (pricePlate != null)
                pricePlate.gameObject.SetActive(false);
            return;
        }

        if (pricePlate == null)
        {
            pricePlate = CraftUi.Rect(fill, "Result price");
            CraftUi.Box(pricePlate, Vector2.zero, new Vector2(.5f, 0), new Vector2(2, 2), new Vector2(-1, 15));
            CraftUi.Panel(pricePlate, new Color32(8, 12, 15, 225));
            priceText = CraftUi.Caption(pricePlate, name.font, "", 11);
            CraftUi.Stretch(priceText.rectTransform, new Vector2(2, 0), new Vector2(-2, 0));
            priceText.enableAutoSizing = true;
            priceText.fontSizeMin = 8;
            priceText.fontSizeMax = 11;
        }
        priceText!.text = price.Text;
        priceText.color = price.Color;
        pricePlate.gameObject.SetActive(true);
    }

    internal void Hide()
    {
        Plugin.Tooltip.Leave(rect);
        dragEntry = null;
        rect.gameObject.SetActive(false);
        Entry = null;
    }

    private static Sprite TintGradient()
    {
        if (tintGradient != null)
            return tintGradient;
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        texture.SetPixel(0, 0, new Color(1, 1, 1, 28f / 255));
        texture.SetPixel(1, 0, new Color(1, 1, 1, 28f / 255));
        texture.SetPixel(0, 1, new Color(1, 1, 1, 105f / 255));
        texture.SetPixel(1, 1, new Color(1, 1, 1, 105f / 255));
        texture.Apply(false, true);
        tintGradient = Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.one * .5f);
        return tintGradient;
    }
}

internal static partial class CraftUi
{
    private static Sprite? cellBorder;

    internal static void UseCellBorder(Image image)
    {
        if (cellBorder == null)
        {
            var texture = new Texture2D(3, 3, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int y = 0; y < 3; y++)
            for (int x = 0; x < 3; x++)
                texture.SetPixel(x, y, Color.white);
            texture.Apply(false, true);
            cellBorder = Sprite.Create(texture, new Rect(0, 0, 3, 3), Vector2.one * .5f,
                100, 0, SpriteMeshType.FullRect, Vector4.one);
        }
        image.sprite = cellBorder;
        image.type = UnityEngine.UI.Image.Type.Sliced;
        image.fillCenter = false;
    }

    internal static RectTransform Rect(Transform parent, string name)
    {
        var rect = new GameObject(name, Il2CppType.Of<RectTransform>()).transform.Cast<RectTransform>();
        rect.SetParent(parent, false);
        return rect;
    }

    internal static void Box(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 min, Vector2 max)
    {
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = min;
        rect.offsetMax = max;
    }

    internal static void Stretch(RectTransform rect, Vector2 min, Vector2 max) =>
        Box(rect, Vector2.zero, Vector2.one, min, max);

    internal static Image Image(RectTransform rect, Color color, bool raycast = false)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = raycast;
        return image;
    }

    internal static TMP_Text Label(RectTransform parent, string name, TMP_FontAsset font, float size)
    {
        var rect = Rect(parent, name);
        var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = font;
        label.fontSize = size;
        label.enableWordWrapping = false;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.richText = false;
        label.raycastTarget = false;
        label.color = new Color32(217, 226, 224, 255);
        return label;
    }

    internal static Scrollbar Scrollbar(RectTransform parent)
    {
        var track = Rect(parent, "Recipe scrollbar");
        Box(track, Vector2.right, Vector2.one, new Vector2(-13, 6), new Vector2(-6, -6));
        Image(track, new Color32(37, 49, 56, 255), true);
        var area = Rect(track, "Sliding area");
        Stretch(area, Vector2.one, -Vector2.one);
        var handle = Rect(area, "Handle");
        Stretch(handle, Vector2.zero, Vector2.zero);

        var scrollbar = track.gameObject.AddComponent<Scrollbar>();
        scrollbar.direction = UnityEngine.UI.Scrollbar.Direction.BottomToTop;
        scrollbar.targetGraphic = Image(handle, new Color32(175, 190, 200, 255), true);
        scrollbar.handleRect = handle;
        scrollbar.value = 1;
        return scrollbar;
    }
}

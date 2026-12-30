using BepInEx.Configuration;
using Comfort.Common;
using EFT;
using EFT.Hideout;
using EFT.InventoryLogic;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using NativeProducers = Il2CppSystem.Collections.Generic.List<EFT.Hideout.ItemsProducerBase>;

namespace HideoutCraftTabs;

internal sealed class CraftTooltip : IDisposable
{
    private enum TooltipKind { Recipe, Producing, Ready }

    private readonly record struct ReadyStamp(IntPtr Storage, int Count, int FirstCompletion);

    private readonly RecipeIcons artwork;
    private readonly ConfigEntry<bool> recipeEnabled;
    private readonly ConfigEntry<bool> stationEnabled;
    private readonly ConfigEntry<float> delay;
    private readonly ConfigEntry<float> opacity;
    private readonly ConfigEntry<int> iconSize;
    private readonly ConfigEntry<int> fontSize;
    private readonly List<(Image Image, RecipeArtwork Artwork)> icons = [];
    private Font? font;
    private Component? owner;
    private AreaWorldPanel? station;
    private NativeProducers? producers;
    private IntPtr areaId;
    private ProductionScheme? scheme;
    private ItemsProducerBase? producer;
    private ProducingItemController? active;
    private ReadyStamp? readyStamp;
    private (ProductionScheme? Recipe, int Quantity) readyResult;
    private int readyCount;
    private float showAt;
    private float refreshAt;
    private RectTransform? canvas;
    private RectTransform? panel;
    private Text? heading;
    private Text? readyCountLabel;
    private int displayedReadyCount;
    private IntPtr builtScheme;
    private TooltipKind builtKind;
    private string? builtLanguage;
    private int builtIconSize;
    private int builtFontSize;
    private float builtOpacity;
    private float iconPollAt;
    private bool hasNewIcons;
    private bool visible;
    private Vector2 lastMouse;
    private Vector2Int lastScreen;

    internal CraftTooltip(RecipeIcons artwork, ConfigFile config)
    {
        this.artwork = artwork;
        recipeEnabled = config.Bind("Tooltips", "RecipeTooltip", true, Describe("recipe_tooltip"));
        stationEnabled = config.Bind("Tooltips", "StationTooltip", true, Describe("station_tooltip"));
        delay = config.Bind("Tooltips", "Delay", .18f, Describe("tooltip_delay", new AcceptableValueRange<float>(0, .75f)));
        opacity = config.Bind("Tooltips", "Opacity", .96f, Describe("tooltip_opacity", new AcceptableValueRange<float>(.5f, 1)));
        iconSize = config.Bind("Tooltips", "IconSize", 54, Describe("tooltip_icon", new AcceptableValueRange<int>(36, 80)));
        fontSize = config.Bind("Tooltips", "FontSize", 20, Describe("tooltip_font", new AcceptableValueRange<int>(14, 30)));
    }

    private static ConfigDescription Describe(string key, AcceptableValueBase? range = null)
    {
        var localized = ModLocale.Describe("settings_group_tooltips", "setting_" + key, "setting_" + key + "_help");
        return new ConfigDescription(localized.Description, range, localized.Tags);
    }

    internal void Recipe(Component target, ProductionScheme recipe)
    {
        if (recipeEnabled.Value && !Input.GetMouseButton(0))
        {
            Enter(target);
            scheme = recipe;
        }
    }

    internal void Station(AreaWorldPanel target)
    {
        if (!stationEnabled.Value || Input.GetMouseButton(0))
            return;

        Enter(target);
        station = target;
    }

    private void RefreshStation()
    {
        scheme = null;
        producer = null;
        active = null;
        readyCount = 0;
        var area = station!.Data;
        if (area == null || !Singleton<HideoutRepresentation>.Instantiated)
            return;
        if (areaId != area.Pointer || producers == null)
        {
            areaId = area.Pointer;
            readyStamp = null;
            readyResult = default;
            producers = Singleton<HideoutRepresentation>.Instance.ProductionController?.GetAreaProducers(area);
            if (producers != null)
                artwork.BeginStation();
        }
        if (producers == null)
            return;

        float shortest = float.PositiveInfinity;
        bool hasCompletedItems = false;
        int count = producers.Count;
        for (int index = 0; index < count; index++)
        {
            var candidate = producers[index];
            if (candidate == null)
                continue;
            var storage = candidate.CompleteItemsStorage;
            int completed = storage?.CompleteItemsCount ?? 0;
            if (completed > 0)
            {
                hasCompletedItems = true;
                var stamp = new ReadyStamp(storage!.Pointer, completed, storage.EarliestCompleteTime);
                if (readyStamp != stamp)
                {
                    readyResult = ReadReadyResult(candidate, storage);
                    readyStamp = stamp;
                }
                if (readyResult.Recipe != null)
                {
                    scheme = readyResult.Recipe;
                    readyCount = readyResult.Quantity;
                    return;
                }
            }

            var craft = candidate.ClosestToEndProducingItem;
            if (craft == null)
                continue;
            float remaining = craft.EstimatedTimeLeft;
            string craftId = craft.SchemeId;
            if (remaining >= shortest || candidate.ProducingItems?.ContainsKey(craftId) != true ||
                candidate.Schemes?.TryGetValue(craftId, out var rawScheme) != true ||
                rawScheme?.TryCast<ProductionScheme>() is not { } eligible)
                continue;
            shortest = remaining;
            active = craft;
            producer = candidate;
            scheme = eligible;
        }

        if (!hasCompletedItems)
        {
            readyStamp = null;
            readyResult = default;
        }
    }

    private static (ProductionScheme? Recipe, int Quantity) ReadReadyResult(ItemsProducerBase producer, IProductionStorage storage)
    {
        var completed = storage.FindCompleteItems();
        if (string.IsNullOrEmpty(completed.Item1) || completed.Item2 == null ||
            producer.Schemes?.TryGetValue(completed.Item1, out var rawScheme) != true ||
            rawScheme?.TryCast<ProductionScheme>() is not { } recipe)
            return default;

        int count = 0;
        var product = recipe.endProduct;
        var items = completed.Item2;
        int itemCount = items.Count;
        for (int index = 0; index < itemCount; index++)
        {
            var item = items[index];
            if (item != null && item.TemplateId == product)
                count += item.StackObjectsCount;
        }
        return count > 0 ? (recipe, count) : default;
    }

    private void Enter(Component target)
    {
        Hide();
        owner = target;
        showAt = Time.unscaledTime + delay.Value;
    }

    internal void Leave(Component target)
    {
        if (owner == target)
            Hide();
    }

    internal void Hide()
    {
        owner = null;
        station = null;
        producers = null;
        areaId = IntPtr.Zero;
        scheme = null;
        producer = null;
        active = null;
        readyStamp = null;
        readyResult = default;
        readyCount = 0;
        refreshAt = 0;
        HidePanel();
    }

    private void HidePanel()
    {
        if (visible && panel != null)
            panel.gameObject.SetActive(false);
        visible = false;
    }

    internal void Tick()
    {
        if (ReferenceEquals(owner, null))
            return;
        bool isStation = !ReferenceEquals(station, null);
        if (owner == null || !owner.gameObject.activeInHierarchy || Input.GetMouseButtonDown(0) ||
            Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.Escape) ||
            !(isStation ? stationEnabled.Value : recipeEnabled.Value))
        {
            Hide();
            return;
        }

        float now = Time.unscaledTime;
        if (now < showAt)
            return;

        bool refreshed = isStation && now >= refreshAt;
        if (refreshed)
        {
            RefreshStation();
            refreshAt = now + (scheme == null ? .45f : .20f);
        }
        if (scheme == null)
        {
            HidePanel();
            return;
        }

        var kind = readyCount > 0 ? TooltipKind.Ready : isStation ? TooltipKind.Producing : TooltipKind.Recipe;
        bool rebuild = panel == null || builtScheme != scheme.Pointer || builtKind != kind ||
            builtLanguage != ModLocale.Language ||
            builtIconSize != iconSize.Value || builtFontSize != fontSize.Value || builtOpacity != opacity.Value;
        if (rebuild)
            Build(scheme, kind);
        if (!visible || rebuild || refreshed)
        {
            if (kind == TooltipKind.Producing)
            {
                string currentHeading = ActiveHeading(producer!.IsWorking, (float)active!.Progress, active.EstimatedTimeLeft);
                if (heading!.text != currentHeading)
                    heading.text = currentHeading;
            }
            else if (kind == TooltipKind.Ready && displayedReadyCount != readyCount)
            {
                displayedReadyCount = readyCount;
                readyCountLabel!.text = $"×{readyCount}";
            }
        }

        UpdateIcons(now);
        var mouse = (Vector2)Input.mousePosition;
        var screen = new Vector2Int(Screen.width, Screen.height);
        if (rebuild || !visible || mouse != lastMouse || screen != lastScreen)
        {
            CraftUi.PlaceOverlay(canvas!, panel!, mouse + new Vector2(16, -16), clamp: true);
            lastMouse = mouse;
            lastScreen = screen;
        }
        if (!visible)
        {
            panel!.gameObject.SetActive(true);
            visible = true;
        }
    }

    private void Build(ProductionScheme recipe, TooltipKind kind)
    {
        canvas ??= CraftUi.Overlay("Hideout Craft Tooltip", 20, false);
        HidePanel();
        if (panel != null)
            Object.Destroy(panel.gameObject);
        icons.Clear();
        iconPollAt = 0;
        hasNewIcons = false;
        readyCountLabel = null;
        displayedReadyCount = 0;
        builtScheme = recipe.Pointer;
        builtKind = kind;
        builtLanguage = ModLocale.Language;
        builtIconSize = iconSize.Value;
        builtFontSize = fontSize.Value;
        builtOpacity = opacity.Value;

        panel = CraftUi.Rect(canvas, "Craft tooltip");
        panel.anchorMin = panel.anchorMax = Vector2.one * .5f;
        panel.pivot = Vector2.up;
        CraftUi.Panel(panel, new Color(.012f, .016f, .021f, builtOpacity));

        var ingredients = new List<ItemRequirement>();
        if (kind != TooltipKind.Ready && recipe.requirements is { } required)
        {
            foreach (var requirement in required)
                if (requirement?.TryCast<ItemRequirement>() is { } item && !string.IsNullOrWhiteSpace(item.TemplateId))
                    ingredients.Add(item);
        }

        const float padding = 6;
        const float sectionPad = 5;
        const float gap = 4;
        const int columns = 4;
        int icon = builtIconSize;
        int textSize = builtFontSize;
        float headerHeight = textSize + 10;
        int rows = (ingredients.Count + columns - 1) / columns;
        float ingredientWidth = rows == 0 ? 0 : Math.Min(ingredients.Count, columns) * (icon + gap) - gap + sectionPad * 2;
        float ingredientHeight = rows == 0 ? 0 : rows * (icon + gap) - gap + sectionPad * 2;
        float outputWidth = Math.Max(icon + 26, textSize * 10.5f);
        float arrowWidth = rows > 0 ? 28 : 0;
        float panelWidth = Math.Max(padding * 2 + ingredientWidth + arrowWidth + outputWidth, textSize * 14);
        var sectionColor = new Color(.021f, .027f, .034f, builtOpacity);
        var header = Box("Header", padding, padding, panelWidth - padding * 2, headerHeight);
        CraftUi.Panel(header, sectionColor);
        heading = Label("Title", "", textSize, padding + 7, padding, panelWidth - padding * 2 - 14,
            headerHeight, TextAnchor.MiddleLeft);

        float headingWidth;
        if (kind == TooltipKind.Producing)
        {
            float seconds = Math.Max(recipe.productionTime, active!.EstimatedTimeLeft);
            heading.text = ActiveHeading(true, 1, seconds);
            float workingWidth = heading.preferredWidth;
            heading.text = ActiveHeading(false, 1, seconds);
            headingWidth = Math.Max(workingWidth, heading.preferredWidth);
        }
        else
        {
            heading.text = kind == TooltipKind.Ready ? ModLocale.Get("recipe_ready")
                : $"{ModLocale.Get("recipe_duration")}   |   {Duration(recipe.productionTime)}";
            headingWidth = heading.preferredWidth;
        }
        panelWidth = Math.Max(panelWidth, Mathf.Ceil(headingWidth) + padding * 2 + 14);
        header.sizeDelta = new Vector2(panelWidth - padding * 2, headerHeight);
        heading.rectTransform.sizeDelta = new Vector2(panelWidth - padding * 2 - 14, headerHeight);

        outputWidth = panelWidth - padding * 2 - ingredientWidth - arrowWidth;
        float bodyTop = padding + headerHeight + gap;
        float resultX = padding + ingredientWidth + arrowWidth;
        var resultBox = Box("Result panel", resultX, bodyTop, outputWidth, 0);
        CraftUi.Panel(resultBox, sectionColor);
        var name = Label("Result name", recipe.endProduct.LocalizedName(), textSize, resultX + sectionPad,
            bodyTop + sectionPad + icon + gap, outputWidth - sectionPad * 2, 0, TextAnchor.UpperCenter);
        name.horizontalOverflow = HorizontalWrapMode.Wrap;
        float nameHeight = Mathf.Max(textSize * 2.3f, name.preferredHeight + 3);
        float resultHeight = icon + nameHeight + gap + sectionPad * 2;
        float bodyHeight = Mathf.Max(ingredientHeight, resultHeight);
        panel.sizeDelta = new Vector2(panelWidth, bodyTop + bodyHeight + padding);
        resultBox.sizeDelta = new Vector2(outputWidth, bodyHeight);
        float resultY = bodyTop + (bodyHeight - resultHeight) / 2 + sectionPad;
        name.rectTransform.anchoredPosition = new Vector2(resultX + sectionPad, -(resultY + icon + gap));
        name.rectTransform.sizeDelta = new Vector2(outputWidth - sectionPad * 2, nameHeight);

        if (rows > 0)
        {
            CraftUi.Panel(Box("Ingredient panel", padding, bodyTop, ingredientWidth, bodyHeight), sectionColor);
            Label("Arrow", "→", textSize + 2, padding + ingredientWidth, bodyTop, arrowWidth, bodyHeight, TextAnchor.MiddleCenter);
        }

        for (int index = 0; index < ingredients.Count; index++)
        {
            var ingredient = ingredients[index];
            float x = padding + sectionPad + index % columns * (icon + gap);
            float y = bodyTop + (bodyHeight - ingredientHeight) / 2 + sectionPad + index / columns * (icon + gap);
            ItemIconAt(new MongoID(ingredient.TemplateId), x, y, icon);
            if (ingredient.IntCount > 1)
                CountAt(ingredient.IntCount.ToString(), Math.Max(textSize - 4, 12), x, y, icon);
        }

        float resultIconX = resultX + (outputWidth - icon) / 2;
        ItemIconAt(recipe.endProduct, resultIconX, resultY, icon);
        if (kind == TooltipKind.Ready)
            readyCountLabel = CountAt("", Math.Max(textSize - 3, 13), resultIconX, resultY, icon);
        else if (recipe.count > 1 && Singleton<ItemFactory>.Instance is { } factory &&
            factory.ItemTemplates.TryGetValue(recipe.endProduct, out var template) && template != null &&
            template.TryCast<AmmoBoxTemplate>() == null)
            CountAt($"×{recipe.count}", Math.Max(textSize - 3, 13), resultIconX, resultY, icon);
    }

    private RectTransform Box(string name, float x, float y, float width, float height) =>
        CraftUi.Place(panel!, name, x, y, width, height);

    private Text Label(string name, string value, int size, float x, float y, float width, float height, TextAnchor alignment)
    {
        font ??= Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var text = Box(name, x, y, width, height).gameObject.AddComponent<Text>();
        text.font = font;
        text.fontSize = size;
        text.alignment = alignment;
        text.color = new Color32(218, 225, 227, 255);
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        text.text = value;
        return text;
    }

    private Text CountAt(string count, int size, float x, float y, int icon)
    {
        var label = Label("Count", count, size, x + 2, y, icon - 4, icon - 2, TextAnchor.LowerRight);
        label.gameObject.AddComponent<Outline>().effectDistance = new Vector2(1, -1);
        return label;
    }

    private void ItemIconAt(MongoID template, float x, float y, int size)
    {
        var frame = Box("Icon", x, y, size, size);
        CraftUi.Panel(frame, new Color(.009f, .013f, .017f));
        var rect = CraftUi.Rect(frame, "Item");
        CraftUi.Stretch(rect, Vector2.one * 2, -Vector2.one * 2);
        var image = CraftUi.Image(rect, Color.white);
        image.preserveAspect = true;
        var item = artwork.ForProduct(template);
        if (item.Sprite is { } sprite && sprite != null)
        {
            image.sprite = sprite;
            return;
        }
        image.enabled = false;
        if (!item.IsReady)
        {
            icons.Add((image, item));
            hasNewIcons |= !item.Requested;
        }
    }

    private void UpdateIcons(float now)
    {
        bool poll = now >= iconPollAt;
        if (icons.Count == 0 || (!poll && !hasNewIcons))
            return;
        if (poll)
            iconPollAt = now + .05f;

        bool attempted = false;
        hasNewIcons = false;
        for (int index = icons.Count - 1; index >= 0; index--)
        {
            var (image, item) = icons[index];
            if (!item.Requested && !attempted)
            {
                attempted = true;
                artwork.TryRequest(item);
            }
            if (!item.Requested)
            {
                hasNewIcons = true;
                continue;
            }
            if (!poll)
                continue;
            var sprite = item.Sprite;
            if (sprite == null && !item.IsReady)
                continue;
            if (sprite != null)
            {
                image.sprite = sprite;
                image.enabled = true;
            }
            icons.RemoveAt(index);
        }
    }

    private static string ActiveHeading(bool working, float progress, float seconds) =>
        $"{ModLocale.Get(working ? "recipe_duration" : "paused")}   |   {Mathf.Clamp01(progress):P0}   |   {Duration(seconds)}";

    private static string Duration(float seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}";
    }

    public void Dispose()
    {
        Hide();
        icons.Clear();
        if (canvas != null)
            Object.Destroy(canvas.gameObject);
        canvas = panel = null;
        heading = readyCountLabel = null;
        builtScheme = IntPtr.Zero;
    }
}

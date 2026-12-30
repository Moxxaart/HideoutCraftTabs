using System.Diagnostics;
using Comfort.Common;
using EFT;
using EFT.Hideout;
using EFT.InputSystem;
using EFT.InventoryLogic;
using EFT.UI;
using Il2CppInterop.Runtime.InteropTypes;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using NativeViews = Il2CppSystem.Collections.Generic.Dictionary<EFT.Hideout.BaseHideoutScheme, EFT.Hideout.IProduceView>;
using NativeItems = Il2CppSystem.Collections.Generic.List<EFT.InventoryLogic.Item>;

namespace HideoutCraftTabs;

internal sealed class CraftGrid : IDisposable
{
    internal const float CellSize = 64;
    private const float Gap = 4;
    private const float TopPadding = 2;
    private const double TileBudgetMs = 2.5;
    private const double RevealTimeoutMs = 300;
    private const float TabBarSlot = 48;

    private readonly ProductionPanel panel;
    private readonly ItemUiContext context;
    private readonly ProduceView template;
    private readonly ItemsProducerBase producer;
    private readonly RecipeIcons icons;
    private readonly bool allowSearch;
    private readonly NativeViews details = new();
    private readonly List<Recipe> recipes = [];
    private readonly List<Recipe> visibleRecipes = [];
    private readonly Dictionary<int, RecipeTile> tiles = [];
    private readonly Stack<RecipeTile> freeTiles = [];
    private readonly List<int> retiredTiles = [];
    private readonly RectTransform detailHost;
    private readonly RectTransform root;
    private readonly RectTransform gridFrame;
    private readonly Image gridSurface;
    private readonly LayoutElement controlsSize;
    private readonly int rows;
    private readonly bool autoFitColumns;
    private readonly int fixedColumns;
    private readonly RectTransform viewport;
    private readonly RectTransform content;
    private readonly CanvasGroup visibility;
    private readonly ScrollRect scroll;
    private readonly TextMeshProUGUI header;
    private readonly TMP_FontAsset font;
    private readonly bool headerWasActive;
    private readonly ValidationInputField? stockSearch;
    private readonly bool stockSearchWasActive;
    private readonly CraftPopup popup = new();
    private readonly CraftTabs tabs;
    private readonly CraftStationSelection selection;
    private readonly CraftSearch search;
    private CraftCategories? categories;
    private readonly ProductionEvents events;
    private readonly Dictionary<string, bool> availability = new(StringComparer.Ordinal);
    private Dictionary<string, NativeItems>? inventory;
    private NativeItems? noIngredients;
    private readonly Il2CppSystem.Action<string> start;
    private readonly Il2CppSystem.Action<string> collect;
    private readonly Il2CppSystem.Action<ProductionScheme> favoriteChanged;
    private ProduceView? detail;
    private Recipe? selected;
    private Recipe? displayed;
    private bool revealSelection;
    private int columns;
    private float cellSize = CellSize;
    private float Step => cellSize + Gap;
    private int nextPrice;
    private int appearanceRevision = -1;
    private int statusRevision;
    private bool favoritesOnly;
    private bool availableOnly;
    private int nextCategoryRecipe;
    private int categoryMask;
    private bool categoriesBuilt;
    private float nextProductionRefresh;
    private bool disposed;
    private string query = "";
    private long revealStarted;

    private CraftGrid(ProductionPanel panel, ItemUiContext context, ProduceView template, bool allowSearch,
        ItemsProducerBase producer, RecipeIcons icons, List<ProductionScheme> schemes, int rows,
        RectTransform container, TextMeshProUGUI header)
    {
        this.panel = panel;
        this.context = context;
        this.template = template;
        this.allowSearch = allowSearch;
        this.producer = producer;
        this.icons = icons;
        this.header = header;
        this.rows = rows;
        autoFitColumns = CraftSettings.AutoFitColumns.Value;
        fixedColumns = CraftSettings.ColumnCount.Value;
        headerWasActive = header.gameObject.activeSelf;
        stockSearch = panel._searchInputField;
        stockSearchWasActive = stockSearch != null && stockSearch.gameObject.activeSelf;
        font = stockSearch?.textComponent?.font ?? header.font;

        icons.BeginStation();
        foreach (var scheme in schemes)
            recipes.Add(new Recipe(scheme, icons.ForProduct(scheme.endProduct)));

        root = CraftUi.Rect(container, "Hideout Craft Tabs layout");
        detailHost = CraftUi.Rect(root, "Selected recipe slot");
        try
        {
            var stack = root.gameObject.AddComponent<VerticalLayoutGroup>();
            stack.spacing = 3;
            stack.childControlHeight = stack.childControlWidth = stack.childForceExpandWidth = true;
            stack.childForceExpandHeight = false;
            var reservation = detailHost.gameObject.AddComponent<LayoutElement>();
            reservation.flexibleWidth = 1;
            var rect = template.transform.TryCast<RectTransform>();
            reservation.minHeight = Mathf.Max(120, rect == null ? 0 :
                Mathf.Max(rect.rect.height - 6, LayoutUtility.GetPreferredHeight(rect)));
            var layout = detailHost.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlHeight = layout.childControlWidth = layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var controlsSlot = CraftUi.Rect(root, "Craft controls slot");
            controlsSize = controlsSlot.gameObject.AddComponent<LayoutElement>();
            UpdateControlsHeight();
            var controls = CraftUi.Rect(controlsSlot, "Tabs and recipes");
            CraftUi.Stretch(controls, new Vector2(-8, 0), new Vector2(4, 0));
            var station = panel.AreaData.Template.Type + "/" + panel.RelatedData.Type;
            var tabStore = CraftTabStore.ForCurrentProfile();
            selection = tabStore.SelectionFor(station);
            tabs = new CraftTabs(this, controls, popup, font, context.Tooltip, tabStore, station, selection,
                Plugin.DynamicTabWidth, Plugin.FixedTabWidth);
            gridFrame = CraftUi.Rect(controls, "Recipe grid frame");
            CraftUi.Stretch(gridFrame, Vector2.zero, new Vector2(0, -TabBarSlot));
            gridSurface = CraftUi.Panel(gridFrame, CraftSettings.GridBackground(), true);
            string initialQuery = stockSearch?.text ?? "";
            if (selection.RecipeId is { } savedId && tabs.Includes(savedId) && recipes.Any(recipe => recipe.Id == savedId))
                initialQuery = "";
            if (stockSearch != null)
                stockSearch.gameObject.SetActive(false);
            search = new CraftSearch(this, gridFrame, popup, font, initialQuery);
            AddCheck("favorites", 0, value => favoritesOnly = value);
            AddCheck("available", .25f, value => availableOnly = value);
            try { categories = new CraftCategories(); }
            catch (Exception error) { Plugin.Report(error); }

            var scrollArea = CraftUi.Rect(gridFrame, "Recipe scroll area");
            CraftUi.Stretch(scrollArea, Vector2.zero, new Vector2(0, -38));
            CraftUi.Image(scrollArea, Color.clear, true);
            scrollArea.SetAsFirstSibling();
            viewport = CraftUi.Rect(scrollArea, "Recipe grid viewport");
            CraftUi.Stretch(viewport, new Vector2(categories?.IsAvailable == true ? 48 : 7, 6), new Vector2(-19, -6));
            viewport.gameObject.AddComponent<RectMask2D>();
            content = CraftUi.Rect(viewport, "Recipe tiles");
            content.pivot = Vector2.up;
            CraftUi.Box(content, Vector2.up, Vector2.one, Vector2.zero, Vector2.zero);
            visibility = content.gameObject.AddComponent<CanvasGroup>();
            visibility.alpha = 0;
            visibility.blocksRaycasts = false;

            scroll = scrollArea.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = Step;
            scroll.verticalScrollbar = CraftUi.Scrollbar(scrollArea);
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            header.gameObject.SetActive(true);
            events = new ProductionEvents(producer);
            start = new Action<string>(id =>
            {
                panel.StartProducing(id);
                events.Mark(ProductionChanges.All);
            });
            collect = new Action<string>(id =>
            {
                panel.GetProducedItems(id);
                events.Mark(ProductionChanges.All);
            });
            favoriteChanged = new Action<ProductionScheme>(scheme =>
            {
                panel.FavoriteSchemeUpdatedHandler(scheme);
                events.Mark(ProductionChanges.Order);
            });
            Search(initialQuery);
            OpenInitialRecipe();
        }
        catch
        {
            try { events?.Dispose(); }
            finally { DestroyLayout(); }
            throw;
        }
    }

    internal IntPtr PanelId => panel.Pointer;
    internal bool IsVisible => !disposed && panel != null && root != null && root.gameObject.activeInHierarchy;
    internal bool IsEditing => IsVisible && (popup.IsEditing || search.IsFocused);
    internal bool TryHandlePopupCommand(ECommand command) => IsVisible && popup.TryHandleCommand(command);

    private void OpenInitialRecipe()
    {
        var purchase = CraftPurchase.ReturningTo(panel.AreaData, panel.Session?.Pointer ?? IntPtr.Zero);
        if (purchase != null && RestorePurchase(purchase))
            return;

        var storage = producer.CompleteItemsStorage;
        if (storage?.CompleteItemsCount > 0)
        {
            string? completeId = storage.FindCompleteItems().Item1;
            if (!string.IsNullOrEmpty(completeId) && OpenRecipe(completeId))
                return;
            var ready = recipes.Find(recipe => storage.GetItemsCount(recipe.Id) > 0);
            if (ready != null && OpenRecipe(ready.Id))
                return;
        }

        selected = selection.RecipeId is { } savedId ? visibleRecipes.Find(recipe => recipe.Id == savedId) : null;
        revealSelection = selected != null;
    }

    internal CraftPurchaseOrigin? PurchaseOrigin(ProduceView view)
    {
        if (view != detail || displayed is not { } recipe || panel.Session is not { } session)
            return null;
        var (mode, tab) = tabs.CurrentView;
        return new CraftPurchaseOrigin(panel.AreaData, session.Pointer, recipe.Id, mode, tab);
    }

    internal bool RestorePurchase(CraftPurchaseOrigin origin)
    {
        if (!IsVisible || panel.AreaData.Pointer != origin.Area.Pointer || panel.Session?.Pointer != origin.Session)
            return false;
        tabs.RestoreView(origin.View, origin.Tab);
        return OpenRecipe(origin.RecipeId);
    }

    private bool OpenRecipe(string id)
    {
        var recipe = recipes.Find(entry => entry.Id == id);
        if (recipe == null)
            return false;
        tabs.RevealRecipe(id);
        if (!visibleRecipes.Contains(recipe) && query.Length > 0)
            search.ClearForRestore();
        Select(recipe);
        revealSelection = true;
        return true;
    }

    private void AddCheck(string key, float offset, Action<bool> change)
    {
        var rect = CraftUi.Rect(gridFrame, key);
        var edge = new Vector2(offset, 1);
        CraftUi.Box(rect, edge, new Vector2(offset + .23f, 1), new Vector2(8, -32), new Vector2(0, -7));
        var box = CraftUi.Rect(rect, "Checkbox");
        CraftUi.Box(box, Vector2.zero, Vector2.up, new Vector2(0, 3), new Vector2(20, -2));
        CraftUi.Image(box, new Color32(159, 176, 180, 255));
        var inset = CraftUi.Rect(box, "Checkbox center");
        CraftUi.Stretch(inset, Vector2.one, -Vector2.one);
        CraftUi.Image(inset, new Color32(10, 14, 16, 255));
        var checkRect = CraftUi.Rect(inset, "Check");
        CraftUi.Stretch(checkRect, Vector2.one * 3, -Vector2.one * 3);
        var check = CraftUi.Image(checkRect, new Color32(167, 195, 205, 255));
        check.enabled = false;
        bool enabled = false;
        CraftUi.Button(rect, Color.clear, () =>
        {
            enabled = !enabled;
            check.enabled = enabled;
            change(enabled);
            FilterChanged();
        });
        var text = CraftUi.Caption(rect, font, ModLocale.Get(key), 18);
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.rectTransform.offsetMin = new Vector2(28, 0);
    }

    internal static CraftGrid? TryCreate(ProductionPanel panel, ItemUiContext context, ProduceView template,
        bool allowSearch, ItemsProducerBase producer, RecipeIcons icons, int rows)
    {
        var container = panel._container;
        var header = panel._header;
        var sorted = panel.GetSortedSchemes(false);
        if (container == null || header == null || sorted == null)
            return null;

        var schemes = new List<ProductionScheme>();
        foreach (var scheme in sorted)
            if (scheme != null)
                schemes.Add(scheme);
        return schemes.Count == 0 ? null : new CraftGrid(panel, context, template, allowSearch, producer,
            icons, schemes, rows, container, header);
    }

    internal void AttachViews()
    {
        var originalViews = panel._views;
        var originalList = panel._viewList;
        try
        {
            panel._viewList = null;
            panel._views = details;
        }
        catch
        {
            panel._viewList = originalList;
            panel._views = originalViews;
            throw;
        }
    }

    internal void Search(string? text)
    {
        query = text?.Trim() ?? "";
        FilterChanged();
    }

    internal void FilterChanged()
    {
        RefreshFilter();
        scroll.StopMovement();
        content.anchoredPosition = Vector2.zero;
    }

    private void RefreshFilter()
    {
        visibleRecipes.Clear();
        foreach (var recipe in recipes)
            if (tabs.Includes(recipe.Id) && (!favoritesOnly || recipe.Scheme.FavoriteScheme) &&
                (categories?.Matches(recipe) ?? true) && recipe.Matches(query, search.Scope) &&
                (!availableOnly || IsAvailable(recipe)))
                visibleRecipes.Add(recipe);
        if (selected != null && !visibleRecipes.Contains(selected))
            selected = null;
        ResizeContent();
    }

    private bool IsAvailable(Recipe recipe)
    {
        if (availability.TryGetValue(recipe.Id, out bool available))
            return available;

        if (inventory == null)
        {
            inventory = new Dictionary<string, NativeItems>(StringComparer.Ordinal);
            var stash = Singleton<HideoutRepresentation>.Instance?.AllStashItems;
            if (stash != null)
                foreach (var item in stash)
                {
                    if (item == null)
                        continue;
                    string id = item.TemplateId.ToString();
                    if (!inventory.TryGetValue(id, out var items))
                        inventory[id] = items = new NativeItems();
                    items.Add(item);
                }
        }

        noIngredients ??= new NativeItems();
        available = true;
        var requirements = recipe.Scheme.RequiredItems;
        if (requirements != null)
            foreach (var requirement in requirements)
            {
                if (requirement == null)
                    continue;
                requirement.Test(inventory.GetValueOrDefault(requirement.TemplateId, noIngredients));
                if (requirement.UserItemsCount >= requirement.IntCount)
                    continue;
                available = false;
                break;
            }
        return availability[recipe.Id] = available;
    }

    private void RefreshOrder()
    {
        var sorted = panel.GetSortedSchemes(true);
        if (sorted == null)
            return;
        var positions = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var scheme in sorted)
            if (scheme != null)
                positions.TryAdd(scheme._id, positions.Count);
        recipes.Sort((left, right) => positions.GetValueOrDefault(left.Id, int.MaxValue)
            .CompareTo(positions.GetValueOrDefault(right.Id, int.MaxValue)));
        if (!categoriesBuilt)
            nextCategoryRecipe = 0;
        RefreshFilter();
    }

    private void ResizeContent()
    {
        if (columns == 0)
            return;
        int rows = (visibleRecipes.Count + columns - 1) / columns;
        content.sizeDelta = new Vector2(0, rows == 0 ? 0 : TopPadding + rows * Step - Gap);
        float end = Mathf.Max(0, content.sizeDelta.y - viewport.rect.height);
        var position = content.anchoredPosition;
        if (position.y < 0 || position.y > end)
            content.anchoredPosition = new Vector2(position.x, Mathf.Clamp(position.y, 0, end));
    }

    private void UpdateControlsHeight() =>
        controlsSize.minHeight = controlsSize.preferredHeight = rows * Step - Gap + TopPadding + 12 + 38 + TabBarSlot;

    internal void Tick(int batchSize)
    {
        popup.Tick();
        tabs.Tick(Plugin.DynamicTabWidth, Plugin.FixedTabWidth);
        if (appearanceRevision != CraftSettings.Revision)
        {
            appearanceRevision = CraftSettings.Revision;
            gridSurface.color = CraftSettings.GridBackground();
        }
        UpdateProduction();
        if (!ReferenceEquals(selected, displayed))
            ShowSelected();

        var rect = viewport.rect;
        if (rect.width < 24 || rect.height <= 0)
            return;
        int nextColumns = autoFitColumns
            ? Mathf.Max(1, Mathf.FloorToInt((rect.width + Gap) / (CellSize + Gap)))
            : Mathf.Min(fixedColumns, Mathf.Max(1, Mathf.FloorToInt((rect.width + Gap) / (24 + Gap))));
        float nextSize = autoFitColumns ? Mathf.Min(CellSize, rect.width) :
            Mathf.Clamp(Mathf.Floor((rect.width - (nextColumns - 1) * Gap) / nextColumns), 24, 96);
        bool resized = cellSize != nextSize;
        if (columns != nextColumns || resized)
        {
            columns = nextColumns;
            cellSize = nextSize;
            scroll.scrollSensitivity = Step;
            UpdateControlsHeight();
            ResizeContent();
        }
        if (revealSelection && !resized)
        {
            revealSelection = false;
            int index = selected != null ? visibleRecipes.IndexOf(selected) : -1;
            if (index >= 0)
            {
                float rowBottom = TopPadding + (index / columns) * Step + cellSize;
                content.anchoredPosition = new Vector2(0, Mathf.Max(0, rowBottom - rect.height));
            }
        }

        float offset = Mathf.Clamp(content.anchoredPosition.y, 0, Mathf.Max(0, content.rect.height - rect.height));
        int first = Mathf.Min(visibleRecipes.Count, Mathf.Max(0, Mathf.FloorToInt((offset - TopPadding) / Step)) * columns);
        int end = Mathf.Min(visibleRecipes.Count, Mathf.Max(0, Mathf.CeilToInt((offset + rect.height - TopPadding) / Step)) * columns);
        int bufferedEnd = Mathf.Min(visibleRecipes.Count, end + columns);
        if (revealStarted == 0)
            revealStarted = Stopwatch.GetTimestamp();
        PrepareIcons(first, end, batchSize);
        var pricing = Plugin.Prices is { Enabled: true } adapter ? adapter : null;
        bool pricesCanLoad = visibility.blocksRaycasts;
        bool dimUnfulfilled = CraftSettings.DimUnfulfilled.Value;

        retiredTiles.Clear();
        foreach (var pair in tiles)
            if (pair.Key < first || pair.Key >= bufferedEnd || pair.Value.Entry != visibleRecipes[pair.Key])
                retiredTiles.Add(pair.Key);
        foreach (int index in retiredTiles)
        {
            var tile = tiles[index];
            tiles.Remove(index);
            tile.Hide();
            freeTiles.Push(tile);
        }

        long started = Stopwatch.GetTimestamp();
        int created = 0;
        bool ready = true;
        for (int index = first; index < bufferedEnd; index++)
        {
            var recipe = visibleRecipes[index];
            if (!tiles.TryGetValue(index, out var tile))
            {
                if (created >= batchSize || (created > 0 && Stopwatch.GetElapsedTime(started).TotalMilliseconds >= TileBudgetMs))
                {
                    ready &= index >= end;
                    break;
                }
                created++;
                tile = freeTiles.Count > 0 ? freeTiles.Pop() : new RecipeTile(content, font, tabs, Select);
                tile.Bind(recipe);
                tiles.Add(index, tile);
            }

            float top = TopPadding + (index / columns) * Step;
            float shown = Mathf.Min(top + cellSize, offset + rect.height) - Mathf.Max(top, offset);
            tile.Place(new Vector2((index % columns) * Step, -top), cellSize, Mathf.Clamp01(shown / cellSize));
            bool? readyToStart = availability.TryGetValue(recipe.Id, out bool available) ? available : null;
            tile.Refresh(ReferenceEquals(recipe, selected), producer, statusRevision, pricing, readyToStart, dimUnfulfilled);
            if (index < end && !visibility.blocksRaycasts && !recipe.Artwork.IsReady &&
                Stopwatch.GetElapsedTime(revealStarted).TotalMilliseconds < RevealTimeoutMs)
                ready = false;
        }
        if (ready && !visibility.blocksRaycasts)
        {
            visibility.alpha = 1;
            visibility.blocksRaycasts = true;
        }
        PrepareCategories(batchSize, started);
        if (pricesCanLoad && Stopwatch.GetElapsedTime(started).TotalMilliseconds < TileBudgetMs)
        {
            if (pricing != null)
                PreparePrices(pricing, first, end);
            if (dimUnfulfilled || CraftSettings.FulfilledBorderColor.Value.a > 0)
                PrepareAvailability(first, end, started);
        }
    }

    private void PrepareAvailability(int first, int end, long started)
    {
        int checkedCount = 0;
        for (int index = first; index < end && checkedCount < 8; index++)
        {
            var recipe = visibleRecipes[index];
            if (availability.ContainsKey(recipe.Id))
                continue;
            if (Stopwatch.GetElapsedTime(started).TotalMilliseconds >= TileBudgetMs)
                break;
            IsAvailable(recipe);
            checkedCount++;
        }
    }

    private void PreparePrices(CraftPrices pricing, int first, int end)
    {
        if (nextPrice < first || nextPrice >= end)
            nextPrice = first;
        float now = Time.unscaledTime;
        for (int i = first; i < end; i++)
        {
            int index = nextPrice++;
            if (nextPrice == end)
                nextPrice = first;
            if (pricing.TryRefresh(visibleRecipes[index].Artwork, now))
                break;
        }
    }

    private void UpdateProduction()
    {
        float now = Time.unscaledTime;
        if (now < nextProductionRefresh)
            return;
        var changes = events.Consume();
        if (changes == ProductionChanges.None)
            return;
        nextProductionRefresh = now + .15f;
        if ((changes & ProductionChanges.Inventory) != 0)
        {
            inventory = null;
            availability.Clear();
        }
        if ((changes & ProductionChanges.Status) != 0)
            statusRevision++;
        if ((changes & ProductionChanges.Order) != 0)
            RefreshOrder();
        else if (availableOnly && (changes & ProductionChanges.Inventory) != 0)
            RefreshFilter();
    }

    private void PrepareCategories(int limit, long started)
    {
        if (categoriesBuilt || categories?.IsAvailable != true ||
            Stopwatch.GetElapsedTime(started).TotalMilliseconds >= TileBudgetMs)
            return;

        try
        {
            int prepared = 0;
            while (nextCategoryRecipe < recipes.Count)
            {
                var recipe = recipes[nextCategoryRecipe++];
                var art = recipe.Artwork;
                if (art.CategoryMask < 0)
                {
                    art.CategoryMask = categories.Classify(recipe.Scheme.endProduct);
                    prepared++;
                }
                categoryMask |= art.CategoryMask;
                if (prepared >= limit || Stopwatch.GetElapsedTime(started).TotalMilliseconds >= TileBudgetMs)
                    break;
            }
            if (nextCategoryRecipe == recipes.Count)
            {
                categories.Build(gridFrame, font, context.Tooltip, categoryMask, FilterChanged);
                categoriesBuilt = true;
            }
        }
        catch (Exception error)
        {
            Plugin.Report(error);
            categories = null;
            viewport.offsetMin = new Vector2(7, 6);
        }
    }

    private void PrepareIcons(int first, int end, int limit)
    {
        int requested = 0;
        for (int index = first; index < end; index++)
        {
            var artwork = visibleRecipes[index].Artwork;
            if (artwork.Requested)
                continue;
            if (!icons.TryRequest(artwork) || ++requested >= limit)
                break;
        }
    }

    private void Select(Recipe recipe)
    {
        selected = recipe;
        selection.RecipeId = recipe.Id;
    }

    private void ShowSelected()
    {
        CloseDetail();
        if (selected == null)
            return;

        detail = Object.Instantiate(template, detailHost, false);
        detail.gameObject.SetActive(true);
        detail.Show(context, panel.InventoryController, selected.Scheme, producer, start, collect, allowSearch);
        detail.add_OnUpdateFavoriteSchemesList(favoriteChanged);
        details.Add(selected.Scheme, detail);
        displayed = selected;
    }

    private void CloseDetail()
    {
        details.Clear();
        displayed = null;
        if (detail == null)
            return;

        var old = detail;
        detail = null;
        try
        {
            old.remove_OnUpdateFavoriteSchemesList(favoriteChanged);
            old.Close();
        }
        finally
        {
            old.gameObject.SetActive(false);
            Object.Destroy(old.gameObject);
        }
    }

    internal void RestoreStockView()
    {
        if (panel != null && panel.isActiveAndEnabled && template != null)
            panel.ShowProduceView(context, template, allowSearch, producer);
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        try
        {
            try { events.Dispose(); }
            finally { CloseDetail(); }
        }
        finally { DestroyLayout(); }
    }

    private void DestroyLayout()
    {
        tabs?.Dispose();
        popup.Dispose();
        if (header != null)
            header.gameObject.SetActive(headerWasActive);
        if (stockSearch != null)
            stockSearch.gameObject.SetActive(stockSearchWasActive);
        Destroy(root);

        static void Destroy(RectTransform rect)
        {
            if (rect == null)
                return;
            rect.gameObject.SetActive(false);
            Object.Destroy(rect.gameObject);
        }
    }
}

internal sealed record Recipe(ProductionScheme Scheme, RecipeArtwork Artwork)
{
    internal string Id { get; } = Scheme._id;
    internal int Count { get; } = Scheme.count;
    private string[]? components;

    internal bool Matches(string query, CraftSearchScope scope)
    {
        if (query.Length == 0)
            return true;
        if (scope != CraftSearchScope.Components && (MatchesText(Artwork.Name) || MatchesText(Artwork.ShortName)))
            return true;
        if (scope == CraftSearchScope.Result)
            return false;
        components ??= ReadComponents();
        return components.Any(MatchesText);

        bool MatchesText(string text) => text.Contains(query, StringComparison.CurrentCultureIgnoreCase);
    }

    private string[] ReadComponents()
    {
        var names = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        var required = Scheme.RequiredItems;
        if (required != null)
            foreach (var requirement in required)
            {
                if (requirement == null || string.IsNullOrWhiteSpace(requirement.TemplateId))
                    continue;
                var id = new MongoID(requirement.TemplateId);
                names.Add(id.LocalizedName());
                names.Add(id.LocalizedShortName());
            }
        return names.ToArray();
    }
}

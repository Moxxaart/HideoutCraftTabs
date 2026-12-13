using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using Comfort.Common;
using EFT;
using EFT.Hideout;
using EFT.InventoryLogic;
using EFT.UI;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using FilterType = EFT.UI.FilterPanel.EFilterItemType;

namespace HideoutCraftTabs
{
    internal sealed class CraftGrid : MonoBehaviour
    {
        private const float CellWidth = 64f;
        private const float CellGap = 4f;
        private const float GridTopPadding = 2f;
        private const float PanelRightExtension = 4f;
        private const double IconBudgetMs = 1.25;
        private const double PriceBudgetMs = 1.5;
        private const double GridRevealTimeoutMs = 300;
        private static readonly FilterType[] Categories =
        {
            FilterType.All, FilterType.Weapon, FilterType.Magazine, FilterType.Ammo,
            FilterType.Meds, FilterType.Food, FilterType.Knife, FilterType.Mod, FilterType.Grenade,
            FilterType.Barter, FilterType.Rig, FilterType.Goggles, FilterType.Container, FilterType.Armor,
            FilterType.Info, FilterType.Keys, FilterType.Special
        };

        private static readonly Color Panel = new Color32(11, 15, 18, 244);
        private static readonly Color TextColor = new Color32(192, 195, 182, 255);
        private readonly List<RecipeEntry> entries = new();
        private readonly List<RecipeEntry> filtered = new();
        private readonly Dictionary<int, RecipeTile> visibleTiles = new();
        private readonly List<int> retired = new();
        private readonly Stack<RecipeTile> spareTiles = new();
        private readonly Dictionary<FilterType, FilterTab> tabs = new Dictionary<FilterType, FilterTab>();
        private ProductionPanel? panel;
        private ItemUiContext? itemUi;
        private ItemsProducerBase? producer;
        private ProduceView? detailTemplate;
        private ProduceView? detail;
        private RecipeEntry? shownDetail;
        private RectTransform? detailHost;
        private TextMeshProUGUI? productionHeader;
        private bool stockHeaderWasActive;
        private CraftTabBar? customTabs;
        private ValidationInputField? searchField;
        private CraftSearch? searchControl;
        private static CraftSearch? activeSearch;
        private bool stockSearchWasActive;
        private bool allowSearch;
        private bool availabilityDirty;
        private Coroutine? buildIndex;
        private bool indexReady;
        private bool revealStarted;
        private VerticalLayoutGroup? stationLayout;
        private float originalSpacing;
        private RectTransform? root;
        private RectTransform? panelStack;
        private RectTransform? grid;
        private RectTransform? viewport;
        private RectTransform? contents;
        private LayoutElement? gridSize;
        private CanvasGroup? gridVisibility;
        private float lastGridWidth;
        private float cellSize = CellWidth;
        private int columnCount = 1;
        private ScrollRect? scroll;
        private TMP_FontAsset? font;
        private static readonly CategoryRules CategoryFields = new();
        private FilterType category = FilterType.All;
        private RecipeEntry? selected;
        private string search = string.Empty;
        private bool favoritesOnly;
        private bool availableOnly;
        private bool initializationFailed;
        private float nextRefresh;
        private int availabilityRevision;
        private ILookup<MongoID, Item>? stashInventory;
        private long iconRevealWaitStarted;

        internal static bool SearchIsFocused => activeSearch?.IsFocused == true;
        internal Dictionary<BaseHideoutScheme, IProduceView> Details { get; } =
            new Dictionary<BaseHideoutScheme, IProduceView>();

        internal bool Attach(ProductionPanel workbench, RectTransform container, ValidationInputField input,
            TextMeshProUGUI header, ItemUiContext itemContext, ProduceView template,
            ItemsProducerBase itemsProducer, bool availableSearch)
        {
            if (initializationFailed || itemsProducer == null || itemContext == null || template == null)
                return false;

            Detach();
            try
            {
                iconRevealWaitStarted = Stopwatch.GetTimestamp();
                var schemes = workbench.GetSortedSchemes(false).ToArray();
                if (schemes.Length == 0)
                    return false;

                panel = workbench;
                itemUi = itemContext;
                detailTemplate = template;
                producer = itemsProducer;
                allowSearch = availableSearch;
                productionHeader = header;
                stockHeaderWasActive = header.gameObject.activeSelf;
                header.gameObject.SetActive(true);
                searchField = input;
                search = input != null ? input.text.Trim() : string.Empty;
                font = input != null && input.textComponent != null
                    ? input.textComponent.font
                    : TMP_Settings.defaultFontAsset;
                RecipeOutput.StartProfile();
                ReserveDetails(container, template);
                BuildPanel(container);
                customTabs!.Bind(this, workbench.AreaData.Template.Type + "/" + workbench.RelatedData.Type);
                TightenStationLayout(container);
                buildIndex = StartCoroutine(BuildRecipeIndex(schemes));
                return true;
            }
            catch (Exception error)
            {
                Detach();
                initializationFailed = true;
                Plugin.Log.LogError(error);
                return false;
            }
        }

        private IEnumerator BuildRecipeIndex(ProductionScheme[] schemes)
        {
            // Let the station draw its controls and reserve the grid and details before indexing.
            yield return null;
            var nativeRules = CategoryFields.Rules;
            long slice = Stopwatch.GetTimestamp();
            foreach (var scheme in schemes)
            {
                var entry = new RecipeEntry(scheme);
                entries.Add(entry);
                if (nativeRules != null && entry.Output.CategoryMask < 0)
                    entry.Output.CategoryMask = Classify(entry.Output);
                if (MillisecondsSince(slice) >= 2.5)
                {
                    yield return null;
                    slice = Stopwatch.GetTimestamp();
                }
            }

            if (nativeRules != null)
            {
                var inventory = MonoBehaviourSingleton<CommonUI>.Instantiated
                    ? MonoBehaviourSingleton<CommonUI>.Instance.InventoryScreen : null;
                var stash = inventory?._simpleStashPanel ?? inventory?.GetComponentInChildren<SimpleStashPanel>(true);
                var filterPanel = stash?._filterPanel;
                if (filterPanel != null && filterPanel._filterTabs?.Length == nativeRules.Length)
                    BuildCategories(filterPanel, nativeRules);
            }
            indexReady = true;
            buildIndex = null;
            availabilityDirty = true;
            RefreshVisibility(false);
        }

        internal bool ApplySearch(string text)
        {
            if (root == null)
                return false;

            search = text.Trim();
            RefreshVisibility(true, waitForIcons: false);
            return true;
        }

        internal void FilterUpdate() => RefreshVisibility(true);
        internal bool ShowRecipeMenu(ProductionScheme scheme, Vector2 position) =>
            customTabs != null && customTabs.ShowRecipeMenu(scheme._id, position);

        internal void InvalidateAvailability() => availabilityDirty = true;

        internal void RefreshOrder()
        {
            if (root == null || panel == null)
                return;

            var order = panel.GetSortedSchemes(true).Select((scheme, index) => (scheme, index))
                .ToDictionary(entry => entry.scheme, entry => entry.index);
            entries.Sort((left, right) =>
                (order.TryGetValue(left.Scheme, out var leftIndex) ? leftIndex : int.MaxValue)
                .CompareTo(order.TryGetValue(right.Scheme, out var rightIndex) ? rightIndex : int.MaxValue));
            availabilityDirty = true;
            RefreshVisibility(false);
        }

        internal void Detach()
        {
            if (buildIndex != null)
                StopCoroutine(buildIndex);
            buildIndex = null;
            CloseDetail();
            CraftPopup.Close(this);
            if (ReferenceEquals(activeSearch, searchControl))
                activeSearch = null;
            searchControl = null;
            if (searchField != null)
                searchField.gameObject.SetActive(stockSearchWasActive);
            searchField = null;
            if (productionHeader != null)
                productionHeader.gameObject.SetActive(stockHeaderWasActive);
            productionHeader = null;
            selected = null;
            foreach (var tile in visibleTiles.Values)
                tile.Park();
            foreach (var tile in spareTiles)
                tile.Park();
            if (detailHost != null)
            {
                detailHost.gameObject.SetActive(false);
                Destroy(detailHost.gameObject);
            }
            detailHost = null;
            if (stationLayout != null)
            {
                stationLayout.spacing = originalSpacing;
                LayoutRebuilder.MarkLayoutForRebuild((RectTransform)stationLayout.transform);
            }
            stationLayout = null;
            customTabs = null;
            if (root != null)
            {
                root.gameObject.SetActive(false);
                Destroy(root.gameObject);
            }
            root = null;
            panelStack = null;
            entries.Clear();
            filtered.Clear();
            visibleTiles.Clear();
            spareTiles.Clear();
            retired.Clear();
            tabs.Clear();
            grid = null;
            gridVisibility = null;
            gridSize = null;
            contents = null;
            lastGridWidth = 0f;
            cellSize = CellWidth;
            columnCount = 1;
            scroll = null;
            viewport = null;
            panel = null;
            producer = null;
            itemUi = null;
            detailTemplate = null;
            search = string.Empty;
            category = FilterType.All;
            favoritesOnly = false;
            availableOnly = false;
            indexReady = false;
            revealStarted = false;
            iconRevealWaitStarted = 0;
            nextRefresh = 0f;
            stashInventory = null;
        }

        private void OnDisable() => Detach();

        private void LateUpdate()
        {
            if (!indexReady || root == null || viewport == null || grid == null)
                return;

            FitGridToWidth();
            if (lastGridWidth <= 0f || viewport.rect.height <= 0f)
                return;

            if (availabilityDirty && Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + 0.2f;
                availabilityDirty = false;
                availabilityRevision++;
                stashInventory = null;
                if (availableOnly)
                    RefreshVisibility(false);
            }

            if (revealStarted && !ReferenceEquals(selected, shownDetail))
            {
                ShowSelected();
                return;
            }

            RenderVisibleTiles();
        }

        private void RenderVisibleTiles()
        {
            if (grid == null || viewport == null || gridVisibility == null)
                return;

            float height = viewport.rect.height;
            float offset = Mathf.Clamp(grid.anchoredPosition.y, 0f, Mathf.Max(0f, grid.rect.height - height));
            float step = cellSize + CellGap;
            int first = Mathf.Min(filtered.Count, Mathf.Max(0, Mathf.FloorToInt((offset - GridTopPadding) / step)) * columnCount);
            int end = Mathf.Min(filtered.Count, Mathf.Max(0, Mathf.CeilToInt((offset + height - GridTopPadding) / step)) * columnCount);
            int bufferedFirst = Mathf.Max(0, first - columnCount);
            int bufferedEnd = Mathf.Min(filtered.Count, end + columnCount);
            bool opening = !revealStarted;
            int batchSize = CraftSettings.BatchSize.Value;
            PrepareArtwork(first, end, opening, batchSize);

            retired.Clear();
            foreach (var pair in visibleTiles)
            {
                int index = pair.Key;
                if (index < bufferedFirst || index >= bufferedEnd || pair.Value.Entry != filtered[index])
                    retired.Add(index);
            }
            foreach (int index in retired)
            {
                var tile = visibleTiles[index];
                visibleTiles.Remove(index);
                tile.Recycle();
                spareTiles.Push(tile);
            }

            long started = Stopwatch.GetTimestamp();
            long budget = Stopwatch.Frequency / 400;
            int remaining = batchSize;
            bool showPrice = CraftSettings.ShowResultPrice.Value;
            bool useBackground = CraftSettings.UseItemBackground.Value;
            bool ready = true;

            UpdateRange(first, end, inViewport: true);
            if (ready)
            {
                UpdateRange(bufferedFirst, first, inViewport: false);
                UpdateRange(end, bufferedEnd, inViewport: false);
                if (!gridVisibility.blocksRaycasts)
                    TryRevealGrid(gridVisibility, first, end);
            }

            if (ready)
                revealStarted = true;

            void UpdateRange(int from, int to, bool inViewport)
            {
                for (int index = from; index < to; index++)
                {
                    var entry = filtered[index];
                    if (!visibleTiles.TryGetValue(index, out var tile))
                    {
                        bool canBuild = remaining > 0 &&
                            (remaining == batchSize || Stopwatch.GetTimestamp() - started < budget);
                        if (!canBuild)
                        {
                            if (inViewport)
                                ready = false;
                            continue;
                        }
                        remaining--;
                        CheckAvailability(entry);
                        if (spareTiles.Count != 0)
                            tile = spareTiles.Pop();
                        else
                            tile = RecipeTile.Rent(grid, font);
                        tile.Bind(this, entry, entry == selected, showPrice, useBackground);
                        visibleTiles.Add(index, tile);
                    }
                    else if (CheckAvailability(entry))
                    {
                        tile.RefreshStyle();
                    }

                    float top = GridTopPadding + (index / columnCount) * step;
                    tile.Place(new Vector2((index % columnCount) * step, -top), cellSize);
                    float shown = Mathf.Min(top + cellSize, offset + height) - Mathf.Max(top, offset);
                    tile.SetEdgeFade(Mathf.Clamp01(shown / cellSize));

                    tile.UpdateIcon();
                    tile.UpdateAppearance(showPrice, useBackground);
                }
            }
        }

        private void TryRevealGrid(CanvasGroup visibility, int first, int end)
        {
            if (iconRevealWaitStarted != 0 && MillisecondsSince(iconRevealWaitStarted) < GridRevealTimeoutMs)
            {
                for (int i = first; i < end; i++)
                {
                    var output = filtered[i].Output;
                    if (!visibleTiles[i].HasIcon && output.Template != null && (!output.IconRequested || output.Icon != null))
                        return;
                }
            }

            visibility.alpha = 1f;
            visibility.blocksRaycasts = true;
        }

        private void PrepareArtwork(int first, int end, bool opening, int batchSize)
        {
            // Work on the current viewport only. No item requests are made on station hover.
            long iconStarted = Stopwatch.GetTimestamp();
            int iconsRequested = 0;
            for (int recipeIndex = first; recipeIndex < end; recipeIndex++)
            {
                var output = filtered[recipeIndex].Output;
                if (output.IconRequested || output.Template == null)
                    continue;

                // The engine can do synchronous work before returning the async icon handle.
                output.RequestIcon();
                iconsRequested++;
                if (iconsRequested >= batchSize || MillisecondsSince(iconStarted) >= IconBudgetMs)
                    break;
            }
            var pricing = CraftPricing.Instance;
            bool prices = CraftSettings.ShowResultPrice.Value;
            bool colors = CraftSettings.UseItemBackground.Value;
            if (pricing != null && (prices || colors))
            {
                long started = Stopwatch.GetTimestamp();
                float now = Time.unscaledTime;
                int limit = opening ? 4 : 2;
                for (int pass = 0; pass < limit; pass++)
                {
                    RecipeOutput? candidate = null;
                    for (int i = first; i < end; i++)
                    {
                        var output = filtered[i].Output;
                        if (output.LastQuoteFrame != Time.frameCount && output.NextQuoteAt <= now &&
                            (candidate == null || output.NextQuoteAt < candidate.NextQuoteAt) &&
                            ((prices && !output.PriceComplete) || (colors && !output.ColorComplete)))
                            candidate = output;
                    }
                    if (candidate == null)
                        break;

                    candidate.NextQuoteAt = now + 0.35f;
                    candidate.LastQuoteFrame = Time.frameCount;
                    pricing.Refresh(candidate, prices && !candidate.PriceComplete, colors && !candidate.ColorComplete);
                    if (CraftPricing.Instance == null || MillisecondsSince(started) >= PriceBudgetMs)
                        break;
                }
            }
        }

        private void FitGridToWidth()
        {
            if (grid == null || gridSize == null || root == null || panelStack == null)
                return;

            float width = grid.rect.width + PanelRightExtension - panelStack.offsetMax.x;
            if (width <= 0f || Mathf.Approximately(lastGridWidth, width))
                return;

            lastGridWidth = width;
            if (CraftSettings.AutoFitColumns.Value)
            {
                columnCount = Mathf.Max(1, Mathf.FloorToInt((width + CellGap) / (CellWidth + CellGap)));
                cellSize = CellWidth;
                float usedWidth = columnCount * (CellWidth + CellGap) - CellGap;
                float inset = Mathf.Clamp(width - usedWidth - 5f, 0f, 20f);
                panelStack.offsetMax = new Vector2(PanelRightExtension - inset, 0f);
            }
            else
            {
                panelStack.offsetMax = new Vector2(PanelRightExtension, 0f);
                columnCount = CraftSettings.ColumnCount.Value;
                cellSize = Mathf.Clamp(Mathf.Floor((width - (columnCount - 1) * CellGap) / columnCount), 24f, 96f);
                gridSize.minHeight = gridSize.preferredHeight = GridHeight(cellSize);
                var layout = root.GetComponent<LayoutElement>();
                layout.minHeight = layout.preferredHeight = 48f + GridHeight(cellSize);
            }
            ResizeContent();
        }

        private void ResizeContent()
        {
            if (grid == null)
                return;

            int rows = (filtered.Count + columnCount - 1) / columnCount;
            grid.sizeDelta = new Vector2(0f, rows == 0 ? 0f : GridTopPadding + rows * (cellSize + CellGap) - CellGap);
        }

        private static float GridHeight(float cell) =>
            45f + GridTopPadding + (cell + CellGap) * CraftSettings.RowCount.Value - CellGap;

        private bool CheckAvailability(RecipeEntry entry)
        {
            if (producer == null || entry.AvailabilityRevision == availabilityRevision)
                return false;

            entry.AvailabilityRevision = availabilityRevision;
            stashInventory ??= Singleton<HideoutRepresentation>.Instance.AllStashItems.ToLookup(item => item.TemplateId);
            bool available = true;
            foreach (var requirement in entry.Scheme.RequiredItems)
            {
                requirement.Test(stashInventory[new MongoID(requirement.TemplateId)]);
                available &= requirement.UserItemsCount >= requirement.IntCount;
            }
            entry.Available = available;
            entry.Complete = producer.CompleteItemsStorage?.GetItemsCount(entry.Scheme._id) > 0;
            entry.Producing = producer.ProducingItems?.ContainsKey(entry.Scheme._id) == true;
            return true;
        }

        private void TightenStationLayout(RectTransform container)
        {
            stationLayout = container.GetComponentsInParent<VerticalLayoutGroup>()
                .FirstOrDefault(layout => layout.spacing > 20f &&
                    layout.GetComponentInChildren<DescriptionPanel>(true) != null &&
                    layout.GetComponentInChildren<BonusesPanel>(true) != null);
            if (stationLayout == null)
                return;

            originalSpacing = stationLayout.spacing;
            stationLayout.spacing = Mathf.Max(16f, originalSpacing - 25f);
            LayoutRebuilder.MarkLayoutForRebuild((RectTransform)stationLayout.transform);
        }

        private void ReserveDetails(RectTransform container, ProduceView template)
        {
            detailHost = NewRect("Selected recipe slot", container);
            var reservation = detailHost.gameObject.AddComponent<LayoutElement>();
            reservation.flexibleWidth = 1f;
            float templateHeight = template.transform is RectTransform templateRect
                ? Mathf.Max(templateRect.rect.height, LayoutUtility.GetPreferredHeight(templateRect)) : 0f;
            reservation.minHeight = Mathf.Max(128f, templateHeight);
            var layout = detailHost.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
        }

        private void BuildPanel(RectTransform container)
        {
            root = NewRect("Hideout Craft Tabs layout", container);
            var layout = root.gameObject.AddComponent<LayoutElement>();
            layout.flexibleWidth = 1f;
            layout.minHeight = layout.preferredHeight = 48f + GridHeight(CellWidth);
            var stack = panelStack = NewRect("Tabs and recipes", root);
            Stretch(stack, new Vector2(-8f, 0f), new Vector2(PanelRightExtension, 0f));
            var stackLayout = stack.gameObject.AddComponent<VerticalLayoutGroup>();
            stackLayout.spacing = 6f;
            stackLayout.childControlHeight = stackLayout.childControlWidth = true;
            stackLayout.childForceExpandHeight = false;
            stackLayout.childForceExpandWidth = true;

            customTabs = CraftTabBar.Create(stack);
            var panelFrame = NewRect("Recipe grid frame", stack);
            gridSize = panelFrame.gameObject.AddComponent<LayoutElement>();
            gridSize.minHeight = gridSize.preferredHeight = GridHeight(CellWidth);
            CraftUi.Panel(panelFrame, CraftSettings.GridBackground(), rounded: true);

            var inside = NewRect("Recipe grid contents", panelFrame);
            contents = inside;
            Stretch(inside, new Vector2(1f, 1f), new Vector2(-1f, -1f));
            AddToggle(inside, CraftSettings.Text("favorites"), 7f, value => favoritesOnly = value);
            AddToggle(inside, CraftSettings.Text("available"), 228f, value => availableOnly = value);
            if (searchField != null)
            {
                stockSearchWasActive = searchField.gameObject.activeSelf;
                searchField.gameObject.SetActive(false);
            }
            searchControl = activeSearch = CraftSearch.Create(this, inside, font, search);

            var area = NewRect("Recipe grid scroll area", inside);
            Stretch(area, new Vector2(48f, 6f), new Vector2(-7f, -38f));
            scroll = area.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 32f;
            Fill(area.gameObject, Color.clear, true);

            viewport = NewRect("Recipe grid viewport", area);
            Stretch(viewport, Vector2.zero, new Vector2(-12f, 0f));
            viewport.gameObject.AddComponent<RectMask2D>();
            var bar = NewRect("Recipe scrollbar", area);
            bar.anchorMin = new Vector2(1f, 0f);
            bar.anchorMax = Vector2.one;
            bar.offsetMin = new Vector2(-6f, 0f);
            bar.offsetMax = Vector2.zero;
            var scrollbar = bar.gameObject.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            var handle = NewRect("Handle", bar);
            Stretch(handle, Vector2.zero, Vector2.zero);
            scrollbar.targetGraphic = Fill(handle.gameObject, new Color32(175, 190, 200, 255), true);
            scrollbar.handleRect = handle;

            grid = NewRect("Recipe tiles", viewport);
            grid.anchorMin = new Vector2(0f, 1f);
            grid.anchorMax = Vector2.one;
            grid.pivot = new Vector2(0f, 1f);
            grid.sizeDelta = Vector2.zero;
            gridVisibility = grid.gameObject.AddComponent<CanvasGroup>();
            gridVisibility.alpha = 0f;
            gridVisibility.blocksRaycasts = false;
            scroll.viewport = viewport;
            scroll.content = grid;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }

        private void BuildCategories(FilterPanel stash, FilterPanel.FilterRule[] nativeRules)
        {
            var railViewport = NewRect("Recipe category viewport", contents!);
            railViewport.anchorMin = Vector2.zero;
            railViewport.anchorMax = Vector2.up;
            railViewport.offsetMin = new Vector2(7f, 6f);
            railViewport.offsetMax = new Vector2(43f, -38f);
            railViewport.gameObject.AddComponent<RectMask2D>();
            Fill(railViewport.gameObject, Color.clear, true);
            var rail = NewRect("Recipe category tabs", railViewport);
            PlaceTopLeft(rail, 0f, 0f, 36f, 0f);
            int visible = 0;
            foreach (var type in Categories)
            {
                var nativeIndex = Array.FindIndex(nativeRules, rule => rule.Type == type);
                if (nativeIndex < 0 || stash._filterTabs[nativeIndex] == null)
                    continue;
                if (type != FilterType.All && !entries.Any(entry => MatchesCategory(entry, type)))
                    continue;

                var tab = Instantiate(stash._filterTabs[nativeIndex], rail, false);
                tab.name = type.ToString();
                var rect = (RectTransform)tab.transform;
                PlaceTopLeft(rect, 0f, visible++ * 35f, 36f, 32f);
                tab.enabled = false;
                tab.SetInteractable(true);
                var input = tab.gameObject.AddComponent<RecipePointer>();
                input.Bind(() => SelectCategory(type), () => type.ToString().Localized(), tab.Hover);
                tab.gameObject.SetActive(true);
                tabs.Add(type, tab);
            }
            rail.sizeDelta = new Vector2(36f, Mathf.Max(0f, visible * 35f - 3f));
            var railScroll = railViewport.gameObject.AddComponent<ScrollRect>();
            railScroll.horizontal = false;
            railScroll.movementType = ScrollRect.MovementType.Clamped;
            railScroll.scrollSensitivity = 20f;
            railScroll.viewport = railViewport;
            railScroll.content = rail;
            foreach (var tab in tabs)
                tab.Value.UpdateVisual(tab.Key == FilterType.All, false);
        }

        private void SelectCategory(FilterType type)
        {
            category = type;
            foreach (var tab in tabs)
                tab.Value.UpdateVisual(tab.Key == category, false);
            RefreshVisibility(true);
        }

        private void AddToggle(RectTransform parent, string caption, float x, Action<bool> setValue)
        {
            var row = NewRect(caption, parent);
            PlaceTopLeft(row, x, 6f, 206f, 24f);
            var toggle = row.gameObject.AddComponent<Toggle>();
            var background = NewRect("Checkbox", row);
            PlaceTopLeft(background, 0f, 3f, 20f, 20f);
            var frame = Fill(background.gameObject, TextColor, true);
            CraftUi.UseBorderOnly(frame);
            toggle.targetGraphic = frame;
            var center = NewRect("Checkbox background", background);
            Stretch(center, new Vector2(1f, 1f), new Vector2(-1f, -1f));
            Fill(center.gameObject, Panel);
            var check = NewRect("Check", center);
            Stretch(check, new Vector2(3f, 3f), new Vector2(-3f, -3f));
            toggle.graphic = Fill(check.gameObject, TextColor);
            toggle.isOn = false;
            toggle.navigation = new Navigation { mode = Navigation.Mode.None };
            var label = NewRect("Label", row);
            Stretch(label, new Vector2(28f, 0f), Vector2.zero);
            var text = label.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = font;
            text.text = caption;
            text.color = TextColor;
            text.fontSize = 18f;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.raycastTarget = true;
            toggle.onValueChanged.AddListener(value =>
            {
                setValue(value);
                RefreshVisibility(true);
            });
        }

        private void RefreshVisibility(bool resetScroll, bool waitForIcons = true)
        {
            if (!indexReady || root == null)
                return;

            if (resetScroll)
                iconRevealWaitStarted = waitForIcons ? Stopwatch.GetTimestamp() : 0;

            var scope = searchControl?.Scope ?? CraftSearchScope.Result;
            filtered.Clear();
            foreach (var entry in entries)
            {
                if ((customTabs != null && !customTabs.Includes(entry.Scheme)) ||
                    (favoritesOnly && !entry.Scheme.FavoriteScheme) || !MatchesCategory(entry, category) ||
                    !entry.Contains(search, scope))
                    continue;
                if (availableOnly)
                {
                    CheckAvailability(entry);
                    if (!entry.Available)
                        continue;
                }
                filtered.Add(entry);
            }

            if (selected != null && !filtered.Contains(selected))
            {
                selected = null;
            }
            ResizeContent();
            if (resetScroll && scroll != null && grid != null)
            {
                scroll.StopMovement();
                grid.anchoredPosition = Vector2.zero;
                if (gridVisibility != null)
                {
                    gridVisibility.alpha = 0f;
                    gridVisibility.blocksRaycasts = false;
                }
            }
        }

        private static int Classify(RecipeOutput output)
        {
            if (output.Template == null)
                return 0;

            MongoID candidate = output.Id;
            Type? itemType = null;
            var templates = Singleton<ItemFactory>.Instance.ItemTemplates;
            for (int level = 0; level < 32; level++)
            {
                if (JsonTypes.TypeTable.TryGetValue(candidate, out itemType))
                    break;
                if (!templates.TryGetValue(candidate, out var template) || template.ParentId is not MongoID parent)
                    break;
                candidate = parent;
            }
            if (itemType == null)
                return 0;

            int mask = 0;
            foreach (var type in Categories)
            {
                if (CategoryFields.Types.TryGetValue(type, out var matches) &&
                    matches.Any(check => check.IsAssignableFrom(itemType)))
                    mask |= 1 << (int)type;
            }
            return mask;
        }

        private static bool MatchesCategory(RecipeEntry entry, FilterType type) => type == FilterType.All ||
            (entry.Output.CategoryMask >= 0 && (entry.Output.CategoryMask & (1 << (int)type)) != 0);

        internal void Select(RecipeEntry entry)
        {
            selected = entry;
        }

        private void RefreshSelection()
        {
            foreach (var tile in visibleTiles.Values)
                tile.SetSelected(ReferenceEquals(selected, tile.Entry));
        }

        private void ShowSelected()
        {
            RefreshSelection();
            if (ReferenceEquals(shownDetail, selected))
                return;

            CloseDetail();
            if (selected == null || detailHost == null || panel == null || itemUi == null || producer == null ||
                detailTemplate == null)
                return;

            detail = Instantiate(detailTemplate, detailHost, false);
            detail.gameObject.SetActive(true);
            detail.Show(itemUi, panel.InventoryController, selected.Scheme, producer,
                panel.StartProducing, panel.GetProducedItems, allowSearch);
            detail.OnUpdateFavoriteSchemesList += panel.FavoriteSchemeUpdatedHandler;
            Details.Add(selected.Scheme, detail);
            shownDetail = selected;
        }

        private void CloseDetail()
        {
            Details.Clear();
            shownDetail = null;
            if (detail == null)
                return;

            if (panel != null)
                detail.OnUpdateFavoriteSchemesList -= panel.FavoriteSchemeUpdatedHandler;
            detail.Close();
            detail.gameObject.SetActive(false);
            Destroy(detail.gameObject);
            detail = null;
        }

        internal static RectTransform NewRect(string name, Transform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            return rect;
        }

        internal static void Stretch(RectTransform rect, Vector2 min, Vector2 max)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = min;
            rect.offsetMax = max;
        }

        private static void PlaceTopLeft(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }

        internal static Image Fill(GameObject target, Color color, bool raycast = false)
        {
            var image = target.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        private static double MillisecondsSince(long start) => (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;

        private sealed class CategoryRules
        {
            private FilterPanel.FilterRule[]? rules;
            internal FilterPanel.FilterRule[]? Rules
            {
                get
                {
                    if (rules != null)
                        return rules;

                    rules = AccessTools.Field(typeof(FilterPanel), "_filterRules")?.GetValue(null) as FilterPanel.FilterRule[];
                    if (rules == null)
                        return null;
                    var byType = rules.Select(rule => (rule.Type,
                        Types: AccessTools.Field(rule.GetType(), "_types")?.GetValue(rule) as Type[]))
                        .Where(rule => rule.Types != null);
                    foreach (var group in byType.GroupBy(rule => rule.Type))
                        Types.Add(group.Key, group.SelectMany(rule => rule.Types!).Distinct().ToArray());
                    return rules;
                }
            }
            internal readonly Dictionary<FilterType, Type[]> Types = new();
        }
    }
}

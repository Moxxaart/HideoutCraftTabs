using EFT.UI;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace HideoutCraftTabs;

internal sealed class CraftTabs : IDisposable
{
    private const int PageSize = 5;
    private const float MinimumWidth = 54;
    private const float MaximumWidth = 216;
    private readonly CraftGrid grid;
    private readonly CraftPopup popup;
    private readonly TMP_FontAsset font;
    private readonly SimpleTooltip? tooltip;
    private readonly CraftTabStore store;
    private readonly CraftStationSelection selection;
    private readonly List<CraftTab> tabs;
    private readonly RectTransform bar;
    private readonly Image backdrop;
    private readonly RectTransform row;
    private readonly Button previous;
    private readonly Button next;
    private readonly Button listButton;
    private readonly RectTransform activeMark;
    private readonly RectTransform insertMark;
    private readonly TabSlot[] slots = new TabSlot[PageSize];
    private static Font? tabFont;
    private CraftTabColors colors = new();
    private int appearanceRevision = -1;
    private CraftTab? selected;
    private CraftListView view;
    private int first;
    private int shown;
    private float lastWidth;
    private bool dynamicWidth;
    private int fixedWidth;
    private CraftTab? draggedTab;
    private Button? dragSource;
    private Recipe? draggedRecipe;
    private RectTransform? dragCanvas;
    private RectTransform? dragGhost;
    private Image? dragImage;
    private int pageDirection;
    private float nextPage;

    internal CraftTabs(CraftGrid grid, RectTransform parent, CraftPopup popup, TMP_FontAsset font,
        SimpleTooltip? tooltip, CraftTabStore store, string station, CraftStationSelection selection,
        bool dynamicWidth, int fixedWidth)
    {
        this.grid = grid;
        this.popup = popup;
        this.font = font;
        this.tooltip = tooltip;
        this.dynamicWidth = dynamicWidth;
        this.fixedWidth = fixedWidth;
        this.store = store;
        this.selection = selection;
        tabs = store.ForStation(station);
        view = selection.View ?? CraftListView.Tab;
        if (view == CraftListView.Tab)
        {
            selected = selection.Tab is { } tab && tabs.Contains(tab) ? tab : tabs.Find(candidate => candidate.LastSelected);
            if (selected == null)
                view = CraftListView.All;
        }
        first = Math.Max(0, tabs.IndexOf(selected!) - PageSize + 1);

        bar = CraftUi.Rect(parent, "Craft Tabs");
        CraftUi.Box(bar, Vector2.up, Vector2.one, new Vector2(0, -42), Vector2.zero);
        backdrop = CraftUi.Panel(bar, new Color(.019f, .025f, .031f, CraftSettings.TabBarBackgroundOpacity.Value));
        row = CraftUi.Rect(bar, "Tab strip controls");
        CraftUi.Stretch(row, Vector2.one * 4, -Vector2.one * 4);
        var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 4;
        layout.childControlHeight = layout.childControlWidth = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = true;

        previous = Control("", 32, () => Page(-1));
        AddChevron(previous, -1);
        for (int index = 0; index < PageSize; index++)
        {
            int slotIndex = index;
            var button = Control("", MinimumWidth, () => Select(slots[slotIndex].Tab, CraftListView.Tab), addCaption: false);
            var labelRect = CraftUi.Rect(button.transform, "Tab title");
            CraftUi.Stretch(labelRect, new Vector2(4, 1), new Vector2(-4, -1));
            var label = labelRect.gameObject.AddComponent<Text>();
            label.font = tabFont ??= Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 18;
            label.color = new Color32(222, 228, 231, 255);
            label.alignment = TextAnchor.MiddleCenter;
            label.supportRichText = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.raycastTarget = false;
            var outline = labelRect.gameObject.AddComponent<Outline>();
            var slot = slots[index] = new TabSlot(button, label, outline, button.GetComponent<LayoutElement>());
            var gestures = new CraftPointer(button.targetGraphic.rectTransform);
            gestures.RightClick = _ => { if (slot.Tab != null) Edit(slot.Tab, button); };
            gestures.BeginDrag = data => BeginTabDrag(slot, data);
            gestures.Drag = MoveDrag;
            gestures.Drop = data => DropOn(slot.Tab, button.targetGraphic.rectTransform, data);
            gestures.EndDrag = () => { if (dragSource == button) EndDrag(); };
        }

        CraftUi.Rect(row, "Tab strip spacer").gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
        next = Control("", 32, () => Page(1));
        AddChevron(next, 1);
        listButton = Control("", 34, OpenListMenu);
        for (int row = 0; row < 4; row++)
        {
            var stroke = CraftUi.Rect(listButton.transform, "Drop-down triangle");
            stroke.anchorMin = stroke.anchorMax = Vector2.one * .5f;
            stroke.sizeDelta = new Vector2(8 - 2 * row, 1.5f);
            stroke.anchoredPosition = new Vector2(0, 2 - 1.5f * row);
            CraftUi.Image(stroke, new Color32(213, 224, 229, 255));
        }
        var listGestures = new CraftPointer(listButton.targetGraphic.rectTransform);
        listGestures.Drop = data => DropOn(null, listButton.targetGraphic.rectTransform, data);
        Button add = null!;
        add = Control("+", 34, () => Edit(null, add));
        activeMark = CraftUi.Rect(bar, "Active tab underline");
        CraftUi.Image(activeMark, new Color(.54f, .62f, .66f, .88f));
        insertMark = CraftUi.Rect(bar, "Tab drop position");
        CraftUi.Image(insertMark, new Color(.68f, .79f, .84f));
        insertMark.gameObject.SetActive(false);
        Refresh();
    }

    internal bool Includes(string id) => view switch
    {
        CraftListView.Tab => selected?.Recipes.Contains(id) == true,
        CraftListView.Unassigned => !tabs.Any(tab => tab.Recipes.Contains(id)),
        _ => true
    };

    internal (CraftListView View, CraftTab? Tab) CurrentView => (view, selected);

    internal void RestoreView(CraftListView mode, CraftTab? tab)
    {
        if (mode == view && tab == selected)
            return;
        if (mode != CraftListView.Tab || tab != null && tabs.Contains(tab))
        {
            Select(tab, mode);
            RevealSelection();
        }
    }

    internal void RevealRecipe(string id)
    {
        if (Includes(id))
            return;
        var tab = tabs.Find(candidate => candidate.Recipes.Contains(id));
        Select(tab, tab == null ? CraftListView.All : CraftListView.Tab);
        RevealSelection();
    }

    internal void Tick(bool useDynamicWidth, int tabWidth)
    {
        if ((draggedRecipe != null || draggedTab != null) && !Input.GetMouseButton(0))
            EndDrag();
        if (draggedRecipe != null && dragGhost != null && dragGhost.gameObject.activeSelf)
            PositionRecipeGhost();
        if (appearanceRevision != CraftSettings.Revision || !Mathf.Approximately(bar.rect.width, lastWidth) ||
            dynamicWidth != useDynamicWidth || fixedWidth != tabWidth)
        {
            bool firstLayout = lastWidth < 150;
            dynamicWidth = useDynamicWidth;
            fixedWidth = tabWidth;
            Refresh();
            if (firstLayout)
                RevealSelection();
        }
        if (pageDirection != 0 && Time.unscaledTime >= nextPage)
        {
            Page(pageDirection);
            nextPage = Time.unscaledTime + .55f;
        }
    }

    private void Refresh()
    {
        if (appearanceRevision != CraftSettings.Revision)
        {
            appearanceRevision = CraftSettings.Revision;
            colors = new CraftTabColors();
            backdrop.color = new Color(.019f, .025f, .031f, CraftSettings.TabBarBackgroundOpacity.Value);
            foreach (var slot in slots)
            {
                float width = CraftSettings.TabLabelOutlineWidth.Value;
                slot.Outline.effectColor = CraftSettings.TabLabelOutlineColor.Value;
                slot.Outline.effectDistance = new Vector2(width, -width);
                slot.Outline.enabled = width > 0 && slot.Outline.effectColor.a > 0;
            }
        }
        insertMark.gameObject.SetActive(false);
        lastWidth = bar.rect.width;
        float widthLeft = Mathf.Max(MinimumWidth, (lastWidth > 150 ? lastWidth : 880) - 164);
        shown = 0;
        Button? active = view == CraftListView.Tab ? null : listButton;
        foreach (var slot in slots)
        {
            int index = first + shown;
            var tab = index < tabs.Count ? tabs[index] : null;
            float width = tab == null ? 0 : dynamicWidth
                ? Mathf.Clamp(Mathf.Ceil(Measure(slot.Label, tab.Name)) + 22, MinimumWidth, MaximumWidth)
                : fixedWidth;
            if (tab == null || widthLeft < MinimumWidth || (shown > 0 && width > widthLeft))
            {
                slot.Tab = null;
                slot.Button.gameObject.SetActive(false);
                continue;
            }

            width = Mathf.Min(width, widthLeft);
            slot.Tab = tab;
            slot.Label.text = FitTitle(slot.Label, tab.Name, width - 12);
            slot.Layout.preferredWidth = width;
            bool isActive = view == CraftListView.Tab && tab == selected;
            slot.Button.targetGraphic.color = colors.Resolve(CraftTabColors.StoredOption(tab), isActive);
            slot.Button.gameObject.SetActive(true);
            CraftUi.Tooltip(slot.Button.targetGraphic.rectTransform, tooltip,
                slot.Label.text != tab.Name ? tab.Name : "");
            if (isActive)
                active = slot.Button;
            shown++;
            widthLeft -= width + 4;
        }
        previous.interactable = first > 0;
        next.interactable = first + shown < tabs.Count;
        listButton.targetGraphic.color = view == CraftListView.Tab ? colors.Default : colors.Active;
        activeMark.gameObject.SetActive(active != null);
        if (active != null)
        {
            activeMark.SetParent(active.transform, false);
            CraftUi.Box(activeMark, Vector2.zero, Vector2.right, new Vector2(5, 2), new Vector2(-5, 4));
        }
    }

    private void Page(int direction)
    {
        if (direction > 0 && first + shown >= tabs.Count)
            return;
        first = Mathf.Clamp(first + direction, 0, Math.Max(0, tabs.Count - 1));
        Refresh();
    }

    private void Select(CraftTab? tab, CraftListView mode)
    {
        if (mode == CraftListView.Tab && tab == null)
            return;
        selected = tab;
        view = mode;
        selection.Tab = tab;
        selection.View = mode;
        if (tab != null)
        {
            foreach (var candidate in tabs)
                candidate.LastSelected = candidate == tab;
            store.Save();
        }
        grid.FilterChanged();
        Refresh();
    }

    private void RevealSelection()
    {
        if (selected == null || slots.Any(slot => slot.Tab == selected))
            return;
        first = Math.Max(0, tabs.IndexOf(selected));
        Refresh();
    }

    private void OpenListMenu()
    {
        var menu = popup.Open(CraftUi.Below(listButton.targetGraphic.rectTransform), new Vector2(192, 76));
        Add("unassigned", CraftListView.Unassigned, 6);
        Add("all", CraftListView.All, 40);

        void Add(string title, CraftListView mode, float y)
        {
            var rect = CraftUi.Place(menu, title, 6, y, 180, 30);
            CraftUi.Button(rect, view == mode ? CraftUi.Selection : CraftUi.Control, () =>
            {
                popup.Dispose();
                Select(null, mode);
            }, framed: true);
            CraftUi.Caption(rect, font, (view == mode ? "✓  " : "") + ModLocale.Get(title));
        }
    }

    private void Edit(CraftTab? tab, Button anchor)
    {
        var menu = popup.Open(CraftUi.Below(anchor.targetGraphic.rectTransform), new Vector2(296, 158));
        var input = CraftUi.InputField(CraftUi.Place(menu, "Tab name", 8, 8, 194, 36), font, ModLocale.Get("tab_name"),
            32, fontSize: 19);
        input.selectionColor = new Color32(39, 79, 103, 255);
        input.SetTextWithoutNotify(tab?.Name ?? "");
        popup.Editor = input;
        string? color = CraftTabColors.StoredOption(tab);
        var save = CraftUi.Place(menu, "Save", 211, 8, 34, 36);
        CraftUi.Button(save, CraftUi.Selection, Commit, framed: true);
        CraftUi.Caption(save, font, "✓", 22);
        CraftUi.Tooltip(save, tooltip, ModLocale.Get("save_tab"));
        UnityEngine.Events.UnityAction<string> submit = new Action<string>(_ => Commit());
        input.onSubmit.AddListener(submit);

        var remove = CraftUi.Place(menu, tab == null ? "Cancel" : "Delete", 253, 8, 34, 36);
        CraftUi.Button(remove, tab == null ? CraftUi.Control : new Color32(66, 29, 34, 255), Delete, framed: true);
        CraftUi.Caption(remove, font, "×", 22);
        CraftUi.Tooltip(remove, tooltip, ModLocale.Get(tab == null ? "cancel_tab" : "delete_tab"));
        var mark = CraftUi.Caption(menu, font, "✓", 15);
        mark.gameObject.SetActive(false);
        for (int i = 0; i < colors.Count; i++)
        {
            string? option = colors.Option(i);
            var swatch = CraftUi.Place(menu, "Tab color", 10 + (i % 7) * 40, 54 + (i / 7) * 33, 33, 25);
            CraftUi.Button(swatch, colors.Resolve(option, false), Mark, framed: true);
            if (string.Equals(color, option, StringComparison.OrdinalIgnoreCase))
                Mark();

            void Mark()
            {
                color = option;
                mark.transform.SetParent(swatch, false);
                CraftUi.Stretch(mark.rectTransform, Vector2.zero, Vector2.zero);
                mark.gameObject.SetActive(true);
            }
        }
        EventSystem.current?.SetSelectedGameObject(input.gameObject);
        input.ActivateInputField();

        void Commit()
        {
            string name = input.text.Trim();
            if (name.Length == 0)
                return;
            if (tab == null)
            {
                tabs.Add(tab = new CraftTab());
                first = Math.Max(0, tabs.Count - PageSize);
            }
            tab.Name = name;
            tab.Color = color;
            popup.Dispose();
            Select(tab, CraftListView.Tab);
            RevealSelection();
        }

        void Delete()
        {
            popup.Dispose();
            if (tab == null || !tabs.Remove(tab))
                return;
            first = Math.Min(first, Math.Max(0, tabs.Count - 1));
            if (tab == selected)
                Select(tabs.ElementAtOrDefault(first), tabs.Count > 0 ? CraftListView.Tab : CraftListView.All);
            else
            {
                store.Save();
                grid.FilterChanged();
                Refresh();
            }
            if (tabs.Count == 0)
                store.Save();
        }
    }

    internal void RecipeMenu(Recipe recipe, Vector2 pointer)
    {
        var tab = selected;
        if (tab?.Recipes.Contains(recipe.Id) != true)
            return;
        var menu = popup.Open(pointer, new Vector2(218, 44));
        var row = CraftUi.Place(menu, "Remove recipe", 6, 6, 206, 32);
        CraftUi.Button(row, CraftUi.Control, () =>
        {
            popup.Dispose();
            if (tab.Recipes.Remove(recipe.Id))
            {
                store.Save();
                grid.FilterChanged();
            }
        }, framed: true);
        CraftUi.Caption(row, font, ModLocale.Get("remove_recipe"));
    }

    internal void BeginRecipeDrag(Recipe recipe, Sprite? sprite, PointerEventData data)
    {
        EndDrag();
        Plugin.Tooltip.Hide();
        draggedRecipe = recipe;
        if (sprite != null)
        {
            if (dragCanvas == null)
            {
                dragCanvas = CraftUi.Overlay("Recipe drag preview", 22, false);
                dragGhost = CraftUi.Rect(dragCanvas, "Recipe");
                dragGhost.anchorMin = dragGhost.anchorMax = new Vector2(.5f, .5f);
                dragGhost.pivot = Vector2.up;
                dragGhost.sizeDelta = Vector2.one * 54;
                CraftUi.Panel(dragGhost, new Color(.042f, .05f, .06f, .93f));
                var rect = CraftUi.Rect(dragGhost, "Item icon");
                CraftUi.Stretch(rect, Vector2.one * 3, -Vector2.one * 3);
                dragImage = CraftUi.Image(rect, Color.white);
                dragImage.preserveAspect = true;
                Canvas.ForceUpdateCanvases();
            }
            dragGhost!.gameObject.SetActive(true);
            dragImage!.sprite = sprite;
            PositionRecipeGhost();
        }
        MoveDrag(data);
    }

    private void BeginTabDrag(TabSlot slot, PointerEventData data)
    {
        EndDrag();
        Plugin.Tooltip.Hide();
        draggedTab = slot.Tab;
        dragSource = slot.Button;
        MoveDrag(data);
    }

    internal void MoveDrag(PointerEventData data)
    {
        if (draggedRecipe == null && draggedTab == null)
            return;
        var hit = data.pointerCurrentRaycast.gameObject;
        var button = hit != null ? hit.GetComponentInParent<Button>() : null;
        int direction = button == previous && previous.interactable ? -1 : button == next && next.interactable ? 1 : 0;
        if (direction != pageDirection)
        {
            pageDirection = direction;
            nextPage = Time.unscaledTime + .55f;
        }
        if (draggedTab != null)
            ShowInsertMark(button, data);
    }

    private void PositionRecipeGhost() =>
        CraftUi.PlaceOverlay(dragCanvas!, dragGhost!, (Vector2)Input.mousePosition + new Vector2(14, -12), clamp: false);

    private void ShowInsertMark(Button? button, PointerEventData data)
    {
        foreach (var slot in slots)
        {
            if (slot.Button != button || slot.Tab == null || slot.Tab == draggedTab)
                continue;

            var rect = slot.Button.targetGraphic.rectTransform;
            var edge = InsertAfter(rect, data) ? Vector2.right : Vector2.zero;
            insertMark.SetParent(rect, false);
            CraftUi.Box(insertMark, edge, edge + Vector2.up, new Vector2(-1, 3), new Vector2(1, -3));
            insertMark.SetAsLastSibling();
            insertMark.gameObject.SetActive(true);
            return;
        }
        insertMark.gameObject.SetActive(false);
    }

    private static bool InsertAfter(RectTransform rect, PointerEventData data) =>
        RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, data.position, data.enterEventCamera,
            out var point) && point.x > rect.rect.center.x;

    private void DropOn(CraftTab? target, RectTransform rect, PointerEventData data)
    {
        if (draggedRecipe != null)
        {
            string id = draggedRecipe.Id;
            bool changed = target?.Recipes.Add(id) == true;
            foreach (var other in tabs)
                if (other != target)
                    changed |= other.Recipes.Remove(id);
            if (changed)
            {
                store.Save();
                grid.FilterChanged();
            }
            EndDrag();
        }
        else if (draggedTab != null && target != null && draggedTab != target)
        {
            int from = tabs.IndexOf(draggedTab);
            int destination = tabs.IndexOf(target);
            bool after = InsertAfter(rect, data);
            var moved = draggedTab;
            int position = destination + (after ? 1 : 0) - (from < destination ? 1 : 0);
            if (position != from)
            {
                tabs.RemoveAt(from);
                tabs.Insert(position, moved);
                store.Save();
            }
            EndDrag();
            Refresh();
        }
    }

    internal void EndDrag()
    {
        draggedRecipe = null;
        draggedTab = null;
        dragSource = null;
        pageDirection = 0;
        insertMark.gameObject.SetActive(false);
        if (dragGhost != null)
            dragGhost.gameObject.SetActive(false);
    }

    public void Dispose()
    {
        EndDrag();
        if (dragCanvas != null)
            Object.Destroy(dragCanvas.gameObject);
    }

    private Button Control(string title, float width, Action click, bool addCaption = true)
    {
        var rect = CraftUi.Rect(row, "Tab button");
        var layout = rect.gameObject.AddComponent<LayoutElement>();
        layout.minWidth = layout.preferredWidth = width;
        var button = CraftUi.Button(rect, CraftUi.Control, click, framed: true);
        if (addCaption)
            CraftUi.Caption(rect, font, title, 24);
        return button;
    }

    private static float Measure(Text label, string value) =>
        label.cachedTextGeneratorForLayout.GetPreferredWidth(value, label.GetGenerationSettings(Vector2.zero)) /
        label.pixelsPerUnit;

    private static string FitTitle(Text label, string title, float width)
    {
        if (title.Length == 0 || Measure(label, title) <= width)
            return title;
        var characters = StringInfo.ParseCombiningCharacters(title);
        int low = 0;
        int high = characters.Length - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (Measure(label, title[..characters[middle]] + "…") <= width)
                low = middle;
            else
                high = middle - 1;
        }
        return title[..characters[low]] + "…";
    }

    private static void AddChevron(Button button, float direction)
    {
        var tip = new Vector2(2.5f * direction, 0);
        AddStroke(new Vector2(-2.5f * direction, 5));
        AddStroke(new Vector2(-2.5f * direction, -5));

        void AddStroke(Vector2 end)
        {
            var stroke = CraftUi.Rect(button.transform, "Chevron stroke");
            var delta = end - tip;
            stroke.anchorMin = stroke.anchorMax = Vector2.one * .5f;
            stroke.anchoredPosition = (tip + end) * .5f;
            stroke.sizeDelta = new Vector2(delta.magnitude + .6f, 1.8f);
            stroke.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
            CraftUi.Image(stroke, new Color32(213, 224, 229, 255));
        }
    }

    private sealed record TabSlot(Button Button, Text Label, Outline Outline, LayoutElement Layout)
    {
        internal CraftTab? Tab { get; set; }
    }
}

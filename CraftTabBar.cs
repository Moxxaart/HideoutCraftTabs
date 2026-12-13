#nullable disable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using EFT.Hideout;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HideoutCraftTabs;

public sealed class CraftTabBar : MonoBehaviour
{
    private enum RecipeList
    {
        None,
        Custom,
        Unassigned,
        All
    }

    private const int PageSize = 5;
    private const int SwatchesPerRow = 7;
    private const float MinTabWidth = 54f;
    private const float MaxTabWidth = 216f;
    private CraftTabStore _store;
    private List<CraftTab> _tabs;
    private CraftTab _selected;
    private CraftGrid _grid;
    [SerializeField]
    private Image _background;
    private RectTransform _row;
    private RectTransform _activeMark;
    private CraftTabColors _colors;
    private Button _listMenu;
    private RecipeList _list;
    private Button _previous;
    private Button _next;
    private readonly Button[] _slots = new Button[PageSize];
    private readonly CraftTab[] _visible = new CraftTab[PageSize];
    private int _firstTab;
    private int _shown;
    private float _lastWidth;

    internal static CraftTabBar Create(Transform parent)
    {
        var panel = CraftUi.Rect(parent, "Craft Tabs");
        var layout = panel.gameObject.AddComponent<LayoutElement>();
        layout.minHeight = layout.preferredHeight = 42f;
        layout.flexibleWidth = 1f;
        var bar = panel.gameObject.AddComponent<CraftTabBar>();
        bar._background = CraftUi.Panel(panel, TabBarBackground(), false, true);
        return bar;
    }

    internal void Bind(CraftGrid grid, string station)
    {
        _grid = grid;
        _store = CraftTabStore.ForCurrentProfile();
        _tabs = _store.ForStation(station, CraftSettings.Text("new_tab"));
        _selected = _tabs.Find(tab => tab.LastSelected) ?? (_tabs.Count > 0 ? _tabs[0] : null);
        _list = _selected?.LastSelected == true ? RecipeList.Custom : RecipeList.All;
        _firstTab = Math.Max(0, _tabs.IndexOf(_selected) - PageSize + 1);
        _colors = new CraftTabColors();
        _background.color = TabBarBackground();
        if (_row == null)
        {
            BuildRow();
        }

        Refresh();
        RevealSelectedTab();
    }

    internal bool Includes(ProductionScheme recipe) => _list switch
    {
        RecipeList.Custom => _selected?.Recipes.Contains(recipe._id) == true,
        RecipeList.Unassigned => !_tabs.Any(tab => tab.Recipes.Contains(recipe._id)),
        RecipeList.All => true,
        _ => false
    };

    internal bool ShowRecipeMenu(string recipe, Vector2 position)
    {
        var tab = _selected;
        if (tab?.Recipes.Contains(recipe) != true)
        {
            return false;
        }

        var panel = CraftPopup.Show(_grid, position, new Vector2(218f, 48f));
        var rect = CraftUi.Rect(panel, "Remove recipe");
        CraftUi.Fill(rect, 6f);
        var button = CraftUi.Button(rect, CraftSettings.Text("remove_recipe"), 17, CraftUi.Background);
        button.onClick.AddListener(() =>
        {
            CraftPopup.Close(_grid);
            if (tab.Recipes.Remove(recipe))
            {
                _store.Save();
                _grid.FilterUpdate();
            }
        });
        return true;
    }

    private void BuildRow()
    {
        _row = CraftUi.Rect(transform, "Buttons");
        CraftUi.Fill(_row, 4f);
        var layout = _row.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = 4f;
        layout.childControlHeight = true;
        layout.childControlWidth = true;
        layout.childForceExpandWidth = false;

        _previous = RowButton("‹", 32f, () => Page(-1));
        CenterChevron(_previous, -1f);
        AddPagingTarget(_previous, -1);
        for (int i = 0; i < PageSize; i++)
        {
            int index = i;
            var button = RowButton("", 108f, () => Select(_visible[index]), true);
            var target = AddDropTarget(button, () => _visible[index]);
            target.Edit = () => Edit(_visible[index], button);
            var tooltip = button.gameObject.AddComponent<RecipePointer>();
            tooltip.Bind(null, () => FullCaption(index));
            _slots[i] = button;
        }

        CraftUi.Rect(_row, "Space").gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
        _next = RowButton("›", 32f, () => Page(1));
        CenterChevron(_next, 1f);
        AddPagingTarget(_next, 1);
        _listMenu = RowButton("▾", 34f, OpenListMenu);
        AddDropTarget(_listMenu, () => null);
        var add = RowButton("+", 34f, null);
        add.onClick.AddListener(() => Edit(null, add));

        _activeMark = CraftUi.Rect(_listMenu.transform, "Active tab underline");
        CraftUi.Image(_activeMark, new Color(0.54f, 0.62f, 0.66f, 0.88f));
    }

    private static void CenterChevron(Button button, float direction)
    {
        var label = TabLabel(button);
        label.enabled = false;
        var tip = new Vector2(2.5f * direction, 0f);
        AddStroke(new Vector2(-2.5f * direction, 5f));
        AddStroke(new Vector2(-2.5f * direction, -5f));

        void AddStroke(Vector2 end)
        {
            var rect = CraftUi.Rect(button.transform, "Chevron stroke");
            var delta = end - tip;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = (tip + end) * 0.5f;
            rect.sizeDelta = new Vector2(delta.magnitude + 0.6f, 1.8f);
            rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
            CraftUi.Image(rect, label.color);
        }
    }

    private void Refresh()
    {
        if (_row == null)
            return;

        float paneWidth = ((RectTransform)transform).rect.width;
        _lastWidth = paneWidth;
        // Keep the arrow, menu and add controls at their full width.
        float widthLeft = Mathf.Max(MinTabWidth, (paneWidth > 160f ? paneWidth : 880f) - 164f);
        _shown = 0;
        _previous.interactable = _firstTab > 0;
        _listMenu.targetGraphic.color = _colors.Resolve(null, _list is RecipeList.All or RecipeList.Unassigned);
        var selectedButton = _list switch
        {
            RecipeList.Unassigned or RecipeList.All => _listMenu,
            _ => null
        };
        for (int i = 0; i < _slots.Length; i++)
        {
            var button = _slots[i];
            int index = _firstTab + i;
            var tab = index < _tabs.Count ? _tabs[index] : null;
            if (tab != null)
            {
                float requested = DesiredWidth(button, tab.Name);
                if (widthLeft < MinTabWidth || (_shown > 0 && requested > widthLeft))
                {
                    tab = null;
                    widthLeft = 0f;
                }
                else
                {
                    float useWidth = Mathf.Min(requested, widthLeft);
                    SetTabLabel(button, tab.Name, useWidth);
                    widthLeft -= useWidth + 4f;
                    _shown++;
                }
            }
            _visible[i] = tab;
            if (tab != null)
            {
                bool selected = _list == RecipeList.Custom && _selected == tab;
                button.targetGraphic.color = _colors.Resolve(CraftTabColors.StoredOption(tab), selected);
                if (selected)
                {
                    selectedButton = button;
                }
            }

            button.gameObject.SetActive(tab != null);
        }
        _next.interactable = _firstTab + _shown < _tabs.Count;

        _activeMark.gameObject.SetActive(selectedButton != null);
        if (selectedButton != null)
        {
            _activeMark.SetParent(selectedButton.transform, false);
            _activeMark.anchorMin = Vector2.zero;
            _activeMark.anchorMax = Vector2.right;
            _activeMark.offsetMin = new Vector2(6f, 2f);
            _activeMark.offsetMax = new Vector2(-6f, 4f);
        }
    }

    private void LateUpdate()
    {
        if (_row != null && !Mathf.Approximately(_lastWidth, ((RectTransform)transform).rect.width))
        {
            bool firstLayout = _lastWidth < 160f;
            Refresh();
            if (firstLayout)
                RevealSelectedTab();
        }
    }

    private void RevealSelectedTab()
    {
        if (_list != RecipeList.Custom || _selected == null || Array.IndexOf(_visible, _selected) >= 0)
            return;

        _firstTab = Math.Max(0, _tabs.IndexOf(_selected));
        Refresh();
    }

    private string FullCaption(int index)
    {
        var tab = _visible[index];
        return tab != null && TabLabel(_slots[index]).text != tab.Name ? tab.Name : string.Empty;
    }

    private void OpenListMenu()
    {
        var panel = CraftPopup.Show(_grid, PopupPosition(_listMenu), new Vector2(192f, 76f));
        AddListOption(panel, "unassigned", RecipeList.Unassigned, 6f);
        AddListOption(panel, "all", RecipeList.All, 40f);
    }

    private void AddListOption(RectTransform panel, string label, RecipeList list, float y)
    {
        bool active = _list == list;
        var rect = Place(panel, label, 6f, y, 180f, 30f);
        var button = CraftUi.Button(rect, CraftSettings.Text(label), 17, _colors.Resolve(null, active));
        var text = button.GetComponentInChildren<Text>();
        text.alignment = TextAnchor.MiddleLeft;
        text.rectTransform.offsetMin = new Vector2(29f, 2f);
        if (active)
        {
            var check = Place(rect, "Selected", 4f, 0f, 24f, 30f);
            CraftUi.Text(check, "✓", 16, TextAnchor.MiddleCenter);
        }
        button.onClick.AddListener(() =>
        {
            CraftPopup.Close(_grid);
            Select(null, list);
        });
    }

    private void Select(CraftTab tab, RecipeList list = RecipeList.Custom)
    {
        if (_selected == tab && _list == list)
        {
            return;
        }

        _selected = tab;
        _list = list;
        if (tab != null && !tab.LastSelected)
        {
            foreach (var candidate in _tabs)
            {
                candidate.LastSelected = candidate == tab;
            }
            _store.Save();
        }
        _grid.FilterUpdate();
        Refresh();
    }

    private void AddPagingTarget(Button button, int direction)
    {
        var target = button.gameObject.AddComponent<CraftTabDropTarget>();
        target.Bar = this;
        target.PageDirection = direction;
    }

    internal void Page(int direction)
    {
        if (direction > 0 && _firstTab + _shown >= _tabs.Count)
            return;
        _firstTab = Mathf.Clamp(_firstTab + direction, 0, Math.Max(0, _tabs.Count - 1));
        Refresh();
    }

    internal void MoveTab(CraftTab source, CraftTab destination, bool after)
    {
        int from = _tabs.IndexOf(source);
        int target = _tabs.IndexOf(destination);
        if (from < 0 || target < 0 || from == target)
        {
            return;
        }

        int position = target + (after ? 1 : 0) - (from < target ? 1 : 0);
        if (position == from)
        {
            return;
        }

        _tabs.RemoveAt(from);
        _tabs.Insert(position, source);
        _store.Save();
        Refresh();
    }

    private CraftTabDropTarget AddDropTarget(Button button, Func<CraftTab> getTab)
    {
        var target = button.gameObject.AddComponent<CraftTabDropTarget>();
        target.Bar = this;
        target.TabAtSlot = getTab;
        target.Drop = source =>
        {
            if (source.Grid != _grid || source.Scheme == null)
            {
                return;
            }

            string id = source.Scheme._id;
            var destination = getTab();
            bool changed = destination?.Recipes.Add(id) == true;
            foreach (var tab in _tabs)
            {
                if (tab != destination)
                {
                    changed |= tab.Recipes.Remove(id);
                }
            }

            if (changed)
            {
                _store.Save();
                _grid.FilterUpdate();
            }
        };
        return target;
    }

    private static Vector2 PopupPosition(Button anchor)
    {
        var anchorRect = (RectTransform)anchor.transform;
        var sourceCanvas = anchor.GetComponentInParent<Canvas>().rootCanvas;
        Camera camera = sourceCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : sourceCanvas.worldCamera;
        return RectTransformUtility.WorldToScreenPoint(camera,
            anchorRect.TransformPoint(new Vector3(anchorRect.rect.xMin, anchorRect.rect.yMin - 5f)));
    }

    private void Edit(CraftTab tab, Button anchor)
    {
        var panel = CraftPopup.Show(_grid, PopupPosition(anchor), new Vector2(296f, 158f), RestoreTabColors);

        var rect = Place(panel, "Name", 9f, 9f, 194f, 36f);
        CraftUi.Panel(rect, new Color(0.023f, 0.029f, 0.035f), true, true);
        var field = rect.gameObject.AddComponent<CraftTextInput>();
        var textRect = CraftUi.Rect(rect, "Text");
        CraftUi.Fill(textRect, 7f);
        field.textComponent = CraftUi.Text(textRect, "", 17, TextAnchor.MiddleLeft);
        var hint = CraftUi.Rect(rect, "Placeholder");
        CraftUi.Fill(hint, 7f);
        var placeholder = CraftUi.Text(hint, CraftSettings.Text("tab_name"), 16, TextAnchor.MiddleLeft);
        placeholder.color = new Color(0.62f, 0.67f, 0.70f);
        field.placeholder = placeholder;
        field.characterLimit = 32;
        field.text = tab?.Name ?? "";

        string pending = CraftTabColors.StoredOption(tab);
        var save = CraftUi.Button(Place(panel, "Save", 211f, 9f, 34f, 36f), "", 18, CraftUi.Highlight);
        var saveIcon = CraftUi.Rect(save.transform, "Floppy disk");
        CraftUi.Fill(saveIcon, 8f);
        CraftUi.Image(saveIcon, Color.white).sprite = CraftUi.SaveIcon();
        var close = CraftUi.Button(Place(panel, tab == null ? "Cancel" : "Delete", 253f, 9f, 34f, 36f),
            "×", 22, tab == null ? CraftUi.Background : new Color(0.23f, 0.085f, 0.095f));
        void Commit()
        {
            string name = field.text.Trim();
            if (name.Length == 0)
            {
                field.ActivateInputField();
                return;
            }

            if (tab == null)
            {
                tab = new CraftTab();
                _tabs.Add(tab);
                _firstTab = Math.Max(0, _tabs.Count - PageSize);
            }

            tab.Name = name;
            tab.Color = pending;
            CraftPopup.Close(_grid);
            Select(tab);
            _store.Save();
            Refresh();
            RevealSelectedTab();
        }

        save.onClick.AddListener(Commit);
        CraftPopup.BindSubmit(field, Commit);
        close.onClick.AddListener(() =>
        {
            CraftPopup.Close(_grid);
            if (tab != null)
            {
                _tabs.Remove(tab);
                _firstTab = Math.Min(_firstTab, Math.Max(0, _tabs.Count - 1));
                _store.Save();
                if (_selected == tab)
                {
                    if (_tabs.Count == 0)
                    {
                        Select(null, RecipeList.None);
                    }
                    else
                    {
                        Select(_tabs[Mathf.Min(_firstTab, _tabs.Count - 1)]);
                    }
                }
                Refresh();
            }
        });

        var marker = CraftUi.Rect(panel, "Selected color");
        marker.gameObject.SetActive(false);
        for (int i = 0; i < _colors.Count; i++)
        {
            string option = _colors.Option(i);
            var button = CraftUi.Button(Place(panel, "Color", 10f + i % SwatchesPerRow * 40f, 55f + i / SwatchesPerRow * 34f, 33f, 25f),
                "", 17, _colors.Resolve(option, false));
            void Mark()
            {
                marker.SetParent(button.transform, false);
                CraftUi.Fill(marker, 1f);
                marker.gameObject.SetActive(true);
            }
            button.onClick.AddListener(() =>
            {
                pending = option;
                Mark();
                if (tab != null)
                {
                    anchor.targetGraphic.color = _colors.Resolve(option, _selected == tab);
                }
            });
            if (string.Equals(option, pending, StringComparison.OrdinalIgnoreCase))
            {
                Mark();
            }
        }
        var check = CraftUi.Text(marker, "✓", 16, TextAnchor.MiddleCenter);
        check.color = Color.white;
        EventSystem.current?.SetSelectedGameObject(field.gameObject);
        field.ActivateInputField();
    }

    private void RestoreTabColors()
    {
        if (this != null && isActiveAndEnabled)
        {
            Refresh();
        }
    }

    private static Text TabLabel(Button button) => button.GetComponentInChildren<Text>(true);

    private static float DesiredWidth(Button button, string title) =>
        CraftSettings.DynamicTabWidth.Value
            ? Mathf.Clamp(Mathf.Ceil(Measure(TabLabel(button), title)) + 22f, MinTabWidth, MaxTabWidth)
            : CraftSettings.FixedTabWidth.Value;

    private static float Measure(Text label, string value) =>
        label.cachedTextGeneratorForLayout.GetPreferredWidth(value, label.GetGenerationSettings(Vector2.zero)) /
        label.pixelsPerUnit;

    private static void SetTabLabel(Button button, string title, float width)
    {
        var label = TabLabel(button);
        float available = width - 12f;
        if (title.Length > 0 && Measure(label, title) > available)
        {
            var characters = StringInfo.ParseCombiningCharacters(title);
            int low = 0;
            int high = characters.Length - 1;
            while (low < high)
            {
                int middle = (low + high + 1) / 2;
                if (Measure(label, title.Substring(0, characters[middle]) + "…") <= available)
                    low = middle;
                else
                    high = middle - 1;
            }
            title = title.Substring(0, characters[low]) + "…";
        }
        label.text = title;

        var outline = label.GetComponent<Outline>();
        float outlineWidth = CraftSettings.TabLabelOutlineWidth.Value;
        outline.effectColor = CraftSettings.TabLabelOutlineColor.Value;
        outline.enabled = outlineWidth > 0f && outline.effectColor.a > 0f;
        outline.effectDistance = new Vector2(outlineWidth, -outlineWidth);

        var layout = button.GetComponent<LayoutElement>();
        layout.preferredWidth = width;
    }

    private Button RowButton(string label, float width, Action action, bool tab = false)
    {
        var rect = CraftUi.Rect(_row, label);
        var layout = rect.gameObject.AddComponent<LayoutElement>();
        layout.minWidth = tab ? MinTabWidth : width;
        layout.preferredWidth = width;
        var button = CraftUi.Button(rect, label, tab ? 18 : 25, CraftUi.Background);
        var text = TabLabel(button);
        text.resizeTextForBestFit = false;
        if (tab)
        {
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.gameObject.AddComponent<Outline>();
        }
        if (action != null)
        {
            button.onClick.AddListener(() => action());
        }

        return button;
    }

    private static Color TabBarBackground() =>
        new(0.019f, 0.025f, 0.031f, CraftSettings.TabBarBackgroundOpacity.Value);

    private static RectTransform Place(RectTransform parent, string name, float x, float y, float width, float height)
    {
        var rect = CraftUi.Rect(parent, name);
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
        return rect;
    }
}

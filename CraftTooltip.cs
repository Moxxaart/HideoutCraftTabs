#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.Hideout;
using EFT.InventoryLogic;
using EFT.UI.DragAndDrop;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HideoutCraftTabs;

internal static class CraftTooltip
{
    private static Component _owner;
    private static ProductionScheme _scheme;
    private static ProducingItemController _active;
    private static ItemsProducerBase _producer;
    private static float _entered;
    private static float _nextRefresh;
    private static readonly Dictionary<MongoID, ItemIcon> CachedIcons = new();

    private static RectTransform _canvas;
    private static RectTransform _panel;
    private static Text _heading;
    private static Image _background;
    private static readonly List<(Image Image, MongoID Template, ItemIcon Icon, bool Requested)> Icons = new();
    private static ProductionScheme _builtScheme;
    private static bool _builtActive;
    private static int _builtIconSize;
    private static int _builtFontSize;

    internal static void Recipe(CraftRecipeHover owner, ProductionScheme scheme) => Enter(owner, scheme, null, null);

    internal static void Station(AreaWorldPanel owner)
    {
        if (CraftPopup.IsOpen || !CraftSettings.StationTooltip.Value || owner.Data == null ||
            !Singleton<HideoutRepresentation>.Instantiated)
        {
            return;
        }

        var producers = Singleton<HideoutRepresentation>.Instance.ProductionController?.GetAreaProducers(owner.Data);
        ItemsProducerBase nearestProducer = null;
        ProducingItemController nearest = null;
        if (producers == null)
        {
            return;
        }

        foreach (var producer in producers)
        {
            var craft = producer?.ClosestToEndProducingItem;
            if (craft != null && (nearest == null || craft.EstimatedTimeLeft < nearest.EstimatedTimeLeft))
            {
                nearestProducer = producer;
                nearest = craft;
            }
        }

        if (nearest != null && nearestProducer.Schemes?.TryGetValue(nearest.SchemeId, out var scheme) == true &&
            scheme is ProductionScheme recipe)
        {
            Enter(owner, recipe, nearest, nearestProducer);
        }
    }

    private static void Enter(Component owner, ProductionScheme scheme, ProducingItemController active, ItemsProducerBase producer)
    {
        Hide();
        _owner = owner;
        _scheme = scheme;
        _active = active;
        _producer = producer;
        _entered = Time.unscaledTime;
    }

    internal static void Leave(Component owner)
    {
        if (_owner == owner)
        {
            Hide();
        }
    }

    internal static void Hide()
    {
        _owner = null;
        _scheme = null;
        _active = null;
        _producer = null;
        if (_panel != null)
        {
            _panel.gameObject.SetActive(false);
        }
    }

    internal static void Reset()
    {
        Hide();
        Icons.Clear();
        CachedIcons.Clear();
        if (_canvas != null)
        {
            UnityEngine.Object.Destroy(_canvas.gameObject);
        }
        _canvas = null;
        _panel = null;
        _builtScheme = null;
    }

    internal static void Tick()
    {
        if (ReferenceEquals(_owner, null))
        {
            return;
        }


        bool enabled = _active == null ? CraftSettings.RecipeTooltip.Value : CraftSettings.StationTooltip.Value;
        if (_owner == null || !_owner.gameObject.activeInHierarchy || CraftPopup.IsOpen || !enabled ||
            Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) ||
            Input.GetKeyDown(KeyCode.Escape) ||
            (_active != null && _producer.ProducingItems?.ContainsKey(_active.SchemeId) != true))
        {
            Hide();
            return;
        }

        float now = Time.unscaledTime;
        if (now - _entered < CraftSettings.TooltipDelay.Value)
        {
            return;
        }

        if (_panel == null || !_panel.gameObject.activeSelf)
        {
            try
            {
                if (_panel != null && _builtScheme == _scheme && _builtActive == (_active != null) &&
                    _builtIconSize == CraftSettings.TooltipIconSize.Value &&
                    _builtFontSize == CraftSettings.TooltipFontSize.Value)
                {
                    _panel.gameObject.SetActive(true);
                    _nextRefresh = 0;
                }
                else
                {
                    Build();
                }
            }
            catch (Exception error)
            {
                Plugin.Log.LogWarning($"Craft tooltip for {_scheme?._id}: {error.Message}");
                Reset();
                return;
            }
        }

        if (now >= _nextRefresh)
        {
            if (_active == null)
            {
                string time = Duration(_scheme.productionTime);
                _heading.text = $"{CraftSettings.Text("recipe_duration")}   |   {time}";
            }
            else
            {
                _heading.text = ActiveHeading(_producer.IsWorking, (float)_active.Progress, _active.EstimatedTimeLeft);
            }

            _background.color = CraftUi.PanelBackground(CraftSettings.TooltipOpacity.Value);
            _nextRefresh = now + 0.15f;
        }

        UpdateIcons();
        CraftUi.PlaceOnScreen(_canvas, _panel, (Vector2)Input.mousePosition + new Vector2(16f, -16f), true);
    }

    private static void Build()
    {
        _canvas ??= CraftUi.ScreenCanvas("Hideout Craft Tooltip", 10);
        

        if (_panel != null)
        {
            _panel.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(_panel.gameObject);
        }
        Icons.Clear();

        _panel = CraftUi.Rect(_canvas, "Craft Tooltip");
        _panel.anchorMin = _panel.anchorMax = new Vector2(0.5f, 0.5f);
        _panel.pivot = new Vector2(0f, 1f);
        _background = CraftUi.Panel(_panel, Color.black, rounded: true, border: CraftUi.TooltipFrame);

        var ingredients = (_scheme.requirements ?? Array.Empty<Requirement>()).OfType<ItemRequirement>().ToArray();
        const float padding = 6f;
        const float sectionPad = 5f;
        const float gap = 4f;
        const int columns = 4;
        int iconSize = CraftSettings.TooltipIconSize.Value;
        int fontSize = CraftSettings.TooltipFontSize.Value;
        _builtScheme = _scheme;
        _builtActive = _active != null;
        _builtIconSize = iconSize;
        _builtFontSize = fontSize;
        float headerHeight = fontSize + 10f;
        int rows = (ingredients.Length + columns - 1) / columns;
        float ingredientWidth = ingredients.Length == 0 ? 0 : Math.Min(ingredients.Length, columns) * (iconSize + gap) - gap + sectionPad * 2f;
        float ingredientHeight = rows == 0 ? 0 : rows * (iconSize + gap) - gap + sectionPad * 2f;
        float outputWidth = Math.Max(iconSize + 26f, fontSize * 10.5f);
        float arrowWidth = ingredients.Length > 0 ? 28f : 0f;
        float panelWidth = Math.Max(padding * 2f + ingredientWidth + arrowWidth + outputWidth, fontSize * 14f);
        var sectionColor = new Color(0.021f, 0.027f, 0.034f, CraftSettings.TooltipOpacity.Value);
        var header = Box("Header", padding, padding, panelWidth - padding * 2f, headerHeight);
        CraftUi.Panel(header, sectionColor, rounded: true, border: CraftUi.TooltipFrame);
        _heading = Label("Title", "", fontSize, padding + 7f, padding, panelWidth - padding * 2f - 14f,
            headerHeight, TextAnchor.MiddleLeft);

        if (_active != null)
        {
            // Reserve enough room for either state without resizing the popup as the timer changes.
            float seconds = Math.Max(_scheme.productionTime, _active.EstimatedTimeLeft);
            _heading.text = ActiveHeading(true, 1f, seconds);
            float workingWidth = _heading.preferredWidth;
            _heading.text = ActiveHeading(false, 1f, seconds);
            float maxHeadingWidth = Math.Max(workingWidth, _heading.preferredWidth);
            panelWidth = Math.Max(panelWidth, Mathf.Ceil(maxHeadingWidth) + padding * 2f + 14f);
            header.sizeDelta = new Vector2(panelWidth - padding * 2f, headerHeight);
            _heading.rectTransform.sizeDelta = new Vector2(panelWidth - padding * 2f - 14f, headerHeight);
        }

        outputWidth = panelWidth - padding * 2f - ingredientWidth - arrowWidth;
        float bodyTop = padding + headerHeight + gap;
        float resultX = padding + ingredientWidth + arrowWidth;

        var resultBox = Box("Result panel", resultX, bodyTop, outputWidth, 0f);
        CraftUi.Panel(resultBox, sectionColor, rounded: true, border: CraftUi.TooltipFrame);
        var name = Label("Result name", _scheme.endProduct.LocalizedName(), fontSize,
            resultX + sectionPad, bodyTop + sectionPad + iconSize + gap,
            outputWidth - sectionPad * 2f, 0f, TextAnchor.UpperCenter);
        name.horizontalOverflow = HorizontalWrapMode.Wrap;
        name.verticalOverflow = VerticalWrapMode.Overflow;
        float nameHeight = Mathf.Max(fontSize * 2.3f, name.preferredHeight + 3f);
        float resultHeight = iconSize + nameHeight + gap + sectionPad * 2f;
        float bodyHeight = Mathf.Max(ingredientHeight, resultHeight);
        _panel.sizeDelta = new Vector2(panelWidth, bodyTop + bodyHeight + padding);
        resultBox.sizeDelta = new Vector2(outputWidth, bodyHeight);
        float resultY = bodyTop + (bodyHeight - resultHeight) / 2f + sectionPad;
        name.rectTransform.anchoredPosition = new Vector2(resultX + sectionPad, -(resultY + iconSize + gap));
        name.rectTransform.sizeDelta = new Vector2(outputWidth - sectionPad * 2f, nameHeight);

        if (ingredients.Length > 0)
        {
            CraftUi.Panel(Box("Ingredient panel", padding, bodyTop, ingredientWidth, bodyHeight), sectionColor, rounded: true, border: CraftUi.TooltipFrame);
            Label("Arrow", "→", fontSize + 2, padding + ingredientWidth, bodyTop, arrowWidth, bodyHeight, TextAnchor.MiddleCenter);
        }

        for (int i = 0; i < ingredients.Length; i++)
        {
            var requirement = ingredients[i];
            float x = padding + sectionPad + i % columns * (iconSize + gap);
            float y = bodyTop + (bodyHeight - ingredientHeight) / 2f + sectionPad + i / columns * (iconSize + gap);
            ItemIconAt(new MongoID(requirement.TemplateId), x, y, iconSize);
            if (requirement.IntCount > 1)
            {
                var count = Label("Count", requirement.IntCount.ToString(), Math.Max(fontSize - 4, 12),
                    x + 2f, y, iconSize - 4f, iconSize - 2f, TextAnchor.LowerRight);
                count.gameObject.AddComponent<Outline>().effectDistance = new Vector2(1f, -1f);
            }
        }

        float resultIconX = resultX + (outputWidth - iconSize) / 2f;
        ItemIconAt(_scheme.endProduct, resultIconX, resultY, iconSize);
        if (_scheme.count > 1 &&
            Singleton<ItemFactory>.Instance.ItemTemplates.TryGetValue(_scheme.endProduct, out var output) &&
            output is not AmmoBoxTemplate)
        {
            var count = Label("Result count", $"×{_scheme.count}", Math.Max(fontSize - 3, 13),
                resultIconX + 2f, resultY, iconSize - 4f, iconSize - 2f, TextAnchor.LowerRight);
            count.gameObject.AddComponent<Outline>().effectDistance = new Vector2(1f, -1f);
        }
        _nextRefresh = 0;
    }

    private static string ActiveHeading(bool working, float progress, float seconds)
    {
        string title = CraftSettings.Text(working ? "recipe_duration" : "paused");
        return $"{title}   |   {Mathf.Clamp01(progress):P0}   |   {Duration(seconds)}";
    }

    private static RectTransform Box(string name, float x, float y, float width, float height)
    {
        var rect = CraftUi.Rect(_panel, name);
        rect.anchorMin = rect.anchorMax = Vector2.up;
        rect.pivot = Vector2.up;
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
        return rect;
    }

    private static Text Label(string name, string value, int size, float x, float y, float width, float height, TextAnchor alignment) =>
        CraftUi.Text(Box(name, x, y, width, height), value, size, alignment);

    private static void ItemIconAt(MongoID template, float x, float y, int size)
    {
        var frame = Box("Icon", x, y, size, size);
        CraftUi.Panel(frame, new Color(0.009f, 0.013f, 0.017f), rounded: true, border: CraftUi.TooltipFrame);
        var rect = CraftUi.Rect(frame, "Item");
        CraftUi.Fill(rect, 2f);
        var image = CraftUi.Image(rect, Color.clear, false);
        image.preserveAspect = true;
        bool cached = CachedIcons.TryGetValue(template, out var icon);
        Icons.Add((image, template, icon, cached));
    }

    private static void UpdateIcons()
    {
        bool requested = false;
        for (int i = 0; i < Icons.Count; i++)
        {
            var value = Icons[i];
            if (!value.Requested && !requested)
            {
                requested = true;
                value.Icon = GetIcon(value.Template);
                value.Requested = true;
                Icons[i] = value;
            }
            var sprite = value.Icon?.Sprite;
            if (value.Image.sprite != sprite)
            {
                value.Image.sprite = sprite;
                value.Image.color = sprite == null ? Color.clear : Color.white;
            }
        }
    }

    internal static ItemIcon GetIcon(MongoID template, Item sample = null)
    {
        if (CachedIcons.TryGetValue(template, out var icon))
        {
            return icon;
        }

        var factory = Singleton<ItemFactory>.Instance;
        if (!factory.ItemTemplates.ContainsKey(template))
            return null;

        try
        {
            var item = sample ?? factory.CreateItem(MongoID.Generate(), template, null);
            icon = ItemViewFactory.LoadItemIcon(item);
        }
        catch (Exception error)
        {
            Plugin.Log.LogWarning($"Cannot load the crafting icon for {template}: {error.Message}");
            return null;
        }
        if (icon != null)
        {
            CachedIcons.Add(template, icon);
        }
        return icon;
    }

    internal static string Duration(float seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Max(0f, seconds));
        return $"{(int)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}";
    }
}

internal sealed class CraftRecipeHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
    IBeginDragHandler, IDragHandler, IEndDragHandler
{
    internal CraftGrid Grid;
    internal ProductionScheme Scheme;
    internal Image ResultImage;

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (!eventData.dragging && CraftSettings.RecipeTooltip.Value)
        {
            CraftTooltip.Recipe(this, Scheme);
        }
    }

    public void OnPointerExit(PointerEventData eventData) => CraftTooltip.Leave(this);
    private void OnDisable()
    {
        CraftTooltip.Leave(this);
        CraftDrag.End(this);
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        CraftTooltip.Leave(this);
        if (eventData.button == PointerEventData.InputButton.Left && Scheme != null)
        {
            var sprite = ResultImage != null ? ResultImage.sprite : null;
            CraftDrag.Begin(this, sprite ?? CraftTooltip.GetIcon(Scheme.endProduct)?.Sprite, eventData.position);
        }
    }

    public void OnDrag(PointerEventData eventData) => CraftDrag.Move(this, eventData.position);
    public void OnEndDrag(PointerEventData eventData) => CraftDrag.End(this);
}

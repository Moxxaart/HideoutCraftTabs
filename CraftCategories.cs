using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using FilterType = EFT.UI.FilterPanel.EFilterItemType;

namespace HideoutCraftTabs;

internal sealed class CraftCategories
{
    private static readonly FilterType[] Categories =
    [
        FilterType.All, FilterType.Weapon, FilterType.Magazine, FilterType.Ammo,
        FilterType.Meds, FilterType.Food, FilterType.Knife, FilterType.Mod, FilterType.Grenade,
        FilterType.Barter, FilterType.Rig, FilterType.Goggles, FilterType.Container, FilterType.Armor,
        FilterType.Info, FilterType.Keys, FilterType.Special
    ];

    private readonly Dictionary<FilterType, List<Il2CppSystem.Type>> types = [];
    private readonly Dictionary<FilterType, int> indices = [];
    private FilterType category = FilterType.All;
    internal bool IsAvailable => types.Count > 0;

    internal CraftCategories()
    {
        var rules = FilterPanel._filterRules;
        if (rules == null)
            return;
        for (int index = 0; index < rules.Length; index++)
        {
            var rule = rules[index];
            if (rule == null)
                continue;
            indices.TryAdd(rule.Type, index);
            var typedRule = rule.TryCast<FilterPanel.TypeRelatedFilterRule>();
            if (typedRule?._types is not { } matches)
                continue;
            if (!types.TryGetValue(rule.Type, out var list))
                types[rule.Type] = list = [];
            foreach (var kind in matches)
                if (kind != null)
                    list.Add(kind);
        }
    }

    internal bool Matches(Recipe recipe) => category == FilterType.All || (recipe.Artwork.CategoryMask & (1 << (int)category)) != 0;

    internal int Classify(MongoID product)
    {
        string candidate = product.ToString();
        var templates = Singleton<ItemFactory>.Instance.ItemTemplates;
        var gameTypes = JsonTypes.TypeTable;
        for (int level = 0; level < 32; level++)
        {
            if (gameTypes.TryGetValue(candidate, out var itemType) && itemType != null)
            {
                int mask = 0;
                foreach (var (type, allowed) in types)
                    if (allowed.Any(kind => kind.IsAssignableFrom(itemType)))
                        mask |= 1 << (int)type;
                return mask;
            }
            if (!templates.TryGetValue(candidate, out var template) || template == null || !template.ParentId.HasValue)
                break;
            candidate = template.ParentId.Value.ToString();
        }
        return 0;
    }

    internal void Build(RectTransform parent, TMP_FontAsset font, SimpleTooltip? tooltip, int mask, Action changed)
    {
        var rail = CraftUi.Rect(parent, "Recipe category viewport");
        CraftUi.Box(rail, Vector2.zero, Vector2.up, new Vector2(7, 6), new Vector2(47, -38));
        CraftUi.Image(rail, Color.clear, true);
        rail.gameObject.AddComponent<RectMask2D>();
        var content = CraftUi.Place(rail, "Recipe category tabs", 0, 0, 36, 0);
        var scroll = rail.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = rail;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 35;

        var inventory = MonoBehaviourSingleton<CommonUI>.Instantiated
            ? MonoBehaviourSingleton<CommonUI>.Instance.InventoryScreen : null;
        var stash = inventory?._simpleStashPanel ?? inventory?.GetComponentInChildren<SimpleStashPanel>(true);
        var stockTabs = stash?._filterPanel?._filterTabs;
        var setSelected = new Dictionary<FilterType, Action<bool>>();
        foreach (var type in Categories)
        {
            if (type != FilterType.All && (mask & (1 << (int)type)) == 0)
                continue;

            var rect = CraftUi.Place(content, type.ToString(), 0, setSelected.Count * 35, 36, 32);
            string caption = type == FilterType.All ? ModLocale.Get("all") : type.ToString().Localized();
            var stock = stockTabs != null && indices.TryGetValue(type, out int index) && index < stockTabs.Length
                ? stockTabs[index] : null;
            var protrusion = CraftUi.Rect(rect, "Selected category edge");
            var protrusionImage = CraftUi.Image(protrusion, new Color32(112, 117, 119, 255));
            protrusionImage.sprite = SelectedEdge();
            CraftUi.Box(protrusion, Vector2.right, Vector2.right, new Vector2(-1, 9), new Vector2(4, 23));
            if (stock != null)
            {
                var tab = Object.Instantiate(stock, rect, false);
                tab.enabled = false;
                CraftUi.Stretch(tab.transform.Cast<RectTransform>(), Vector2.zero, Vector2.zero);
                tab.SetInteractable(true);
                tab.gameObject.SetActive(true);
                tab.Hover(false);
                protrusion.SetAsLastSibling();
                setSelected.Add(type, selected =>
                {
                    tab.UpdateVisual(selected, false);
                    protrusion.gameObject.SetActive(selected);
                });

                var hit = CraftUi.Rect(rect, "Category input");
                CraftUi.Stretch(hit, Vector2.zero, Vector2.zero);
                CraftUi.Button(hit, Color.clear, () => Select(type));
                var hover = hit.gameObject.AddComponent<EventTrigger>();
                CraftPointer.Bind(hover, EventTriggerType.PointerEnter, _ => tab.Hover(true));
                CraftPointer.Bind(hover, EventTriggerType.PointerExit, _ => tab.Hover(false));
                CraftPointer.Bind(hover, EventTriggerType.Scroll, scroll.OnScroll);
                CraftUi.Tooltip(hit, tooltip, caption);
            }
            else
            {
                var button = CraftUi.Button(rect, CraftUi.Control, () => Select(type), framed: true);
                setSelected.Add(type, selected =>
                {
                    button.targetGraphic.color = selected ? CraftUi.Selection : CraftUi.Control;
                    protrusion.gameObject.SetActive(selected);
                });
                CraftUi.Caption(rect, font, caption[..Math.Min(caption.Length, 4)], 12);
                CraftUi.Tooltip(rect, tooltip, caption);
            }
        }
        content.sizeDelta = new Vector2(36, Mathf.Max(0, setSelected.Count * 35 - 3));
        foreach (var (type, update) in setSelected)
            update(type == category);

        void Select(FilterType type)
        {
            if (type == category)
                return;
            setSelected[category](false);
            category = type;
            setSelected[category](true);
            changed();
        }
    }

    private static Sprite? selectedEdge;

    private static Sprite SelectedEdge()
    {
        if (selectedEdge != null)
            return selectedEdge;
        const int width = 5;
        const int height = 14;
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            float edge = width * (1 - Mathf.Abs((y + .5f) * 2 / height - 1));
            texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(edge - x)));
        }
        texture.Apply(false, true);
        selectedEdge = Sprite.Create(texture, new Rect(0, 0, width, height), Vector2.one * .5f);
        return selectedEdge;
    }
}

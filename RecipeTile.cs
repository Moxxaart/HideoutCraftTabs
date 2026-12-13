using System;
using System.Collections.Generic;
using EFT;
using EFT.UI;
using JsonType;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HideoutCraftTabs
{
    internal sealed class RecipeTile : MonoBehaviour
    {
        private static readonly Color Idle = new Color32(63, 70, 73, 255);
        private static readonly Color Neutral = new Color32(35, 39, 44, 255);
        private static readonly Stack<RecipeTile> Pool = new();
        private static Transform? poolHost;
        private static RecipeTile? template;
        private static Sprite? gradient;
        [SerializeField] private Image border = null!;
        [SerializeField] private Image icon = null!;
        [SerializeField] private Image tint = null!;
        [SerializeField] private Image pricePlate = null!;
        [SerializeField] private CanvasGroup edgeFade = null!;
        [SerializeField] private TextMeshProUGUI caption = null!;
        [SerializeField] private TextMeshProUGUI status = null!;
        [SerializeField] private TextMeshProUGUI price = null!;
        private CraftGrid? owner;
        private bool selected;
        private bool finished;
        private float edgeVisibleFraction = -1f;
        private Sprite? currentIcon;
        internal bool HasIcon => currentIcon != null;
        [SerializeField] private CraftRecipeHover hover = null!;

        internal RecipeEntry? Entry { get; private set; }
        internal RectTransform Rect => (RectTransform)transform;

        private void BuildTemplate()
        {
            edgeFade = Rect.gameObject.AddComponent<CanvasGroup>();
            border = CraftGrid.Fill(Rect.gameObject, Idle, true);
            CraftUi.UseBorderOnly(border);
            var inner = CraftGrid.NewRect("Tile background", Rect);
            CraftGrid.Stretch(inner, Vector2.one, -Vector2.one);
            CraftGrid.Fill(inner.gameObject, new Color32(8, 10, 12, 255));
            var tintRect = CraftGrid.NewRect("Item rarity background", inner);
            CraftGrid.Stretch(tintRect, Vector2.zero, Vector2.zero);
            tint = CraftGrid.Fill(tintRect.gameObject, Neutral);
            tint.sprite = BackgroundGradient();

            var graphic = CraftGrid.NewRect("Result icon", inner);
            CraftGrid.Stretch(graphic, new Vector2(2f, 8f), new Vector2(-2f, -12f));
            icon = CraftGrid.Fill(graphic.gameObject, Color.white);
            icon.preserveAspect = true;
            icon.enabled = false;

            var label = CraftGrid.NewRect("Item short name", inner);
            label.anchorMin = Vector2.up;
            label.anchorMax = Vector2.one;
            label.offsetMin = new Vector2(2f, -13f);
            label.offsetMax = new Vector2(-3f, -1f);
            caption = label.gameObject.AddComponent<TextMeshProUGUI>();
            caption.fontSize = 11f;
            caption.alignment = TextAlignmentOptions.TopRight;
            caption.enableWordWrapping = false;
            caption.color = new Color32(218, 225, 227, 255);
            caption.overflowMode = TextOverflowModes.Ellipsis;
            caption.raycastTarget = false;
            caption.fontSizeMin = 8f;
            caption.fontSizeMax = 11f;
            caption.enableAutoSizing = true;

            var badge = CraftGrid.NewRect("Craft status", inner);
            badge.anchorMin = new Vector2(0.5f, 0f);
            badge.anchorMax = Vector2.right;
            badge.offsetMin = new Vector2(2f, 2f);
            badge.offsetMax = new Vector2(-2f, 15f);
            status = badge.gameObject.AddComponent<TextMeshProUGUI>();
            status.fontSize = 11f;
            status.fontSizeMin = 7f;
            status.fontSizeMax = 11f;
            status.enableAutoSizing = true;
            status.enableWordWrapping = false;
            status.overflowMode = TextOverflowModes.Ellipsis;
            status.alignment = TextAlignmentOptions.MidlineRight;
            status.raycastTarget = false;
            status.enabled = false;

            var priceRect = CraftGrid.NewRect("Result price", inner);
            priceRect.anchorMin = Vector2.zero;
            priceRect.anchorMax = new Vector2(0.5f, 0f);
            priceRect.offsetMin = new Vector2(2f, 2f);
            priceRect.offsetMax = new Vector2(-1f, 15f);
            pricePlate = CraftUi.Panel(priceRect, new Color32(8, 12, 15, 225), rounded: true);
            var priceLabel = CraftGrid.NewRect("Price label", priceRect);
            CraftGrid.Stretch(priceLabel, new Vector2(1f, 0f), new Vector2(-1f, 0f));
            price = priceLabel.gameObject.AddComponent<TextMeshProUGUI>();
            price.fontSize = 11f;
            price.fontSizeMin = 7f;
            price.fontSizeMax = 11f;
            price.enableAutoSizing = true;
            price.enableWordWrapping = false;
            price.overflowMode = TextOverflowModes.Ellipsis;
            price.alignment = TextAlignmentOptions.Midline;
            price.raycastTarget = false;
            priceRect.gameObject.SetActive(false);

            Rect.gameObject.AddComponent<RecipePointer>();
            hover = Rect.gameObject.AddComponent<CraftRecipeHover>();
        }

        private void BindInput()
        {
            var input = GetComponent<RecipePointer>();
            input.Bind(() =>
            {
                if (Entry != null)
                    owner?.Select(Entry);
            }, null, onRightClick: position =>
            {
                if (Entry != null)
                    owner?.ShowRecipeMenu(Entry.Scheme, position);
            });
            hover.ResultImage = icon;
        }

        internal static RecipeTile Rent(RectTransform parent, TMP_FontAsset? font)
        {
            RecipeTile tile;
            if (Pool.Count == 0)
            {
                if (template == null)
                {
                    var rect = CraftGrid.NewRect("Recipe tile", PoolHost());
                    rect.gameObject.SetActive(false);
                    template = rect.gameObject.AddComponent<RecipeTile>();
                    template.BuildTemplate();
                }
                tile = Instantiate(template, parent, false);
                tile.BindInput();
            }
            else
            {
                tile = Pool.Pop();
                tile.Rect.SetParent(parent, false);
            }
            tile.caption.font = tile.price.font = tile.status.font = font;
            return tile;
        }

        internal void Park()
        {
            Recycle();
            if (Pool.Count >= 96)
            {
                UnityEngine.Object.Destroy(Rect.gameObject);
                return;
            }
            Rect.SetParent(PoolHost(), false);
            Pool.Push(this);
        }

        private static Transform PoolHost()
        {
            if (poolHost == null)
            {
                poolHost = new GameObject("Hideout Craft Tabs cell pool").transform;
                DontDestroyOnLoad(poolHost.gameObject);
            }
            return poolHost;
        }

        internal static void ClearPool()
        {
            Pool.Clear();
            if (poolHost != null)
                UnityEngine.Object.Destroy(poolHost.gameObject);
            poolHost = null;
            template = null;
        }

        internal void Bind(CraftGrid grid, RecipeEntry entry, bool isSelected, bool showPrice, bool useItemBackground)
        {
            owner = grid;
            Entry = entry;
            hover.Grid = grid;
            hover.Scheme = entry.Scheme;
            caption.text = entry.ShortName;
            selected = isSelected;
            SetIcon(entry.Output.Icon?.Sprite);
            tint.color = ResolveBackground(entry, useItemBackground);
            ApplyPrice(entry.Output, showPrice);
            RefreshStyle();
            Rect.gameObject.SetActive(true);
        }

        internal void Recycle()
        {
            Rect.gameObject.SetActive(false);
            owner = null;
            Entry = null;
            hover.Grid = null;
            hover.Scheme = null;
        }

        internal void RefreshStyle()
        {
            if (Entry == null)
                return;

            var entry = Entry;
            finished = entry.Complete;
            icon.color = new Color(1f, 1f, 1f, !CraftSettings.DimUnfulfilled.Value ||
                entry.Available || entry.Producing || entry.Complete ? 1f : 0.58f);
            status.enabled = entry.Complete || entry.Producing || entry.Scheme.count > 1;
            status.text = entry.Complete ? "✓" : entry.Producing ? "◷" : $"×{entry.Scheme.count}";
            var ready = CraftSettings.FinishedColor.Value;
            status.color = entry.Complete ? new Color(ready.r, ready.g, ready.b, 1f) : new Color32(185, 205, 205, 255);
            RefreshBorder();
        }

        internal void UpdateAppearance(bool showPrice, bool useItemBackground)
        {
            if (Entry == null)
                return;
            tint.color = ResolveBackground(Entry, useItemBackground);
            ApplyPrice(Entry.Output, showPrice);
        }

        private static Color ResolveBackground(RecipeEntry entry, bool useItemBackground)
        {
            if (!useItemBackground)
                return Neutral;
            if (entry.Output.ResolvedBackground is Color resolved)
                return resolved;

            var color = BackgroundColor(entry.Output);
            if (entry.Output.ColorComplete || CraftPricing.Instance == null)
                entry.Output.ResolvedBackground = color;
            return color;
        }

        private static Color BackgroundColor(RecipeOutput output)
        {
            if (output.Template == null)
                return Neutral;

            var source = output.Background ?? output.Template.BackgroundColor.ToColor();
            source.a = 1f;
            return Color.Lerp(Neutral, source, 0.70f);
        }

        private void ApplyPrice(RecipeOutput output, bool showPrice)
        {
            bool visible = showPrice && output.Price != null;
            if (visible)
            {
                price.text = output.Price!;
                price.color = output.PriceColor;
            }

            if (pricePlate.gameObject.activeSelf != visible)
                pricePlate.gameObject.SetActive(visible);
        }

        internal void SetEdgeFade(float visibleFraction)
        {
            if (edgeVisibleFraction == visibleFraction)
                return;
            edgeVisibleFraction = visibleFraction;
            edgeFade.alpha = visibleFraction <= 0f ? 0f :
                Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(visibleFraction + 0.16f));
            edgeFade.blocksRaycasts = visibleFraction > 0f;
        }

        internal void Place(Vector2 position, float side)
        {
            var size = Vector2.one * side;
            if (Rect.anchorMin != Vector2.up)
                Rect.anchorMin = Rect.anchorMax = Rect.pivot = Vector2.up;
            if (Rect.anchoredPosition != position)
                Rect.anchoredPosition = position;
            if (Rect.sizeDelta != size)
                Rect.sizeDelta = size;
        }

        internal void UpdateIcon()
        {
            if (Entry == null)
                return;
            SetIcon(Entry.Output.Icon?.Sprite);
        }

        private void SetIcon(Sprite? sprite)
        {
            if (ReferenceEquals(currentIcon, sprite))
                return;
            currentIcon = sprite;
            icon.sprite = sprite;
            icon.enabled = sprite != null;
        }

        internal void SetSelected(bool active)
        {
            selected = active;
            RefreshBorder();
        }

        private void RefreshBorder() => border.color = selected ? CraftSettings.SelectedBorderColor.Value
            : finished ? CraftSettings.FinishedColor.Value
            : Entry?.Available == true ? CraftSettings.FulfilledBorderColor.Value : Idle;

        private static Sprite BackgroundGradient()
        {
            if (gradient != null)
                return gradient;

            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            texture.SetPixels32(new Color32[]
            {
                new Color32(255, 255, 255, 28), new Color32(255, 255, 255, 28),
                new Color32(255, 255, 255, 105), new Color32(255, 255, 255, 105)
            });
            texture.Apply(false, true);
            gradient = Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.one * 0.5f);
            return gradient;
        }
    }

    internal sealed class RecipePointer : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
    {
        private Action? select;
        private Action<Vector2>? rightClick;
        private Func<string>? label;
        private Action<bool>? hover;
        private SimpleTooltip? activeTooltip;

        internal void Bind(Action? onSelect, Func<string>? getLabel, Action<bool>? setHover = null,
            Action<Vector2>? onRightClick = null)
        {
            select = onSelect;
            label = getLabel;
            hover = setHover;
            rightClick = onRightClick;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
                select?.Invoke();
            if (eventData.button == PointerEventData.InputButton.Right)
                rightClick?.Invoke(eventData.position);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            hover?.Invoke(true);
            var tooltip = ItemUiContext.Instance?.Tooltip;
            if (tooltip != null && label != null)
            {
                string text = label();
                if (string.IsNullOrEmpty(text))
                    return;
                activeTooltip = tooltip;
                tooltip.Show(text, delay: 0.25f);
            }
        }

        public void OnPointerExit(PointerEventData eventData) => HideTooltip();
        private void OnDisable() => HideTooltip();

        private void HideTooltip()
        {
            if (activeTooltip != null)
                activeTooltip.Close();
            activeTooltip = null;
            hover?.Invoke(false);
        }
    }
}

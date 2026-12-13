using System.IO;
using Comfort.Common;
using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HideoutCraftTabs;

internal enum CraftSearchScope
{
    Result,
    Components,
    ResultOrComponents
}

internal sealed class CraftSearch : MonoBehaviour
{
    private static readonly Color Highlight = new Color32(111, 178, 197, 255);
    private static Sprite? gearSprite;
    private CraftGrid owner = null!;
    private TMP_InputField field = null!;
    private TMP_Text prompt = null!;
    private RectTransform clear = null!;
    private Image settingsFill = null!;
    private Image border = null!;
    private CraftPopupInput? commands;
    private bool menuOpen;
    internal CraftSearchScope Scope { get; private set; }
    internal bool IsFocused => field != null && field.isFocused;

    internal static CraftSearch Create(CraftGrid owner, RectTransform parent, TMP_FontAsset? font, string initial)
    {
        var rect = CraftGrid.NewRect("Craft search", parent);
        rect.anchorMin = new Vector2(0.67f, 1f);
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(0f, -34f);
        rect.offsetMax = new Vector2(-6f, -5f);
        var search = rect.gameObject.AddComponent<CraftSearch>();
        search.Build(rect, owner, font, initial);
        return search;
    }

    private void Build(RectTransform rect, CraftGrid grid, TMP_FontAsset? font, string initial)
    {
        owner = grid;
        var surface = CraftUi.Panel(rect, new Color32(14, 23, 29, 247), out border, interactive: true, rounded: true);
        field = rect.gameObject.AddComponent<TMP_InputField>();
        field.targetGraphic = surface;
        field.transition = Selectable.Transition.None;
        field.lineType = TMP_InputField.LineType.SingleLine;
        field.characterLimit = 128;
        field.richText = false;
        field.customCaretColor = true;
        field.caretColor = Highlight;
        field.caretWidth = 2;
        field.selectionColor = new Color(0.20f, 0.48f, 0.62f, 0.45f);

        var textViewport = CraftGrid.NewRect("Search text", rect);
        CraftGrid.Stretch(textViewport, new Vector2(8f, 1f), new Vector2(-53f, -1f));
        textViewport.gameObject.AddComponent<RectMask2D>();
        field.textViewport = textViewport;
        field.textComponent = Label(textViewport, font, "", 17);
        prompt = Label(textViewport, font, CraftSettings.Text("search"), 16);
        prompt.color = new Color32(162, 184, 191, 255);

        clear = IconButton(rect, "Clear search", -50f, 19f, 4f, Clear, out _);
        var cross = CraftUi.Rect(clear, "Clear icon");
        CraftUi.Fill(cross);
        CraftUi.Text(cross, "×", 17, TextAnchor.MiddleCenter);
        var settings = IconButton(rect, "Search settings", -27f, 24f, 2f, OpenMenu, out settingsFill);
        var gear = CraftUi.Rect(settings, "Gear icon");
        CraftUi.Fill(gear, 3f);
        var icon = CraftUi.Image(gear, new Color32(208, 222, 225, 255));
        icon.preserveAspect = true;
        icon.sprite = Gear();

        field.SetTextWithoutNotify(initial);
        field.onSelect.AddListener(_ => Refresh(focused: true));
        field.onDeselect.AddListener(_ => Refresh(focused: false));
        field.onValueChanged.AddListener(value =>
        {
            owner.ApplySearch(value);
            Refresh(field.isFocused);
        });
        Refresh(focused: false);
        if (MonoBehaviourSingleton<CommonUI>.Instantiated)
        {
            var overlay = MonoBehaviourSingleton<CommonUI>.Instance.HideoutScreenOverlay;
            if (overlay != null)
            {
                commands = gameObject.AddComponent<CraftPopupInput>();
                commands.Connect(overlay, ReleaseFocus, dismissWithoutFocus: false);
                commands.BindSubmit(field, () => field.isFocused, ReleaseFocus);
            }
        }
    }

    private static RectTransform IconButton(RectTransform parent, string name, float x, float width, float verticalInset,
        UnityEngine.Events.UnityAction click, out Image fill)
    {
        var rect = CraftGrid.NewRect(name, parent);
        rect.anchorMin = Vector2.right;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(x, verticalInset);
        rect.offsetMax = new Vector2(x + width, -verticalInset);
        fill = CraftUi.Panel(rect, CraftUi.Background, interactive: true, rounded: true);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = fill;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(click);
        return rect;
    }

    private static TMP_Text Label(RectTransform parent, TMP_FontAsset? font, string text, int size)
    {
        var rect = CraftGrid.NewRect("Text", parent);
        CraftUi.Fill(rect);
        var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = font ?? TMP_Settings.defaultFontAsset;
        label.fontSize = size;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.raycastTarget = false;
        label.enableWordWrapping = false;
        label.text = text;
        return label;
    }

    private void OpenMenu()
    {
        ReleaseFocus();
        var anchor = settingsFill.rectTransform;
        var canvas = GetComponentInParent<Canvas>();
        var camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        var point = RectTransformUtility.WorldToScreenPoint(camera,
            anchor.TransformPoint(new Vector3(anchor.rect.xMax, anchor.rect.yMin, 0f)));
        var menu = CraftPopup.Show(owner, point + Vector2.down * 4f, new Vector2(164f, 121f), () =>
        {
            menuOpen = false;
            Refresh(field.isFocused);
        });
        menuOpen = true;
        Refresh(focused: false);

        var title = MenuRow(menu, "Search scope", 6f, 23f);
        Label(title, field.textComponent.font, CraftSettings.Text("search_scope"), 16).color = Highlight;
        var divider = MenuRow(menu, "Divider", 31f, 1f);
        CraftUi.Image(divider, CraftUi.Frame);
        AddMode(CraftSearchScope.Result, "search_by_result", 38f);
        AddMode(CraftSearchScope.Components, "search_by_components", 64f);
        AddMode(CraftSearchScope.ResultOrComponents, "search_by_both", 90f);

        void AddMode(CraftSearchScope mode, string caption, float top)
        {
            var row = MenuRow(menu, caption, top, 23f);
            var selected = Scope == mode;
            var surface = CraftUi.Panel(row, selected ? CraftUi.Highlight : CraftUi.Background,
                interactive: true, rounded: true);
            var button = row.gameObject.AddComponent<Button>();
            button.targetGraphic = surface;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(() =>
            {
                Scope = mode;
                CraftPopup.Close(owner);
                owner.ApplySearch(field.text);
            });
            var text = Label(row, field.textComponent.font, (selected ? "✓  " : "    ") + CraftSettings.Text(caption), 16);
            text.rectTransform.offsetMin = new Vector2(8f, 0f);
        }
    }

    private static RectTransform MenuRow(RectTransform menu, string name, float top, float height)
    {
        var row = CraftGrid.NewRect(name, menu);
        row.anchorMin = Vector2.up;
        row.anchorMax = Vector2.one;
        row.offsetMin = new Vector2(8f, -top - height);
        row.offsetMax = new Vector2(-8f, -top);
        return row;
    }

    private void Clear()
    {
        Scope = CraftSearchScope.Result;
        field.SetTextWithoutNotify(string.Empty);
        owner.ApplySearch(string.Empty);
        EventSystem.current?.SetSelectedGameObject(field.gameObject);
        field.ActivateInputField();
        Refresh(focused: true);
    }

    private void ReleaseFocus()
    {
        field.DeactivateInputField();
        if (EventSystem.current?.currentSelectedGameObject == field.gameObject)
            EventSystem.current.SetSelectedGameObject(null);
        Refresh(focused: false);
    }

    private void Refresh(bool focused)
    {
        bool hasText = field.text.Length > 0;
        prompt.enabled = !hasText && !focused;
        clear.gameObject.SetActive(hasText || Scope != CraftSearchScope.Result);
        settingsFill.color = menuOpen || Scope != CraftSearchScope.Result ? CraftUi.Highlight : CraftUi.Background;
        border.color = focused ? Highlight : CraftUi.Frame;
    }

    private void OnDisable() => commands?.Disconnect();

    private static Sprite? Gear()
    {
        if (gearSprite != null)
            return gearSprite;
        using var stream = typeof(CraftSearch).Assembly.GetManifestResourceStream("HideoutCraftTabs.assets.gear.png");
        if (stream == null)
            return null;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        if (!ImageConversion.LoadImage(texture, bytes.ToArray(), true))
        {
            Destroy(texture);
            return null;
        }
        gearSprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.one * 0.5f);
        return gearSprite;
    }
}

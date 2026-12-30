using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HideoutCraftTabs;

internal enum CraftSearchScope { Result, Components, ResultOrComponents }

internal sealed class CraftSearch
{
    private static Sprite? gear;
    private readonly CraftGrid grid;
    private readonly CraftPopup popup;
    private readonly TMP_FontAsset font;
    private readonly TMP_InputField field;
    private readonly RectTransform clear;
    private readonly Button settings;
    internal CraftSearchScope Scope { get; private set; }
    internal bool IsFocused => this.field != null && this.field.isFocused;

    internal CraftSearch(CraftGrid grid, RectTransform parent, CraftPopup popup, TMP_FontAsset font, string initial)
    {
        this.grid = grid;
        this.popup = popup;
        this.font = font;
        var rect = CraftUi.Rect(parent, "Craft search");
        CraftUi.Box(rect, new Vector2(.67f, 1), Vector2.one, new Vector2(0, -34), new Vector2(-6, -5));
        field = CraftUi.InputField(rect, font, ModLocale.Get("search"), 128, 54);

        clear = CraftUi.Rect(rect, "Clear search");
        CraftUi.Box(clear, Vector2.right, Vector2.one, new Vector2(-51, 3), new Vector2(-29, -3));
        CraftUi.Button(clear, CraftUi.Control, Clear);
        CraftUi.Caption(clear, font, "×", 17);

        var toggle = CraftUi.Rect(rect, "Search options");
        CraftUi.Box(toggle, Vector2.right, Vector2.one, new Vector2(-27, 2), new Vector2(-2, -2));
        settings = CraftUi.Button(toggle, CraftUi.Control, Open, framed: true);
        var glyph = CraftUi.Rect(toggle, "Gear");
        CraftUi.Stretch(glyph, Vector2.one * 4, -Vector2.one * 4);
        var sprite = Gear();
        if (sprite != null)
        {
            var image = CraftUi.Image(glyph, new Color32(208, 222, 225, 255));
            image.sprite = sprite;
            image.preserveAspect = true;
        }
        else
            CraftUi.Caption(glyph, font, "⚙", 16);

        field.SetTextWithoutNotify(initial);
        UnityEngine.Events.UnityAction<string> changed = new Action<string>(value =>
        {
            grid.Search(value);
            Refresh();
        });
        field.onValueChanged.AddListener(changed);
        Refresh();
    }

    private void Open()
    {
        field.DeactivateInputField();
        var anchor = settings.targetGraphic.rectTransform;
        var point = CraftUi.Below(anchor, right: true);
        const float width = 168;
        var canvas = anchor.GetComponentInParent<Canvas>()?.rootCanvas;
        float scale = canvas != null ? canvas.scaleFactor : 1;
        var menu = popup.Open(point - Vector2.right * width * scale, new Vector2(width, 124));
        CraftUi.Caption(CraftUi.Place(menu, "Title", 6, 4, 156, 29), font, ModLocale.Get("search_scope"));
        Add(CraftSearchScope.Result, "search_by_result", 36);
        Add(CraftSearchScope.Components, "search_by_components", 64);
        Add(CraftSearchScope.ResultOrComponents, "search_by_both", 92);

        void Add(CraftSearchScope mode, string title, float y)
        {
            var row = CraftUi.Place(menu, title, 6, y, 156, 23);
            bool selected = Scope == mode;
            CraftUi.Button(row, selected ? CraftUi.Selection : CraftUi.Control, () =>
            {
                Scope = mode;
                popup.Dispose();
                grid.Search(field.text);
                Refresh();
            }, framed: true);
            var text = CraftUi.Caption(row, font, ModLocale.Get(title));
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.rectTransform.offsetMin = new Vector2(24, 0);
            if (selected)
            {
                Stroke(11, 15, 5, 138);
                Stroke(11, 15, 10, 50);
            }

            void Stroke(float x, float y, float length, float angle)
            {
                var mark = CraftUi.Place(row, "Selection check", x, y, length, 1.6f);
                mark.pivot = new Vector2(0, .5f);
                mark.anchoredPosition = new Vector2(x, -y);
                mark.localRotation = Quaternion.Euler(0, 0, angle);
                CraftUi.Image(mark, new Color32(213, 224, 229, 255));
            }
        }
    }

    private void Clear()
    {
        ClearForRestore();
        EventSystem.current?.SetSelectedGameObject(field.gameObject);
        field.ActivateInputField();
    }

    internal void ClearForRestore()
    {
        Scope = CraftSearchScope.Result;
        field.SetTextWithoutNotify("");
        grid.Search("");
        Refresh();
    }

    private void Refresh()
    {
        clear.gameObject.SetActive(field.text.Length > 0 || Scope != CraftSearchScope.Result);
        settings.targetGraphic.color = Scope == CraftSearchScope.Result ? CraftUi.Control : CraftUi.Selection;
    }

    private static Sprite? Gear()
    {
        if (gear != null)
            return gear;
        using var source = typeof(CraftSearch).Assembly.GetManifestResourceStream("HideoutCraftTabs.assets.gear.png");
        if (source == null)
            return null;
        using var stream = new MemoryStream();
        source.CopyTo(stream);
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        if (!ImageConversion.LoadImage(texture, stream.ToArray(), true))
        {
            UnityEngine.Object.Destroy(texture);
            return null;
        }
        gear = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.one * .5f);
        return gear;
    }
}

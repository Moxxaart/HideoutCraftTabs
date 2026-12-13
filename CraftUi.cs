#nullable disable
using UnityEngine;
using UnityEngine.UI;

namespace HideoutCraftTabs;

internal static class CraftUi
{
    private static Font _font;
    private static Sprite _rounded;
    private static Sprite _roundedBorder;
    private static Sprite _squareBorder;
    private static Sprite _save;
    internal static readonly Color Background = new Color32(15, 19, 23, 255);
    internal static readonly Color Frame = new(0.27f, 0.32f, 0.36f, 0.72f);
    internal static readonly Color TooltipFrame = new(0.23f, 0.27f, 0.30f, 0.64f);
    internal static readonly Color Highlight = new Color32(32, 45, 53, 255);

    internal static Color PanelBackground(float opacity = 0.96f) => new(0.012f, 0.016f, 0.021f, opacity);

    internal static RectTransform Rect(Transform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    internal static void Fill(RectTransform rect, float padding = 0f)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(padding, padding);
        rect.offsetMax = -rect.offsetMin;
    }

    internal static Image Image(RectTransform rect, Color color, bool interactive = false)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = interactive;
        return image;
    }

    internal static Image Panel(RectTransform rect, Color color, bool interactive = false, bool rounded = false, Color? border = null)
        => Panel(rect, color, out _, interactive, rounded, border);

    internal static Image Panel(RectTransform rect, Color color, out Image edge, bool interactive = false, bool rounded = false, Color? border = null)
    {
        var image = Image(rect, color, interactive);
        if (rounded)
        {
            image.sprite = RoundedSprite();
            image.type = UnityEngine.UI.Image.Type.Sliced;
        }

        var frame = Rect(rect, "Border");
        Fill(frame);
        frame.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        edge = Image(frame, border ?? Frame);
        UseBorderOnly(edge, rounded);
        return image;
    }

    internal static void UseBorderOnly(Image edge, bool rounded = false)
    {
        if (!rounded && _squareBorder == null)
        {
            var texture = new Texture2D(3, 3, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int y = 0; y < 3; y++)
                for (int x = 0; x < 3; x++)
                    texture.SetPixel(x, y, Color.white);
            texture.Apply(false, true);
            _squareBorder = Sprite.Create(texture, new Rect(0, 0, 3, 3),
                new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, Vector4.one);
        }
        edge.sprite = rounded ? RoundedSprite(outline: true) : _squareBorder;
        edge.type = UnityEngine.UI.Image.Type.Sliced;
        edge.fillCenter = false;
    }

    internal static Button Button(RectTransform rect, string label, int size, Color color, bool rounded = true)
    {
        var image = Panel(rect, color, true, rounded);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        var colors = button.colors;
        colors.highlightedColor = new Color(0.90f, 0.94f, 0.97f);
        colors.pressedColor = new Color(0.78f, 0.80f, 0.83f);
        colors.disabledColor = new Color(0.65f, 0.68f, 0.70f, 0.66f);
        colors.fadeDuration = 0.07f;
        button.colors = colors;
        var labelRect = Rect(rect, "Label");
        Fill(labelRect, 3f);
        var text = Text(labelRect, label, size, TextAnchor.MiddleCenter);
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = 12;
        text.resizeTextMaxSize = size;
        return button;
    }

    internal static Text Text(RectTransform rect, string value, int size, TextAnchor align)
    {
        var text = rect.gameObject.AddComponent<Text>();
        _font ??= Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.font = _font;
        text.text = value;
        text.fontSize = size;
        text.alignment = align;
        text.color = new Color(0.91f, 0.93f, 0.93f, 1f);
        text.raycastTarget = false;
        return text;
    }

    internal static RectTransform ScreenCanvas(string name, int order, bool interactive = false)
    {
        var rect = Rect(null, name);
        Object.DontDestroyOnLoad(rect.gameObject);
        var canvas = rect.gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = order;
        var scaler = rect.gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f;
        if (interactive)
        {
            rect.gameObject.AddComponent<GraphicRaycaster>();
        }

        return rect;
    }

    internal static void PlaceOnScreen(RectTransform canvas, RectTransform panel, Vector2 screen, bool flipAroundPointer)
    {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, screen, null, out var point))
        {
            return;
        }

        var bounds = canvas.rect;
        var size = panel.sizeDelta;
        float x = point.x;
        float y = point.y;
        if (flipAroundPointer && x + size.x > bounds.xMax)
        {
            x -= size.x + 28f;
        }
        if (flipAroundPointer && y - size.y < bounds.yMin)
        {
            y += size.y + 28f;
        }

        panel.anchoredPosition = new Vector2(
            Mathf.Clamp(x, bounds.xMin + 4f, Mathf.Max(bounds.xMin + 4f, bounds.xMax - size.x - 4f)),
            Mathf.Clamp(y, Mathf.Min(bounds.yMax - 4f, bounds.yMin + size.y + 4f), bounds.yMax - 4f));
    }

    internal static Sprite SaveIcon()
    {
        if (_save != null)
        {
            return _save;
        }

        string[] pixels =
        {
            "##########..",
            "##....#####.",
            "##.....#####",
            "##....######",
            "############",
            "##........##",
            "##.######.##",
            "##........##",
            "##.######.##",
            "##........##",
            "############",
            ".##########."
        };
        var texture = new Texture2D(12, 12, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        for (int y = 0; y < pixels.Length; y++)
        {
            for (int x = 0; x < pixels[y].Length; x++)
            {
                texture.SetPixel(x, pixels.Length - y - 1, pixels[y][x] == '#' ? Color.white : Color.clear);
            }
        }
        texture.Apply(false, true);
        _save = Sprite.Create(texture, new Rect(0, 0, 12, 12), new Vector2(0.5f, 0.5f));
        return _save;
    }

    private static Sprite RoundedSprite(bool outline = false)
    {
        var cached = outline ? _roundedBorder : _rounded;
        if (cached != null)
        {
            return cached;
        }

        const int size = 16;
        const float radius = 5f;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(0f, Mathf.Abs(x + 0.5f - size / 2f) - (size / 2f - radius));
                float dy = Mathf.Max(0f, Mathf.Abs(y + 0.5f - size / 2f) - (size / 2f - radius));
                float distance = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha = Mathf.Clamp01(radius + 0.5f - distance);
                if (outline)
                    alpha -= Mathf.Clamp01(radius - 0.5f - distance);
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        texture.Apply(false, true);
        var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f),
            100f, 0, SpriteMeshType.FullRect, new Vector4(6f, 6f, 6f, 6f));
        if (outline)
            _roundedBorder = sprite;
        else
            _rounded = sprite;
        return sprite;
    }
}

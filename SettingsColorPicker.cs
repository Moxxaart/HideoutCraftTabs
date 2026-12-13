#nullable disable
using System;
using BepInEx.Configuration;
using UnityEngine;


namespace HideoutCraftTabs;

internal sealed class SettingsColorPicker : IDisposable
{
    private const int PlaneSize = 32;
    private static readonly Color Edge = new(0.33f, 0.39f, 0.43f);
    private static readonly Color Selected = new(0.77f, 0.67f, 0.44f);
    private ConfigEntryBase _entry;
    private int _index;
    private float _hue;
    private float _saturation;
    private float _value;
    private float _alpha;
    private string _hex;
    private Texture2D _hueTexture;
    private Texture2D _colorTexture;
    private Color[] _planePixels;
    private float _textureHue = -1;

    private Color Draft
    {
        get
        {
            var color = Color.HSVToRGB(_hue, _saturation, _value);
            color.a = _alpha;
            return color;
        }
    }

    internal void DrawOpaque(ConfigEntryBase entry)
    {
        var setting = (ConfigEntry<string>)entry;
        Color color = ReadColor(setting.Value, (string)setting.DefaultValue);
        if (DrawSingle(setting, color, false))
            setting.Value = ToHex(Draft, false);
    }

    internal void DrawWithAlpha(ConfigEntryBase entry)
    {
        var setting = (ConfigEntry<Color>)entry;
        if (DrawSingle(setting, setting.Value, true))
            setting.Value = Draft;
    }

    private bool DrawSingle(ConfigEntryBase setting, Color color, bool alpha)
    {
        using var layout = new GUILayout.VerticalScope();
        string hex = ToHex(color, alpha);
        if (GUILayout.Button(hex, GUILayout.ExpandWidth(true)))
        {
            if (_entry == setting)
                _entry = null;
            else
                Open(setting, color, alpha);
        }

        Rect button = GUILayoutUtility.GetLastRect();
        if (Event.current.type == EventType.Repaint && button.width > 45)
            Swatch(new Rect(button.x + 5, button.y + 3, 22, button.height - 6), color, false);

        return _entry == setting && DrawEditor(alpha);
    }

    internal void DrawPalette(ConfigEntryBase entry)
    {
        var setting = (ConfigEntry<string>)entry;
        using var layout = new GUILayout.VerticalScope();
        string[] colors = setting.Value.Split(',');
        const int columns = 10;
        const float cellSize = 16;
        const float rowStep = 20;
        int rows = (CraftTabColors.PaletteSize + columns - 1) / columns;
        Rect palette = GUILayoutUtility.GetRect(140, rows * rowStep, GUILayout.ExpandWidth(true));
        float step = palette.width / columns;
        for (int index = 0; index < CraftTabColors.PaletteSize; index++)
        {
            Color color = CraftTabColors.ReadPaletteColor(colors, index, out _);
            var rect = new Rect(palette.x + step * (index % columns) + 2,
                palette.y + rowStep * (index / columns) + 2, Mathf.Max(1, step - 4), cellSize);
            if (GUI.Button(rect, GUIContent.none, GUIStyle.none))
            {
                if (_entry == setting && _index == index)
                    _entry = null;
                else
                    Open(setting, color, false, index);
            }

            if (Event.current.type == EventType.Repaint)
                Swatch(rect, color, _entry == setting && _index == index);
        }

        if (_entry != setting || !DrawEditor(false))
            return;

        if (_index >= colors.Length)
            Array.Resize(ref colors, _index + 1);
        colors[_index] = ToHex(Draft, false);
        setting.Value = string.Join(", ", Array.ConvertAll(colors, color => color?.Trim() ?? ""));
    }

    private void Open(ConfigEntryBase entry, Color color, bool alpha, int index = -1)
    {
        _entry = entry;
        _index = index;
        SetDraft(color);
        _hex = ToHex(color, alpha);
    }

    private void SetDraft(Color color)
    {
        Color.RGBToHSV(color, out _hue, out _saturation, out _value);
        _alpha = color.a;
    }

    private bool DrawEditor(bool alpha)
    {
        GUILayout.Space(4);
        Rect plane = GUILayoutUtility.GetRect(140, 82, GUILayout.ExpandWidth(true));
        if (Drag(plane, out var position))
        {
            _saturation = position.x;
            _value = 1 - position.y;
            _hex = ToHex(Draft, alpha);
        }
        if (Event.current.type == EventType.Repaint)
        {
            GUI.DrawTexture(plane, ColorPlane());
            var marker = new Rect(Mathf.Lerp(plane.x + 3, plane.xMax - 3, _saturation) - 3,
                Mathf.Lerp(plane.y + 3, plane.yMax - 3, 1 - _value) - 3, 6, 6);
            Fill(marker, Color.black);
            Fill(new Rect(marker.x + 1, marker.y + 1, 4, 4), Color.white);
        }

        Rect hue = GUILayoutUtility.GetRect(140, 13, GUILayout.ExpandWidth(true));
        if (Drag(hue, out position))
        {
            _hue = position.x;
            _hex = ToHex(Draft, alpha);
        }
        if (Event.current.type == EventType.Repaint)
        {
            _hueTexture ??= CreateHue();
            GUI.DrawTexture(hue, _hueTexture);
            float x = Mathf.Lerp(hue.x + 1, hue.xMax - 3, _hue);
            Fill(new Rect(x, hue.y, 2, hue.height), Color.white);
        }

        if (alpha)
        {
            using var opacity = new GUILayout.HorizontalScope();
            GUILayout.Label(CraftSettings.Text("color_opacity"), GUILayout.ExpandWidth(false));
            float value = GUILayout.HorizontalSlider(_alpha, 0, 1);
            if (value != _alpha)
            {
                _alpha = value;
                _hex = ToHex(Draft, true);
            }
        }

        bool valid;
        using (new GUILayout.HorizontalScope())
        {
            Rect preview = GUILayoutUtility.GetRect(25, 18, GUILayout.Width(25));
            if (Event.current.type == EventType.Repaint)
                Swatch(preview, Draft, false);
            GUILayout.Label("HEX", GUILayout.ExpandWidth(false));
            string hex = GUILayout.TextField(_hex, 9, GUILayout.ExpandWidth(true));
            valid = TryHex(hex, alpha, out var parsed);
            if (hex != _hex)
            {
                _hex = hex;
                if (valid)
                    SetDraft(parsed);
            }
        }

        using var actions = new GUILayout.HorizontalScope();
        if (GUILayout.Button(CraftSettings.Text("color_cancel")))
            _entry = null;
        bool enabled = GUI.enabled;
        GUI.enabled = enabled && valid && _entry != null;
        bool apply = GUILayout.Button(CraftSettings.Text("color_apply"));
        GUI.enabled = enabled;
        if (apply)
            _entry = null;
        return apply;
    }

    private static bool Drag(Rect rect, out Vector2 position)
    {
        position = default;
        int id = GUIUtility.GetControlID(FocusType.Passive, rect);
        Event mouse = Event.current;
        EventType type = mouse.GetTypeForControl(id);
        if (type == EventType.MouseDown && mouse.button == 0 && rect.Contains(mouse.mousePosition))
        {
            GUIUtility.hotControl = id;
            GUIUtility.keyboardControl = 0;
        }
        else if (GUIUtility.hotControl != id || (type != EventType.MouseDrag && type != EventType.MouseUp))
        {
            return false;
        }

        position = new Vector2(Mathf.Clamp01((mouse.mousePosition.x - rect.x) / rect.width),
            Mathf.Clamp01((mouse.mousePosition.y - rect.y) / rect.height));
        if (type == EventType.MouseUp)
            GUIUtility.hotControl = 0;
        mouse.Use();
        return true;
    }

    private Texture2D ColorPlane()
    {
        _colorTexture ??= Texture(PlaneSize, PlaneSize);
        if (_textureHue != _hue)
        {
            _planePixels ??= new Color[PlaneSize * PlaneSize];
            Color hue = Color.HSVToRGB(_hue, 1, 1);
            for (int y = 0; y < PlaneSize; y++)
            {
                float brightness = (float)y / (PlaneSize - 1);
                for (int x = 0; x < PlaneSize; x++)
                {
                    float saturation = (float)x / (PlaneSize - 1);
                    Color saturated = Color.Lerp(Color.white, hue, saturation);
                    _planePixels[y * PlaneSize + x] = Color.Lerp(Color.black, saturated, brightness);
                }
            }
            _colorTexture.SetPixels(_planePixels);
            _colorTexture.Apply(false);
            _textureHue = _hue;
        }
        return _colorTexture;
    }

    private static Texture2D CreateHue()
    {
        const int steps = 64;
        var texture = Texture(steps, 1);
        for (int index = 0; index < steps; index++)
            texture.SetPixel(index, 0, Color.HSVToRGB((float)index / (steps - 1), 1, 1));
        texture.Apply(false, true);
        return texture;
    }

    private static Texture2D Texture(int width, int height) => new(width, height, TextureFormat.RGBA32, false)
    {
        wrapMode = TextureWrapMode.Clamp,
        filterMode = FilterMode.Bilinear,
        hideFlags = HideFlags.HideAndDontSave,
    };

    private static void Swatch(Rect rect, Color color, bool selected)
    {
        Fill(rect, selected ? Selected : Edge);
        var inner = new Rect(rect.x + 1, rect.y + 1, rect.width - 2, rect.height - 2);
        if (color.a < 1)
        {
            Fill(inner, Color.gray);
            Fill(new Rect(inner.x, inner.y, inner.width / 2, inner.height), Color.white);
        }
        Fill(inner, color);
    }

    private static void Fill(Rect rect, Color color)
    {
        Color previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = previous;
    }

    private static string ToHex(Color color, bool alpha) =>
        "#" + (alpha ? ColorUtility.ToHtmlStringRGBA(color) : ColorUtility.ToHtmlStringRGB(color));

    private static Color ReadColor(string value, string fallback) =>
        ColorUtility.TryParseHtmlString(value.Trim(), out var color) ||
        ColorUtility.TryParseHtmlString(fallback, out color) ? color : Color.white;

    private static bool TryHex(string value, bool alpha, out Color color)
    {
        color = default;
        string hex = value.StartsWith("#", StringComparison.Ordinal) ? value : "#" + value;
        return (hex.Length == 7 || alpha && hex.Length == 9) && ColorUtility.TryParseHtmlString(hex, out color);
    }

    public void Dispose()
    {
        if (_hueTexture != null)
            UnityEngine.Object.Destroy(_hueTexture);
        if (_colorTexture != null)
            UnityEngine.Object.Destroy(_colorTexture);
    }
}

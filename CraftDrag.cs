#nullable disable
using UnityEngine;
using UnityEngine.UI;

namespace HideoutCraftTabs;

internal static class CraftDrag
{
    private static RectTransform _canvas;
    private static RectTransform _ghost;
    private static Image _image;
    private static CraftRecipeHover _source;

    internal static void Begin(CraftRecipeHover source, Sprite icon, Vector2 position)
    {
        if (icon == null)
        {
            return;
        }

        if (_canvas == null)
        {
            _canvas = CraftUi.ScreenCanvas("Craft Drag Preview", 12);
            _ghost = CraftUi.Rect(_canvas, "Recipe");
            _ghost.anchorMin = _ghost.anchorMax = new Vector2(0.5f, 0.5f);
            _ghost.pivot = Vector2.up;
            _ghost.sizeDelta = new Vector2(54f, 54f);
            CraftUi.Panel(_ghost, new Color(0.042f, 0.05f, 0.06f, 0.93f), false, true);
            var iconRect = CraftUi.Rect(_ghost, "Icon");
            CraftUi.Fill(iconRect, 3f);
            _image = CraftUi.Image(iconRect, Color.white);
            _image.preserveAspect = true;
        }

        _source = source;
        _ghost.gameObject.SetActive(true);
        _image.sprite = icon;
        Move(source, position);
    }

    internal static void Move(CraftRecipeHover source, Vector2 position)
    {
        if (_source == source)
        {
            CraftUi.PlaceOnScreen(_canvas, _ghost, position + new Vector2(14f, -12f), true);
        }
    }

    internal static void End(CraftRecipeHover source)
    {
        if (_source != source)
        {
            return;
        }

        _source = null;
        if (_ghost != null)
        {
            _ghost.gameObject.SetActive(false);
        }
    }

    internal static void Reset()
    {
        _source = null;
        if (_canvas != null)
        {
            Object.Destroy(_canvas.gameObject);
        }
        _canvas = _ghost = null;
    }
}

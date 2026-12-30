using EFT.InputSystem;
using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace HideoutCraftTabs;

internal sealed class CraftPointer
{
    internal Action<PointerEventData>? RightClick;
    internal Action<PointerEventData>? BeginDrag;
    internal Action<PointerEventData>? Drag;
    internal Action<PointerEventData>? Drop;
    internal Action? EndDrag;
    internal Action? Enter;
    internal Action? Exit;

    internal CraftPointer(RectTransform rect)
    {
        var trigger = rect.gameObject.AddComponent<EventTrigger>();
        Bind(trigger, EventTriggerType.PointerClick, data =>
        {
            if (data.button == PointerEventData.InputButton.Right)
                RightClick?.Invoke(data);
        });
        Bind(trigger, EventTriggerType.BeginDrag, data =>
        {
            if (data.button == PointerEventData.InputButton.Left)
                BeginDrag?.Invoke(data);
        });
        Bind(trigger, EventTriggerType.Drag, data => Drag?.Invoke(data));
        Bind(trigger, EventTriggerType.Drop, data => Drop?.Invoke(data));
        Bind(trigger, EventTriggerType.EndDrag, _ => EndDrag?.Invoke());
        Bind(trigger, EventTriggerType.PointerEnter, data =>
        {
            if (!data.dragging)
                Enter?.Invoke();
        });
        Bind(trigger, EventTriggerType.PointerExit, _ => Exit?.Invoke());

        // EventTrigger receives wheel events before the enclosing ScrollRect.
        var scroll = rect.GetComponentInParent<ScrollRect>();
        if (scroll != null)
            Bind(trigger, EventTriggerType.Scroll, data => scroll.OnScroll(data));
    }

    internal static void Bind(EventTrigger trigger, EventTriggerType type, Action<PointerEventData> action)
    {
        var callback = new EventTrigger.TriggerEvent();
        callback.AddListener(new Action<BaseEventData>(data =>
        {
            try
            {
                if (data?.TryCast<PointerEventData>() is { } pointer)
                    action(pointer);
            }
            catch (Exception error) { Plugin.Report(error); }
        }));
        trigger.triggers.Add(new EventTrigger.Entry { eventID = type, callback = callback });
    }
}

internal sealed class CraftPopup : IDisposable
{
    private RectTransform? canvas;
    private Action? submitEditor;
    private int handledFrame = -1;
    internal bool IsEditing => submitEditor != null || handledFrame == Time.frameCount;

    internal RectTransform Open(Vector2 screen, Vector2 size)
    {
        Dispose();
        Plugin.Tooltip.Hide();
        canvas = CraftUi.Overlay("Craft menu", 21, true);
        var outside = CraftUi.Rect(canvas, "Close menu backdrop");
        CraftUi.Stretch(outside, Vector2.zero, Vector2.zero);
        CraftUi.Button(outside, Color.clear, Dispose);
        var popup = CraftUi.Rect(canvas, "Craft menu options");
        popup.anchorMin = popup.anchorMax = new Vector2(.5f, .5f);
        popup.pivot = Vector2.up;
        popup.sizeDelta = size;
        CraftUi.Panel(popup, new Color32(6, 8, 9, 255), true);
        Canvas.ForceUpdateCanvases();
        CraftUi.PlaceOverlay(canvas, popup, screen, clamp: true);
        return popup;
    }

    internal void BindEditor(TMP_InputField input, Action submit)
    {
        submitEditor = submit;
        UnityEngine.Events.UnityAction<string> onSubmit = new Action<string>(_ => TryHandleCommand(ECommand.Enter));
        input.onSubmit.AddListener(onSubmit);
    }

    internal bool TryHandleCommand(ECommand command)
    {
        if (command is not (ECommand.Enter or ECommand.Escape))
            return false;

        // TMP can submit before the hideout sees the same Enter. Keep consuming it after the popup closes.
        if (handledFrame == Time.frameCount)
            return true;
        if (canvas == null || (command == ECommand.Enter && submitEditor == null))
            return false;

        handledFrame = Time.frameCount;
        try
        {
            if (command == ECommand.Escape)
                Dispose();
            else
                submitEditor!.Invoke();
        }
        catch (Exception error) { Plugin.Report(error); }
        return true;
    }

    internal void Tick()
    {
        if (canvas == null)
            return;
        if (Input.GetKeyDown(KeyCode.Escape))
            TryHandleCommand(ECommand.Escape);
        else if (submitEditor != null && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)))
            TryHandleCommand(ECommand.Enter);
    }

    public void Dispose()
    {
        submitEditor = null;
        if (canvas == null)
            return;
        canvas.gameObject.SetActive(false);
        Object.Destroy(canvas.gameObject);
        canvas = null;
    }
}

internal static partial class CraftUi
{
    internal static readonly Color Control = new Color32(20, 27, 32, 255);
    internal static readonly Color Selection = new Color32(36, 50, 58, 255);
    private static Sprite? rounded;
    private static Sprite? roundedBorder;

    internal static Image Panel(RectTransform rect, Color color, bool interactive = false)
    {
        var fill = Image(rect, color, interactive);
        fill.sprite = RoundedSprite(outline: false);
        fill.type = UnityEngine.UI.Image.Type.Sliced;

        var edge = Rect(rect, "Border");
        Stretch(edge, Vector2.zero, Vector2.zero);
        edge.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        var border = Image(edge, new Color(.27f, .32f, .36f, .72f));
        border.sprite = RoundedSprite(outline: true);
        border.type = UnityEngine.UI.Image.Type.Sliced;
        border.fillCenter = false;
        return fill;
    }

    private static Sprite RoundedSprite(bool outline)
    {
        ref var cached = ref (outline ? ref roundedBorder : ref rounded);
        if (cached != null)
            return cached;

        const int size = 16;
        const float radius = 5;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = Mathf.Max(0, Mathf.Abs(x + .5f - size / 2f) - (size / 2f - radius));
            float dy = Mathf.Max(0, Mathf.Abs(y + .5f - size / 2f) - (size / 2f - radius));
            float distance = Mathf.Sqrt(dx * dx + dy * dy);
            float alpha = Mathf.Clamp01(radius + .5f - distance);
            if (outline)
                alpha -= Mathf.Clamp01(radius - .5f - distance);
            texture.SetPixel(x, y, new Color(1, 1, 1, alpha));
        }
        texture.Apply(false, true);
        cached = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f,
            100, 0, SpriteMeshType.FullRect, Vector4.one * 6);
        return cached;
    }

    internal static Button Button(RectTransform rect, Color color, Action click, bool framed = false)
    {
        var image = framed ? Panel(rect, color, true) : Image(rect, color, true);
        var button = rect.gameObject.AddComponent<Button>();
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.targetGraphic = image;
        if (framed)
        {
            var colors = button.colors;
            colors.highlightedColor = new Color(.90f, .94f, .97f);
            colors.pressedColor = new Color(.78f, .80f, .83f);
            colors.disabledColor = new Color(.65f, .68f, .70f, .66f);
            colors.fadeDuration = .07f;
            button.colors = colors;
        }
        UnityEngine.Events.UnityAction listener = click;
        button.onClick.AddListener(listener);
        return button;
    }

    internal static TMP_Text Caption(RectTransform parent, TMP_FontAsset font, string text, float size = 16)
    {
        var label = Label(parent, "Label", font, size);
        Stretch(label.rectTransform, new Vector2(4, 0), new Vector2(-4, 0));
        label.alignment = TextAlignmentOptions.Center;
        label.text = text;
        return label;
    }

    internal static RectTransform Place(Transform parent, string name, float x, float y, float width, float height)
    {
        var rect = Rect(parent, name);
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
        return rect;
    }

    internal static Vector2 Below(RectTransform button, bool right = false)
    {
        var canvas = button.GetComponentInParent<Canvas>()?.rootCanvas;
        var camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        return RectTransformUtility.WorldToScreenPoint(camera,
            button.TransformPoint(new Vector3(right ? button.rect.xMax : button.rect.xMin, button.rect.yMin - 4)));
    }

    internal static RectTransform Overlay(string name, int order, bool interactive)
    {
        var rect = Rect(null!, name);
        var canvas = rect.gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = order;
        var scaler = rect.gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 1;
        if (interactive)
            rect.gameObject.AddComponent<GraphicRaycaster>();
        return rect;
    }

    internal static void PlaceOverlay(RectTransform canvas, RectTransform item, Vector2 screen, bool clamp)
    {
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, screen, null, out var position))
            return;
        if (clamp)
        {
            var bounds = canvas.rect;
            position.x = Mathf.Clamp(position.x, bounds.xMin, Mathf.Max(bounds.xMin, bounds.xMax - item.rect.width));
            position.y = Mathf.Clamp(position.y, Mathf.Min(bounds.yMax, bounds.yMin + item.rect.height), bounds.yMax);
        }
        item.anchoredPosition = position;
    }

    internal static void Tooltip(RectTransform rect, SimpleTooltip? tooltip, string message)
    {
        if (tooltip != null)
        {
            var area = rect.GetComponent<HoverTooltipArea>() ?? rect.gameObject.AddComponent<HoverTooltipArea>();
            area.enabled = message.Length != 0;
            area.Init(tooltip, message, true);
        }
    }

    internal static TMP_InputField InputField(RectTransform rect, TMP_FontAsset font, string prompt,
        int limit, float rightInset = 8, float fontSize = 16)
    {
        rect.gameObject.SetActive(false);
        var surface = Panel(rect, new Color32(15, 24, 29, 255), true);
        var field = rect.gameObject.AddComponent<TMP_InputField>();
        field.targetGraphic = surface;
        field.transition = Selectable.Transition.None;
        field.lineType = TMP_InputField.LineType.SingleLine;
        field.characterLimit = limit;
        field.richText = false;
        var viewport = Rect(rect, "Input viewport");
        Stretch(viewport, new Vector2(8, 1), new Vector2(-rightInset, -1));
        viewport.gameObject.AddComponent<RectMask2D>();
        field.textViewport = viewport;
        var hint = Caption(viewport, font, prompt, fontSize);
        hint.alignment = TextAlignmentOptions.MidlineLeft;
        hint.color = new Color32(157, 180, 191, 255);
        field.placeholder = hint;
        var text = Caption(viewport, font, "", fontSize);
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.overflowMode = TextOverflowModes.Overflow;
        field.textComponent = text;
        rect.gameObject.SetActive(true);
        return field;
    }
}

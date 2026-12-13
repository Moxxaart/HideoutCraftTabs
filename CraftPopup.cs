#nullable disable
using System;
using Comfort.Common;
using EFT.Hideout;
using EFT.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HideoutCraftTabs;

internal sealed class CraftPopup : MonoBehaviour, IPointerClickHandler
{
    private static CraftPopup _open;
    private CraftGrid _owner;
    private Action _onClosed;
    private CraftPopupInput _input;

    internal static bool IsOpen => _open != null;

    internal static RectTransform Show(CraftGrid owner, Vector2 position, Vector2 size, Action onClosed = null)
    {
        Close();
        CraftTooltip.Hide();
        var canvas = CraftUi.ScreenCanvas("Craft Context Menu", 11, true);
        var backdrop = CraftUi.Rect(canvas, "Catch outside clicks");
        CraftUi.Fill(backdrop);
        CraftUi.Image(backdrop, Color.clear, true);
        _open = canvas.gameObject.AddComponent<CraftPopup>();
        _open._owner = owner;
        _open._onClosed = onClosed;
        var overlay = MonoBehaviourSingleton<CommonUI>.Instantiated
            ? MonoBehaviourSingleton<CommonUI>.Instance.HideoutScreenOverlay
            : null;
        if (overlay != null)
        {
            _open._input = canvas.gameObject.AddComponent<CraftPopupInput>();
            _open._input.Connect(overlay, () => Close(owner));
        }
        var panel = CraftUi.Rect(canvas, "Menu");
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
        panel.pivot = Vector2.up;
        panel.sizeDelta = size;
        CraftUi.Panel(panel, new Color(0.023f, 0.029f, 0.035f), true, true);
        Canvas.ForceUpdateCanvases();
        CraftUi.PlaceOnScreen(canvas, panel, position, false);
        return panel;
    }

    internal static void BindSubmit(InputField field, Action submit)
    {
        if (_open?._input != null)
        {
            _open._input.BindSubmit(field, () => field != null && field.isFocused, submit);
        }
    }

    internal static void Close(CraftGrid owner = null)
    {
        if (_open == null || (owner != null && _open._owner != owner))
        {
            return;
        }
        var popup = _open;
        _open = null;
        popup._input?.Disconnect();
        popup.gameObject.SetActive(false);
        UnityEngine.Object.Destroy(popup.gameObject);
        popup._onClosed?.Invoke();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.pointerCurrentRaycast.gameObject?.name == "Catch outside clicks")
        {
            Close();
        }
    }

    private void Update()
    {
        if (_owner == null || !_owner.isActiveAndEnabled ||
            (_input == null && Input.GetKeyDown(KeyCode.Escape)))
        {
            Close();
        }
    }
}

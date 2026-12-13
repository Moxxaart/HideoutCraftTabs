#nullable disable
using System;
using EFT.Hideout;
using EFT.InputSystem;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HideoutCraftTabs;

// A child of the hideout UI input route for a craft modal or focused search field.
internal sealed class CraftPopupInput : InputNode
{
    private HideoutScreenOverlay _overlay;
    private Selectable _field;
    private Func<bool> _isFocused;
    private Action _submit;
    private Action _dismiss;
    private bool _dismissWithoutFocus;

    internal void Connect(HideoutScreenOverlay overlay, Action dismiss, bool dismissWithoutFocus = true)
    {
        _overlay = overlay;
        _dismiss = dismiss;
        _dismissWithoutFocus = dismissWithoutFocus;
        overlay.Add(this);
    }

    internal void BindSubmit(Selectable field, Func<bool> isFocused, Action submit)
    {
        _field = field;
        _isFocused = isFocused;
        _submit = submit;
    }

    internal void Disconnect()
    {
        if (_overlay != null)
        {
            _overlay.Remove(this);
        }
        _overlay = null;
    }

    private bool FieldSelected => _field != null &&
        (_isFocused?.Invoke() == true || EventSystem.current?.currentSelectedGameObject == _field.gameObject);

    public override ETranslateResult TranslateCommand(ECommand command)
    {
        if (command == ECommand.Escape && (_dismissWithoutFocus || FieldSelected))
        {
            _dismiss?.Invoke();
            return ETranslateResult.Block;
        }

        if (command == ECommand.Enter && FieldSelected)
        {
            _submit?.Invoke();
            return ETranslateResult.Block;
        }

        return ETranslateResult.Ignore;
    }

    public override void TranslateAxes(ref float[] axes) { }

    public override ECursorResult ShouldLockCursor() => ECursorResult.Ignore;

    private void OnDestroy() => Disconnect();
}

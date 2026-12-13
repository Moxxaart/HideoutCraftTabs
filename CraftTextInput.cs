#nullable disable
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HideoutCraftTabs;

internal sealed class CraftTextInput : InputField
{
    private static CraftTextInput _selected;

    internal static bool IsEditing => _selected != null && _selected.isActiveAndEnabled && _selected.isFocused;

    public override void OnSelect(BaseEventData eventData)
    {
        base.OnSelect(eventData);
        _selected = this;
    }

    public override void OnDeselect(BaseEventData eventData)
    {
        ReleaseSelection();
        base.OnDeselect(eventData);
    }

    protected override void OnDisable()
    {
        ReleaseSelection();
        base.OnDisable();
    }

    private void ReleaseSelection()
    {
        if (_selected == this)
        {
            _selected = null;
        }
    }
}

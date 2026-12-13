#nullable disable
using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HideoutCraftTabs;

internal sealed class CraftTabDropTarget : MonoBehaviour, IDropHandler, IPointerClickHandler,
    IBeginDragHandler, IDragHandler, IEndDragHandler
{
    internal CraftTabBar Bar;
    internal Func<CraftTab> TabAtSlot;
    internal Action<CraftRecipeHover> Drop;
    internal Action Edit;
    internal int PageDirection;

    private CraftTab _dragging;
    private CraftTabDropTarget _hover;
    private RectTransform _marker;
    private float _pageAt;

    public void OnBeginDrag(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left)
        {
            _dragging = TabAtSlot?.Invoke();
        }
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (_dragging == null)
        {
            return;
        }

        var hit = eventData.pointerCurrentRaycast.gameObject;
        var target = hit != null ? hit.GetComponentInParent<CraftTabDropTarget>() : null;
        if (target != null && target.Bar != Bar)
        {
            target = null;
        }
        if (_hover != target)
        {
            _hover?.HideMarker();
            _hover = target;
            _pageAt = Time.unscaledTime + 0.55f;
        }
        if (_hover == null)
        {
            return;
        }

        if (_hover.PageDirection != 0)
        {
            return;
        }

        var tab = _hover.TabAtSlot?.Invoke();
        if (tab != null && tab != _dragging)
        {
            _hover.ShowMarker(_hover.IsAfter(eventData));
        }
        else
        {
            _hover.HideMarker();
        }
    }

    private void Update()
    {
        if (_dragging != null && _hover != null && _hover.PageDirection != 0 && Time.unscaledTime >= _pageAt)
        {
            Bar.Page(_hover.PageDirection);
            _pageAt = Time.unscaledTime + 0.55f;
        }
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        _hover?.HideMarker();
        _hover = null;
        _dragging = null;
    }

    public void OnDrop(PointerEventData eventData)
    {
        var source = eventData.pointerDrag;
        if (source == null)
        {
            return;
        }
        var recipe = source.GetComponent<CraftRecipeHover>();
        if (recipe != null)
        {
            Drop?.Invoke(recipe);
            return;
        }

        var from = source.GetComponent<CraftTabDropTarget>();
        var target = TabAtSlot?.Invoke();
        if (target != null && from != null && from.Bar == Bar && from._dragging != null)
        {
            Bar.MoveTab(from._dragging, target, IsAfter(eventData));
        }
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Right)
        {
            Edit?.Invoke();
        }
    }

    private bool IsAfter(PointerEventData eventData)
    {
        var rect = (RectTransform)transform;
        return RectTransformUtility.ScreenPointToLocalPointInRectangle(
            rect, eventData.position, eventData.enterEventCamera, out var point) && point.x > rect.rect.center.x;
    }

    private void ShowMarker(bool after)
    {
        if (_marker == null)
        {
            _marker = CraftUi.Rect(transform, "Tab drop position");
            CraftUi.Image(_marker, new Color(0.68f, 0.79f, 0.84f));
        }
        float edge = after ? 1f : 0f;
        _marker.anchorMin = new Vector2(edge, 0f);
        _marker.anchorMax = new Vector2(edge, 1f);
        _marker.offsetMin = new Vector2(-1f, 3f);
        _marker.offsetMax = new Vector2(1f, -3f);
        _marker.gameObject.SetActive(true);
    }

    private void HideMarker()
    {
        if (_marker != null)
        {
            _marker.gameObject.SetActive(false);
        }
    }

    private void OnDisable()
    {
        _hover?.HideMarker();
        _hover = null;
        _dragging = null;
        HideMarker();
    }
}

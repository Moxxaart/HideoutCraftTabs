using Comfort.Common;
using EFT.Hideout;
using EFT.UI;
using UnityEngine;
using UnityEngine.UI;

namespace HideoutCraftTabs;

internal sealed class CraftStationLayout : IDisposable
{
    private const float CaptionHeight = 86;
    private readonly List<Action> restoreSpacing = [];
    private Action? restoreHeader;
    private Action? updateHeaderContent;
    private IntPtr stationId;
    private IntPtr areaId;
    private StagePanels currentStage;
    private StagePanels nextStage;
    private float nextSpacingCheck;
    private bool headerChecked;
    private bool failed;

    internal void Tick()
    {
        try { UpdateStation(); }
        catch (Exception error)
        {
            failed = true;
            RestoreHeader();
            RestoreSpacing();
            Plugin.Report(error);
        }
    }

    private void UpdateStation()
    {
        var overlay = MonoBehaviourSingleton<CommonUI>.Instantiated
            ? MonoBehaviourSingleton<CommonUI>.Instance?.HideoutScreenOverlay : null;
        var station = overlay != null && overlay.isActiveAndEnabled
            ? overlay._areaSubstrate : null;
        if (station != null && !station.isActiveAndEnabled)
            station = null;
        var id = station?.Pointer ?? IntPtr.Zero;
        var area = station?._areaPanel?.Data?.Pointer ?? IntPtr.Zero;
        if (stationId != id || areaId != area)
        {
            Dispose();
            stationId = id;
            areaId = area;
        }
        if (station == null || failed)
            return;

        if (!headerChecked)
            ApplyHeader(station);
        else
            updateHeaderContent?.Invoke();

        float now = Time.unscaledTime;
        if (now >= nextSpacingCheck)
        {
            nextSpacingCheck = now + .25f;
            RefreshSpacing(station);
        }
    }

    private void RefreshSpacing(AreaScreenSubstrate station)
    {
        // The two stage lists can rebuild independently while the station window stays open.
        var current = InspectStage(station._currentStageContainer);
        var next = InspectStage(station._nextStageContainer);
        if (current == currentStage && next == nextStage)
            return;

        RestoreSpacing();
        currentStage = current;
        nextStage = next;
        CompactSpacing(current);
        CompactSpacing(next);
    }

    private static StagePanels InspectStage(RectTransform stage)
    {
        if (stage == null || !stage.gameObject.activeInHierarchy ||
            stage.GetComponent<VerticalLayoutGroup>() is not { } layout)
            return default;

        return new StagePanels(layout, stage.GetComponentInChildren<DescriptionPanel>(),
            stage.GetComponentInChildren<BonusesPanel>());
    }

    private void CompactSpacing(StagePanels panels)
    {
        var layout = panels.Layout;
        if (layout == null)
            return;

        float spacing = layout.spacing;
        var rect = layout.transform.Cast<RectTransform>();
        if (spacing > 5)
        {
            restoreSpacing.Add(() =>
            {
                if (layout == null)
                    return;
                layout.spacing = spacing;
                LayoutRebuilder.MarkLayoutForRebuild(rect);
            });
            layout.spacing = 5;
        }
        if (panels.Description != null)
            TrimPadding(panels.Description, top: false);
        if (panels.Bonuses != null)
            TrimPadding(panels.Bonuses, top: true);
        LayoutRebuilder.MarkLayoutForRebuild(rect);
    }

    private void TrimPadding(Component panel, bool top)
    {
        foreach (var layout in panel.GetComponentsInChildren<VerticalLayoutGroup>(true))
        {
            var padding = layout.padding;
            if (padding == null)
                continue;
            int amount = top ? padding.top : padding.bottom;
            if (amount < 5)
                continue;
            int reduced = Math.Max(3, amount - 8);
            layout.padding = new RectOffset(padding.left, padding.right, top ? reduced : padding.top,
                top ? padding.bottom : reduced);
            var rect = layout.transform.Cast<RectTransform>();
            restoreSpacing.Add(() =>
            {
                if (layout == null)
                    return;
                layout.padding = padding;
                LayoutRebuilder.MarkLayoutForRebuild(rect);
            });
            LayoutRebuilder.MarkLayoutForRebuild(rect);
            break;
        }
    }

    private void ApplyHeader(AreaScreenSubstrate station)
    {
        var space = station.transform.TryCast<RectTransform>();
        var area = station._areaPanel;
        var row = area?.transform.TryCast<RectTransform>();
        var icon = area?._iconImageContainer;
        var caption = space?.Find("CaptionPanel")?.TryCast<RectTransform>();
        var captionSize = caption?.GetComponent<LayoutElement>();
        var rootLayout = space?.GetComponent<VerticalLayoutGroup>();
        var contentSize = station._contentLayout;
        var content = contentSize?.transform.TryCast<RectTransform>();
        if (space == null || row == null || icon == null || caption == null || captionSize == null ||
            content == null || contentSize == null || rootLayout == null || !rootLayout.childControlHeight ||
            row.parent != caption || caption.parent != space || content.parent != space)
        {
            headerChecked = true;
            return;
        }
        if (caption.rect.height < 1 || icon.rect.height < 1 || content.rect.height < 1)
            return;
        headerChecked = true;
        float originalCaptionHeight = captionSize.preferredHeight;
        if (originalCaptionHeight < CaptionHeight + 8)
            return;

        // The station's vertical layout sizes both siblings from their preferred heights.
        // Keep enough space below the painted band for the full-size icon and status row.
        float captionTop = EdgeIn(space, caption, top: true);
        float iconTop = EdgeIn(space, icon, top: true);
        float titleShift = captionTop - 4 - iconTop;
        float headerBottom = captionTop - CaptionHeight;
        float rowBottom = Mathf.Min(EdgeIn(space, row, top: false), EdgeIn(space, icon, top: false)) + titleShift;
        float originalSpacing = rootLayout.spacing;
        float spacing = Mathf.Max(originalSpacing, headerBottom - rowBottom + 6);
        float reclaimedHeight = originalCaptionHeight + originalSpacing - CaptionHeight - spacing;
        if (reclaimedHeight <= 0)
            return;

        float originalCaptionMinimum = captionSize.minHeight;
        var originalRow = row.anchoredPosition;
        var layout = caption.GetComponent<HorizontalOrVerticalLayoutGroup>();
        bool layoutEnabled = layout != null && layout.enabled;
        float nativeContentHeight = contentSize.preferredHeight;
        float adjustedContentHeight = float.NaN;
        updateHeaderContent = () =>
        {
            if (contentSize == null || space == null)
                return;
            float preferred = contentSize.preferredHeight;
            if (Mathf.Approximately(preferred, adjustedContentHeight) || preferred < 0)
                return;
            // Station updates can publish a new stock height while the window is open.
            nativeContentHeight = preferred;
            adjustedContentHeight = preferred + reclaimedHeight;
            contentSize.preferredHeight = adjustedContentHeight;
            LayoutRebuilder.MarkLayoutForRebuild(space);
        };

        restoreHeader = () =>
        {
            if (captionSize != null)
            {
                captionSize.minHeight = originalCaptionMinimum;
                captionSize.preferredHeight = originalCaptionHeight;
            }
            if (rootLayout != null)
                rootLayout.spacing = originalSpacing;
            if (contentSize != null && Mathf.Approximately(contentSize.preferredHeight, adjustedContentHeight))
                contentSize.preferredHeight = nativeContentHeight;
            if (row != null)
                row.anchoredPosition = originalRow;
            if (layout != null)
                layout.enabled = layoutEnabled;
            if (space != null)
                LayoutRebuilder.MarkLayoutForRebuild(space);
        };
        if (layoutEnabled)
            layout!.enabled = false;

        captionSize.minHeight = CaptionHeight;
        captionSize.preferredHeight = CaptionHeight;
        rootLayout.spacing = spacing;
        row.anchoredPosition = originalRow + Vector2.up * titleShift;
        updateHeaderContent();
    }

    private static float EdgeIn(RectTransform space, RectTransform rect, bool top)
    {
        var edge = new Vector3(rect.rect.center.x, top ? rect.rect.yMax : rect.rect.yMin);
        return space.InverseTransformPoint(rect.TransformPoint(edge)).y;
    }

    private void RestoreHeader()
    {
        updateHeaderContent = null;
        restoreHeader?.Invoke();
        restoreHeader = null;
    }

    private void RestoreSpacing()
    {
        for (int index = restoreSpacing.Count - 1; index >= 0; index--)
            restoreSpacing[index]();
        restoreSpacing.Clear();
    }

    public void Dispose()
    {
        RestoreHeader();
        RestoreSpacing();
        stationId = IntPtr.Zero;
        areaId = IntPtr.Zero;
        currentStage = nextStage = default;
        nextSpacingCheck = 0;
        headerChecked = false;
        failed = false;
    }

    private readonly record struct StagePanels(VerticalLayoutGroup? Layout, DescriptionPanel? Description, BonusesPanel? Bonuses);
}

using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.Hideout;
using EFT.InventoryLogic;
using UnityEngine;

namespace HideoutCraftTabs;

internal sealed class RecipeEntry
{
    internal readonly ProductionScheme Scheme;
    internal readonly RecipeOutput Output;
    internal bool Available;
    internal bool Producing;
    internal bool Complete;
    internal int AvailabilityRevision = -1;
    private string? name;
    private string? shortName;
    private string[]? components;

    internal RecipeEntry(ProductionScheme scheme)
    {
        Scheme = scheme;
        Output = RecipeOutput.Get(scheme.endProduct);
    }

    internal string Name => name ??= Output.Id.LocalizedName();

    internal string ShortName
    {
        get
        {
            if (shortName != null)
                return shortName;
            string abbreviation = Output.Id.LocalizedShortName();
            return shortName = string.IsNullOrWhiteSpace(abbreviation) ||
                abbreviation.StartsWith(Output.Id.ToString(), StringComparison.Ordinal) ? Name : abbreviation;
        }
    }

    internal bool Contains(string query, CraftSearchScope scope)
    {
        if (query.Length == 0)
            return true;

        if (scope != CraftSearchScope.Components && (Matches(Name, query) || Matches(ShortName, query)))
            return true;
        if (scope == CraftSearchScope.Result)
            return false;

        components ??= Scheme.RequiredItems.SelectMany(requirement =>
        {
            var id = new MongoID(requirement.TemplateId);
            return new[] { id.LocalizedName(), id.LocalizedShortName() };
        }).Distinct().ToArray();
        return components.Any(component => Matches(component, query));
    }

    private static bool Matches(string text, string query) =>
        text.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0;
}

internal sealed class RecipeOutput
{
    private static readonly Dictionary<MongoID, RecipeOutput> Cache = new();
    private static string? profileId;
    private static IEftSession? session;
    internal readonly MongoID Id;
    internal readonly ItemTemplate? Template;
    private Item? sample;
    private bool sampleRequested;
    internal ItemIcon? Icon;
    internal bool IconRequested;
    internal Color? Background;
    internal Color? ResolvedBackground;
    internal string? Price;
    internal Color PriceColor;
    internal bool PriceComplete;
    internal bool ColorComplete;
    internal volatile float NextQuoteAt;
    internal int LastQuoteFrame = -1;
    internal readonly Action OnQuoteReady;
    internal int CategoryMask = -1;

    private RecipeOutput(MongoID id)
    {
        Id = id;
        OnQuoteReady = () => NextQuoteAt = 0f;
        Singleton<ItemFactory>.Instance.ItemTemplates.TryGetValue(id, out Template);
    }

    internal Item? GetItem()
    {
        if (sampleRequested || Template == null)
            return sample;

        sampleRequested = true;
        try
        {
            sample = Singleton<ItemFactory>.Instance.CreateItem(MongoID.Generate(), Id, null);
            sample.StackObjectsCount = 1;
        }
        catch (Exception error)
        {
            Plugin.Log.LogWarning($"Cannot create the preview item for {Id}: {error.Message}");
        }
        return sample;
    }

    internal void RequestIcon()
    {
        if (IconRequested || Template == null)
            return;

        IconRequested = true;
        Icon = CraftTooltip.GetIcon(Id, GetItem());
    }

    internal static void StartProfile()
    {
        var currentSession = Singleton<HideoutRepresentation>.Instance?._session;
        string? current = currentSession?.Profile?.Id;
        if (!ReferenceEquals(session, currentSession) || !string.Equals(profileId, current, StringComparison.Ordinal))
        {
            Clear();
            session = currentSession;
            profileId = current;
        }
    }

    internal static RecipeOutput Get(MongoID id)
    {
        if (!Cache.TryGetValue(id, out var output))
            Cache.Add(id, output = new RecipeOutput(id));
        return output;
    }

    internal static void Clear()
    {
        Cache.Clear();
        session = null;
        profileId = null;
    }

    internal static void ClearAppearance()
    {
        foreach (var output in Cache.Values)
        {
            output.Price = null;
            output.Background = null;
            output.ResolvedBackground = null;
            output.PriceComplete = false;
            output.ColorComplete = false;
            output.NextQuoteAt = 0f;
        }
    }
}

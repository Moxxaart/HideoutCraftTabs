using System.Text.Json;
using System.Text.Json.Serialization;
using BepInEx;
using Comfort.Common;
using EFT.Hideout;

namespace HideoutCraftTabs;

internal sealed class CraftTab
{
    public string Name { get; set; } = "";
    public string? Color { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool LastSelected { get; set; }
    public HashSet<string> Recipes { get; set; } = new(StringComparer.Ordinal);
}

internal enum CraftListView { All, Unassigned, Tab }

internal sealed class CraftStationSelection
{
    internal CraftListView? View { get; set; }
    internal CraftTab? Tab { get; set; }
    internal string? RecipeId { get; set; }
}

internal sealed class CraftTabStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new() { WriteIndented = true };
    private static CraftTabStore? current;
    private readonly string? path;
    private readonly string? profile;
    private readonly Dictionary<string, List<CraftTab>?> stations = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CraftStationSelection> selections = new(StringComparer.Ordinal);
    private IntPtr sessionId;
    private bool canSave;

    private CraftTabStore(string? profile)
    {
        this.profile = profile;
        if (string.IsNullOrEmpty(profile) || profile.Any(c => !char.IsLetterOrDigit(c) && c != '-'))
            return;

        path = Path.Combine(BepInEx.Paths.ConfigPath, "HideoutCraftTabs", profile + ".json");
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<Dictionary<string, List<CraftTab>?>>(
                File.ReadAllText(path)) is { } stored)
            {
                foreach (var (station, tabs) in stored)
                {
                    if (tabs == null)
                        stations[station] = [];
                    else
                    {
                        tabs.RemoveAll(tab => tab?.Recipes == null || string.IsNullOrWhiteSpace(tab.Name));
                        // Empty arrays in older files were placeholders for the built-in Favorites tab.
                        if (tabs.Count > 0)
                            stations[station] = tabs;
                    }
                }
            }
            canSave = true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Plugin.Report(new InvalidOperationException($"Could not read crafting tabs from {path}.", error));
        }
    }

    internal static CraftTabStore ForCurrentProfile()
    {
        var session = Singleton<HideoutRepresentation>.Instance?._session;
        string? profile = session?.Profile?.Id;
        if (current == null || current.profile != profile)
            current = new CraftTabStore(profile);
        var id = session?.Pointer ?? IntPtr.Zero;
        if (current.sessionId != id)
        {
            current.selections.Clear();
            current.sessionId = id;
        }
        return current;
    }

    internal CraftStationSelection SelectionFor(string station)
    {
        if (!selections.TryGetValue(station, out var selection))
            selections.Add(station, selection = new CraftStationSelection());
        return selection;
    }

    internal List<CraftTab> ForStation(string station)
    {
        if (!stations.TryGetValue(station, out var tabs) || tabs == null)
        {
            stations[station] = tabs = [new CraftTab { Name = ModLocale.Get("new_tab") }];
            Save();
        }
        return tabs;
    }

    internal void Save()
    {
        if (!canSave || path == null)
            return;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var persisted = stations.ToDictionary(pair => pair.Key, pair => pair.Value is { Count: > 0 } ? pair.Value : null);
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(persisted, SerializerOptions));
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Plugin.Report(new InvalidOperationException($"Could not save crafting tabs to {path}.", error));
        }
    }
}

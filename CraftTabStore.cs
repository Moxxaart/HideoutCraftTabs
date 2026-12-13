#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Comfort.Common;
using EFT.Hideout;
using Newtonsoft.Json;

namespace HideoutCraftTabs;

internal sealed class CraftTab
{
    public string Name { get; set; }
    public string Color { get; set; }
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public bool LastSelected { get; set; }
    public HashSet<string> Recipes { get; set; } = new();
}

internal sealed class CraftTabStore
{
    private static CraftTabStore _current;
    private readonly string _path;
    private readonly Dictionary<string, List<CraftTab>> _stations = new();

    private CraftTabStore(string profileId)
    {
        if (string.IsNullOrEmpty(profileId) || profileId.Any(c => !char.IsLetterOrDigit(c) && c != '-'))
        {
            return;
        }

        _path = Path.Combine(BepInEx.Paths.ConfigPath, "HideoutCraftTabs", profileId + ".json");
        if (!File.Exists(_path))
        {
            return;
        }

        try
        {
            var stored = JsonConvert.DeserializeObject<Dictionary<string, List<CraftTab>>>(File.ReadAllText(_path));
            if (stored != null)
            {
                foreach (var entry in stored)
                {
                    if (entry.Value == null)
                    {
                        // An explicit empty station remains empty after the last tab is deleted.
                        _stations.Add(entry.Key, new List<CraftTab>());
                        continue;
                    }

                    var tabs = entry.Value
                        .Where(tab => tab?.Recipes != null && !string.IsNullOrWhiteSpace(tab.Name))
                        .ToList();
                    // Old versions also wrote empty arrays for stations with the virtual Favorites tab.
                    if (tabs.Count > 0)
                    {
                        _stations.Add(entry.Key, tabs);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Plugin.Log.LogWarning($"Failed to read crafting tabs: {ex.Message}");
            _path = null;
        }
    }

    private string ProfileId { get; set; }

    internal static CraftTabStore ForCurrentProfile()
    {
        string profileId = Singleton<HideoutRepresentation>.Instantiated
            ? Singleton<HideoutRepresentation>.Instance._session?.Profile?.Id
            : null;
        if (_current == null || _current.ProfileId != profileId)
        {
            _current = new CraftTabStore(profileId) { ProfileId = profileId };
        }

        return _current;
    }

    internal List<CraftTab> ForStation(string station, string starterName)
    {
        if (!_stations.TryGetValue(station, out var tabs))
        {
            tabs = new List<CraftTab> { new() { Name = starterName } };
            _stations.Add(station, tabs);
            Save();
        }

        return tabs;
    }

    internal void Save()
    {
        if (_path == null)
        {
            return;
        }

        var temporary = _path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            var stored = _stations.ToDictionary(entry => entry.Key,
                entry => entry.Value.Count > 0 ? entry.Value : null);
            File.WriteAllText(temporary, JsonConvert.SerializeObject(stored, Formatting.Indented));
            if (File.Exists(_path))
            {
                File.Replace(temporary, _path, null);
            }
            else
            {
                File.Move(temporary, _path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Plugin.Log.LogWarning($"Failed to save crafting tabs: {ex.Message}");
        }
    }
}

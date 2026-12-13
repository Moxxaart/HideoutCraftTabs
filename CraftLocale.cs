using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace HideoutCraftTabs;

internal sealed class CraftLocale
{
    private const string DefaultLanguage = "en";
    private static readonly Regex LocaleCode = new(@"\A[a-z]{2,3}(?:-[a-z0-9]{2,8})*\z");
    private readonly string folder;
    private readonly Dictionary<string, string> english = new(StringComparer.Ordinal);
    private Dictionary<string, string> strings;
    private string? currentCulture;

    internal CraftLocale(string folder)
    {
        this.folder = folder;
        Merge(DefaultLanguage, english, required: true);
        strings = english;
    }

    internal string Text(string? culture, string key)
    {
        if (currentCulture != culture)
        {
            currentCulture = culture;
            string language = culture?.Trim().ToLowerInvariant().Replace('_', '-') ?? "";
            strings = LocaleCode.IsMatch(language) && language != DefaultLanguage ? Load(language) : english;
        }

        return strings.TryGetValue(key, out var value) ? value : key;
    }

    private Dictionary<string, string> Load(string language)
    {
        var result = new Dictionary<string, string>(english, StringComparer.Ordinal);
        int separator = language.IndexOf('-');
        string baseLanguage = separator < 0 ? language : language.Substring(0, separator);
        if (baseLanguage != DefaultLanguage)
            Merge(baseLanguage, result);
        if (baseLanguage != language)
            Merge(language, result);
        return result;
    }

    private void Merge(string language, Dictionary<string, string> result, bool required = false)
    {
        string path = Path.Combine(folder, language + ".json");
        if (!required && !File.Exists(path))
            return;

        try
        {
            var values = JsonConvert.DeserializeObject<Dictionary<string, string?>>(File.ReadAllText(path))
                ?? throw new JsonSerializationException("Expected a JSON object with translation strings.");
            foreach (var pair in values)
            {
                if (!string.IsNullOrWhiteSpace(pair.Value))
                    result[pair.Key] = pair.Value!;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Plugin.Log.LogWarning($"Could not load translation {path}: {error.Message}");
        }
    }
}

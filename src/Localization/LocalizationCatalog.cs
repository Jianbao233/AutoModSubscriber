using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace AutoModSubscriber.Localization;

/// <summary>Embedded, version-independent strings. Language IDs follow the game's LocManager.</summary>
internal static class LocalizationCatalog
{
    private const string ResourcePrefix = "AutoModSubscriber.Localization.";
    public static IReadOnlyList<string> SupportedLanguages { get; } = Array.AsReadOnly(new[]
    {
        "eng", "ara", "zhs", "zht", "deu", "esp", "fra", "ind", "ita",
        "jpn", "kor", "pol", "ptb", "rus", "spa", "tha", "tur",
    });

    private static readonly Lazy<Dictionary<string, IReadOnlyDictionary<string, string>>> Catalogs = new(() =>
        SupportedLanguages.ToDictionary(language => language, Load, StringComparer.Ordinal));

    public static string ResolveLanguage(string? gameLanguage, string? systemLocale) =>
        NormalizeLanguage(string.IsNullOrWhiteSpace(gameLanguage) ? systemLocale : gameLanguage);

    public static string NormalizeLanguage(string? language)
    {
        string code = (language ?? "").Trim().Replace('_', '-').ToLowerInvariant();
        if (SupportedLanguages.Contains(code)) return code;
        string root = code.Split('-')[0];
        if (root == "zh")
        {
            var parts = code.Split('-');
            if (parts.Contains("hant")) return "zht";
            if (parts.Contains("hans")) return "zhs";
            return parts.Any(part => part is "tw" or "hk" or "mo") ? "zht" : "zhs";
        }
        if (root == "es")
            return code == "es" || code.StartsWith("es-es", StringComparison.Ordinal) ? "spa" : "esp";
        return root switch
        {
            "en" => "eng", "ar" => "ara", "de" => "deu", "fr" => "fra",
            "id" => "ind", "it" => "ita", "ja" => "jpn", "ko" => "kor",
            "pl" => "pol", "pt" => "ptb", "ru" => "rus", "th" => "tha",
            "tr" => "tur", _ => "eng",
        };
    }

    public static bool IsRightToLeft(string language) => NormalizeLanguage(language) == "ara";

    public static IReadOnlyDictionary<string, string> GetCatalog(string language) =>
        Catalogs.Value[NormalizeLanguage(language)];

    public static string Get(string language, string key)
    {
        if (GetCatalog(language).TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value))
            return value;
        return Catalogs.Value["eng"].TryGetValue(key, out var english) ? english : key;
    }

    public static string Format(string language, string key, params object[] arguments)
    {
        // Keep opaque IDs, versions and counts intact when surrounded by Arabic text.
        object[] values = IsRightToLeft(language)
            ? arguments.Select(value => (object)("\u2068" + Convert.ToString(value, CultureInfo.InvariantCulture) + "\u2069")).ToArray()
            : arguments;
        return string.Format(CultureInfo.InvariantCulture, Get(language, key), values);
    }

    private static IReadOnlyDictionary<string, string> Load(string language)
    {
        using var stream = typeof(LocalizationCatalog).Assembly.GetManifestResourceStream(ResourcePrefix + language + ".json");
        if (stream == null)
        {
            if (language == "eng") throw new InvalidDataException("English localization resource is missing.");
            return new Dictionary<string, string>();
        }
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)
                ?? new Dictionary<string, string>();
        }
        catch (JsonException) when (language != "eng")
        {
            return new Dictionary<string, string>();
        }
    }
}

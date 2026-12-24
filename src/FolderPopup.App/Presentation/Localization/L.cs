using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace FolderPopup.Presentation;

/// <summary>
/// Локализация интерфейса по стабильным ключам ресурсов.
/// Видимые строки хранятся в Localization/Strings, отдельные формулировки для экранного диктора — в Localization/Raw.
/// При отсутствии ключа используется английский перевод, затем русский оригинал.
/// </summary>
public static class L
{
    static string? _lang;
    static readonly Assembly Assembly = typeof(L).Assembly;
    static readonly ConcurrentDictionary<string, IReadOnlyDictionary<string, string>> Cache = new(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string, string> PseudoCache = new(StringComparer.Ordinal);

    public static string Lang => _lang ??= Resolve();

    // Включается только для специальных тестовых сборок, чтобы проверять длинные строки и переносы.
    public const bool TestLanguageEnabled = false;
    public static readonly string[] Supported = TestLanguageEnabled
        ? new[] { "ru", "en", "fr", "de", "zh", "su", "test" }
        : new[] { "ru", "en", "fr", "de", "zh", "su" };

    static string Resolve()
    {
        string selected = AppSettings.Current.Language;
        if (Array.IndexOf(Supported, selected) >= 0) return selected;

        string system = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return system != "su" && Array.IndexOf(Supported, system) >= 0 ? system : "en";
    }

    public static void Reload()
    {
        _lang = null;
        lock (PseudoCache) PseudoCache.Clear();
    }

    /// <summary>Возвращает видимую строку по ключу, например <c>ui.create_popup</c>.</summary>
    public static string T(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return string.Empty;
        string lang = Lang;
        if (lang == "test") return Pseudo(key);

        if (TryGet("Strings", lang, key, out var value)) return value;

        // Шуточный язык намеренно возвращается к русскому, а не к английскому.
        if (lang == "su")
        {
            if (TryGet("Strings", "ru", key, out value)) return value;
            if (TryGet("Strings", "en", key, out value)) return value;
        }
        else
        {
            if (lang != "en" && TryGet("Strings", "en", key, out value)) return value;
            if (TryGet("Strings", "ru", key, out value)) return value;
        }

        return key; // видимый идентификатор помогает сразу заметить отсутствующий ключ ресурса
    }

    /// <summary>Строка, предназначенная для озвучивания экранным диктором. При отсутствии raw-версии берётся обычный перевод.</summary>
    public static string Raw(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return string.Empty;
        string lang = Lang;
        if (lang == "test") return PseudoRaw(key);

        if (TryGet("Raw", lang, key, out var value)) return value;
        if (lang == "su" && TryGet("Raw", "ru", key, out value)) return value;
        if (TryGet("Raw", "en", key, out value)) return value;
        return T(key);
    }

    public static string F(string key, params object[] args) => Format(T(key), args);

    /// <summary>Форматированная строка из raw-каталога для экранного диктора.</summary>
    public static string RawF(string key, params object[] args) => Format(Raw(key), args);

    static string Format(string format, object[] args)
    {
        try { return string.Format(CultureInfo.CurrentCulture, format, args); }
        catch (FormatException) { return format; }
    }

    static bool TryGet(string group, string lang, string key, out string value)
    {
        var catalog = Cache.GetOrAdd(group + ":" + lang, _ => Load(group, lang));
        return catalog.TryGetValue(key, out value!);
    }

    static IReadOnlyDictionary<string, string> Load(string group, string lang)
    {
        string resource = "FolderPopup.Localization." + group + "." + lang + ".json";
        try
        {
            using Stream? stream = Assembly.GetManifestResourceStream(resource);
            if (stream == null) return new Dictionary<string, string>(StringComparer.Ordinal);
            return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)
                   ?? new Dictionary<string, string>(StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }

    static string Pseudo(string key)
    {
        lock (PseudoCache)
        {
            if (PseudoCache.TryGetValue(key, out var cached)) return cached;
            string best = GetForPseudo("ru", key);
            void Try(string lang)
            {
                string candidate = GetForPseudo(lang, key);
                if (candidate.Length > best.Length) best = candidate;
            }
            Try("en"); Try("fr"); Try("de");
            return PseudoCache[key] = Stretch(best);
        }
    }

    static string PseudoRaw(string key)
    {
        string source = TryGet("Raw", "ru", key, out var value) ? value : T(key);
        return Stretch(source);
    }

    static string GetForPseudo(string lang, string key)
    {
        if (TryGet("Strings", lang, key, out var value)) return value;
        return TryGet("Strings", "ru", key, out value) ? value : key;
    }

    static string Stretch(string source)
    {
        var result = new StringBuilder(source.Length);
        bool inBrace = false;
        foreach (char ch in source)
        {
            if (ch == '{') inBrace = true;
            if (inBrace || !char.IsLetterOrDigit(ch)) result.Append(ch);
            else result.Append(char.IsUpper(ch) ? 'Щ' : 'щ');
            if (ch == '}') inBrace = false;
        }
        return result.ToString();
    }
}

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace GetCookie.Umbraco.Settings;

/// <summary>
/// Settings saved from the backoffice dashboard. They override the matching values in
/// the <c>GetCookie</c> section of appsettings.json until they are reset.
/// </summary>
public sealed record GetCookieStoredSettings
{
    /// <summary>Gets the GetCookies domain ID; empty runs the local standalone banner.</summary>
    public string DomainId { get; init; } = string.Empty;

    /// <summary>Gets the optional GetCookies plugin API token (gcpat_... or olc_...).</summary>
    public string PluginToken { get; init; } = string.Empty;

    /// <summary>Gets whether known trackers wait for consent.</summary>
    public bool EnableAutoBlocking { get; init; } = true;

    /// <summary>Gets whether the loader passes consent on to Microsoft UET Consent Mode.</summary>
    public bool EnableUetConsentMode { get; init; } = true;

    /// <summary>Gets when the settings were saved.</summary>
    public DateTimeOffset? UpdatedAt { get; init; }

    /// <summary>Gets the name of the backoffice user who saved the settings.</summary>
    public string? UpdatedBy { get; init; }
}

/// <summary>
/// A settings change sent by the backoffice dashboard.
/// </summary>
public sealed record GetCookieSettingsUpdate
{
    public string? DomainId { get; init; }

    public string? PluginToken { get; init; }

    public bool? EnableAutoBlocking { get; init; }

    public bool? EnableUetConsentMode { get; init; }
}

/// <summary>
/// Pure helpers for validating, merging and (de)serialising settings.
/// </summary>
public static class GetCookieSettingsRules
{
    private static readonly Regex DomainIdPattern = new(
        "^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase,
        TimeSpan.FromMilliseconds(100));

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>
    /// Normalises a domain ID: trims it, lower-cases it and checks that it is a UUID.
    /// An empty or missing value is valid and means "no account" (standalone banner).
    /// </summary>
    public static bool TryNormalizeDomainId(string? raw, out string normalized)
    {
        normalized = string.Empty;
        var trimmed = raw?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            return true;
        }

        if (!DomainIdPattern.IsMatch(trimmed))
        {
            return false;
        }

        normalized = trimmed.ToLowerInvariant();
        return true;
    }

    /// <summary>
    /// Validates an update and turns it into the settings to store. Values the update
    /// leaves out keep their current effective value.
    /// </summary>
    public static GetCookieSettingsValidation Validate(
        GetCookieSettingsUpdate? update,
        GetCookieOptions current,
        DateTimeOffset now,
        string? userName)
    {
        if (update is null)
        {
            return GetCookieSettingsValidation.Fail("body", "A JSON body is required.");
        }

        if (!TryNormalizeDomainId(update.DomainId ?? current.DomainId, out var domainId))
        {
            return GetCookieSettingsValidation.Fail(
                "domainId",
                "The domain ID must be the UUID shown in the GetCookies dashboard, for example 1b4e28ba-2fa1-11d2-883f-0016d3cca427.");
        }

        if (!TryNormalizePluginToken(update.PluginToken, current.PluginToken, out var pluginToken))
        {
            return GetCookieSettingsValidation.Fail(
                "pluginToken",
                "The Plugin API Token contains invalid characters or exceeds 512 characters.");
        }

        return GetCookieSettingsValidation.Ok(new GetCookieStoredSettings
        {
            DomainId = domainId,
            PluginToken = pluginToken,
            EnableAutoBlocking = update.EnableAutoBlocking ?? current.EnableAutoBlocking,
            EnableUetConsentMode = update.EnableUetConsentMode ?? current.EnableUetConsentMode,
            UpdatedAt = now,
            UpdatedBy = string.IsNullOrWhiteSpace(userName) ? null : userName.Trim(),
        });
    }

    /// <summary>
    /// Normalises an optional plugin API token (<c>gcpat_...</c> or <c>olc_...</c>).
    /// When <paramref name="raw"/> is <c>null</c> (omitted), keeps <paramref name="fallback"/>.
    /// </summary>
    public static bool TryNormalizePluginToken(string? raw, string? fallback, out string normalized)
    {
        if (raw is null)
        {
            normalized = string.IsNullOrWhiteSpace(fallback) ? string.Empty : fallback.Trim();
            return true;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length == 0)
        {
            normalized = string.Empty;
            return true;
        }

        if (trimmed.Length > 512 || trimmed.Any(char.IsControl) || trimmed.Any(char.IsWhiteSpace))
        {
            normalized = string.Empty;
            return false;
        }

        normalized = trimmed;
        return true;
    }

    /// <summary>
    /// Returns a copy of <paramref name="configured"/> with the stored backoffice values applied.
    /// </summary>
    public static GetCookieOptions Merge(GetCookieOptions configured, GetCookieStoredSettings? stored)
    {
        var effective = Copy(configured);
        if (stored is null)
        {
            return effective;
        }

        effective.DomainId = stored.DomainId;
        if (!string.IsNullOrWhiteSpace(stored.PluginToken))
        {
            effective.PluginToken = stored.PluginToken;
        }
        effective.EnableAutoBlocking = stored.EnableAutoBlocking;
        effective.EnableUetConsentMode = stored.EnableUetConsentMode;
        return effective;
    }

    /// <summary>Serialises stored settings for the key-value table.</summary>
    public static string Serialize(GetCookieStoredSettings settings)
        => JsonSerializer.Serialize(settings, JsonOptions);

    /// <summary>
    /// Reads stored settings. Returns <c>null</c> for an empty value; throws
    /// <see cref="JsonException"/> for a value that is not valid settings JSON.
    /// </summary>
    public static GetCookieStoredSettings? Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        var settings = JsonSerializer.Deserialize<GetCookieStoredSettings>(json, JsonOptions)
            ?? throw new JsonException("Stored GetCookies settings are null.");

        if (!TryNormalizeDomainId(settings.DomainId, out var domainId))
        {
            throw new JsonException("Stored GetCookies settings contain an invalid domain ID.");
        }

        return settings with { DomainId = domainId };
    }

    private static GetCookieOptions Copy(GetCookieOptions source) => new()
    {
        DomainId = source.DomainId,
        ApiKey = source.ApiKey,
        PluginToken = source.PluginToken,
        ApiUrl = source.ApiUrl,
        LoaderUrl = source.LoaderUrl,
        StandaloneFreeMode = source.StandaloneFreeMode,
        StandaloneBannerUrl = source.StandaloneBannerUrl,
        EnableAutoBlocking = source.EnableAutoBlocking,
        EnableUetConsentMode = source.EnableUetConsentMode,
        EnablePrivacyTrigger = source.EnablePrivacyTrigger,
        RespectGpcSignal = source.RespectGpcSignal,
        DefaultLanguage = source.DefaultLanguage,
    };
}

/// <summary>
/// The result of validating a settings update.
/// </summary>
public sealed record GetCookieSettingsValidation
{
    public GetCookieStoredSettings? Settings { get; private init; }

    public string? Field { get; private init; }

    public string? Error { get; private init; }

    public bool IsValid => Settings is not null;

    internal static GetCookieSettingsValidation Ok(GetCookieStoredSettings settings) => new() { Settings = settings };

    internal static GetCookieSettingsValidation Fail(string field, string error) => new() { Field = field, Error = error };
}

using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Services;

namespace GetCookie.Umbraco.Settings;

/// <summary>
/// Reads and writes the settings saved from the backoffice and gives every other part
/// of the package the effective options (appsettings.json with saved values applied).
/// </summary>
public interface IGetCookieSettingsStore
{
    /// <summary>Gets the options to use now: appsettings.json with any saved values applied.</summary>
    GetCookieOptions GetEffectiveOptions();

    /// <summary>Gets the options from appsettings.json alone.</summary>
    GetCookieOptions GetConfiguredOptions();

    /// <summary>Gets the saved backoffice settings, or <c>null</c> when none are saved.</summary>
    GetCookieStoredSettings? GetStored();

    /// <summary>Saves backoffice settings; they take effect on the next request.</summary>
    void Save(GetCookieStoredSettings settings);

    /// <summary>Removes the saved settings so appsettings.json applies again.</summary>
    void Reset();
}

/// <summary>
/// Stores the backoffice settings as JSON in Umbraco's key-value table
/// (<see cref="IKeyValueService"/>, available in Umbraco 10 to 16), so they live in the
/// site database and are shared by every server that uses it.
/// </summary>
public sealed class GetCookieSettingsStore : IGetCookieSettingsStore
{
    internal const string StorageKey = "GetCookies.Umbraco.Settings";

    /// <summary>
    /// Saves on this server apply at once; other servers of a load-balanced site pick
    /// them up within this interval.
    /// </summary>
    internal static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);

    private readonly IKeyValueService _keyValueService;
    private readonly IOptionsMonitor<GetCookieOptions> _options;
    private readonly ILogger<GetCookieSettingsStore> _logger;
    private readonly Func<DateTimeOffset> _clock;
    private readonly object _sync = new();

    private CachedValue? _cached;

    public GetCookieSettingsStore(
        IKeyValueService keyValueService,
        IOptionsMonitor<GetCookieOptions> options,
        ILogger<GetCookieSettingsStore> logger)
        : this(keyValueService, options, logger, () => DateTimeOffset.UtcNow)
    {
    }

    internal GetCookieSettingsStore(
        IKeyValueService keyValueService,
        IOptionsMonitor<GetCookieOptions> options,
        ILogger<GetCookieSettingsStore> logger,
        Func<DateTimeOffset> clock)
    {
        _keyValueService = keyValueService;
        _options = options;
        _logger = logger;
        _clock = clock;
    }

    /// <inheritdoc />
    public GetCookieOptions GetEffectiveOptions()
        => GetCookieSettingsRules.Merge(_options.CurrentValue, GetStored());

    /// <inheritdoc />
    public GetCookieOptions GetConfiguredOptions()
        => GetCookieSettingsRules.Merge(_options.CurrentValue, null);

    /// <inheritdoc />
    public GetCookieStoredSettings? GetStored()
    {
        var now = _clock();
        var cached = _cached;
        if (cached is not null && cached.ExpiresAt > now)
        {
            return cached.Settings;
        }

        lock (_sync)
        {
            cached = _cached;
            if (cached is not null && cached.ExpiresAt > now)
            {
                return cached.Settings;
            }

            var settings = Load(cached);
            _cached = new CachedValue(settings, now + CacheDuration);
            return settings;
        }
    }

    /// <inheritdoc />
    public void Save(GetCookieStoredSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        lock (_sync)
        {
            _keyValueService.SetValue(StorageKey, GetCookieSettingsRules.Serialize(settings));
            _cached = new CachedValue(settings, _clock() + CacheDuration);
        }

        _logger.LogInformation(
            "GetCookie: Backoffice settings saved by {User} ({Mode})",
            settings.UpdatedBy ?? "unknown user",
            string.IsNullOrEmpty(settings.DomainId) ? "standalone banner" : "GetCookies loader");
    }

    /// <inheritdoc />
    public void Reset()
    {
        lock (_sync)
        {
            // An empty value is read as "nothing saved"; IKeyValueService has no delete.
            _keyValueService.SetValue(StorageKey, string.Empty);
            _cached = new CachedValue(null, _clock() + CacheDuration);
        }

        _logger.LogInformation("GetCookie: Backoffice settings reset to appsettings.json");
    }

    private GetCookieStoredSettings? Load(CachedValue? previous)
    {
        string? json;
        try
        {
            json = _keyValueService.GetValue(StorageKey);
        }
        catch (Exception ex)
        {
            // The database can be unavailable (for example before Umbraco is installed).
            // Keep serving the last known settings rather than switching the banner off.
            _logger.LogWarning(ex, "GetCookie: Could not read backoffice settings; using the last known settings");
            return previous?.Settings;
        }

        try
        {
            return GetCookieSettingsRules.Deserialize(json);
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "GetCookie: Saved backoffice settings are not valid; using appsettings.json");
            return null;
        }
    }

    private sealed record CachedValue(GetCookieStoredSettings? Settings, DateTimeOffset ExpiresAt);
}

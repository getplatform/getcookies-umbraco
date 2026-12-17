using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using GetCookie.Umbraco.Settings;
using Microsoft.Extensions.Options;

namespace GetCookie.Umbraco.Services;

/// <summary>
/// HTTP client for communicating with the GetCookie API.
/// </summary>
public sealed class GetCookieClient : IGetCookieClient
{
    private readonly HttpClient _httpClient;
    private readonly GetCookieOptions _options;
    private readonly IGetCookieSettingsStore _settings;
    private readonly ILogger<GetCookieClient> _logger;
    private readonly GetCookieDeclarationCacheInvalidator _cacheInvalidator;
    private readonly JsonSerializerOptions _jsonOptions;

    public GetCookieClient(
        HttpClient httpClient,
        IOptions<GetCookieOptions> options,
        IGetCookieSettingsStore settings,
        ILogger<GetCookieClient> logger)
        : this(httpClient, options, settings, logger, GetCookieDeclarationCacheInvalidator.Shared)
    {
    }

    public GetCookieClient(
        HttpClient httpClient,
        IOptions<GetCookieOptions> options,
        IGetCookieSettingsStore settings,
        ILogger<GetCookieClient> logger,
        GetCookieDeclarationCacheInvalidator cacheInvalidator)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _settings = settings;
        _logger = logger;
        _cacheInvalidator = cacheInvalidator;

        var baseUrl = string.IsNullOrWhiteSpace(_options.ApiUrl)
            ? "https://api.getcookies.co"
            : _options.ApiUrl.Trim();
        if (_httpClient.BaseAddress is null)
        {
            _httpClient.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
        }
        if (!_httpClient.DefaultRequestHeaders.Accept.Any(h => string.Equals(h.MediaType, "application/json", StringComparison.OrdinalIgnoreCase)))
        {
            _httpClient.DefaultRequestHeaders.Add("Accept", "application/json");
        }

        var startupToken = _options.ResolveApiToken();
        if (!string.IsNullOrEmpty(startupToken))
        {
            _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("X-API-Key", startupToken);
        }

        _jsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = SnakeCaseNamingPolicy.Instance,
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };
    }

    /// <summary>The domain ID in effect now; it can be changed from the backoffice.</summary>
    private string DomainId => _settings.GetEffectiveOptions().DomainId;

    /// <inheritdoc />
    public async Task<WidgetConfiguration?> GetWidgetConfigurationAsync(
        CancellationToken cancellationToken = default)
    {
        var domainId = DomainId;
        if (string.IsNullOrEmpty(domainId))
        {
            _logger.LogWarning("GetCookie: DomainId is not configured");
            return null;
        }

        try
        {
            var response = await _httpClient.GetAsync(
                $"api/v1/widget/config/{Uri.EscapeDataString(domainId)}",
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "GetCookie: Failed to fetch widget configuration. Status: {StatusCode}",
                    response.StatusCode);
                return null;
            }

            return await response.Content.ReadFromJsonAsync<WidgetConfiguration>(
                _jsonOptions, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "GetCookie: Error fetching widget configuration");
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<CookieDeclaration?> GetCookieDeclarationAsync(
        string? language = null,
        CancellationToken cancellationToken = default)
    {
        var domainId = DomainId;
        if (string.IsNullOrEmpty(domainId))
        {
            _logger.LogWarning("GetCookie: DomainId is not configured");
            return null;
        }

        try
        {
            // The public declaration endpoint: the authenticated one under
            // /api/v1/cookie-declaration needs a dashboard session, not an API key.
            var url = $"api/v1/public/cookie-declaration/domains/{Uri.EscapeDataString(domainId)}";
            if (!string.IsNullOrEmpty(language))
            {
                url += $"?language={Uri.EscapeDataString(language)}";
            }

            var response = await _httpClient.GetAsync(url, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "GetCookie: Failed to fetch cookie declaration. Status: {StatusCode}",
                    response.StatusCode);
                return null;
            }

            var declaration = await response.Content.ReadFromJsonAsync<CookieDeclaration>(
                _jsonOptions, cancellationToken);

            return declaration is null ? null : WithCategories(declaration);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "GetCookie: Error fetching cookie declaration");
            return null;
        }
    }

    /// <summary>
    /// A domain whose declaration is set not to group by category gets a flat
    /// <c>cookies</c> list instead of <c>categories</c>; group it here so the
    /// rendered declaration always lists every cookie.
    /// </summary>
    private static CookieDeclaration WithCategories(CookieDeclaration declaration)
    {
        if (declaration.Categories.Count > 0 || declaration.Cookies.Count == 0)
        {
            return declaration;
        }

        var categories = declaration.Cookies
            .GroupBy(cookie => string.IsNullOrEmpty(cookie.Category) ? "unknown" : cookie.Category)
            .Select(group => new CookieCategory
            {
                Id = group.Key,
                Label = group.Key,
                Cookies = group.ToList(),
            })
            .ToList();

        return declaration with { Categories = categories };
    }

    /// <inheritdoc />
    public async Task<ConsentResponse> LogConsentAsync(
        ConsentSubmission submission,
        CancellationToken cancellationToken = default)
    {
        var domainId = DomainId;
        if (string.IsNullOrEmpty(domainId))
        {
            _logger.LogWarning("GetCookie: DomainId is not configured");
            return new ConsentResponse
            {
                Success = false,
                Message = "DomainId is not configured"
            };
        }

        try
        {
            var response = await _httpClient.PostAsJsonAsync(
                $"api/v1/domains/{Uri.EscapeDataString(domainId)}/consent-log",
                submission,
                _jsonOptions,
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                var errorContent = await response.Content.ReadAsStringAsync(cancellationToken);
                _logger.LogWarning(
                    "GetCookie: Failed to log consent. Status: {StatusCode}, Error: {Error}",
                    response.StatusCode, errorContent);

                return new ConsentResponse
                {
                    Success = false,
                    Message = $"Failed to log consent: {response.StatusCode}"
                };
            }

            var result = await response.Content.ReadFromJsonAsync<ConsentResponse>(
                _jsonOptions, cancellationToken);

            return result ?? new ConsentResponse
            {
                Success = true,
                Message = "Consent logged successfully"
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "GetCookie: Error logging consent");
            return new ConsentResponse
            {
                Success = false,
                Message = $"Error logging consent: {ex.Message}"
            };
        }
    }

    /// <inheritdoc />
    public async Task<PluginDomainStatus?> GetPluginStatusAsync(
        string? language = null,
        CancellationToken cancellationToken = default)
    {
        var effective = _settings.GetEffectiveOptions();
        if (string.IsNullOrWhiteSpace(effective.DomainId))
        {
            return null;
        }

        var url = $"api/v1/plugin/domains/{Uri.EscapeDataString(effective.DomainId.Trim())}/status";
        if (!string.IsNullOrWhiteSpace(language))
        {
            url += $"?language={Uri.EscapeDataString(language.Trim())}";
        }

        try
        {
            using var request = CreatePluginRequest(HttpMethod.Get, url, effective);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "GetCookie: Failed to fetch plugin domain status. Status: {StatusCode}",
                    response.StatusCode);
                return null;
            }

            return await response.Content.ReadFromJsonAsync<PluginDomainStatus>(_jsonOptions, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "GetCookie: Error fetching plugin domain status");
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<PluginMatchStyleResult> MatchSiteStyleAsync(
        string? siteUrl = null,
        bool apply = true,
        string paletteSource = "page",
        CancellationToken cancellationToken = default)
    {
        var effective = _settings.GetEffectiveOptions();
        if (string.IsNullOrWhiteSpace(effective.DomainId))
        {
            return new PluginMatchStyleResult { Success = false, StatusCode = 400, Error = "DomainId is not configured." };
        }

        var url = $"api/v1/plugin/domains/{Uri.EscapeDataString(effective.DomainId.Trim())}/match-style";
        var payload = new
        {
            url = string.IsNullOrWhiteSpace(siteUrl) ? null : siteUrl.Trim(),
            palette_source = string.Equals(paletteSource, "logo", StringComparison.OrdinalIgnoreCase) ? "logo" : "page",
            apply
        };

        try
        {
            using var request = CreatePluginRequest(HttpMethod.Post, url, effective, payload);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var error = await ReadErrorDetailAsync(response, cancellationToken);
                return new PluginMatchStyleResult
                {
                    Success = false,
                    StatusCode = (int)response.StatusCode,
                    Error = error
                };
            }

            var parsed = await response.Content.ReadFromJsonAsync<PluginMatchStyleResult>(_jsonOptions, cancellationToken);
            return (parsed ?? new PluginMatchStyleResult()) with
            {
                Success = true,
                StatusCode = (int)response.StatusCode
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "GetCookie: Error matching site style");
            return new PluginMatchStyleResult { Success = false, StatusCode = 502, Error = ex.Message };
        }
    }

    /// <inheritdoc />
    public async Task<PluginAppearanceUpdateResult> UpdateAppearanceAsync(
        PluginAppearanceUpdate requestBody,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requestBody);

        var effective = _settings.GetEffectiveOptions();
        if (string.IsNullOrWhiteSpace(effective.DomainId))
        {
            return new PluginAppearanceUpdateResult { Success = false, StatusCode = 400, Error = "DomainId is not configured." };
        }

        var url = $"api/v1/plugin/domains/{Uri.EscapeDataString(effective.DomainId.Trim())}/appearance";
        try
        {
            using var request = CreatePluginRequest(HttpMethod.Patch, url, effective, requestBody);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var error = await ReadErrorDetailAsync(response, cancellationToken);
                return new PluginAppearanceUpdateResult
                {
                    Success = false,
                    StatusCode = (int)response.StatusCode,
                    Error = error
                };
            }

            var parsed = await response.Content.ReadFromJsonAsync<PluginAppearanceUpdateResult>(_jsonOptions, cancellationToken);
            return (parsed ?? new PluginAppearanceUpdateResult()) with
            {
                Success = true,
                StatusCode = (int)response.StatusCode
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "GetCookie: Error updating banner appearance");
            return new PluginAppearanceUpdateResult { Success = false, StatusCode = 502, Error = ex.Message };
        }
    }

    /// <inheritdoc />
    public async Task<PluginDeclarationSettingsResult> UpdateDeclarationSettingsAsync(
        PluginDeclarationSettingsUpdate requestBody,
        string? language = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requestBody);

        var effective = _settings.GetEffectiveOptions();
        if (string.IsNullOrWhiteSpace(effective.DomainId))
        {
            return new PluginDeclarationSettingsResult { Success = false, StatusCode = 400, Error = "DomainId is not configured." };
        }

        var domainId = effective.DomainId.Trim();
        var url = $"api/v1/plugin/domains/{Uri.EscapeDataString(domainId)}/declaration";
        if (!string.IsNullOrWhiteSpace(language))
        {
            url += $"?language={Uri.EscapeDataString(language.Trim())}";
        }

        try
        {
            using var request = CreatePluginRequest(HttpMethod.Put, url, effective, requestBody);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var error = await ReadErrorDetailAsync(response, cancellationToken);
                return new PluginDeclarationSettingsResult
                {
                    Success = false,
                    StatusCode = (int)response.StatusCode,
                    Error = error
                };
            }

            var parsed = await response.Content.ReadFromJsonAsync<PluginDeclarationSettingsResult>(_jsonOptions, cancellationToken);
            _cacheInvalidator.Invalidate(domainId);

            return (parsed ?? new PluginDeclarationSettingsResult()) with
            {
                Success = true,
                StatusCode = (int)response.StatusCode
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "GetCookie: Error updating declaration settings");
            return new PluginDeclarationSettingsResult { Success = false, StatusCode = 502, Error = ex.Message };
        }
    }

    private HttpRequestMessage CreatePluginRequest(
        HttpMethod method,
        string relativeUrl,
        GetCookieOptions effective,
        object? jsonBody = null)
    {
        var request = new HttpRequestMessage(method, relativeUrl);
        var token = effective.ResolveApiToken();
        if (!string.IsNullOrWhiteSpace(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.TryAddWithoutValidation("X-API-Key", token);
        }

        if (jsonBody is not null)
        {
            var json = JsonSerializer.Serialize(jsonBody, _jsonOptions);
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        return request;
    }

    private static async Task<string> ReadErrorDetailAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var raw = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!string.IsNullOrWhiteSpace(raw))
            {
                using var doc = JsonDocument.Parse(raw);
                if (doc.RootElement.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.String)
                {
                    return detail.GetString() ?? response.ReasonPhrase ?? $"HTTP {(int)response.StatusCode}";
                }
                if (doc.RootElement.TryGetProperty("message", out var msg) && msg.ValueKind == JsonValueKind.String)
                {
                    return msg.GetString() ?? response.ReasonPhrase ?? $"HTTP {(int)response.StatusCode}";
                }
            }
        }
        catch
        {
            // Fall through to status code description
        }

        return $"Request failed with HTTP {(int)response.StatusCode} ({response.ReasonPhrase}).";
    }
}

using System.Net.Http.Json;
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
    private readonly JsonSerializerOptions _jsonOptions;

    public GetCookieClient(
        HttpClient httpClient,
        IOptions<GetCookieOptions> options,
        IGetCookieSettingsStore settings,
        ILogger<GetCookieClient> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _settings = settings;
        _logger = logger;

        _httpClient.BaseAddress = new Uri(_options.ApiUrl.TrimEnd('/') + "/");
        _httpClient.DefaultRequestHeaders.Add("Accept", "application/json");

        if (!string.IsNullOrEmpty(_options.ApiKey))
        {
            _httpClient.DefaultRequestHeaders.Add("X-API-Key", _options.ApiKey);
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
}

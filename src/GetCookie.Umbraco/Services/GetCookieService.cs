using GetCookie.Umbraco.Settings;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace GetCookie.Umbraco.Services;

/// <summary>
/// Service for generating the GetCookie loader or standalone banner script.
/// </summary>
public sealed class GetCookieService : IGetCookieService
{
    private readonly IGetCookieSettingsStore _settings;
    private readonly ILogger<GetCookieService> _logger;
    private readonly IHttpContextAccessor? _httpContextAccessor;

    public GetCookieService(
        IGetCookieSettingsStore settings,
        ILogger<GetCookieService> logger,
        IHttpContextAccessor? httpContextAccessor = null)
    {
        _settings = settings;
        _logger = logger;
        _httpContextAccessor = httpContextAccessor;
    }

    /// <inheritdoc />
    public Task<string> GetHeadScriptAsync(CancellationToken cancellationToken = default)
    {
        var isPreview = string.Equals(
            _httpContextAccessor?.HttpContext?.Request.Query["getcookies_preview"].ToString(),
            "1",
            StringComparison.Ordinal);

        var options = _settings.GetEffectiveOptions();
        if (string.IsNullOrWhiteSpace(options.DomainId) && !options.StandaloneFreeMode)
        {
            _logger.LogWarning("GetCookie: DomainId is not configured and StandaloneFreeMode is disabled");
        }

        return Task.FromResult(HeadScriptBuilder.Build(options, isPreview));
    }

    /// <inheritdoc />
    [Obsolete("The loader is printed by _GetCookieHead in <head>. This returns an empty string.")]
    public Task<string> GetWidgetScriptAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(string.Empty);
}

/// <summary>
/// Builds the script tag printed first in <c>&lt;head&gt;</c>.
/// </summary>
public static class HeadScriptBuilder
{
    /// <summary>The standalone banner shipped in the package (served from its static web assets).</summary>
    public const string DefaultStandaloneBannerUrl = "/App_Plugins/GetCookie/standalone-banner.min.js";

    /// <summary>
    /// Returns the loader tag for a configured domain, the standalone banner tag when no
    /// domain is set, or an HTML comment when neither applies.
    /// </summary>
    public static string Build(GetCookieOptions options, bool preview)
    {
        ArgumentNullException.ThrowIfNull(options);

        var previewAttr = preview ? " data-preview=\"true\"" : string.Empty;

        if (string.IsNullOrWhiteSpace(options.DomainId))
        {
            if (!options.StandaloneFreeMode)
            {
                return "<!-- GetCookie: DomainId not configured -->";
            }

            var standaloneUrl = string.IsNullOrWhiteSpace(options.StandaloneBannerUrl)
                ? DefaultStandaloneBannerUrl
                : options.StandaloneBannerUrl.Trim();

            return string.Concat(
                "<script src=\"",
                EscapeHtml(standaloneUrl),
                "\" data-platform=\"umbraco\" data-show-branding=\"true\" data-cfasync=\"false\" data-no-optimize=\"1\" data-no-defer=\"1\"",
                previewAttr,
                "></script>",
                Environment.NewLine);
        }

        var loaderUrl = options.LoaderUrl.Trim();
        var separator = loaderUrl.Contains('?') ? '&' : '?';
        var src = $"{loaderUrl}{separator}id={Uri.EscapeDataString(options.DomainId.Trim())}";
        var blocking = options.EnableAutoBlocking ? string.Empty : " data-blocking=\"off\"";
        var uet = options.EnableUetConsentMode ? string.Empty : " data-uet=\"off\"";

        // Synchronous on purpose (no async or defer); data-cfasync="false" keeps Cloudflare Rocket Loader from delaying it.
        return $"<script src=\"{EscapeHtml(src)}\" data-platform=\"umbraco\" data-cfasync=\"false\" data-no-optimize=\"1\" data-no-defer=\"1\"{blocking}{uet}{previewAttr}></script>{Environment.NewLine}";
    }

    private static string EscapeHtml(string value)
        => System.Net.WebUtility.HtmlEncode(value);
}

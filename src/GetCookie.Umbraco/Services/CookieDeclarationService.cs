using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using GetCookie.Umbraco.Settings;

namespace GetCookie.Umbraco.Services;

/// <summary>
/// Service for rendering cookie declarations.
/// </summary>
public sealed class CookieDeclarationService : ICookieDeclarationService
{
    private readonly IGetCookieClient _client;
    private readonly IGetCookieSettingsStore _settings;
    private readonly IMemoryCache _cache;
    private readonly ILogger<CookieDeclarationService> _logger;

    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(30);

    public CookieDeclarationService(
        IGetCookieClient client,
        IGetCookieSettingsStore settings,
        IMemoryCache cache,
        ILogger<CookieDeclarationService> logger)
    {
        _client = client;
        _settings = settings;
        _cache = cache;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<CookieDeclaration?> GetDeclarationAsync(
        string? language = null,
        CancellationToken cancellationToken = default)
    {
        var options = _settings.GetEffectiveOptions();
        var effectiveLanguage = language ?? options.DefaultLanguage;
        var cacheKey = $"olc_declaration_{options.DomainId}_{effectiveLanguage}";

        if (_cache.TryGetValue(cacheKey, out CookieDeclaration? cached) && cached is not null)
        {
            return cached;
        }

        var declaration = await _client.GetCookieDeclarationAsync(effectiveLanguage, cancellationToken);

        if (declaration is not null)
        {
            _cache.Set(cacheKey, declaration, CacheDuration);
        }

        return declaration;
    }

    /// <inheritdoc />
    public async Task<string> RenderDeclarationHtmlAsync(
        string? language = null,
        CancellationToken cancellationToken = default)
    {
        var declaration = await GetDeclarationAsync(language, cancellationToken);

        if (declaration is null)
        {
            _logger.LogWarning("GetCookie: No cookie declaration available");
            return "<div class=\"olc-declaration-empty\"><p>Cookie declaration not available.</p></div>";
        }

        return RenderDeclaration(declaration);
    }

    private static string RenderDeclaration(CookieDeclaration declaration)
    {
        var sb = new StringBuilder();

        sb.AppendLine("<div class=\"olc-cookie-declaration\" data-olc-declaration>");
        sb.AppendLine("  <div class=\"olc-declaration-header\">");
        sb.AppendLine($"    <h2>Cookie Declaration</h2>");

        if (declaration.LastScanDate.HasValue)
        {
            sb.AppendLine($"    <p class=\"olc-last-scan\">Last updated: {declaration.LastScanDate.Value:MMMM d, yyyy}</p>");
        }

        sb.AppendLine($"    <p class=\"olc-total-cookies\">Total cookies: {declaration.TotalCookies}</p>");
        sb.AppendLine("  </div>");

        if (declaration.Categories.Count == 0)
        {
            sb.AppendLine("  <p class=\"olc-no-cookies\">No cookies have been detected on this website.</p>");
        }
        else
        {
            sb.AppendLine("  <div class=\"olc-categories\">");

            foreach (var category in declaration.Categories)
            {
                sb.AppendLine($"    <div class=\"olc-category\" data-category=\"{EscapeHtml(category.Id)}\">");
                sb.AppendLine($"      <h3 class=\"olc-category-title\">{EscapeHtml(category.Label)}</h3>");

                if (!string.IsNullOrEmpty(category.Description))
                {
                    sb.AppendLine($"      <p class=\"olc-category-description\">{EscapeHtml(category.Description)}</p>");
                }

                if (category.Cookies.Count > 0)
                {
                    sb.AppendLine("      <table class=\"olc-cookie-table\">");
                    sb.AppendLine("        <thead>");
                    sb.AppendLine("          <tr>");
                    sb.AppendLine("            <th>Name</th>");
                    sb.AppendLine("            <th>Domain</th>");
                    sb.AppendLine("            <th>Expiry</th>");
                    sb.AppendLine("            <th>Description</th>");
                    sb.AppendLine("          </tr>");
                    sb.AppendLine("        </thead>");
                    sb.AppendLine("        <tbody>");

                    foreach (var cookie in category.Cookies)
                    {
                        sb.AppendLine("          <tr>");
                        sb.AppendLine($"            <td class=\"olc-cookie-name\">{EscapeHtml(cookie.Name)}</td>");
                        sb.AppendLine($"            <td class=\"olc-cookie-domain\">{EscapeHtml(cookie.Domain)}</td>");
                        sb.AppendLine($"            <td class=\"olc-cookie-expiry\">{FormatExpiry(cookie.ExpiryDays)}</td>");
                        sb.AppendLine($"            <td class=\"olc-cookie-description\">{EscapeHtml(cookie.Description)}</td>");
                        sb.AppendLine("          </tr>");
                    }

                    sb.AppendLine("        </tbody>");
                    sb.AppendLine("      </table>");
                }
                else
                {
                    sb.AppendLine("      <p class=\"olc-no-category-cookies\">No cookies in this category.</p>");
                }

                sb.AppendLine("    </div>");
            }

            sb.AppendLine("  </div>");
        }

        sb.AppendLine("  <div class=\"olc-declaration-footer\">");
        sb.AppendLine("    <p class=\"olc-powered-by\">Cookie consent by <a href=\"https://getcookies.co\" target=\"_blank\" rel=\"noopener\">GetCookie</a></p>");
        sb.AppendLine("  </div>");
        sb.AppendLine("</div>");

        return sb.ToString();
    }

    private static string FormatExpiry(int? expiryDays)
    {
        if (!expiryDays.HasValue || expiryDays.Value <= 0)
            return "Session";

        if (expiryDays.Value == 1)
            return "1 day";

        if (expiryDays.Value < 30)
            return $"{expiryDays.Value} days";

        if (expiryDays.Value < 365)
        {
            var months = expiryDays.Value / 30;
            return months == 1 ? "1 month" : $"{months} months";
        }

        var years = expiryDays.Value / 365;
        return years == 1 ? "1 year" : $"{years} years";
    }

    private static string EscapeHtml(string value)
        => System.Net.WebUtility.HtmlEncode(value);
}

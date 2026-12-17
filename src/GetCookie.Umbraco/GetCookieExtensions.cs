using System.Net.Http.Headers;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using GetCookie.Umbraco.Composing;
using GetCookie.Umbraco.Services;
using GetCookie.Umbraco.Settings;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Notifications;

namespace GetCookie.Umbraco;

/// <summary>
/// Extension methods for GetCookie Umbraco integration.
/// </summary>
public static class GetCookieExtensions
{
    /// <summary>
    /// Adds GetCookie services to the service collection. <see cref="GetCookieComposer"/>
    /// calls this for every Umbraco site; calling it again from Program.cs is harmless.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configuration">The configuration.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddGetCookie(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        if (services.Any(descriptor => descriptor.ServiceType == typeof(GetCookieServicesMarker)))
        {
            return services;
        }

        services.AddSingleton<GetCookieServicesMarker>();

        services.Configure<GetCookieOptions>(
            configuration.GetSection("GetCookie"));

        services.AddHttpContextAccessor();
        services.AddMemoryCache();

        services.AddHttpClient<IGetCookieClient, GetCookieClient>();
        services.TryAddSingleton<GetCookieDeclarationCacheInvalidator>();
        services.TryAddSingleton<IGetCookieSettingsStore, GetCookieSettingsStore>();
        services.TryAddScoped<IGetCookieService, GetCookieService>();
        services.TryAddScoped<ICookieDeclarationService, CookieDeclarationService>();
        services.TryAddScoped<IConsentService, ConsentService>();

        return services;
    }

    /// <summary>
    /// Adds GetCookie integration to the Umbraco builder. <see cref="GetCookieComposer"/>
    /// does the same automatically; this stays for sites written for earlier versions.
    /// </summary>
    /// <param name="builder">The Umbraco builder.</param>
    /// <returns>The Umbraco builder for chaining.</returns>
    public static IUmbracoBuilder AddGetCookieIntegration(
        this IUmbracoBuilder builder)
    {
        builder.Services.AddGetCookie(builder.Config);

        if (!builder.Services.Any(descriptor => descriptor.ServiceType == typeof(GetCookieIntegrationMarker)))
        {
            builder.Services.AddSingleton<GetCookieIntegrationMarker>();
            builder.AddNotificationHandler<UmbracoApplicationStartedNotification, GetCookieStartupLogger>();
#if NET6_0
            builder.ManifestFilters().Append<GetCookieLegacyManifestFilter>();
#endif
        }

        return builder;
    }

    private sealed class GetCookieServicesMarker
    {
    }

    private sealed class GetCookieIntegrationMarker
    {
    }
}

/// <summary>
/// Configuration options for GetCookie.
/// </summary>
public sealed class GetCookieOptions
{
    /// <summary>
    /// Gets or sets the domain ID from GetCookie dashboard. A value saved in the
    /// Umbraco backoffice (Settings > GetCookies) takes precedence.
    /// </summary>
    public string DomainId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the API key from GetCookie dashboard.
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the GetCookies Plugin API token (<c>gcpat_...</c> or <c>olc_...</c>).
    /// When set, takes precedence over <see cref="ApiKey"/> for plugin management endpoints.
    /// </summary>
    public string PluginToken { get; set; } = string.Empty;

    internal string ResolveApiToken()
        => !string.IsNullOrWhiteSpace(PluginToken) ? PluginToken.Trim() : ApiKey.Trim();

    /// <summary>
    /// Gets or sets the API URL.
    /// </summary>
    public string ApiUrl { get; set; } = "https://api.getcookies.co";

    /// <summary>
    /// Gets or sets the URL of the GetCookies loader script.
    /// </summary>
    public string LoaderUrl { get; set; } = "https://api.getcookies.co/api/v1/widget/loader.js";

    /// <summary>
    /// Gets or sets whether Free Standalone Mode is enabled when DomainId is empty.
    /// </summary>
    public bool StandaloneFreeMode { get; set; } = true;

    /// <summary>
    /// Gets or sets the URL of the local standalone banner script.
    /// </summary>
    public string StandaloneBannerUrl { get; set; } = HeadScriptBuilder.DefaultStandaloneBannerUrl;

    /// <summary>
    /// Gets or sets whether to enable auto-blocking of scripts.
    /// </summary>
    public bool EnableAutoBlocking { get; set; } = true;

    /// <summary>
    /// Gets or sets whether the loader passes consent on to Microsoft UET Consent Mode.
    /// </summary>
    public bool EnableUetConsentMode { get; set; } = true;

    /// <summary>
    /// Gets or sets whether to enable the privacy trigger.
    /// </summary>
    public bool EnablePrivacyTrigger { get; set; } = true;

    /// <summary>
    /// Gets or sets whether to respect GPC signals.
    /// </summary>
    public bool RespectGpcSignal { get; set; } = true;

    /// <summary>
    /// Gets or sets the default language.
    /// </summary>
    public string DefaultLanguage { get; set; } = "en";
}

/// <summary>
/// Interface for GetCookie API client.
/// </summary>
public interface IGetCookieClient
{
    /// <summary>
    /// Gets the widget configuration from the API.
    /// </summary>
    Task<WidgetConfiguration?> GetWidgetConfigurationAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the cookie declaration from the API.
    /// </summary>
    Task<CookieDeclaration?> GetCookieDeclarationAsync(string? language = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Logs a consent submission to the API.
    /// </summary>
    Task<ConsentResponse> LogConsentAsync(ConsentSubmission submission, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the Paid Mode status, appearance, and cookie declaration inventory for the configured domain.
    /// </summary>
    Task<PluginDomainStatus?> GetPluginStatusAsync(string? language = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs 1-Click "Match My Site's Design" for the configured domain (Paid Mode).
    /// </summary>
    Task<PluginMatchStyleResult> MatchSiteStyleAsync(
        string? siteUrl = null,
        bool apply = true,
        string paletteSource = "page",
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates the live cookie banner appearance for the configured domain (Paid Mode).
    /// </summary>
    Task<PluginAppearanceUpdateResult> UpdateAppearanceAsync(
        PluginAppearanceUpdate request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates the dynamic cookie declaration layout and per-cookie visibility (Paid Mode),
    /// invalidating the local declaration cache on success.
    /// </summary>
    Task<PluginDeclarationSettingsResult> UpdateDeclarationSettingsAsync(
        PluginDeclarationSettingsUpdate request,
        string? language = null,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Interface for GetCookie widget service.
/// </summary>
public interface IGetCookieService
{
    /// <summary>
    /// Gets an empty string: the loader is printed by <see cref="GetHeadScriptAsync"/>.
    /// </summary>
    [Obsolete("The loader is printed by _GetCookieHead in <head>. This returns an empty string.")]
    Task<string> GetWidgetScriptAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the synchronous loader script, to print first in the head section.
    /// </summary>
    Task<string> GetHeadScriptAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Interface for cookie declaration service.
/// </summary>
public interface ICookieDeclarationService
{
    /// <summary>
    /// Gets the cookie declaration data.
    /// </summary>
    Task<CookieDeclaration?> GetDeclarationAsync(string? language = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Renders the cookie declaration as HTML.
    /// </summary>
    Task<string> RenderDeclarationHtmlAsync(string? language = null, CancellationToken cancellationToken = default);
}

/// <summary>
/// Interface for consent service.
/// </summary>
public interface IConsentService
{
    /// <summary>
    /// Logs a consent submission.
    /// </summary>
    Task<ConsentResponse> LogConsentAsync(ConsentSubmission submission, CancellationToken cancellationToken = default);

    /// <summary>
    /// Detects GPC signal from HTTP context.
    /// </summary>
    bool DetectGpcSignal(HttpContext context);
}

/// <summary>
/// Widget configuration from the API.
/// </summary>
public sealed record WidgetConfiguration
{
    public string DomainId { get; init; } = string.Empty;
    public string Position { get; init; } = "bottom-left";
    public string Theme { get; init; } = "light";
    public string PrimaryColor { get; init; } = "#1976d2";
    public string AccentColor { get; init; } = "#42a5f5";
    public string BannerTitle { get; init; } = "Cookie Consent";
    public string BannerDescription { get; init; } = "";
    public bool ShowRejectButton { get; init; } = true;
    public bool PrivacyTriggerEnabled { get; init; } = true;
    public bool GpcEnabled { get; init; } = true;
    public int Version { get; init; } = 1;
}

/// <summary>
/// Cookie declaration data.
/// </summary>
public sealed record CookieDeclaration
{
    public string DomainId { get; init; } = string.Empty;
    public string Domain { get; init; } = string.Empty;
    public DateTime? LastScanDate { get; init; }
    public int TotalCookies { get; init; }
    public List<CookieCategory> Categories { get; init; } = new();

    /// <summary>Set instead of <see cref="Categories"/> when the domain does not group by category.</summary>
    public List<CookieInfo> Cookies { get; init; } = new();
}

/// <summary>
/// Cookie category in a declaration.
/// </summary>
public sealed record CookieCategory
{
    public string Id { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public List<CookieInfo> Cookies { get; init; } = new();
}

/// <summary>
/// Cookie information.
/// </summary>
public sealed record CookieInfo
{
    public string Name { get; init; } = string.Empty;
    public string Domain { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public int? ExpiryDays { get; init; }
    public bool IsHttpOnly { get; init; }
    public bool IsSecure { get; init; }
}

/// <summary>
/// Consent submission for logging.
/// </summary>
public sealed record ConsentSubmission
{
    public string VisitorIpHash { get; init; } = string.Empty;
    public Dictionary<string, bool> ConsentChoices { get; init; } = new();
    public string? UserAgent { get; init; }
    public bool GpcDetected { get; init; }
}

/// <summary>
/// Response from consent logging.
/// </summary>
public sealed record ConsentResponse
{
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;
    public Guid? LogId { get; init; }
}

/// <summary>
/// Paid Mode status, appearance, and cookie declaration state returned by
/// <c>GET /api/v1/plugin/domains/{domainId}/status</c>.
/// </summary>
public sealed record PluginDomainStatus
{
    [JsonPropertyName("domain_id")]
    public string DomainId { get; init; } = string.Empty;

    [JsonPropertyName("domain")]
    public string Domain { get; init; } = string.Empty;

    [JsonPropertyName("authenticated")]
    public bool Authenticated { get; init; }

    [JsonPropertyName("paid_mode")]
    public bool PaidMode { get; init; }

    [JsonPropertyName("plan_tier")]
    public string PlanTier { get; init; } = "free";

    [JsonPropertyName("features")]
    public PluginFeatures Features { get; init; } = new();

    [JsonPropertyName("appearance")]
    public PluginAppearance Appearance { get; init; } = new();

    [JsonPropertyName("valid_positions")]
    public List<string> ValidPositions { get; init; } = new();

    [JsonPropertyName("declaration_summary")]
    public PluginDeclarationSummary DeclarationSummary { get; init; } = new();

    [JsonPropertyName("declaration")]
    public PluginDeclarationDetails? Declaration { get; init; }

    [JsonPropertyName("urls")]
    public PluginUrls Urls { get; init; } = new();
}

public sealed record PluginFeatures
{
    [JsonPropertyName("cookie_declaration")]
    public bool CookieDeclaration { get; init; }

    [JsonPropertyName("cookie_visibility")]
    public bool CookieVisibility { get; init; }

    [JsonPropertyName("style_matcher")]
    public bool StyleMatcher { get; init; }

    [JsonPropertyName("custom_appearance")]
    public bool CustomAppearance { get; init; }

    [JsonPropertyName("remove_branding")]
    public bool RemoveBranding { get; init; }
}

public sealed record PluginAppearance
{
    [JsonPropertyName("theme")]
    public string Theme { get; init; } = "light";

    [JsonPropertyName("layout")]
    public string Layout { get; init; } = "box";

    [JsonPropertyName("position")]
    public string Position { get; init; } = "bottom-left";

    [JsonPropertyName("primary_color")]
    public string PrimaryColor { get; init; } = "#1976d2";

    [JsonPropertyName("accent_color")]
    public string AccentColor { get; init; } = "#1565c0";

    [JsonPropertyName("background_color")]
    public string BackgroundColor { get; init; } = "#ffffff";

    [JsonPropertyName("text_color")]
    public string TextColor { get; init; } = "#111827";

    [JsonPropertyName("button_color")]
    public string ButtonColor { get; init; } = "#1976d2";

    [JsonPropertyName("button_text_color")]
    public string ButtonTextColor { get; init; } = "#ffffff";

    [JsonPropertyName("reject_button_color")]
    public string? RejectButtonColor { get; init; }

    [JsonPropertyName("reject_button_text_color")]
    public string? RejectButtonTextColor { get; init; }

    [JsonPropertyName("border_radius")]
    public int BorderRadius { get; init; } = 8;

    [JsonPropertyName("font_family")]
    public string FontFamily { get; init; } = "system-ui, -apple-system, sans-serif";

    [JsonPropertyName("logo_url")]
    public string? LogoUrl { get; init; }
}

public sealed record PluginAppearanceUpdate
{
    [JsonPropertyName("theme")]
    public string? Theme { get; init; }

    [JsonPropertyName("layout")]
    public string? Layout { get; init; }

    [JsonPropertyName("position")]
    public string? Position { get; init; }

    [JsonPropertyName("primary_color")]
    public string? PrimaryColor { get; init; }

    [JsonPropertyName("accent_color")]
    public string? AccentColor { get; init; }

    [JsonPropertyName("background_color")]
    public string? BackgroundColor { get; init; }

    [JsonPropertyName("text_color")]
    public string? TextColor { get; init; }

    [JsonPropertyName("button_color")]
    public string? ButtonColor { get; init; }

    [JsonPropertyName("button_text_color")]
    public string? ButtonTextColor { get; init; }

    [JsonPropertyName("border_radius")]
    public int? BorderRadius { get; init; }

    [JsonPropertyName("font_family")]
    public string? FontFamily { get; init; }
}

public sealed record PluginDeclarationSummary
{
    [JsonPropertyName("enabled")]
    public bool Enabled { get; init; }

    [JsonPropertyName("layout")]
    public string Layout { get; init; } = "accordion";

    [JsonPropertyName("columns")]
    public List<string> Columns { get; init; } = new();

    [JsonPropertyName("show_last_scan_date")]
    public bool ShowLastScanDate { get; init; } = true;

    [JsonPropertyName("total_detected_cookies")]
    public int TotalDetectedCookies { get; init; }

    [JsonPropertyName("visible_cookies_count")]
    public int VisibleCookiesCount { get; init; }

    [JsonPropertyName("hidden_cookies_count")]
    public int HiddenCookiesCount { get; init; }

    [JsonPropertyName("last_scan_at")]
    public string? LastScanAt { get; init; }
}

public sealed record PluginDeclarationDetails
{
    [JsonPropertyName("enabled")]
    public bool Enabled { get; init; }

    [JsonPropertyName("layout")]
    public string Layout { get; init; } = "accordion";

    [JsonPropertyName("columns")]
    public List<string> Columns { get; init; } = new();

    [JsonPropertyName("hidden_cookies")]
    public List<string> HiddenCookies { get; init; } = new();

    [JsonPropertyName("show_last_scan_date")]
    public bool ShowLastScanDate { get; init; } = true;

    [JsonPropertyName("custom_intro")]
    public string? CustomIntro { get; init; }

    [JsonPropertyName("total_detected_cookies")]
    public int TotalDetectedCookies { get; init; }

    [JsonPropertyName("visible_cookies_count")]
    public int VisibleCookiesCount { get; init; }

    [JsonPropertyName("hidden_cookies_count")]
    public int HiddenCookiesCount { get; init; }

    [JsonPropertyName("cookies")]
    public List<PluginDetectedCookie> Cookies { get; init; } = new();
}

public sealed record PluginDetectedCookie
{
    [JsonPropertyName("id")]
    public string? Id { get; init; }

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    [JsonPropertyName("domain")]
    public string? Domain { get; init; }

    [JsonPropertyName("provider")]
    public string? Provider { get; init; }

    [JsonPropertyName("category")]
    public string? Category { get; init; }

    [JsonPropertyName("category_label")]
    public string? CategoryLabel { get; init; }

    [JsonPropertyName("duration")]
    public string? Duration { get; init; }

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("source")]
    public string Source { get; init; } = "scan";

    [JsonPropertyName("visibility_key")]
    public string VisibilityKey { get; init; } = string.Empty;

    [JsonPropertyName("visible")]
    public bool Visible { get; init; } = true;
}

public sealed record PluginUrls
{
    [JsonPropertyName("upgrade")]
    public string Upgrade { get; init; } = string.Empty;

    [JsonPropertyName("dashboard")]
    public string Dashboard { get; init; } = string.Empty;

    [JsonPropertyName("widget_editor")]
    public string WidgetEditor { get; init; } = string.Empty;

    [JsonPropertyName("declaration_editor")]
    public string DeclarationEditor { get; init; } = string.Empty;

    [JsonPropertyName("connect")]
    public string Connect { get; init; } = string.Empty;

    [JsonPropertyName("public_declaration_api")]
    public string PublicDeclarationApi { get; init; } = string.Empty;

    [JsonPropertyName("declaration_embed_js")]
    public string DeclarationEmbedJs { get; init; } = string.Empty;
}

public sealed record PluginMatchStyleResult
{
    public bool Success { get; init; }
    public int StatusCode { get; init; }
    public string? Error { get; init; }

    [JsonPropertyName("applied")]
    public bool Applied { get; init; }

    [JsonPropertyName("analyzed_url")]
    public string? AnalyzedUrl { get; init; }

    [JsonPropertyName("palette_source")]
    public string PaletteSource { get; init; } = "page";

    [JsonPropertyName("appearance")]
    public PluginAppearance? Appearance { get; init; }
}

public sealed record PluginAppearanceUpdateResult
{
    public bool Success { get; init; }
    public int StatusCode { get; init; }
    public string? Error { get; init; }

    [JsonPropertyName("updated")]
    public bool Updated { get; init; }

    [JsonPropertyName("appearance")]
    public PluginAppearance? Appearance { get; init; }

    [JsonPropertyName("widget_editor_url")]
    public string? WidgetEditorUrl { get; init; }
}

public sealed record PluginDeclarationSettingsUpdate
{
    [JsonPropertyName("enabled")]
    public bool Enabled { get; init; } = true;

    [JsonPropertyName("layout")]
    public string? Layout { get; init; }

    [JsonPropertyName("columns")]
    public List<string>? Columns { get; init; }

    [JsonPropertyName("hidden_cookies")]
    public List<string>? HiddenCookies { get; init; }

    [JsonPropertyName("show_last_scan_date")]
    public bool? ShowLastScanDate { get; init; }

    [JsonPropertyName("custom_intro")]
    public string? CustomIntro { get; init; }
}

public sealed record PluginDeclarationSettingsResult
{
    public bool Success { get; init; }
    public int StatusCode { get; init; }
    public string? Error { get; init; }

    [JsonPropertyName("updated")]
    public bool Updated { get; init; }

    [JsonPropertyName("total_detected_cookies")]
    public int TotalDetectedCookies { get; init; }

    [JsonPropertyName("visible_cookies_count")]
    public int VisibleCookiesCount { get; init; }

    [JsonPropertyName("hidden_cookies_count")]
    public int HiddenCookiesCount { get; init; }

    [JsonPropertyName("cookies")]
    public List<PluginDetectedCookie> Cookies { get; init; } = new();
}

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

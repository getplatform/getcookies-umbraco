using GetCookie.Umbraco.Settings;
using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Notifications;

namespace GetCookie.Umbraco.Composing;

/// <summary>
/// Registers GetCookies on every Umbraco site that references the package, so no
/// Program.cs change is needed. Uses only APIs that Umbraco 10 to 16 all have.
/// </summary>
public sealed class GetCookieComposer : IComposer
{
    /// <inheritdoc />
    public void Compose(IUmbracoBuilder builder) => builder.AddGetCookieIntegration();
}

/// <summary>
/// Logs once at startup which mode the site runs in.
/// </summary>
public sealed class GetCookieStartupLogger : INotificationHandler<UmbracoApplicationStartedNotification>
{
    private readonly IGetCookieSettingsStore _settings;
    private readonly ILogger<GetCookieStartupLogger> _logger;

    public GetCookieStartupLogger(IGetCookieSettingsStore settings, ILogger<GetCookieStartupLogger> logger)
    {
        _settings = settings;
        _logger = logger;
    }

    /// <inheritdoc />
    public void Handle(UmbracoApplicationStartedNotification notification)
    {
        var options = _settings.GetEffectiveOptions();
        if (string.IsNullOrEmpty(options.DomainId))
        {
            _logger.LogInformation(
                options.StandaloneFreeMode
                    ? "GetCookie: No domain ID set; the local standalone banner is used. Connect under Settings > GetCookies."
                    : "GetCookie: No domain ID set and StandaloneFreeMode is off; no banner is printed.");
            return;
        }

        _logger.LogInformation("GetCookie: Initialized for domain {DomainId}", Mask(options.DomainId));
    }

    internal static string Mask(string domainId)
        => domainId.Length < 8 ? "****" : $"{domainId[..4]}...{domainId[^4..]}";
}

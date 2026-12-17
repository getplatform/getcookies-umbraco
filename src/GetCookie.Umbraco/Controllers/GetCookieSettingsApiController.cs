using System.Text.Json;
using GetCookie.Umbraco.Services;
using GetCookie.Umbraco.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Web.Common.Authorization;

namespace GetCookie.Umbraco.Controllers;

/// <summary>
/// Backoffice API for the GetCookies dashboard, for users with access to the Settings section.
/// </summary>
/// <remarks>
/// A plain ASP.NET Core controller on purpose: Umbraco 13 and 14 both run the net8.0 build,
/// and the backoffice base controllers of one do not exist in the other. Umbraco's own
/// <c>SectionAccessSettings</c> policy picks the right authentication for each version:
/// the backoffice cookie in 10-13 and the Management API bearer token in 14-16.
/// The 10-13 dashboard calls the first route (a path the backoffice cookie is read for);
/// the 14-16 dashboard calls the second (the Management API path).
/// No [ApiController]: with it, Asp.Versioning (loaded by Umbraco 13 and later) treats the
/// controller as a versioned API and drops its unversioned routes. Unauthenticated calls
/// still get 401, because the policy's schemes (cookie or bearer token) answer the challenge.
/// </remarks>
[Route(LegacyRoute)]
[Route(ManagementRoute)]
[Authorize(Policy = AuthorizationPolicies.SectionAccessSettings)]
public sealed class GetCookieSettingsApiController : ControllerBase
{
    /// <summary>Route used by the AngularJS dashboard (Umbraco 10-13).</summary>
    public const string LegacyRoute = "umbraco/backoffice/getcookies/api/v1";

    /// <summary>Route used by the web component dashboard (Umbraco 14-16).</summary>
    public const string ManagementRoute = "umbraco/management/api/v1/getcookies";

    private const string JsonContentType = "application/json";

    private readonly IGetCookieSettingsStore _settings;
    private readonly IGetCookieClient _client;
    private readonly IBackOfficeSecurityAccessor _backOfficeSecurityAccessor;

    public GetCookieSettingsApiController(
        IGetCookieSettingsStore settings,
        IGetCookieClient client,
        IBackOfficeSecurityAccessor backOfficeSecurityAccessor)
    {
        _settings = settings;
        _client = client;
        _backOfficeSecurityAccessor = backOfficeSecurityAccessor;
    }

    /// <summary>Gets the settings in effect, where each comes from, and the tag printed in head.</summary>
    [HttpGet("settings")]
    public IActionResult GetSettings() => JsonResponse(StatusCodes.Status200OK, BuildSettingsResponse());

    /// <summary>Saves settings; they apply to the next front-end request.</summary>
    [HttpPut("settings")]
    [Consumes(JsonContentType)]
    public async Task<IActionResult> SaveSettings(CancellationToken cancellationToken)
    {
        GetCookieSettingsUpdate? update;
        try
        {
            update = await JsonSerializer.DeserializeAsync<GetCookieSettingsUpdate>(
                Request.Body, GetCookieSettingsRules.JsonOptions, cancellationToken);
        }
        catch (JsonException)
        {
            return InvalidSettings("body", "The request body is not valid JSON.");
        }

        var validation = GetCookieSettingsRules.Validate(
            update,
            _settings.GetEffectiveOptions(),
            DateTimeOffset.UtcNow,
            CurrentUserName());

        if (!validation.IsValid)
        {
            return InvalidSettings(validation.Field!, validation.Error!);
        }

        _settings.Save(validation.Settings!);
        return JsonResponse(StatusCodes.Status200OK, BuildSettingsResponse());
    }

    /// <summary>Removes the saved settings so appsettings.json applies again.</summary>
    [HttpDelete("settings")]
    public IActionResult ResetSettings()
    {
        _settings.Reset();
        return JsonResponse(StatusCodes.Status200OK, BuildSettingsResponse());
    }

    /// <summary>Gets the scan figures for the connected domain from the GetCookies API.</summary>
    [HttpGet("status")]
    public async Task<IActionResult> GetStatus(CancellationToken cancellationToken)
    {
        var options = _settings.GetEffectiveOptions();
        if (string.IsNullOrEmpty(options.DomainId))
        {
            return JsonResponse(StatusCodes.Status200OK, new { configured = false });
        }

        var declaration = await _client.GetCookieDeclarationAsync(cancellationToken: cancellationToken);
        return JsonResponse(StatusCodes.Status200OK, new
        {
            configured = true,
            domainId = options.DomainId,
            reachable = declaration is not null,
            cookiesDetected = declaration?.TotalCookies,
            lastScan = declaration?.LastScanDate,
        });
    }

    private object BuildSettingsResponse()
    {
        var stored = _settings.GetStored();
        var configured = _settings.GetConfiguredOptions();
        var effective = GetCookieSettingsRules.Merge(configured, stored);
        var mode = !string.IsNullOrEmpty(effective.DomainId)
            ? "cloud"
            : effective.StandaloneFreeMode ? "standalone" : "off";

        return new
        {
            domainId = effective.DomainId,
            enableAutoBlocking = effective.EnableAutoBlocking,
            enableUetConsentMode = effective.EnableUetConsentMode,
            mode,
            source = stored is null ? "appsettings" : "backoffice",
            updatedAt = stored?.UpdatedAt,
            updatedBy = stored?.UpdatedBy,
            appsettings = new
            {
                domainId = configured.DomainId,
                enableAutoBlocking = configured.EnableAutoBlocking,
                enableUetConsentMode = configured.EnableUetConsentMode,
            },
            headScript = HeadScriptBuilder.Build(effective, preview: false).Trim(),
        };
    }

    private string? CurrentUserName()
        => _backOfficeSecurityAccessor.BackOfficeSecurity?.CurrentUser?.Name
           ?? User.Identity?.Name;

    // Serialised here rather than by MVC: Umbraco 10-13 and 14-16 configure MVC's JSON
    // output differently, and the dashboards rely on one exact shape.
    private static ContentResult JsonResponse(int statusCode, object value) => new()
    {
        StatusCode = statusCode,
        ContentType = JsonContentType,
        Content = JsonSerializer.Serialize(value, GetCookieSettingsRules.JsonOptions),
    };

    private static ContentResult InvalidSettings(string field, string error) => new()
    {
        StatusCode = StatusCodes.Status400BadRequest,
        ContentType = "application/problem+json",
        Content = JsonSerializer.Serialize(
            new
            {
                type = "https://getcookies.co/help/umbraco-setup",
                title = "Invalid GetCookies settings",
                status = StatusCodes.Status400BadRequest,
                errors = new Dictionary<string, string[]> { [field] = new[] { error } },
            },
            GetCookieSettingsRules.JsonOptions),
    };
}

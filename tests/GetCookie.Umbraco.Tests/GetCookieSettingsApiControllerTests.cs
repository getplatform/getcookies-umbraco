using System.Reflection;
using System.Text;
using System.Text.Json;
using GetCookie.Umbraco.Controllers;
using GetCookie.Umbraco.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.Security;
using Xunit;

namespace GetCookie.Umbraco.Tests;

public class GetCookieSettingsApiControllerTests
{
    private const string DomainId = "1b4e28ba-2fa1-11d2-883f-0016d3cca427";

    private readonly IGetCookieSettingsStore _store = Substitute.For<IGetCookieSettingsStore>();
    private readonly IGetCookieClient _client = Substitute.For<IGetCookieClient>();
    private readonly IBackOfficeSecurityAccessor _security = Substitute.For<IBackOfficeSecurityAccessor>();
    private GetCookieStoredSettings? _stored;

    public GetCookieSettingsApiControllerTests()
    {
        _store.GetConfiguredOptions().Returns(_ => new GetCookieOptions());
        _store.GetStored().Returns(_ => _stored);
        _store.GetEffectiveOptions().Returns(_ => GetCookieSettingsRules.Merge(new GetCookieOptions(), _stored));
        _store.When(s => s.Save(Arg.Any<GetCookieStoredSettings>())).Do(call => _stored = call.Arg<GetCookieStoredSettings>());

        var user = Substitute.For<IUser>();
        user.Name.Returns("Jane Admin");
        var backOfficeSecurity = Substitute.For<IBackOfficeSecurity>();
        backOfficeSecurity.CurrentUser.Returns(user);
        _security.BackOfficeSecurity.Returns(backOfficeSecurity);
    }

    private GetCookieSettingsApiController CreateController(string? body = null)
    {
        var httpContext = new DefaultHttpContext();
        if (body is not null)
        {
            httpContext.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
            httpContext.Request.ContentType = "application/json";
        }

        return new GetCookieSettingsApiController(_store, _client, _security)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
        };
    }

    private static JsonElement Body(IActionResult result, int expectedStatus)
    {
        var content = Assert.IsType<ContentResult>(result);
        Assert.Equal(expectedStatus, content.StatusCode);
        return JsonDocument.Parse(content.Content!).RootElement;
    }

    [Fact]
    public void GetSettings_reports_standalone_mode_from_appsettings()
    {
        var body = Body(CreateController().GetSettings(), 200);

        Assert.Equal("standalone", body.GetProperty("mode").GetString());
        Assert.Equal("appsettings", body.GetProperty("source").GetString());
        Assert.Contains("/App_Plugins/GetCookie/standalone-banner.min.js", body.GetProperty("headScript").GetString());
    }

    [Fact]
    public async Task SaveSettings_stores_the_domain_and_returns_the_new_loader()
    {
        var result = await CreateController($"{{\"domainId\":\"{DomainId.ToUpperInvariant()}\",\"enableUetConsentMode\":false}}")
            .SaveSettings(CancellationToken.None);

        var body = Body(result, 200);
        Assert.Equal(DomainId, body.GetProperty("domainId").GetString());
        Assert.Equal("cloud", body.GetProperty("mode").GetString());
        Assert.Equal("backoffice", body.GetProperty("source").GetString());
        Assert.Equal("Jane Admin", body.GetProperty("updatedBy").GetString());
        Assert.False(body.GetProperty("enableUetConsentMode").GetBoolean());
        Assert.Contains($"loader.js?id={DomainId}", body.GetProperty("headScript").GetString());
        Assert.Contains("data-uet=\"off\"", body.GetProperty("headScript").GetString());
    }

    [Fact]
    public async Task SaveSettings_rejects_an_invalid_domain_id_without_saving()
    {
        var result = await CreateController("{\"domainId\":\"your-domain-id\"}").SaveSettings(CancellationToken.None);

        var body = Body(result, 400);
        Assert.True(body.GetProperty("errors").TryGetProperty("domainId", out _));
        _store.DidNotReceive().Save(Arg.Any<GetCookieStoredSettings>());
    }

    [Fact]
    public async Task SaveSettings_rejects_malformed_json()
    {
        var result = await CreateController("{\"domainId\":").SaveSettings(CancellationToken.None);

        Assert.True(Body(result, 400).GetProperty("errors").TryGetProperty("body", out _));
    }

    [Fact]
    public void ResetSettings_returns_appsettings_values()
    {
        _stored = new GetCookieStoredSettings { DomainId = DomainId };
        _store.When(s => s.Reset()).Do(_ => _stored = null);

        var body = Body(CreateController().ResetSettings(), 200);

        Assert.Equal("appsettings", body.GetProperty("source").GetString());
        Assert.Equal("", body.GetProperty("domainId").GetString());
    }

    [Fact]
    public async Task GetStatus_reports_scan_figures_for_a_connected_domain()
    {
        _stored = new GetCookieStoredSettings { DomainId = DomainId };
        _client.GetCookieDeclarationAsync(null, Arg.Any<CancellationToken>())
            .Returns(new CookieDeclaration { TotalCookies = 12, LastScanDate = new DateTime(2026, 12, 1) });

        var body = Body(await CreateController().GetStatus(CancellationToken.None), 200);

        Assert.True(body.GetProperty("reachable").GetBoolean());
        Assert.Equal(12, body.GetProperty("cookiesDetected").GetInt32());
    }

    [Fact]
    public async Task SaveSettings_stores_and_masks_plugin_token()
    {
        var result = await CreateController($"{{\"domainId\":\"{DomainId}\",\"pluginToken\":\"gcpat_secret_token_9876\"}}")
            .SaveSettings(CancellationToken.None);

        var body = Body(result, 200);
        Assert.True(body.GetProperty("hasPluginToken").GetBoolean());
        Assert.Equal("backoffice", body.GetProperty("pluginTokenSource").GetString());
        Assert.Equal("gcpat_...9876", body.GetProperty("pluginTokenPreview").GetString());
        Assert.Equal("gcpat_secret_token_9876", _stored!.PluginToken);
    }

    [Fact]
    public async Task MatchStyle_UpdateAppearance_And_UpdateDeclaration_proxy_to_client()
    {
        _stored = new GetCookieStoredSettings { DomainId = DomainId, PluginToken = "gcpat_secret_token_9876" };
        _client.MatchSiteStyleAsync("https://example.com/", true, "page", Arg.Any<CancellationToken>())
            .Returns(new PluginMatchStyleResult { Success = true, StatusCode = 200, Applied = true, PaletteSource = "page" });
        _client.UpdateAppearanceAsync(Arg.Any<PluginAppearanceUpdate>(), Arg.Any<CancellationToken>())
            .Returns(new PluginAppearanceUpdateResult { Success = true, StatusCode = 200, Updated = true });
        _client.UpdateDeclarationSettingsAsync(Arg.Any<PluginDeclarationSettingsUpdate>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(new PluginDeclarationSettingsResult { Success = true, StatusCode = 200, Updated = true, VisibleCookiesCount = 3 });

        var matchBody = Body(await CreateController("{\"url\":\"https://example.com/\",\"paletteSource\":\"page\",\"apply\":true}").MatchStyle(CancellationToken.None), 200);
        Assert.True(matchBody.GetProperty("applied").GetBoolean());

        var appBody = Body(await CreateController("{\"layout\":\"banner\",\"primary_color\":\"#2563eb\",\"border_radius\":12}").UpdateAppearance(CancellationToken.None), 200);
        Assert.True(appBody.GetProperty("updated").GetBoolean());

        var declBody = Body(await CreateController("{\"enabled\":true,\"layout\":\"table\",\"hidden_cookies\":[\"_fbp|.example.com\"]}").UpdateDeclaration(CancellationToken.None), 200);
        Assert.Equal(3, declBody.GetProperty("visible_cookies_count").GetInt32());
    }

    [Fact]
    public void Is_protected_by_the_settings_section_policy_on_both_routes()
    {
        var type = typeof(GetCookieSettingsApiController);

        Assert.Equal("SectionAccessSettings", type.GetCustomAttribute<AuthorizeAttribute>()!.Policy);
        Assert.Equal(
            new[] { "umbraco/backoffice/getcookies/api/v1", "umbraco/management/api/v1/getcookies" },
            type.GetCustomAttributes<RouteAttribute>().Select(r => r.Template).OrderBy(t => t));
        Assert.Contains("application/json", type.GetMethod(nameof(GetCookieSettingsApiController.SaveSettings))!
            .GetCustomAttribute<ConsumesAttribute>()!.ContentTypes);
    }
}

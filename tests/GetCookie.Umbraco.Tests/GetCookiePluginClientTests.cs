using System.Net;
using System.Text;
using GetCookie.Umbraco.Services;
using GetCookie.Umbraco.Settings;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace GetCookie.Umbraco.Tests;

public class GetCookiePluginClientTests
{
    private const string DomainId = "1b4e28ba-2fa1-11d2-883f-0016d3cca427";
    private const string Token = "gcpat_test_secret_token_1234";

    private static IGetCookieSettingsStore CreateStore(string? domainId = DomainId, string? token = Token)
    {
        var store = Substitute.For<IGetCookieSettingsStore>();
        store.GetEffectiveOptions().Returns(new GetCookieOptions
        {
            DomainId = domainId ?? string.Empty,
            PluginToken = token ?? string.Empty,
            ApiUrl = "https://api.getcookies.co",
            DefaultLanguage = "en"
        });
        return store;
    }

    [Fact]
    public async Task GetPluginStatusAsync_SendsAuthHeaders_AndDeserializesPaidStatus()
    {
        const string json = @"{
          ""domain_id"": ""1b4e28ba-2fa1-11d2-883f-0016d3cca427"",
          ""domain"": ""example.com"",
          ""authenticated"": true,
          ""paid_mode"": true,
          ""plan_tier"": ""starter"",
          ""appearance"": {
            ""theme"": ""custom"",
            ""layout"": ""banner"",
            ""position"": ""bottom-right"",
            ""primary_color"": ""#2563eb"",
            ""background_color"": ""#ffffff"",
            ""text_color"": ""#111827"",
            ""button_color"": ""#2563eb"",
            ""button_text_color"": ""#ffffff"",
            ""border_radius"": 12
          },
          ""declaration_summary"": {
            ""enabled"": true,
            ""layout"": ""table"",
            ""total_detected_cookies"": 5,
            ""visible_cookies_count"": 4,
            ""hidden_cookies_count"": 1
          },
          ""declaration"": {
            ""enabled"": true,
            ""layout"": ""table"",
            ""hidden_cookies"": [""_fbp|.example.com""],
            ""total_detected_cookies"": 5,
            ""visible_cookies_count"": 4,
            ""hidden_cookies_count"": 1,
            ""cookies"": [
              {
                ""name"": ""_ga"",
                ""domain"": "".example.com"",
                ""category"": ""analytics"",
                ""category_label"": ""Analytics"",
                ""visibility_key"": ""_ga|.example.com"",
                ""visible"": true
              }
            ]
          },
          ""urls"": {
            ""upgrade"": ""https://getcookies.co/billing?domain=1b4e28ba-2fa1-11d2-883f-0016d3cca427""
          }
        }";

        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });

        using var http = new HttpClient(handler);
        var client = new GetCookieClient(
            http,
            Options.Create(new GetCookieOptions { DomainId = DomainId, ApiUrl = "https://api.getcookies.co" }),
            CreateStore(),
            NullLogger<GetCookieClient>.Instance);

        var status = await client.GetPluginStatusAsync("no");

        Assert.NotNull(status);
        Assert.True(status!.PaidMode);
        Assert.True(status.Authenticated);
        Assert.Equal("starter", status.PlanTier);
        Assert.Equal("#2563eb", status.Appearance.PrimaryColor);
        Assert.Equal(12, status.Appearance.BorderRadius);
        Assert.Equal(5, status.DeclarationSummary.TotalDetectedCookies);
        Assert.Single(status.Declaration!.Cookies);
        Assert.Equal("_ga|.example.com", status.Declaration.Cookies[0].VisibilityKey);

        Assert.Equal(HttpMethod.Get, handler.LastMethod);
        Assert.Equal($"https://api.getcookies.co/api/v1/plugin/domains/{DomainId}/status?language=no", handler.LastUri?.ToString());
        Assert.Equal($"Bearer {Token}", handler.LastAuthorization);
        Assert.Equal(Token, handler.LastApiKey);
    }

    [Fact]
    public async Task MatchSiteStyleAsync_PostsJsonAndReturnsMatchedAppearance()
    {
        const string json = @"{
          ""applied"": true,
          ""analyzed_url"": ""https://example.com/"",
          ""palette_source"": ""logo"",
          ""appearance"": {
            ""theme"": ""custom"",
            ""layout"": ""bar"",
            ""position"": ""bottom-center"",
            ""primary_color"": ""#0f766e"",
            ""border_radius"": 10
          }
        }";

        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });

        using var http = new HttpClient(handler);
        var client = new GetCookieClient(
            http,
            Options.Create(new GetCookieOptions { ApiUrl = "https://api.getcookies.co" }),
            CreateStore(),
            NullLogger<GetCookieClient>.Instance);

        var result = await client.MatchSiteStyleAsync("https://example.com/", apply: true, paletteSource: "logo");

        Assert.True(result.Success);
        Assert.Equal(200, result.StatusCode);
        Assert.True(result.Applied);
        Assert.Equal("logo", result.PaletteSource);
        Assert.Equal("#0f766e", result.Appearance?.PrimaryColor);
        Assert.Equal(HttpMethod.Post, handler.LastMethod);
        Assert.Contains("/match-style", handler.LastUri?.ToString());
        Assert.Contains("\"palette_source\":\"logo\"", handler.LastBody);
        Assert.Contains("\"apply\":true", handler.LastBody);
    }

    [Fact]
    public async Task UpdateAppearanceAsync_PatchesAppearance_AndSurfaces403Errors()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden)
        {
            Content = new StringContent("{\"detail\":\"Custom Banner Appearance requires Paid Mode.\"}", Encoding.UTF8, "application/json")
        });

        using var http = new HttpClient(handler);
        var client = new GetCookieClient(
            http,
            Options.Create(new GetCookieOptions { ApiUrl = "https://api.getcookies.co" }),
            CreateStore(),
            NullLogger<GetCookieClient>.Instance);

        var result = await client.UpdateAppearanceAsync(new PluginAppearanceUpdate
        {
            Layout = "banner",
            PrimaryColor = "#111827",
            BorderRadius = 14
        });

        Assert.False(result.Success);
        Assert.Equal(403, result.StatusCode);
        Assert.Contains("Paid Mode", result.Error);
        Assert.Equal(HttpMethod.Patch, handler.LastMethod);
        Assert.Contains("\"primary_color\":\"#111827\"", handler.LastBody);
        Assert.Contains("\"border_radius\":14", handler.LastBody);
    }

    [Fact]
    public async Task UpdateDeclarationSettingsAsync_PutsSettings_AndInvalidatesDeclarationCache()
    {
        var declarationCalls = 0;
        var handler = new StubHandler(req =>
        {
            if (req.Method == HttpMethod.Get && req.RequestUri!.AbsolutePath.Contains("/public/cookie-declaration/"))
            {
                declarationCalls++;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        $"{{\"domain_id\":\"{DomainId}\",\"total_cookies\":{declarationCalls},\"cookies\":[]}}",
                        Encoding.UTF8,
                        "application/json")
                };
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"updated\":true,\"total_detected_cookies\":2,\"visible_cookies_count\":1,\"hidden_cookies_count\":1,\"cookies\":[]}",
                    Encoding.UTF8,
                    "application/json")
            };
        });

        using var http = new HttpClient(handler);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var invalidator = new GetCookieDeclarationCacheInvalidator();
        var store = CreateStore();
        var client = new GetCookieClient(
            http,
            Options.Create(new GetCookieOptions { DomainId = DomainId, ApiUrl = "https://api.getcookies.co" }),
            store,
            NullLogger<GetCookieClient>.Instance,
            invalidator);
        var declService = new CookieDeclarationService(
            client,
            store,
            cache,
            NullLogger<CookieDeclarationService>.Instance,
            invalidator);

        var first = await declService.GetDeclarationAsync("en");
        var second = await declService.GetDeclarationAsync("en");
        Assert.Equal(1, first!.TotalCookies);
        Assert.Equal(1, second!.TotalCookies);
        Assert.Equal(1, declarationCalls);

        var update = await client.UpdateDeclarationSettingsAsync(new PluginDeclarationSettingsUpdate
        {
            Enabled = true,
            Layout = "table",
            HiddenCookies = new List<string> { "_fbp|.example.com" }
        });

        Assert.True(update.Success);
        Assert.Equal(1, update.VisibleCookiesCount);
        Assert.Contains("\"hidden_cookies\":[\"_fbp|.example.com\"]", handler.LastBody);

        // Cache was invalidated -> next GetDeclarationAsync hits HTTP again
        var afterUpdate = await declService.GetDeclarationAsync("en");
        Assert.Equal(2, afterUpdate!.TotalCookies);
        Assert.Equal(2, declarationCalls);
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

        public HttpMethod? LastMethod { get; private set; }
        public Uri? LastUri { get; private set; }
        public string? LastAuthorization { get; private set; }
        public string? LastApiKey { get; private set; }
        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastMethod = request.Method;
            LastUri = request.RequestUri;
            LastAuthorization = request.Headers.Authorization?.ToString();
            LastApiKey = request.Headers.TryGetValues("X-API-Key", out var values) ? values.FirstOrDefault() : null;
            LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return _responder(request);
        }
    }
}

using System.Text.Json;
using GetCookie.Umbraco.Settings;
using Xunit;

namespace GetCookie.Umbraco.Tests;

public class GetCookieSettingsRulesTests
{
    private const string DomainId = "1b4e28ba-2fa1-11d2-883f-0016d3cca427";
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData(DomainId, DomainId)]
    [InlineData("  1B4E28BA-2FA1-11D2-883F-0016D3CCA427 ", DomainId)]
    public void TryNormalizeDomainId_accepts_empty_and_uuid(string? raw, string expected)
    {
        Assert.True(GetCookieSettingsRules.TryNormalizeDomainId(raw, out var normalized));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData("your-domain-id")]
    [InlineData("1b4e28ba2fa111d2883f0016d3cca427")]
    [InlineData("1b4e28ba-2fa1-11d2-883f-0016d3cca427x")]
    [InlineData("\"><script>alert(1)</script>")]
    public void TryNormalizeDomainId_rejects_anything_else(string raw)
    {
        Assert.False(GetCookieSettingsRules.TryNormalizeDomainId(raw, out var normalized));
        Assert.Equal(string.Empty, normalized);
    }

    [Fact]
    public void Validate_fails_without_body()
    {
        var result = GetCookieSettingsRules.Validate(null, new GetCookieOptions(), Now, "Admin");

        Assert.False(result.IsValid);
        Assert.Equal("body", result.Field);
    }

    [Fact]
    public void Validate_reports_invalid_domain_id_on_the_field()
    {
        var result = GetCookieSettingsRules.Validate(
            new GetCookieSettingsUpdate { DomainId = "not-a-uuid" }, new GetCookieOptions(), Now, "Admin");

        Assert.False(result.IsValid);
        Assert.Equal("domainId", result.Field);
        Assert.Contains("UUID", result.Error);
    }

    [Fact]
    public void Validate_keeps_current_values_the_update_leaves_out()
    {
        var current = new GetCookieOptions { DomainId = DomainId, EnableAutoBlocking = false, EnableUetConsentMode = true };

        var result = GetCookieSettingsRules.Validate(
            new GetCookieSettingsUpdate { EnableUetConsentMode = false }, current, Now, "  Jane Admin ");

        Assert.True(result.IsValid);
        Assert.Equal(
            new GetCookieStoredSettings
            {
                DomainId = DomainId,
                EnableAutoBlocking = false,
                EnableUetConsentMode = false,
                UpdatedAt = Now,
                UpdatedBy = "Jane Admin",
            },
            result.Settings);
    }

    [Fact]
    public void Validate_allows_clearing_the_domain_id_for_standalone_mode()
    {
        var result = GetCookieSettingsRules.Validate(
            new GetCookieSettingsUpdate { DomainId = "" }, new GetCookieOptions { DomainId = DomainId }, Now, null);

        Assert.True(result.IsValid);
        Assert.Equal(string.Empty, result.Settings!.DomainId);
        Assert.Null(result.Settings.UpdatedBy);
    }

    [Fact]
    public void Merge_without_stored_settings_returns_a_copy_of_appsettings()
    {
        var configured = new GetCookieOptions { DomainId = DomainId, ApiKey = "key", DefaultLanguage = "nb" };

        var merged = GetCookieSettingsRules.Merge(configured, null);

        Assert.NotSame(configured, merged);
        Assert.Equal(DomainId, merged.DomainId);
        Assert.Equal("key", merged.ApiKey);
        Assert.Equal("nb", merged.DefaultLanguage);
    }

    [Fact]
    public void Merge_applies_only_the_backoffice_fields()
    {
        var configured = new GetCookieOptions
        {
            DomainId = "",
            LoaderUrl = "https://cdn.example/loader.js",
            EnableAutoBlocking = true,
            EnableUetConsentMode = true,
        };
        var stored = new GetCookieStoredSettings { DomainId = DomainId, EnableAutoBlocking = false, EnableUetConsentMode = false };

        var merged = GetCookieSettingsRules.Merge(configured, stored);

        Assert.Equal(DomainId, merged.DomainId);
        Assert.False(merged.EnableAutoBlocking);
        Assert.False(merged.EnableUetConsentMode);
        Assert.Equal("https://cdn.example/loader.js", merged.LoaderUrl);
        Assert.Equal("", configured.DomainId);
    }

    [Fact]
    public void Serialize_and_Deserialize_round_trip()
    {
        var stored = new GetCookieStoredSettings
        {
            DomainId = DomainId,
            EnableAutoBlocking = false,
            EnableUetConsentMode = true,
            UpdatedAt = Now,
            UpdatedBy = "Admin",
        };

        var json = GetCookieSettingsRules.Serialize(stored);

        Assert.Contains("\"domainId\":\"" + DomainId + "\"", json);
        Assert.Equal(stored, GetCookieSettingsRules.Deserialize(json));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Deserialize_reads_empty_as_nothing_saved(string? json)
        => Assert.Null(GetCookieSettingsRules.Deserialize(json));

    [Theory]
    [InlineData("{not json")]
    [InlineData("null")]
    [InlineData("{\"domainId\":\"evil\\\"><script>\"}")]
    public void Deserialize_throws_for_invalid_values(string json)
        => Assert.ThrowsAny<JsonException>(() => GetCookieSettingsRules.Deserialize(json));

    [Fact]
    public void Validate_and_Merge_handle_plugin_token_safely()
    {
        var configured = new GetCookieOptions { DomainId = DomainId, ApiKey = "olc_fallback" };
        var updated = GetCookieSettingsRules.Validate(
            new GetCookieSettingsUpdate { PluginToken = "  gcpat_abc123  " },
            configured,
            Now,
            "Admin");

        Assert.True(updated.IsValid);
        Assert.Equal("gcpat_abc123", updated.Settings!.PluginToken);

        var merged = GetCookieSettingsRules.Merge(configured, updated.Settings);
        Assert.Equal("gcpat_abc123", merged.ResolveApiToken());

        var bad = GetCookieSettingsRules.Validate(
            new GetCookieSettingsUpdate { PluginToken = "bad token with spaces" },
            configured,
            Now,
            "Admin");
        Assert.False(bad.IsValid);
        Assert.Equal("pluginToken", bad.Field);
    }
}

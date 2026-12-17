using GetCookie.Umbraco.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Umbraco.Cms.Core.Services;
using Xunit;

namespace GetCookie.Umbraco.Tests;

public class GetCookieSettingsStoreTests
{
    private const string DomainId = "1b4e28ba-2fa1-11d2-883f-0016d3cca427";

    private readonly IKeyValueService _keyValue = Substitute.For<IKeyValueService>();
    private readonly IOptionsMonitor<GetCookieOptions> _options = Substitute.For<IOptionsMonitor<GetCookieOptions>>();
    private DateTimeOffset _now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    public GetCookieSettingsStoreTests()
    {
        _options.CurrentValue.Returns(new GetCookieOptions { DomainId = "", EnableAutoBlocking = true });
    }

    private GetCookieSettingsStore CreateStore()
        => new(_keyValue, _options, NullLogger<GetCookieSettingsStore>.Instance, () => _now);

    private static string Json(string domainId, bool blocking = true)
        => GetCookieSettingsRules.Serialize(new GetCookieStoredSettings { DomainId = domainId, EnableAutoBlocking = blocking });

    [Fact]
    public void Without_saved_settings_the_effective_options_are_appsettings()
    {
        _keyValue.GetValue(GetCookieSettingsStore.StorageKey).Returns((string?)null);

        var store = CreateStore();

        Assert.Null(store.GetStored());
        Assert.Equal("", store.GetEffectiveOptions().DomainId);
    }

    [Fact]
    public void Saved_settings_override_appsettings()
    {
        _keyValue.GetValue(GetCookieSettingsStore.StorageKey).Returns(Json(DomainId, blocking: false));

        var effective = CreateStore().GetEffectiveOptions();

        Assert.Equal(DomainId, effective.DomainId);
        Assert.False(effective.EnableAutoBlocking);
    }

    [Fact]
    public void Reads_the_database_once_per_cache_interval()
    {
        _keyValue.GetValue(GetCookieSettingsStore.StorageKey).Returns(Json(DomainId));
        var store = CreateStore();

        store.GetEffectiveOptions();
        store.GetEffectiveOptions();
        _now += GetCookieSettingsStore.CacheDuration - TimeSpan.FromSeconds(1);
        store.GetStored();

        _keyValue.Received(1).GetValue(GetCookieSettingsStore.StorageKey);

        _now += TimeSpan.FromSeconds(2);
        store.GetStored();

        _keyValue.Received(2).GetValue(GetCookieSettingsStore.StorageKey);
    }

    [Fact]
    public void Save_writes_json_and_applies_at_once()
    {
        _keyValue.GetValue(GetCookieSettingsStore.StorageKey).Returns((string?)null);
        var store = CreateStore();
        Assert.Equal("", store.GetEffectiveOptions().DomainId);

        var settings = new GetCookieStoredSettings { DomainId = DomainId, UpdatedBy = "Admin" };
        store.Save(settings);

        _keyValue.Received(1).SetValue(GetCookieSettingsStore.StorageKey, GetCookieSettingsRules.Serialize(settings));
        Assert.Equal(DomainId, store.GetEffectiveOptions().DomainId);
        _keyValue.Received(1).GetValue(GetCookieSettingsStore.StorageKey);
    }

    [Fact]
    public void Reset_clears_the_value_so_appsettings_applies()
    {
        _keyValue.GetValue(GetCookieSettingsStore.StorageKey).Returns(Json(DomainId));
        var store = CreateStore();
        Assert.Equal(DomainId, store.GetEffectiveOptions().DomainId);

        store.Reset();

        _keyValue.Received(1).SetValue(GetCookieSettingsStore.StorageKey, string.Empty);
        Assert.Null(store.GetStored());
        Assert.Equal("", store.GetEffectiveOptions().DomainId);
    }

    [Fact]
    public void Keeps_the_last_known_settings_when_the_database_fails()
    {
        _keyValue.GetValue(GetCookieSettingsStore.StorageKey).Returns(Json(DomainId));
        var store = CreateStore();
        Assert.Equal(DomainId, store.GetEffectiveOptions().DomainId);

        _keyValue.GetValue(GetCookieSettingsStore.StorageKey).Throws(new InvalidOperationException("database down"));
        _now += GetCookieSettingsStore.CacheDuration + TimeSpan.FromSeconds(1);

        Assert.Equal(DomainId, store.GetEffectiveOptions().DomainId);
    }

    [Fact]
    public void Corrupt_saved_settings_fall_back_to_appsettings()
    {
        _keyValue.GetValue(GetCookieSettingsStore.StorageKey).Returns("{broken");

        Assert.Equal("", CreateStore().GetEffectiveOptions().DomainId);
    }

    [Fact]
    public void Configured_options_ignore_saved_settings()
    {
        _keyValue.GetValue(GetCookieSettingsStore.StorageKey).Returns(Json(DomainId));

        Assert.Equal("", CreateStore().GetConfiguredOptions().DomainId);
    }
}

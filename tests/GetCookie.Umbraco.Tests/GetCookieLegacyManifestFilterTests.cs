#if NET6_0
using GetCookie.Umbraco.Composing;
using Umbraco.Cms.Core.Manifest;
using Xunit;

namespace GetCookie.Umbraco.Tests;

public class GetCookieLegacyManifestFilterTests
{
    [Fact]
    public void Adds_the_dashboard_section_and_scripts_when_umbraco_did_not_read_the_manifest()
    {
        var manifests = new List<PackageManifest>();

        new GetCookieLegacyManifestFilter().Filter(manifests);

        var manifest = Assert.Single(manifests);
        var dashboard = Assert.Single(manifest.Dashboards);
        Assert.Equal("getCookieDashboard", dashboard.Alias);
        Assert.Equal("/App_Plugins/GetCookie/dashboard.html", dashboard.View);
        Assert.Equal(new[] { "settings", "getCookie" }, dashboard.Sections);
        Assert.Contains("/App_Plugins/GetCookie/dashboard.controller.js", manifest.Scripts);
        Assert.Equal("getCookie", Assert.Single(manifest.Sections).Alias);
    }

    [Fact]
    public void Does_nothing_when_the_shipped_package_manifest_was_already_read()
    {
        var manifests = new List<PackageManifest>();
        new GetCookieLegacyManifestFilter().Filter(manifests);

        new GetCookieLegacyManifestFilter().Filter(manifests);

        Assert.Single(manifests);
    }
}
#endif

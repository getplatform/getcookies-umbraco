#if NET6_0
using Umbraco.Cms.Core.Dashboards;
using Umbraco.Cms.Core.Manifest;

namespace GetCookie.Umbraco.Composing;

/// <summary>
/// Registers the AngularJS dashboard and section on Umbraco 10-12 (the net6.0 build).
/// Umbraco 10 reads package.manifest only from the site's own App_Plugins folder, not from
/// a package's static web assets, so the same manifest is added here in code. Umbraco 13
/// reads the shipped file itself; this filter skips any site that already has it.
/// </summary>
public sealed class GetCookieLegacyManifestFilter : IManifestFilter
{
    internal const string DashboardAlias = "getCookieDashboard";

    /// <inheritdoc />
    public void Filter(List<PackageManifest> manifests)
    {
        if (manifests.Any(m => m.Dashboards.Any(d => d.Alias == DashboardAlias)))
        {
            return;
        }

        manifests.Add(new PackageManifest
        {
            PackageName = "GetCookies.Umbraco",
            Version = typeof(GetCookieLegacyManifestFilter).Assembly.GetName().Version?.ToString(3) ?? string.Empty,
            AllowPackageTelemetry = false,
            Scripts = new[] { "/App_Plugins/GetCookie/dashboard.controller.js" },
            Stylesheets = new[] { "/App_Plugins/GetCookie/dashboard.css" },
            Dashboards = new[]
            {
                new ManifestDashboard
                {
                    Alias = DashboardAlias,
                    View = "/App_Plugins/GetCookie/dashboard.html",
                    Sections = new[] { "settings", "getCookie" },
                    Weight = 10,
                    AccessRules = Array.Empty<IAccessRule>(),
                },
            },
            Sections = new[] { new ManifestSection { Alias = "getCookie", Name = "GetCookies" } },
        });
    }
}
#endif

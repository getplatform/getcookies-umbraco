using System.Text.Json;
using System.Xml.Linq;
using GetCookie.Umbraco.Controllers;
using Xunit;

namespace GetCookie.Umbraco.Tests;

/// <summary>
/// Guards the things that make one package work on Umbraco 10-16.
/// </summary>
public class PackageShapeTests
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    private static string CsprojVersion()
        => XDocument.Load(Fixture("GetCookie.Umbraco.csproj")).Descendants("Version").Single().Value;

    [Fact]
    public void The_assembly_only_references_umbraco_assemblies_every_supported_version_has()
    {
        // Umbraco.Web.BackOffice exists only up to 13 and Umbraco.Cms.Api.Management only from 14.
        // The net8.0 build runs on both 13 and 14, so it may reference neither.
        var references = typeof(GetCookieSettingsApiController).Assembly.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(n => n.StartsWith("Umbraco", StringComparison.Ordinal))
            .ToArray();

        Assert.NotEmpty(references);
        Assert.DoesNotContain(references, n => n.Contains("BackOffice", StringComparison.Ordinal));
        Assert.DoesNotContain(references, n => n.StartsWith("Umbraco.Cms.Api", StringComparison.Ordinal));
    }

    [Fact]
    public void Both_backoffice_manifests_carry_the_package_version()
    {
        var version = CsprojVersion();

        using var modern = JsonDocument.Parse(File.ReadAllText(Fixture("umbraco-package.json")));
        using var legacy = JsonDocument.Parse(File.ReadAllText(Fixture("package.manifest")));

        Assert.Equal(version, modern.RootElement.GetProperty("version").GetString());
        Assert.Equal(version, legacy.RootElement.GetProperty("version").GetString());
        Assert.Equal("GetCookies.Umbraco", modern.RootElement.GetProperty("id").GetString());
    }

    [Fact]
    public void The_modern_dashboard_is_registered_in_the_settings_section()
    {
        using var modern = JsonDocument.Parse(File.ReadAllText(Fixture("umbraco-package.json")));

        var dashboards = modern.RootElement.GetProperty("extensions").EnumerateArray()
            .Where(e => e.GetProperty("type").GetString() == "dashboard")
            .ToArray();

        Assert.Contains(dashboards, d =>
            d.GetProperty("element").GetString() == "/App_Plugins/GetCookie/getcookie-dashboard.element.js"
            && d.GetProperty("conditions").EnumerateArray().Any(c => c.GetProperty("match").GetString() == "Umb.Section.Settings"));
    }

    [Fact]
    public void Each_target_framework_depends_on_the_umbraco_majors_it_serves()
    {
        var references = XDocument.Load(Fixture("GetCookie.Umbraco.csproj"))
            .Descendants("PackageReference")
            .Where(r => r.Attribute("Include")?.Value == "Umbraco.Cms.Web.Website")
            .ToDictionary(
                r => r.Parent!.Attribute("Condition")!.Value,
                r => r.Attribute("Version")!.Value);

        Assert.Equal("[10.8.9, 13.0.0)", references["'$(TargetFramework)' == 'net6.0'"]);
        Assert.Equal("[13.7.1, 15.0.0)", references["'$(TargetFramework)' == 'net8.0'"]);
        Assert.Equal("[15.0.0, 17.0.0)", references["'$(TargetFramework)' == 'net9.0'"]);
    }
}

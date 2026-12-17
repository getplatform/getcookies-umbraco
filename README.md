# GetCookies for Umbraco (v1.4.0)

GDPR/CCPA-compliant cookie consent management for Umbraco CMS with Google Consent Mode v2, Microsoft UET Consent Mode, automatic tracker blocking, **always-updated legal Cookie Page**, **Paid Mode 1-Click Design Match**, and backoffice appearance & cookie visibility controls.

## Features

- Easy integration with Umbraco CMS
- Full GDPR, CCPA, LGPD, POPIA compliance
- IAB TCF 2.3 support, which switches on once GetCookies is a registered IAB Europe CMP (it is not registered yet)
- Google Consent Mode v2 compatible
- Microsoft UET Consent Mode support
- Global Privacy Control (GPC) signal support
- Multi-language support (47 banner languages)
- Customizable cookie banner
- Automatic tracker blocking (Meta, TikTok, LinkedIn, Microsoft Ads, Hotjar and others wait for consent)
- Cookie declaration widget
- Privacy Trigger floating button
- Backoffice dashboard (Settings > GetCookies) to connect the site, change settings and see detected cookies and the last scan date

## Requirements

- Umbraco 10.x, 11.x, 12.x, 13.x, 14.x, 15.x or 16.x
- .NET 6.0 or 7.0 (Umbraco 10-12), .NET 8.0 (Umbraco 13 and 14) or .NET 9.0 (Umbraco 15 and 16)
- A GetCookies account for scans and consent logs (every plan, including Free). Without one the package shows a local standalone banner.

One package covers every version: NuGet picks the build for your site's target framework.
Umbraco 10-13 get an AngularJS dashboard (`package.manifest`), Umbraco 14-16 a web component
dashboard (`umbraco-package.json`); both talk to the same API. Each major was installed and
tested on a fresh site; see [VERIFICATION.md](VERIFICATION.md).

## Installation

### Via NuGet Package Manager

```bash
dotnet add package GetCookies.Umbraco --version 1.4.0
```

### Via Package Manager Console

```powershell
Install-Package GetCookies.Umbraco -Version 1.4.0
```

## Configuration

The package registers itself through an Umbraco composer, so there is nothing to add to
`Program.cs`. Set the domain ID in the backoffice or in appsettings.json.

### 1a. In the backoffice

Open **Settings > GetCookies**, click **Connect to GetCookies** (or paste the domain ID) and
save. Users with access to the Settings section can change the domain ID, automatic blocking
and UET Consent Mode there. The values are stored in the site database (Umbraco's key-value
table), apply to the next page view and override appsettings.json until you click
**Use appsettings.json instead**.

### 1b. Or in appsettings.json

```json
{
  "GetCookie": {
    "DomainId": "your-domain-id"
  }
}
```

Optional settings:

| Setting | Default | Description |
|---------|---------|-------------|
| `PluginToken` | `""` | Plugin API token (`gcpat_...` or `olc_...`) captured by 1-Click Connect or set in config for Paid Mode controls |
| `ApiKey` | `""` | Optional API key fallback when `PluginToken` is unset |
| `EnableAutoBlocking` | `true` | `false` adds `data-blocking="off"` to the loader, so known trackers are not held back on this site |
| `EnableUetConsentMode` | `true` | `false` adds `data-uet="off"` to the loader, so no Microsoft UET Consent Mode signals are sent |
| `LoaderUrl` | `https://api.getcookies.co/api/v1/widget/loader.js` | Loader script URL |
| `ApiUrl` | `https://api.getcookies.co` | API used for the cookie declaration and the backoffice dashboard |

### 2. Program.cs (optional)

Not needed: the composer does this. Sites set up for earlier versions can keep these calls;
running them twice is harmless.

```csharp
using GetCookie.Umbraco;

// Add GetCookie services
builder.Services.AddGetCookie(builder.Configuration);

// Add to Umbraco pipeline
builder.CreateUmbracoBuilder()
    .AddBackOffice()
    .AddWebsite()
    .AddGetCookieIntegration()
    .Build();
```

### 3. Add to Layout View

Add the partial to your `_Layout.cshtml` as the **first thing in `<head>`**, before any other script (Google Tag Manager, gtag, analytics, ad pixels):

```html
@using GetCookie.Umbraco
<!DOCTYPE html>
<html>
<head>
    @await Html.PartialAsync("_GetCookieHead")
    <meta charset="utf-8" />
    ...
</head>
```

Or use the Tag Helper: `<get-cookie-head />`.

It prints the GetCookies loader, synchronously and without `async` or `defer`:

```html
<script src="https://api.getcookies.co/api/v1/widget/loader.js?id=YOUR_DOMAIN_ID" data-cfasync="false"></script>
```

`data-cfasync="false"` stops Cloudflare Rocket Loader from delaying it.

The loader has to run before any other script, so Google Consent Mode and Microsoft UET Consent Mode defaults are set before those tags start and known trackers can be held back. The banner itself loads asynchronously.

#### Upgrading from 1.0

Version 1.0 told you to add `_GetCookieWidget` before `</body>`. That partial (and `<get-cookie-widget />`) now prints nothing: move `_GetCookieHead` to the top of `<head>` and remove `_GetCookieWidget`.

## Usage

### Cookie Banner

The cookie banner will automatically appear based on your GetCookie dashboard configuration.

### Cookie Declaration

To add a cookie declaration to a page:

```html
@await Html.PartialAsync("_GetCookieDeclaration")
```

Or use the Tag Helper:

```html
<get-cookie-declaration />
```

### Privacy Trigger

The privacy trigger (floating re-open button) is enabled by default. Configure it in your GetCookie dashboard.

### Blocking Scripts

Known trackers are held back automatically. Mark other scripts that should wait for consent:

```html
<script type="text/plain" data-gc-category="analytics">
  console.log('Runs once analytics consent is given');
</script>
```

### Microsoft UET

The loader sets UET Consent Mode (`ad_storage` denied, or granted after a stored marketing choice) before the UET tag runs, and the banner passes every choice on. Set `EnableUetConsentMode` to `false` to turn this off.

## Umbraco Backoffice Integration

The dashboard sits in **Settings > GetCookies** (and in a GetCookies section that you can grant
to user groups). It shows which mode the site runs in, lets users with Settings access connect
GetCookies in 1 click (capturing both `domainId` and `pluginToken`), change automatic blocking and UET Consent Mode,
copy the `<get-cookie-declaration />` / `_GetCookieDeclaration` Cookie Page snippet, and view scan counts.

On **Paid Mode (Starter+)** plans, the backoffice dashboard unlocks:
- **1-Click "Match My Site's Design"** (`POST /api/v1/plugin/domains/{domainId}/match-style`)
- **Banner Appearance Customizer** (colors, layout, position, border radius via `PATCH /api/v1/plugin/domains/{domainId}/appearance`)
- **Always-Updated Cookie Page & Per-Cookie Visibility Picker** (layout & per-cookie visibility checkboxes via `PUT /api/v1/plugin/domains/{domainId}/declaration`, automatically invalidating Umbraco's `IMemoryCache`)

On **Free** or unconnected sites, the dashboard renders a **Paid Mode Preview** showing detected cookies and locked controls with an upgrade CTA.

Its API is `umbraco/backoffice/getcookies/api/v1` on Umbraco 10-13 (backoffice cookie) and
`umbraco/management/api/v1/getcookies` on Umbraco 14-16 (backoffice bearer token); both require
access to the Settings section.

### Upgrading from 1.2

- Nothing in `Program.cs` is needed any more; existing calls keep working.
- The standalone banner is served from `/App_Plugins/GetCookie/standalone-banner.min.js`. If
  you set `StandaloneBannerUrl` to the old `/_content/...` path, remove the setting.

## Support

- Documentation: https://getcookies.co/help/umbraco-setup
- Support: support@getcookies.co
- Issues: https://github.com/getplatform/getcookies-umbraco/issues

## License

This package is licensed under the MIT License.

# Verification: GetCookies.Umbraco 1.3.0 on Umbraco 10, 13, 14, 15 and 16

Recorded 2026-12-11. Every claimed major line was installed from the packed `.nupkg` on a fresh
site made with that version's official `dotnet new umbraco` template, booted, and checked over
HTTP and in a real (headless Chromium) backoffice. Umbraco 11 and 12 use the same net6.0 build
as Umbraco 10 (they run on .NET 7, which loads net6.0 assets).

## How the sites were made

- SDK: .NET SDK 11.0.101 (builds all target frameworks). Runtimes to run the sites, side by
  side in a user folder with Microsoft's `dotnet-install.sh`:
  `dotnet-install.sh --runtime aspnetcore --channel 6.0|8.0|9.0 --install-dir ~/.dotnet-getcookies`
  (ASP.NET Core 6.0.36, 8.0.34, 9.0.23).
- Package: `dotnet pack -c Release` of `src/GetCookie.Umbraco` into a local folder feed. The
  `.nupkg` holds `lib/net6.0`, `lib/net8.0`, `lib/net9.0` and the `App_Plugins/GetCookie` static
  web assets, with dependency groups `Umbraco.Cms.Web.Website` [10.8.9, 13.0.0), [13.7.1, 15.0.0)
  and [15.0.0, 17.0.0).
- Templates: the official `Umbraco.Templates` package of each version. (SDK 11's template
  engine does not list templates from these `.nupkg` files, so each was unzipped and installed
  from its `UmbracoProject` folder into its own hive.)

```bash
dotnet new install ./templates/<ver>/UmbracoProject --debug:custom-hive hive/<major>
dotnet new umbraco -n Site<major> -o <major> --debug:custom-hive hive/<major> \
  --development-database-type SQLite --friendly-name "Test Admin" \
  --email admin@example.com --password '<test password>'
dotnet add package GetCookies.Umbraco --version 1.3.0      # from the local feed
dotnet add package Umbraco.TheStarterKit --version <major>.0.0   # content and templates to render
dotnet build
DOTNET_ROOT=~/.dotnet-getcookies ASPNETCORE_ENVIRONMENT=Development \
  ASPNETCORE_URLS=http://127.0.0.1:57<major> ~/.dotnet-getcookies/dotnet bin/Debug/<tfm>/Site<major>.dll
```

`Program.cs` was left exactly as the template made it: the package's composer registers
everything. The only site change is the first line in `<head>` of the starter kit's
`Views/master.cshtml`: `@await Html.PartialAsync("_GetCookieHead")`.

Signing in: Umbraco 10-13 by `POST /umbraco/backoffice/UmbracoApi/Authentication/PostLogin`
(backoffice cookie). Umbraco 14-16 by the backoffice's own OAuth flow: `POST
/umbraco/management/api/v1/security/back-office/login`, then `authorize` with PKCE for client
`umbraco-back-office`, then `token`, giving a bearer token.

Each section below is the trimmed output of the same script: front page, unauthenticated call,
sign-in, extension registration, settings read, save, read back, the stored database row,
invalid input, the rendered `<head>` after saving, status, reset, and `<head>` after reset.
The browser check then signed in through the login page, opened Settings > GetCookies, typed a
domain ID into the dashboard, clicked Save and read the front page again.

## Umbraco 10

Umbraco.Cms 10.8.11 on .NET 6 (runtime 6.0.36); the site loaded the package's `lib/net6.0` build
(same SHA-1 as in the `.nupkg`).

```text
$ curl http://127.0.0.1:5710/  -> HTTP 200
first script in <head>: <script src="/App_Plugins/GetCookie/standalone-banner.min.js" data-platform="umbraco" data-show-branding="true" data-cfasync="false" data-no-optimize="1" data-no-defer="1"></script>
$ curl http://127.0.0.1:5710/umbraco/backoffice/getcookies/api/v1/settings (no auth) -> HTTP 302
signed in: backoffice cookie (POST /umbraco/backoffice/UmbracoApi/Authentication/PostLogin)
$ curl /umbraco/application | grep App_Plugins/GetCookie
  /App_Plugins/GetCookie/dashboard.controller.js
  /App_Plugins/GetCookie/dashboard.css
$ curl /umbraco/backoffice/UmbracoApi/Dashboard/GetDashboard?section=settings (dashboard aliases)
  settingsWelcome, getCookieDashboard, settingsExamine, settingsPublishedStatus, settingsModelsBuilder, settingsHealthCheck, settingsProfiler, settingsAnalytics
$ GET http://127.0.0.1:5710/umbraco/backoffice/getcookies/api/v1/settings
{"domainId": "", "enableAutoBlocking": true, "enableUetConsentMode": true, "mode": "standalone", "source": "appsettings", "appsettings": {"domainId": "", "enableAutoBlocking": true, "enableUetConsentMode": true}, "headScript": "<script src=\"/App_Plugins/GetCookie/standalone-banner.min.js\" data-platform=\"umbraco\" data-show-br...
$ PUT http://127.0.0.1:5710/umbraco/backoffice/getcookies/api/v1/settings {"domainId":"0F8FAD5B-D9CB-469F-A165-70867728950E","enableUetConsentMode":false}
{"domainId":"0f8fad5b-d9cb-469f-a165-70867728950e","enableAutoBlocking":true,"enableUetConsentMode":false,"mode":"cloud","source":"backoffice","updatedAt":"2026-12-11T17:21:12.014327+00:00","updatedBy":"Test Admin","appsettings":{"domainId":"","enableAutoBlocking":true,"enableUetConsentMode":true},"headScript":"\u003Cscript src=...
  HTTP 200
$ GET http://127.0.0.1:5710/umbraco/backoffice/getcookies/api/v1/settings (read back)
  {"domainId": "0f8fad5b-d9cb-469f-a165-70867728950e", "enableAutoBlocking": true, "enableUetConsentMode": false, "mode": "cloud", "source": "backoffice", "updatedBy": "Test Admin"}
$ sqlite3 umbraco/Data/Umbraco.sqlite.db "select value from umbracoKeyValue where key='GetCookies.Umbraco.Settings'"
  {"domainId":"0f8fad5b-d9cb-469f-a165-70867728950e","enableAutoBlocking":true,"enableUetConsentMode":false,"updatedAt":"2026-12-11T17:21:12.014327+00:00","updatedBy":"Test Admin"}
$ PUT http://127.0.0.1:5710/umbraco/backoffice/getcookies/api/v1/settings {"domainId":"your-domain-id"} -> {"type":"https://getcookies.co/help/umbraco-setup","title":"Invalid GetCookies settings","status":400,"errors":{"domainId":["The domain ID must be the UUID shown in the GetCookies dashboard, for example 1b4e28ba-2fa1-11d2-8...
first script in <head> after save: <script src="https://api.getcookies.co/api/v1/widget/loader.js?id=0f8fad5b-d9cb-469f-a165-70867728950e" data-platform="umbraco" data-cfasync="false" data-no-optimize="1" data-no-defer="1" data-uet="off"></script>
$ GET http://127.0.0.1:5710/umbraco/backoffice/getcookies/api/v1/status -> {"configured":true,"domainId":"0f8fad5b-d9cb-469f-a165-70867728950e","reachable":false}
$ DELETE http://127.0.0.1:5710/umbraco/backoffice/getcookies/api/v1/settings -> HTTP 200
first script in <head> after reset: <script src="/App_Plugins/GetCookie/standalone-banner.min.js" data-platform="umbraco" data-show-branding="true" data-cfasync="false" data-no-optimize="1" data-no-defer="1"></script>
```

Browser check:

```text
Umbraco 10: dashboard rendered, saved 7c9e6679-7425-40de-944b-e07fc1f90ae7 through the UI, badge "Connected to GetCookies" shown
front page head now: <script src="https://api.getcookies.co/api/v1/widget/loader.js?id=7c9e6679-7425-40de-944b-e07fc1f90ae7" data-platform="umbraco" data-cfasync="false" data-no-optimize="1" data-no-defer="1"></script>
```

## Umbraco 13

Umbraco.Cms 13.16.6 on .NET 8 (runtime 8.0.34); the site loaded the package's `lib/net8.0` build
(same SHA-1 as in the `.nupkg`).

```text
$ curl http://127.0.0.1:5713/  -> HTTP 200
first script in <head>: <script src="/App_Plugins/GetCookie/standalone-banner.min.js" data-platform="umbraco" data-show-branding="true" data-cfasync="false" data-no-optimize="1" data-no-defer="1"></script>
$ curl http://127.0.0.1:5713/umbraco/backoffice/getcookies/api/v1/settings (no auth) -> HTTP 302
signed in: backoffice cookie (POST /umbraco/backoffice/UmbracoApi/Authentication/PostLogin)
$ curl /umbraco/application | grep App_Plugins/GetCookie
  /App_Plugins/GetCookie/dashboard.controller.js
  /App_Plugins/GetCookie/dashboard.css
$ curl /umbraco/backoffice/UmbracoApi/Dashboard/GetDashboard?section=settings (dashboard aliases)
  settingsWelcome, getCookieDashboard, settingsExamine, settingsPublishedStatus, settingsModelsBuilder, settingsHealthCheck, settingsProfiler, settingsAnalytics
$ GET http://127.0.0.1:5713/umbraco/backoffice/getcookies/api/v1/settings
{"domainId": "", "enableAutoBlocking": true, "enableUetConsentMode": true, "mode": "standalone", "source": "appsettings", "appsettings": {"domainId": "", "enableAutoBlocking": true, "enableUetConsentMode": true}, "headScript": "<script src=\"/App_Plugins/GetCookie/standalone-banner.min.js\" data-platform=\"umbraco\" data-show-br...
$ PUT http://127.0.0.1:5713/umbraco/backoffice/getcookies/api/v1/settings {"domainId":"0F8FAD5B-D9CB-469F-A165-70867728950E","enableUetConsentMode":false}
{"domainId":"0f8fad5b-d9cb-469f-a165-70867728950e","enableAutoBlocking":true,"enableUetConsentMode":false,"mode":"cloud","source":"backoffice","updatedAt":"2026-12-11T17:21:13.776773+00:00","updatedBy":"Test Admin","appsettings":{"domainId":"","enableAutoBlocking":true,"enableUetConsentMode":true},"headScript":"\u003Cscript src=...
  HTTP 200
$ GET http://127.0.0.1:5713/umbraco/backoffice/getcookies/api/v1/settings (read back)
  {"domainId": "0f8fad5b-d9cb-469f-a165-70867728950e", "enableAutoBlocking": true, "enableUetConsentMode": false, "mode": "cloud", "source": "backoffice", "updatedBy": "Test Admin"}
$ sqlite3 umbraco/Data/Umbraco.sqlite.db "select value from umbracoKeyValue where key='GetCookies.Umbraco.Settings'"
  {"domainId":"0f8fad5b-d9cb-469f-a165-70867728950e","enableAutoBlocking":true,"enableUetConsentMode":false,"updatedAt":"2026-12-11T17:21:13.776773+00:00","updatedBy":"Test Admin"}
$ PUT http://127.0.0.1:5713/umbraco/backoffice/getcookies/api/v1/settings {"domainId":"your-domain-id"} -> {"type":"https://getcookies.co/help/umbraco-setup","title":"Invalid GetCookies settings","status":400,"errors":{"domainId":["The domain ID must be the UUID shown in the GetCookies dashboard, for example 1b4e28ba-2fa1-11d2-8...
first script in <head> after save: <script src="https://api.getcookies.co/api/v1/widget/loader.js?id=0f8fad5b-d9cb-469f-a165-70867728950e" data-platform="umbraco" data-cfasync="false" data-no-optimize="1" data-no-defer="1" data-uet="off"></script>
$ GET http://127.0.0.1:5713/umbraco/backoffice/getcookies/api/v1/status -> {"configured":true,"domainId":"0f8fad5b-d9cb-469f-a165-70867728950e","reachable":false}
$ DELETE http://127.0.0.1:5713/umbraco/backoffice/getcookies/api/v1/settings -> HTTP 200
first script in <head> after reset: <script src="/App_Plugins/GetCookie/standalone-banner.min.js" data-platform="umbraco" data-show-branding="true" data-cfasync="false" data-no-optimize="1" data-no-defer="1"></script>
```

Browser check:

```text
Umbraco 13: dashboard rendered, saved 7c9e6679-7425-40de-944b-e07fc1f90ae7 through the UI, badge "Connected to GetCookies" shown
front page head now: <script src="https://api.getcookies.co/api/v1/widget/loader.js?id=7c9e6679-7425-40de-944b-e07fc1f90ae7" data-platform="umbraco" data-cfasync="false" data-no-optimize="1" data-no-defer="1"></script>
console errors: none
```

## Umbraco 14

Umbraco.Cms 14.3.4 on .NET 8 (runtime 8.0.34); the site loaded the package's `lib/net8.0` build
(same SHA-1 as in the `.nupkg`).

```text
$ curl http://127.0.0.1:5714/  -> HTTP 200
first script in <head>: <script src="/App_Plugins/GetCookie/standalone-banner.min.js" data-platform="umbraco" data-show-branding="true" data-cfasync="false" data-no-optimize="1" data-no-defer="1"></script>
$ curl http://127.0.0.1:5714/umbraco/management/api/v1/getcookies/settings (no auth) -> HTTP 401
signed in: bearer token via the backoffice OAuth flow (login, authorize + PKCE, token)
$ curl /umbraco/management/api/v1/manifest/manifest/private | GetCookies entry
  name=GetCookies Cookie Consent version=1.3.0 extensions=['GetCookies.Section', 'GetCookies.Dashboard.Settings', 'GetCookies.Dashboard.Section']
$ curl /App_Plugins/GetCookie/getcookie-dashboard.element.js -> HTTP 200
$ GET http://127.0.0.1:5714/umbraco/management/api/v1/getcookies/settings
{"domainId": "", "enableAutoBlocking": true, "enableUetConsentMode": true, "mode": "standalone", "source": "appsettings", "appsettings": {"domainId": "", "enableAutoBlocking": true, "enableUetConsentMode": true}, "headScript": "<script src=\"/App_Plugins/GetCookie/standalone-banner.min.js\" data-platform=\"umbraco\" data-show-br...
$ PUT http://127.0.0.1:5714/umbraco/management/api/v1/getcookies/settings {"domainId":"0F8FAD5B-D9CB-469F-A165-70867728950E","enableUetConsentMode":false}
{"domainId":"0f8fad5b-d9cb-469f-a165-70867728950e","enableAutoBlocking":true,"enableUetConsentMode":false,"mode":"cloud","source":"backoffice","updatedAt":"2026-12-11T17:23:48.639803+00:00","updatedBy":"Test Admin","appsettings":{"domainId":"","enableAutoBlocking":true,"enableUetConsentMode":true},"headScript":"\u003Cscript src=...
  HTTP 200
$ GET http://127.0.0.1:5714/umbraco/management/api/v1/getcookies/settings (read back)
  {"domainId": "0f8fad5b-d9cb-469f-a165-70867728950e", "enableAutoBlocking": true, "enableUetConsentMode": false, "mode": "cloud", "source": "backoffice", "updatedBy": "Test Admin"}
$ sqlite3 umbraco/Data/Umbraco.sqlite.db "select value from umbracoKeyValue where key='GetCookies.Umbraco.Settings'"
  {"domainId":"0f8fad5b-d9cb-469f-a165-70867728950e","enableAutoBlocking":true,"enableUetConsentMode":false,"updatedAt":"2026-12-11T17:23:48.639803+00:00","updatedBy":"Test Admin"}
$ PUT http://127.0.0.1:5714/umbraco/management/api/v1/getcookies/settings {"domainId":"your-domain-id"} -> {"type":"https://getcookies.co/help/umbraco-setup","title":"Invalid GetCookies settings","status":400,"errors":{"domainId":["The domain ID must be the UUID shown in the GetCookies dashboard, for example 1b4e28ba-2fa1-11d2-8...
first script in <head> after save: <script src="https://api.getcookies.co/api/v1/widget/loader.js?id=0f8fad5b-d9cb-469f-a165-70867728950e" data-platform="umbraco" data-cfasync="false" data-no-optimize="1" data-no-defer="1" data-uet="off"></script>
$ GET http://127.0.0.1:5714/umbraco/management/api/v1/getcookies/status -> {"configured":true,"domainId":"0f8fad5b-d9cb-469f-a165-70867728950e","reachable":false}
$ DELETE http://127.0.0.1:5714/umbraco/management/api/v1/getcookies/settings -> HTTP 200
first script in <head> after reset: <script src="/App_Plugins/GetCookie/standalone-banner.min.js" data-platform="umbraco" data-show-branding="true" data-cfasync="false" data-no-optimize="1" data-no-defer="1"></script>
```

Browser check:

```text
Umbraco 14: dashboard rendered, saved 7c9e6679-7425-40de-944b-e07fc1f90ae7 through the UI, badge "Connected to GetCookies" shown
front page head now: <script src="https://api.getcookies.co/api/v1/widget/loader.js?id=7c9e6679-7425-40de-944b-e07fc1f90ae7" data-platform="umbraco" data-cfasync="false" data-no-optimize="1" data-no-defer="1"></script>
console errors: none
```

## Umbraco 15

Umbraco.Cms 15.4.4 on .NET 9 (runtime 9.0.23); the site loaded the package's `lib/net9.0` build
(same SHA-1 as in the `.nupkg`).

```text
$ curl http://127.0.0.1:5715/  -> HTTP 200
first script in <head>: <script src="/App_Plugins/GetCookie/standalone-banner.min.js" data-platform="umbraco" data-show-branding="true" data-cfasync="false" data-no-optimize="1" data-no-defer="1"></script>
$ curl http://127.0.0.1:5715/umbraco/management/api/v1/getcookies/settings (no auth) -> HTTP 401
signed in: bearer token via the backoffice OAuth flow (login, authorize + PKCE, token)
$ curl /umbraco/management/api/v1/manifest/manifest/private | GetCookies entry
  name=GetCookies Cookie Consent version=1.3.0 extensions=['GetCookies.Section', 'GetCookies.Dashboard.Settings', 'GetCookies.Dashboard.Section']
$ curl /App_Plugins/GetCookie/getcookie-dashboard.element.js -> HTTP 200
$ GET http://127.0.0.1:5715/umbraco/management/api/v1/getcookies/settings
{"domainId": "", "enableAutoBlocking": true, "enableUetConsentMode": true, "mode": "standalone", "source": "appsettings", "appsettings": {"domainId": "", "enableAutoBlocking": true, "enableUetConsentMode": true}, "headScript": "<script src=\"/App_Plugins/GetCookie/standalone-banner.min.js\" data-platform=\"umbraco\" data-show-br...
$ PUT http://127.0.0.1:5715/umbraco/management/api/v1/getcookies/settings {"domainId":"0F8FAD5B-D9CB-469F-A165-70867728950E","enableUetConsentMode":false}
{"domainId":"0f8fad5b-d9cb-469f-a165-70867728950e","enableAutoBlocking":true,"enableUetConsentMode":false,"mode":"cloud","source":"backoffice","updatedAt":"2026-12-11T17:23:57.574218+00:00","updatedBy":"Test Admin","appsettings":{"domainId":"","enableAutoBlocking":true,"enableUetConsentMode":true},"headScript":"\u003Cscript src=...
  HTTP 200
$ GET http://127.0.0.1:5715/umbraco/management/api/v1/getcookies/settings (read back)
  {"domainId": "0f8fad5b-d9cb-469f-a165-70867728950e", "enableAutoBlocking": true, "enableUetConsentMode": false, "mode": "cloud", "source": "backoffice", "updatedBy": "Test Admin"}
$ sqlite3 umbraco/Data/Umbraco.sqlite.db "select value from umbracoKeyValue where key='GetCookies.Umbraco.Settings'"
  {"domainId":"0f8fad5b-d9cb-469f-a165-70867728950e","enableAutoBlocking":true,"enableUetConsentMode":false,"updatedAt":"2026-12-11T17:23:57.574218+00:00","updatedBy":"Test Admin"}
$ PUT http://127.0.0.1:5715/umbraco/management/api/v1/getcookies/settings {"domainId":"your-domain-id"} -> {"type":"https://getcookies.co/help/umbraco-setup","title":"Invalid GetCookies settings","status":400,"errors":{"domainId":["The domain ID must be the UUID shown in the GetCookies dashboard, for example 1b4e28ba-2fa1-11d2-8...
first script in <head> after save: <script src="https://api.getcookies.co/api/v1/widget/loader.js?id=0f8fad5b-d9cb-469f-a165-70867728950e" data-platform="umbraco" data-cfasync="false" data-no-optimize="1" data-no-defer="1" data-uet="off"></script>
$ GET http://127.0.0.1:5715/umbraco/management/api/v1/getcookies/status -> {"configured":true,"domainId":"0f8fad5b-d9cb-469f-a165-70867728950e","reachable":false}
$ DELETE http://127.0.0.1:5715/umbraco/management/api/v1/getcookies/settings -> HTTP 200
first script in <head> after reset: <script src="/App_Plugins/GetCookie/standalone-banner.min.js" data-platform="umbraco" data-show-branding="true" data-cfasync="false" data-no-optimize="1" data-no-defer="1"></script>
```

Browser check:

```text
Umbraco 15: dashboard rendered, saved 7c9e6679-7425-40de-944b-e07fc1f90ae7 through the UI, badge "Connected to GetCookies" shown
front page head now: <script src="https://api.getcookies.co/api/v1/widget/loader.js?id=7c9e6679-7425-40de-944b-e07fc1f90ae7" data-platform="umbraco" data-cfasync="false" data-no-optimize="1" data-no-defer="1"></script>
console errors: none
```

## Umbraco 16

Umbraco.Cms 16.5.1 on .NET 9 (runtime 9.0.23); the site loaded the package's `lib/net9.0` build
(same SHA-1 as in the `.nupkg`).

```text
$ curl http://127.0.0.1:5716/  -> HTTP 200
first script in <head>: <script src="/App_Plugins/GetCookie/standalone-banner.min.js" data-platform="umbraco" data-show-branding="true" data-cfasync="false" data-no-optimize="1" data-no-defer="1"></script>
$ curl http://127.0.0.1:5716/umbraco/management/api/v1/getcookies/settings (no auth) -> HTTP 401
signed in: bearer token via the backoffice OAuth flow (login, authorize + PKCE, token)
$ curl /umbraco/management/api/v1/manifest/manifest/private | GetCookies entry
  name=GetCookies Cookie Consent version=1.3.0 extensions=['GetCookies.Section', 'GetCookies.Dashboard.Settings', 'GetCookies.Dashboard.Section']
$ curl /App_Plugins/GetCookie/getcookie-dashboard.element.js -> HTTP 200
$ GET http://127.0.0.1:5716/umbraco/management/api/v1/getcookies/settings
{"domainId": "", "enableAutoBlocking": true, "enableUetConsentMode": true, "mode": "standalone", "source": "appsettings", "appsettings": {"domainId": "", "enableAutoBlocking": true, "enableUetConsentMode": true}, "headScript": "<script src=\"/App_Plugins/GetCookie/standalone-banner.min.js\" data-platform=\"umbraco\" data-show-br...
$ PUT http://127.0.0.1:5716/umbraco/management/api/v1/getcookies/settings {"domainId":"0F8FAD5B-D9CB-469F-A165-70867728950E","enableUetConsentMode":false}
{"domainId":"0f8fad5b-d9cb-469f-a165-70867728950e","enableAutoBlocking":true,"enableUetConsentMode":false,"mode":"cloud","source":"backoffice","updatedAt":"2026-12-11T17:24:06.601154+00:00","updatedBy":"Test Admin","appsettings":{"domainId":"","enableAutoBlocking":true,"enableUetConsentMode":true},"headScript":"\u003Cscript src=...
  HTTP 200
$ GET http://127.0.0.1:5716/umbraco/management/api/v1/getcookies/settings (read back)
  {"domainId": "0f8fad5b-d9cb-469f-a165-70867728950e", "enableAutoBlocking": true, "enableUetConsentMode": false, "mode": "cloud", "source": "backoffice", "updatedBy": "Test Admin"}
$ sqlite3 umbraco/Data/Umbraco.sqlite.db "select value from umbracoKeyValue where key='GetCookies.Umbraco.Settings'"
  {"domainId":"0f8fad5b-d9cb-469f-a165-70867728950e","enableAutoBlocking":true,"enableUetConsentMode":false,"updatedAt":"2026-12-11T17:24:06.601154+00:00","updatedBy":"Test Admin"}
$ PUT http://127.0.0.1:5716/umbraco/management/api/v1/getcookies/settings {"domainId":"your-domain-id"} -> {"type":"https://getcookies.co/help/umbraco-setup","title":"Invalid GetCookies settings","status":400,"errors":{"domainId":["The domain ID must be the UUID shown in the GetCookies dashboard, for example 1b4e28ba-2fa1-11d2-8...
first script in <head> after save: <script src="https://api.getcookies.co/api/v1/widget/loader.js?id=0f8fad5b-d9cb-469f-a165-70867728950e" data-platform="umbraco" data-cfasync="false" data-no-optimize="1" data-no-defer="1" data-uet="off"></script>
$ GET http://127.0.0.1:5716/umbraco/management/api/v1/getcookies/status -> {"configured":true,"domainId":"0f8fad5b-d9cb-469f-a165-70867728950e","reachable":false}
$ DELETE http://127.0.0.1:5716/umbraco/management/api/v1/getcookies/settings -> HTTP 200
first script in <head> after reset: <script src="/App_Plugins/GetCookie/standalone-banner.min.js" data-platform="umbraco" data-show-branding="true" data-cfasync="false" data-no-optimize="1" data-no-defer="1"></script>
```

Browser check:

```text
Umbraco 16: dashboard rendered, saved 7c9e6679-7425-40de-944b-e07fc1f90ae7 through the UI, badge "Connected to GetCookies" shown
front page head now: <script src="https://api.getcookies.co/api/v1/widget/loader.js?id=7c9e6679-7425-40de-944b-e07fc1f90ae7" data-platform="umbraco" data-cfasync="false" data-no-optimize="1" data-no-defer="1"></script>
console errors: none
```

## Result

| Umbraco | Package build | Front-end tag | Backoffice extension | Save + read back | Browser |
|---|---|---|---|---|---|
| 10.8.11 | net6.0 | yes | `getCookieDashboard` in Settings | yes, row in `umbracoKeyValue` | saved through the dashboard |
| 13.16.6 | net8.0 | yes | `getCookieDashboard` in Settings | yes, row in `umbracoKeyValue` | saved through the dashboard |
| 14.3.4 | net8.0 | yes | manifest `GetCookies.Umbraco` 1.3.0 | yes, row in `umbracoKeyValue` | saved through the dashboard |
| 15.4.4 | net9.0 | yes | manifest `GetCookies.Umbraco` 1.3.0 | yes, row in `umbracoKeyValue` | saved through the dashboard |
| 16.5.1 | net9.0 | yes | manifest `GetCookies.Umbraco` 1.3.0 | yes, row in `umbracoKeyValue` | saved through the dashboard |

Umbraco 13 and 14 ran the same net8.0 assembly. `status` answers `reachable: false` because the
test domain IDs are not real GetCookies domains.

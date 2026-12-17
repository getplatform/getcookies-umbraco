(function () {
    "use strict";

    // Umbraco 10-13 (AngularJS backoffice). Umbraco 14-16 load getcookie-dashboard.element.js instead.
    var apiBase = "/umbraco/backoffice/getcookies/api/v1";
    var domainIdPattern = /[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/i;
    var connectOrigin = "https://getcookies.co";
    var stateKey = "getcookies_connect_state";
    var samplePreviewCookies = [
        { name: ".AspNetCore.Antiforgery", domain: "yoursite.com", category_label: "Necessary", duration: "Session", visible: true },
        { name: "UMB_UCONTEXT", domain: "yoursite.com", category_label: "Necessary", duration: "Session", visible: true },
        { name: "_ga", domain: ".yoursite.com", category_label: "Analytics", duration: "2 years", visible: true },
        { name: "_fbp", domain: ".yoursite.com", category_label: "Marketing", duration: "90 days", visible: false }
    ];

    angular.module("umbraco").controller("GetCookie.DashboardController", DashboardController);

    DashboardController.$inject = ["$http", "$scope", "$window", "notificationsService"];

    function DashboardController($http, $scope, $window, notificationsService) {
        var vm = this;
        var connectState = createState();

        vm.loading = true;
        vm.saving = false;
        vm.studioBusy = false;
        vm.matchingStyle = false;
        vm.error = "";
        vm.fieldError = "";
        vm.fieldErrorPluginToken = "";
        vm.copiedSnippet = "";
        vm.settings = null;
        vm.form = { domainId: "", pluginToken: "", enableAutoBlocking: true, enableUetConsentMode: true };
        vm.status = null;
        vm.pluginStatus = null;
        vm.paletteSource = "page";
        vm.appearance = defaultAppearance();
        vm.declarationLayout = "accordion";
        vm.cookies = [];
        vm.cookieFilter = "";
        vm.previewUrl = $window.location.origin + "/?getcookies_preview=1";

        vm.save = save;
        vm.clearToken = clearToken;
        vm.reset = reset;
        vm.connect = connect;
        vm.matchSiteStyle = matchSiteStyle;
        vm.saveAppearance = saveAppearance;
        vm.saveDeclaration = saveDeclaration;
        vm.copySnippet = copySnippet;
        vm.visibleCookiesCount = visibleCookiesCount;
        vm.filteredCookies = filteredCookies;
        vm.previewCookies = previewCookies;

        function defaultAppearance() {
            return {
                theme: "light",
                layout: "box",
                position: "bottom-left",
                primary_color: "#1976d2",
                background_color: "#ffffff",
                text_color: "#111827",
                button_color: "#1976d2",
                button_text_color: "#ffffff",
                border_radius: 8
            };
        }

        function onMessage(event) {
            if (event.origin !== connectOrigin) return;
            var data = event.data;
            if (!data || data.type !== "getcookies:cms-connected" || data.state !== connectState) return;
            var match = String(data.domainId || "").match(domainIdPattern);
            if (!match) return;
            var token = String(data.pluginToken || "").trim();
            $scope.$applyAsync(function () {
                vm.form.domainId = match[0].toLowerCase();
                if (token) {
                    vm.form.pluginToken = token;
                }
                save();
            });
        }

        $window.addEventListener("message", onMessage);
        $scope.$on("$destroy", function () {
            $window.removeEventListener("message", onMessage);
        });

        load();

        function applyPluginStatus(pluginStatus) {
            vm.pluginStatus = pluginStatus || null;
            if (!pluginStatus) {
                vm.cookies = [];
                return;
            }
            if (pluginStatus.appearance) {
                vm.appearance = angular.extend(defaultAppearance(), pluginStatus.appearance);
            }
            if (pluginStatus.declaration && Array.isArray(pluginStatus.declaration.cookies)) {
                vm.declarationLayout = pluginStatus.declaration.layout || "accordion";
                vm.cookies = pluginStatus.declaration.cookies.map(function (c) {
                    return angular.copy(c);
                });
            } else if (pluginStatus.declaration_summary) {
                vm.declarationLayout = pluginStatus.declaration_summary.layout || "accordion";
                vm.cookies = [];
            }
        }

        function refreshStatus() {
            if (!vm.settings || vm.settings.mode !== "cloud") {
                vm.status = null;
                vm.pluginStatus = null;
                vm.cookies = [];
                return;
            }
            $http.get(apiBase + "/status").then(function (response) {
                vm.status = response.data;
                applyPluginStatus(response.data && response.data.pluginStatus);
            });
        }

        function apply(settings) {
            vm.settings = settings;
            vm.form = {
                domainId: settings.domainId || "",
                pluginToken: "",
                enableAutoBlocking: settings.enableAutoBlocking,
                enableUetConsentMode: settings.enableUetConsentMode
            };
            vm.status = null;
            vm.pluginStatus = null;
            refreshStatus();
        }

        function load() {
            vm.loading = true;
            $http.get(apiBase + "/settings")
                .then(function (response) {
                    apply(response.data);
                    var connected = takeCallbackConnect();
                    if (connected && connected.domainId) {
                        vm.form.domainId = connected.domainId;
                        if (connected.pluginToken) {
                            vm.form.pluginToken = connected.pluginToken;
                        }
                        save();
                    }
                })
                .catch(function (response) {
                    vm.error = "Could not load the GetCookies settings (HTTP " + response.status + ").";
                })
                .finally(function () {
                    vm.loading = false;
                });
        }

        function save(explicitTokenOverride) {
            vm.saving = true;
            vm.fieldError = "";
            vm.fieldErrorPluginToken = "";
            var payload = {
                domainId: vm.form.domainId,
                enableAutoBlocking: vm.form.enableAutoBlocking,
                enableUetConsentMode: vm.form.enableUetConsentMode
            };
            if (explicitTokenOverride !== undefined) {
                payload.pluginToken = explicitTokenOverride;
            } else if (vm.form.pluginToken && vm.form.pluginToken.trim()) {
                payload.pluginToken = vm.form.pluginToken.trim();
            }

            $http.put(apiBase + "/settings", payload)
                .then(function (response) {
                    apply(response.data);
                    notificationsService.success("GetCookies", "Settings saved. They apply to the next page view.");
                })
                .catch(function (response) {
                    var errors = response.data && response.data.errors;
                    vm.fieldError = errors && errors.domainId ? errors.domainId[0] : "";
                    vm.fieldErrorPluginToken = errors && errors.pluginToken ? errors.pluginToken[0] : "";
                    notificationsService.error("GetCookies", vm.fieldError || vm.fieldErrorPluginToken || "Saving failed (HTTP " + response.status + ").");
                })
                .finally(function () {
                    vm.saving = false;
                });
        }

        function clearToken() {
            save("");
        }

        function reset() {
            vm.saving = true;
            $http.delete(apiBase + "/settings")
                .then(function (response) {
                    apply(response.data);
                    notificationsService.success("GetCookies", "Saved settings removed; appsettings.json applies again.");
                })
                .catch(function (response) {
                    notificationsService.error("GetCookies", "Reset failed (HTTP " + response.status + ").");
                })
                .finally(function () {
                    vm.saving = false;
                });
        }

        function matchSiteStyle() {
            vm.studioBusy = true;
            vm.matchingStyle = true;
            $http.post(apiBase + "/match-style", {
                url: $window.location.origin + "/",
                paletteSource: vm.paletteSource || "page",
                apply: true
            })
                .then(function (response) {
                    if (response.data && response.data.appearance) {
                        vm.appearance = angular.extend(defaultAppearance(), response.data.appearance);
                    }
                    notificationsService.success("GetCookies", "1-Click Design Match applied to your live cookie banner.");
                })
                .catch(function (response) {
                    var msg = (response.data && response.data.error) || ("Match site design failed (HTTP " + response.status + ").");
                    notificationsService.error("GetCookies", msg);
                })
                .finally(function () {
                    vm.studioBusy = false;
                    vm.matchingStyle = false;
                });
        }

        function saveAppearance() {
            vm.studioBusy = true;
            $http({
                method: "PATCH",
                url: apiBase + "/appearance",
                data: {
                    layout: vm.appearance.layout,
                    position: vm.appearance.position,
                    border_radius: Number(vm.appearance.border_radius || 0),
                    primary_color: vm.appearance.primary_color,
                    background_color: vm.appearance.background_color,
                    text_color: vm.appearance.text_color,
                    button_color: vm.appearance.button_color,
                    button_text_color: vm.appearance.button_text_color
                }
            })
                .then(function (response) {
                    if (response.data && response.data.appearance) {
                        vm.appearance = angular.extend(defaultAppearance(), response.data.appearance);
                    }
                    notificationsService.success("GetCookies", "Banner appearance saved.");
                })
                .catch(function (response) {
                    var msg = (response.data && response.data.error) || ("Saving appearance failed (HTTP " + response.status + ").");
                    notificationsService.error("GetCookies", msg);
                })
                .finally(function () {
                    vm.studioBusy = false;
                });
        }

        function saveDeclaration() {
            vm.studioBusy = true;
            var hidden = vm.cookies
                .filter(function (c) { return !c.visible; })
                .map(function (c) { return c.visibility_key || (c.name + "|" + (c.domain || "")); });

            $http.put(apiBase + "/declaration", {
                enabled: true,
                layout: vm.declarationLayout || "accordion",
                hidden_cookies: hidden
            })
                .then(function (response) {
                    if (response.data && Array.isArray(response.data.cookies)) {
                        vm.cookies = response.data.cookies.map(function (c) { return angular.copy(c); });
                    }
                    notificationsService.success("GetCookies", "Cookie Page updated and Umbraco cache refreshed.");
                })
                .catch(function (response) {
                    var msg = (response.data && response.data.error) || ("Updating Cookie Page failed (HTTP " + response.status + ").");
                    notificationsService.error("GetCookies", msg);
                })
                .finally(function () {
                    vm.studioBusy = false;
                });
        }

        function copySnippet(snippet) {
            if ($window.navigator && $window.navigator.clipboard && $window.navigator.clipboard.writeText) {
                $window.navigator.clipboard.writeText(snippet).then(function () {
                    $scope.$applyAsync(function () { vm.copiedSnippet = snippet; });
                });
            } else {
                vm.copiedSnippet = snippet;
            }
        }

        function visibleCookiesCount() {
            return vm.cookies.filter(function (c) { return c.visible; }).length;
        }

        function filteredCookies() {
            var q = String(vm.cookieFilter || "").trim().toLowerCase();
            if (!q) return vm.cookies;
            return vm.cookies.filter(function (c) {
                return String(c.name || "").toLowerCase().indexOf(q) !== -1 ||
                    String(c.domain || "").toLowerCase().indexOf(q) !== -1 ||
                    String(c.category_label || c.category || "").toLowerCase().indexOf(q) !== -1;
            });
        }

        function previewCookies() {
            if (vm.pluginStatus && vm.pluginStatus.declaration && Array.isArray(vm.pluginStatus.declaration.cookies) && vm.pluginStatus.declaration.cookies.length > 0) {
                return vm.pluginStatus.declaration.cookies.slice(0, 6);
            }
            return samplePreviewCookies;
        }

        function connect() {
            var params = [
                "platform=umbraco",
                "site=" + encodeURIComponent($window.location.origin + "/"),
                "callback=" + encodeURIComponent($window.location.href.split("#")[0]),
                "state=" + encodeURIComponent(connectState)
            ];
            var url = connectOrigin + "/connect-site?" + params.join("&");
            var popup = $window.open(url, "getcookies_connect", "width=560,height=720,resizable=yes,scrollbars=yes");
            if (!popup) {
                $window.location.href = url;
            }
        }

        // The connect page redirects back with ?gc_connected_domain_id=...&gc_plugin_token=...&gc_state=...
        // when it cannot message this window (popup blocked). Accept it only with our own state and scrub URL.
        function takeCallbackConnect() {
            var params = new URLSearchParams($window.location.search);
            var match = String(params.get("gc_connected_domain_id") || "").match(domainIdPattern);
            var token = String(params.get("gc_plugin_token") || "").trim();
            if (!match || params.get("gc_state") !== connectState) return null;
            params.delete("gc_connected_domain_id");
            params.delete("gc_plugin_token");
            params.delete("gc_state");
            var query = params.toString();
            $window.history.replaceState({}, "", $window.location.pathname + (query ? "?" + query : "") + $window.location.hash);
            $window.sessionStorage.removeItem(stateKey);
            return { domainId: match[0].toLowerCase(), pluginToken: token };
        }

        function createState() {
            var existing = $window.sessionStorage.getItem(stateKey);
            if (existing) return existing;
            var bytes = new Uint8Array(16);
            $window.crypto.getRandomValues(bytes);
            var state = Array.prototype.map.call(bytes, function (b) {
                return ("0" + b.toString(16)).slice(-2);
            }).join("");
            $window.sessionStorage.setItem(stateKey, state);
            return state;
        }
    }
})();

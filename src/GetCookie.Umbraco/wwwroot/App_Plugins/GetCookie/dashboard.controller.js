(function () {
    "use strict";

    // Umbraco 10-13 (AngularJS backoffice). Umbraco 14-16 load getcookie-dashboard.element.js instead.
    var apiBase = "/umbraco/backoffice/getcookies/api/v1";
    var domainIdPattern = /[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/i;
    var connectOrigin = "https://getcookies.co";
    var stateKey = "getcookies_connect_state";

    angular.module("umbraco").controller("GetCookie.DashboardController", DashboardController);

    DashboardController.$inject = ["$http", "$scope", "$window", "notificationsService"];

    function DashboardController($http, $scope, $window, notificationsService) {
        var vm = this;
        var connectState = createState();

        vm.loading = true;
        vm.saving = false;
        vm.error = "";
        vm.fieldError = "";
        vm.settings = null;
        vm.form = { domainId: "", enableAutoBlocking: true, enableUetConsentMode: true };
        vm.status = null;
        vm.previewUrl = $window.location.origin + "/?getcookies_preview=1";

        vm.save = save;
        vm.reset = reset;
        vm.connect = connect;

        function onMessage(event) {
            if (event.origin !== connectOrigin) return;
            var data = event.data;
            if (!data || data.type !== "getcookies:cms-connected" || data.state !== connectState) return;
            var match = String(data.domainId || "").match(domainIdPattern);
            if (!match) return;
            $scope.$applyAsync(function () {
                vm.form.domainId = match[0].toLowerCase();
                save();
            });
        }

        $window.addEventListener("message", onMessage);
        $scope.$on("$destroy", function () {
            $window.removeEventListener("message", onMessage);
        });

        load();

        function apply(settings) {
            vm.settings = settings;
            vm.form = {
                domainId: settings.domainId || "",
                enableAutoBlocking: settings.enableAutoBlocking,
                enableUetConsentMode: settings.enableUetConsentMode
            };
            vm.status = null;
            if (settings.mode === "cloud") {
                $http.get(apiBase + "/status").then(function (response) {
                    vm.status = response.data;
                });
            }
        }

        function load() {
            vm.loading = true;
            $http.get(apiBase + "/settings")
                .then(function (response) {
                    apply(response.data);
                    var connected = takeCallbackDomainId();
                    if (connected) {
                        vm.form.domainId = connected;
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

        function save() {
            vm.saving = true;
            vm.fieldError = "";
            $http.put(apiBase + "/settings", {
                domainId: vm.form.domainId,
                enableAutoBlocking: vm.form.enableAutoBlocking,
                enableUetConsentMode: vm.form.enableUetConsentMode
            })
                .then(function (response) {
                    apply(response.data);
                    notificationsService.success("GetCookies", "Settings saved. They apply to the next page view.");
                })
                .catch(function (response) {
                    var errors = response.data && response.data.errors;
                    vm.fieldError = errors && errors.domainId ? errors.domainId[0] : "";
                    notificationsService.error("GetCookies", vm.fieldError || "Saving failed (HTTP " + response.status + ").");
                })
                .finally(function () {
                    vm.saving = false;
                });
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

        // The connect page redirects back with ?gc_connected_domain_id=...&gc_state=... when it
        // cannot message this window (popup blocked). Accept it only with our own state.
        function takeCallbackDomainId() {
            var params = new URLSearchParams($window.location.search);
            var match = String(params.get("gc_connected_domain_id") || "").match(domainIdPattern);
            if (!match || params.get("gc_state") !== connectState) return "";
            params.delete("gc_connected_domain_id");
            params.delete("gc_state");
            var query = params.toString();
            $window.history.replaceState({}, "", $window.location.pathname + (query ? "?" + query : "") + $window.location.hash);
            $window.sessionStorage.removeItem(stateKey);
            return match[0].toLowerCase();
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

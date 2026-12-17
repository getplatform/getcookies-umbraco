// GetCookies dashboard for the Umbraco 14-16 backoffice (web component, loaded from umbraco-package.json).
// Umbraco 10-13 use dashboard.html / dashboard.controller.js instead.
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import { html, css, nothing } from '@umbraco-cms/backoffice/external/lit';
import { UMB_AUTH_CONTEXT } from '@umbraco-cms/backoffice/auth';
import { UMB_NOTIFICATION_CONTEXT } from '@umbraco-cms/backoffice/notification';

const API_BASE = '/umbraco/management/api/v1/getcookies';
const CONNECT_ORIGIN = 'https://getcookies.co';
const STATE_KEY = 'getcookies_connect_state';
const DOMAIN_ID_PATTERN = /[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/i;

const SAMPLE_PREVIEW_COOKIES = [
    { name: '.AspNetCore.Antiforgery', domain: 'yoursite.com', category_label: 'Necessary', duration: 'Session', visible: true },
    { name: 'UMB_UCONTEXT', domain: 'yoursite.com', category_label: 'Necessary', duration: 'Session', visible: true },
    { name: '_ga', domain: '.yoursite.com', category_label: 'Analytics', duration: '2 years', visible: true },
    { name: '_fbp', domain: '.yoursite.com', category_label: 'Marketing', duration: '90 days', visible: false },
];

function extractDomainId(raw) {
    const match = String(raw || '').match(DOMAIN_ID_PATTERN);
    return match ? match[0].toLowerCase() : '';
}

function defaultAppearance() {
    return {
        theme: 'light',
        layout: 'box',
        position: 'bottom-left',
        primary_color: '#1976d2',
        background_color: '#ffffff',
        text_color: '#111827',
        button_color: '#1976d2',
        button_text_color: '#ffffff',
        border_radius: 8,
    };
}

function connectState() {
    const existing = window.sessionStorage.getItem(STATE_KEY);
    if (existing) return existing;
    const bytes = new Uint8Array(16);
    window.crypto.getRandomValues(bytes);
    const state = Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('');
    window.sessionStorage.setItem(STATE_KEY, state);
    return state;
}

export class GetCookiesDashboardElement extends UmbLitElement {
    static properties = {
        _loading: { state: true },
        _saving: { state: true },
        _studioBusy: { state: true },
        _matchingStyle: { state: true },
        _error: { state: true },
        _fieldError: { state: true },
        _fieldErrorToken: { state: true },
        _copiedSnippet: { state: true },
        _settings: { state: true },
        _form: { state: true },
        _status: { state: true },
        _pluginStatus: { state: true },
        _paletteSource: { state: true },
        _appearance: { state: true },
        _declarationLayout: { state: true },
        _cookies: { state: true },
        _cookieFilter: { state: true },
    };

    constructor() {
        super();
        this._loading = true;
        this._saving = false;
        this._studioBusy = false;
        this._matchingStyle = false;
        this._error = '';
        this._fieldError = '';
        this._fieldErrorToken = '';
        this._copiedSnippet = '';
        this._settings = null;
        this._form = { domainId: '', pluginToken: '', enableAutoBlocking: true, enableUetConsentMode: true };
        this._status = null;
        this._pluginStatus = null;
        this._paletteSource = 'page';
        this._appearance = defaultAppearance();
        this._declarationLayout = 'accordion';
        this._cookies = [];
        this._cookieFilter = '';
        this._state = connectState();
        this._authContext = undefined;
        this._notificationContext = undefined;
        this._onMessage = this._handleMessage.bind(this);

        this.consumeContext(UMB_NOTIFICATION_CONTEXT, (context) => {
            this._notificationContext = context;
        });
        this.consumeContext(UMB_AUTH_CONTEXT, (context) => {
            const first = !this._authContext;
            this._authContext = context;
            if (first) this._load();
        });
    }

    connectedCallback() {
        super.connectedCallback();
        window.addEventListener('message', this._onMessage);
    }

    disconnectedCallback() {
        window.removeEventListener('message', this._onMessage);
        super.disconnectedCallback();
    }

    async _token() {
        const context = this._authContext;
        if (!context) throw new Error('The backoffice is not signed in.');
        if (typeof context.getOpenApiConfiguration === 'function') {
            const config = context.getOpenApiConfiguration();
            if (config && typeof config.token === 'function') return config.token();
        }
        return context.getLatestToken();
    }

    async _request(method, path, body) {
        const headers = { Accept: 'application/json', Authorization: `Bearer ${await this._token()}` };
        if (body !== undefined) headers['Content-Type'] = 'application/json';
        const response = await fetch(`${API_BASE}${path}`, {
            method,
            headers,
            credentials: 'include',
            body: body === undefined ? undefined : JSON.stringify(body),
        });
        const data = await response.json().catch(() => null);
        if (!response.ok) {
            const error = new Error(`HTTP ${response.status}`);
            error.status = response.status;
            error.data = data;
            throw error;
        }
        return data;
    }

    _notify(color, message) {
        this._notificationContext?.peek(color, { data: { headline: 'GetCookies', message } });
    }

    _applyPluginStatus(pluginStatus) {
        this._pluginStatus = pluginStatus || null;
        if (!pluginStatus) {
            this._cookies = [];
            return;
        }
        if (pluginStatus.appearance) {
            this._appearance = { ...defaultAppearance(), ...pluginStatus.appearance };
        }
        if (pluginStatus.declaration && Array.isArray(pluginStatus.declaration.cookies)) {
            this._declarationLayout = pluginStatus.declaration.layout || 'accordion';
            this._cookies = pluginStatus.declaration.cookies.map((c) => ({ ...c }));
        } else if (pluginStatus.declaration_summary) {
            this._declarationLayout = pluginStatus.declaration_summary.layout || 'accordion';
            this._cookies = [];
        }
    }

    _apply(settings) {
        this._settings = settings;
        this._form = {
            domainId: settings.domainId || '',
            pluginToken: '',
            enableAutoBlocking: settings.enableAutoBlocking,
            enableUetConsentMode: settings.enableUetConsentMode,
        };
        this._status = null;
        this._pluginStatus = null;
        this._cookies = [];
        if (settings.mode === 'cloud') {
            this._request('GET', '/status')
                .then((status) => {
                    this._status = status;
                    this._applyPluginStatus(status && status.pluginStatus);
                })
                .catch(() => {
                    this._status = { reachable: false };
                });
        }
    }

    async _load() {
        this._loading = true;
        try {
            this._apply(await this._request('GET', '/settings'));
            const connected = this._takeCallbackConnect();
            if (connected && connected.domainId) {
                this._form = {
                    ...this._form,
                    domainId: connected.domainId,
                    pluginToken: connected.pluginToken || this._form.pluginToken,
                };
                await this._save();
            }
        } catch (error) {
            this._error = `Could not load the GetCookies settings (${error.message}).`;
        } finally {
            this._loading = false;
        }
    }

    async _save(explicitTokenOverride) {
        this._saving = true;
        this._fieldError = '';
        this._fieldErrorToken = '';
        const payload = {
            domainId: this._form.domainId,
            enableAutoBlocking: this._form.enableAutoBlocking,
            enableUetConsentMode: this._form.enableUetConsentMode,
        };
        if (explicitTokenOverride !== undefined) {
            payload.pluginToken = explicitTokenOverride;
        } else if (this._form.pluginToken && this._form.pluginToken.trim()) {
            payload.pluginToken = this._form.pluginToken.trim();
        }

        try {
            this._apply(await this._request('PUT', '/settings', payload));
            this._notify('positive', 'Settings saved. They apply to the next page view.');
        } catch (error) {
            const errors = error.data && error.data.errors;
            this._fieldError = errors && errors.domainId ? errors.domainId[0] : '';
            this._fieldErrorToken = errors && errors.pluginToken ? errors.pluginToken[0] : '';
            this._notify('danger', this._fieldError || this._fieldErrorToken || `Saving failed (${error.message}).`);
        } finally {
            this._saving = false;
        }
    }

    async _reset() {
        this._saving = true;
        try {
            this._apply(await this._request('DELETE', '/settings'));
            this._notify('positive', 'Saved settings removed; appsettings.json applies again.');
        } catch (error) {
            this._notify('danger', `Reset failed (${error.message}).`);
        } finally {
            this._saving = false;
        }
    }

    async _matchSiteStyle() {
        this._studioBusy = true;
        this._matchingStyle = true;
        try {
            const res = await this._request('POST', '/match-style', {
                url: `${window.location.origin}/`,
                paletteSource: this._paletteSource || 'page',
                apply: true,
            });
            if (res && res.appearance) {
                this._appearance = { ...defaultAppearance(), ...res.appearance };
            }
            this._notify('positive', '1-Click Design Match applied to your live cookie banner.');
        } catch (error) {
            const msg = (error.data && error.data.error) || `Match site design failed (${error.message}).`;
            this._notify('danger', msg);
        } finally {
            this._studioBusy = false;
            this._matchingStyle = false;
        }
    }

    async _saveAppearance() {
        this._studioBusy = true;
        try {
            const res = await this._request('PATCH', '/appearance', {
                layout: this._appearance.layout,
                position: this._appearance.position,
                border_radius: Number(this._appearance.border_radius || 0),
                primary_color: this._appearance.primary_color,
                background_color: this._appearance.background_color,
                text_color: this._appearance.text_color,
                button_color: this._appearance.button_color,
                button_text_color: this._appearance.button_text_color,
            });
            if (res && res.appearance) {
                this._appearance = { ...defaultAppearance(), ...res.appearance };
            }
            this._notify('positive', 'Banner appearance saved.');
        } catch (error) {
            const msg = (error.data && error.data.error) || `Saving appearance failed (${error.message}).`;
            this._notify('danger', msg);
        } finally {
            this._studioBusy = false;
        }
    }

    async _saveDeclaration() {
        this._studioBusy = true;
        const hiddenCookies = this._cookies
            .filter((c) => !c.visible)
            .map((c) => c.visibility_key || `${c.name}|${c.domain || ''}`);
        try {
            const res = await this._request('PUT', '/declaration', {
                enabled: true,
                layout: this._declarationLayout || 'accordion',
                hidden_cookies: hiddenCookies,
            });
            if (res && Array.isArray(res.cookies)) {
                this._cookies = res.cookies.map((c) => ({ ...c }));
            }
            this._notify('positive', 'Cookie Page updated and Umbraco cache refreshed.');
        } catch (error) {
            const msg = (error.data && error.data.error) || `Updating Cookie Page failed (${error.message}).`;
            this._notify('danger', msg);
        } finally {
            this._studioBusy = false;
        }
    }

    async _copySnippet(snippet) {
        try {
            await navigator.clipboard?.writeText(snippet);
        } catch {
            // Clipboard permission optional
        }
        this._copiedSnippet = snippet;
    }

    _takeCallbackConnect() {
        const params = new URLSearchParams(window.location.search);
        const domainId = extractDomainId(params.get('gc_connected_domain_id'));
        const pluginToken = String(params.get('gc_plugin_token') || '').trim();
        if (!domainId || params.get('gc_state') !== this._state) return null;
        params.delete('gc_connected_domain_id');
        params.delete('gc_plugin_token');
        params.delete('gc_state');
        const query = params.toString();
        window.history.replaceState({}, '', window.location.pathname + (query ? `?${query}` : '') + window.location.hash);
        window.sessionStorage.removeItem(STATE_KEY);
        return { domainId, pluginToken };
    }

    _handleMessage(event) {
        if (event.origin !== CONNECT_ORIGIN) return;
        const data = event.data;
        if (!data || data.type !== 'getcookies:cms-connected' || data.state !== this._state) return;
        const domainId = extractDomainId(data.domainId);
        if (!domainId) return;
        const pluginToken = String(data.pluginToken || '').trim();
        this._form = {
            ...this._form,
            domainId,
            pluginToken: pluginToken || this._form.pluginToken,
        };
        this._save();
    }

    _connect() {
        const qs = new URLSearchParams({
            platform: 'umbraco',
            site: `${window.location.origin}/`,
            callback: window.location.href.split('#')[0],
            state: this._state,
        });
        const url = `${CONNECT_ORIGIN}/connect-site?${qs.toString()}`;
        const popup = window.open(url, 'getcookies_connect', 'width=560,height=720,resizable=yes,scrollbars=yes');
        if (!popup) window.location.href = url;
    }

    _onSubmit(event) {
        event.preventDefault();
        this._save();
    }

    _modeTag() {
        switch (this._settings.mode) {
            case 'cloud':
                return html`<uui-tag color="positive">Connected to GetCookies</uui-tag>`;
            case 'standalone':
                return html`<uui-tag color="default">Free standalone banner</uui-tag>`;
            default:
                return html`<uui-tag color="danger">No banner printed</uui-tag>`;
        }
    }

    _filteredCookies() {
        const q = String(this._cookieFilter || '').trim().toLowerCase();
        if (!q) return this._cookies;
        return this._cookies.filter(
            (c) =>
                String(c.name || '').toLowerCase().includes(q) ||
                String(c.domain || '').toLowerCase().includes(q) ||
                String(c.category_label || c.category || '').toLowerCase().includes(q)
        );
    }

    _toggleCookie(cookie, visible) {
        const key = cookie.visibility_key || `${cookie.name}|${cookie.domain || ''}`;
        this._cookies = this._cookies.map((c) => {
            const cKey = c.visibility_key || `${c.name}|${c.domain || ''}`;
            return cKey === key ? { ...c, visible } : c;
        });
    }

    _renderPaidStudio() {
        const settings = this._settings;
        const ps = this._pluginStatus;
        if (!ps || !ps.paid_mode || settings.mode !== 'cloud') return nothing;

        const a = this._appearance;
        const filtered = this._filteredCookies();
        const visibleCount = this._cookies.filter((c) => c.visible).length;
        const widgetEditorUrl = (ps.urls && ps.urls.widget_editor) || `https://getcookies.co/domains/${encodeURIComponent(settings.domainId)}/widget`;
        const declEditorUrl = (ps.urls && ps.urls.declaration_editor) || `https://getcookies.co/domains/${encodeURIComponent(settings.domainId)}/cookie-declaration`;

        return html`
            <uui-box headline="Paid Mode Studio — Banner & Cookie Page Controls">
                <div slot="header-actions">
                    <uui-tag color="positive">Paid Mode Active · ${ps.plan_tier}</uui-tag>
                </div>

                <div class="studio-panel">
                    <div class="panel-header">
                        <h4>1-Click "Match My Site's Design"</h4>
                        <a class="link-btn" href=${widgetEditorUrl} target="_blank" rel="noopener">Open full visual editor ↗</a>
                    </div>
                    <p class="hint">Automatically extracts your Umbraco site's colors, typography, and corner radius and applies them to your live consent banner.</p>
                    <div class="actions">
                        <select class="native-select" .value=${this._paletteSource} @change=${(e) => (this._paletteSource = e.target.value)}>
                            <option value="page">Match from page palette</option>
                            <option value="logo">Match from site logo</option>
                        </select>
                        <uui-button
                            look="primary"
                            label=${this._matchingStyle ? 'Matching site design...' : "Match My Site's Design"}
                            .disabled=${this._studioBusy || !settings.hasPluginToken}
                            @click=${this._matchSiteStyle}
                        ></uui-button>
                    </div>
                    ${!settings.hasPluginToken
                        ? html`<p class="error">Save a Plugin API Token (or click Reconnect GetCookies) to edit Paid Mode controls.</p>`
                        : nothing}
                </div>

                <div class="studio-panel">
                    <h4>Banner Appearance Customizer</h4>
                    <div
                        class="banner-preview"
                        style="background:${a.background_color};color:${a.text_color};border-radius:${a.border_radius || 8}px;"
                    >
                        <div>
                            <strong>We value your privacy</strong>
                            <div class="preview-sub">Layout: ${a.layout} · Position: ${a.position}</div>
                        </div>
                        <span
                            class="preview-btn"
                            style="background:${a.button_color};color:${a.button_text_color};border-radius:${Math.max(4, (a.border_radius || 8) - 2)}px;"
                        >
                            Accept all
                        </span>
                    </div>

                    <div class="studio-grid">
                        <label class="field-label">
                            <span>Layout</span>
                            <select class="native-select" .value=${a.layout} @change=${(e) => (this._appearance = { ...a, layout: e.target.value })}>
                                <option value="box">Box</option>
                                <option value="banner">Banner</option>
                                <option value="bar">Bar</option>
                            </select>
                        </label>
                        <label class="field-label">
                            <span>Position</span>
                            <select class="native-select" .value=${a.position} @change=${(e) => (this._appearance = { ...a, position: e.target.value })}>
                                <option value="bottom-left">Bottom left</option>
                                <option value="bottom-right">Bottom right</option>
                                <option value="bottom-center">Bottom center</option>
                                <option value="top">Top</option>
                                <option value="center">Center</option>
                            </select>
                        </label>
                        <label class="field-label">
                            <span>Border radius (${a.border_radius}px)</span>
                            <input
                                class="native-input"
                                type="number"
                                min="0"
                                max="50"
                                .value=${String(a.border_radius ?? 8)}
                                @input=${(e) => (this._appearance = { ...a, border_radius: Number(e.target.value || 0) })}
                            />
                        </label>
                    </div>

                    <div class="studio-grid">
                        ${this._colorControl('Primary color', 'primary_color')}
                        ${this._colorControl('Background', 'background_color')}
                        ${this._colorControl('Text color', 'text_color')}
                        ${this._colorControl('Button color', 'button_color')}
                        ${this._colorControl('Button text', 'button_text_color')}
                    </div>

                    <div class="actions">
                        <uui-button
                            look="primary"
                            color="positive"
                            label="Save banner styling"
                            .disabled=${this._studioBusy || !settings.hasPluginToken}
                            @click=${this._saveAppearance}
                        ></uui-button>
                    </div>
                </div>

                <div class="studio-panel">
                    <div class="panel-header">
                        <h4>Dynamic Cookie Declaration & Per-Cookie Visibility</h4>
                        <a class="link-btn" href=${declEditorUrl} target="_blank" rel="noopener">Declaration editor ↗</a>
                    </div>
                    <p class="hint">
                        Select which detected cookies appear inside <code>@await Html.PartialAsync("_GetCookieDeclaration")</code> and
                        <code>&lt;get-cookie-declaration /&gt;</code>. Saving immediately refreshes Umbraco's server cache.
                    </p>
                    <div class="cookie-toolbar">
                        <div class="toolbar-inputs">
                            <select
                                class="native-select"
                                .value=${this._declarationLayout}
                                @change=${(e) => (this._declarationLayout = e.target.value)}
                            >
                                <option value="accordion">Layout: Accordion</option>
                                <option value="table">Layout: Table</option>
                                <option value="cards">Layout: Cards</option>
                                <option value="flat">Layout: Flat</option>
                            </select>
                            <input
                                class="native-input"
                                type="text"
                                placeholder="Filter cookies..."
                                .value=${this._cookieFilter}
                                @input=${(e) => (this._cookieFilter = e.target.value)}
                            />
                        </div>
                        <span class="cookie-counter">Showing ${visibleCount} of ${this._cookies.length} detected cookies</span>
                    </div>

                    ${this._cookies.length > 0
                        ? html`<div class="cookie-list">
                              ${filtered.map(
                                  (cookie) => html`
                                      <label class="cookie-row">
                                          <input
                                              type="checkbox"
                                              .checked=${Boolean(cookie.visible)}
                                              @change=${(e) => this._toggleCookie(cookie, e.target.checked)}
                                          />
                                          <div>
                                              <span class="cookie-name">${cookie.name}</span>
                                              <span class="cookie-meta"> · ${cookie.domain || 'first-party'} · ${cookie.category_label || cookie.category || 'uncategorized'}</span>
                                          </div>
                                          <span class="cookie-meta">${cookie.duration || 'Session'}</span>
                                      </label>
                                  `
                              )}
                          </div>`
                        : html`<p class="hint">No detected cookies returned yet. Run a scan or add a Plugin API Token with domain access.</p>`}

                    <div class="actions">
                        <uui-button
                            look="primary"
                            color="positive"
                            label="Save Cookie Page settings"
                            .disabled=${this._studioBusy || !settings.hasPluginToken}
                            @click=${this._saveDeclaration}
                        ></uui-button>
                    </div>
                </div>
            </uui-box>
        `;
    }

    _colorControl(label, field) {
        const val = this._appearance[field] || '#1976d2';
        return html`
            <div class="color-row">
                <span>${label}</span>
                <input
                    type="color"
                    .value=${val}
                    @input=${(e) => (this._appearance = { ...this._appearance, [field]: e.target.value })}
                />
                <input
                    class="native-input hex-input"
                    type="text"
                    .value=${val}
                    @input=${(e) => (this._appearance = { ...this._appearance, [field]: e.target.value })}
                />
            </div>
        `;
    }

    _renderFreePreview() {
        if (this._pluginStatus && this._pluginStatus.paid_mode) return nothing;
        const settings = this._settings;
        const ps = this._pluginStatus;
        const upgradeUrl =
            (ps && ps.urls && ps.urls.upgrade) ||
            (settings.domainId
                ? `https://getcookies.co/billing?domain=${encodeURIComponent(settings.domainId)}&utm_source=cms_plugin`
                : 'https://getcookies.co/pricing?utm_source=umbraco_plugin');

        const cookies =
            ps && ps.declaration && Array.isArray(ps.declaration.cookies) && ps.declaration.cookies.length > 0
                ? ps.declaration.cookies.slice(0, 6)
                : SAMPLE_PREVIEW_COOKIES;

        return html`
            <uui-box headline="Paid Mode Preview — Always-Updated Cookie Page & 1-Click Design Match">
                <div slot="header-actions">
                    <uui-tag color="warning">Paid Mode Feature (Starter+)</uui-tag>
                </div>
                <div class="locked-overlay">
                    <div class="panel-header">
                        <p class="hint" style="margin:0;">
                            Upgrade to unlock <strong>Always-Updated Cookie Page (<code>_GetCookieDeclaration</code>)</strong>,
                            <strong>Per-Cookie Visibility Selection</strong>, <strong>1-Click Match My Site's Design</strong>, and
                            <strong>Custom Banner Styling</strong>.
                        </p>
                        <uui-button
                            look="primary"
                            color="positive"
                            label="Activate Paid Mode on GetCookies.co →"
                            href=${upgradeUrl}
                            target="_blank"
                        ></uui-button>
                    </div>
                    <div class="studio-grid" style="margin-top:12px;">
                        <div class="studio-panel">
                            <h4>1-Click Match Site Design</h4>
                            <p class="hint">Extract your site's palette, font & radius in 1 click.</p>
                            <uui-button look="secondary" label="Match My Site's Design (Locked)" disabled></uui-button>
                        </div>
                        <div class="studio-panel">
                            <h4>Custom Banner Styling</h4>
                            <p class="hint">Full color, layout (box/banner/bar) & radius controls.</p>
                            <div style="display:flex;gap:6px;">
                                <span style="width:24px;height:24px;border-radius:6px;background:#1976d2;display:inline-block;"></span>
                                <span style="width:24px;height:24px;border-radius:6px;background:#ffffff;border:1px solid #d1d5db;display:inline-block;"></span>
                                <span style="width:24px;height:24px;border-radius:6px;background:#111827;display:inline-block;"></span>
                            </div>
                        </div>
                    </div>
                    <div class="studio-panel" style="margin-top:12px;">
                        <div class="panel-header">
                            <h4>Always-Updated Cookie Page & Per-Cookie Visibility</h4>
                            <span class="cookie-counter">${cookies.length} detected cookies preview</span>
                        </div>
                        <div class="cookie-list">
                            ${cookies.map(
                                (c) => html`
                                    <div class="cookie-row" style="cursor:not-allowed;">
                                        <input type="checkbox" .checked=${Boolean(c.visible)} disabled />
                                        <div>
                                            <span class="cookie-name">${c.name}</span>
                                            <span class="cookie-meta"> · ${c.domain || 'first-party'} · ${c.category_label || c.category || 'Necessary'}</span>
                                        </div>
                                        <span class="cookie-meta">${c.duration || 'Session'}</span>
                                    </div>
                                `
                            )}
                        </div>
                    </div>
                </div>
            </uui-box>
        `;
    }

    _renderStatus() {
        if (this._settings.mode !== 'cloud') return nothing;
        const domainPath = `https://app.getcookies.co/domains/${encodeURIComponent(this._settings.domainId)}`;
        const status = this._status;
        return html`
            <uui-box headline="Scan">
                ${status && status.reachable
                    ? html`<div class="stats">
                          <div><strong>${status.cookiesDetected ?? 0}</strong><span>Cookies detected</span></div>
                          <div>
                              <strong>${status.lastScan ? new Date(status.lastScan).toLocaleDateString() : 'Never'}</strong>
                              <span>Last scan</span>
                          </div>
                      </div>`
                    : status
                      ? html`<p>The GetCookies API did not return a cookie declaration for this domain ID.</p>`
                      : html`<uui-loader></uui-loader>`}
                <ul>
                    <li><a href="${domainPath}/scans" target="_blank" rel="noopener">Scan results</a></li>
                    <li><a href="https://app.getcookies.co/consent-logs" target="_blank" rel="noopener">Consent logs</a></li>
                    <li><a href="${domainPath}/widget" target="_blank" rel="noopener">Banner settings</a></li>
                </ul>
            </uui-box>
        `;
    }

    render() {
        if (this._loading) return html`<uui-loader-bar></uui-loader-bar>`;
        if (this._error) return html`<uui-box><p class="error">${this._error}</p></uui-box>`;
        if (!this._settings) return nothing;

        const settings = this._settings;
        const previewUrl = `${window.location.origin}/?getcookies_preview=1`;

        return html`
            <uui-box headline="GetCookies cookie consent">
                <div slot="header-actions">${this._modeTag()}</div>

                <div class="selling-banner">
                    <div>
                        <div class="selling-title">Always-Updated Legal Cookie List on Your Cookie Page</div>
                        <p class="selling-copy">
                            Publish an always-updated list of active cookies detected on your Umbraco site so your Cookie Policy stays legally compliant (GDPR & ePrivacy) automatically after every scan.
                        </p>
                        <div class="snippet-row">
                            <span class="snippet-pill">&lt;get-cookie-declaration /&gt;</span>
                            <uui-button
                                look="secondary"
                                label=${this._copiedSnippet === '<get-cookie-declaration />' ? 'Copied!' : 'Copy TagHelper'}
                                @click=${() => this._copySnippet('<get-cookie-declaration />')}
                            ></uui-button>
                            <uui-button
                                look="secondary"
                                label=${this._copiedSnippet === '@await Html.PartialAsync("_GetCookieDeclaration")' ? 'Copied!' : 'Copy Razor Partial'}
                                @click=${() => this._copySnippet('@await Html.PartialAsync("_GetCookieDeclaration")')}
                            ></uui-button>
                        </div>
                    </div>
                </div>

                ${settings.mode === 'standalone'
                    ? html`<p class="hint">
                          Without a domain ID the package prints a local GDPR and Google Consent Mode v2 banner with a small
                          "Powered by GetCookies" link. Connect a GetCookies account for cookie scans, consent logs, 1-Click Design Match and an always-updated Cookie Page.
                      </p>`
                    : nothing}
                <form @submit=${this._onSubmit}>
                    <uui-form-layout-item>
                        <uui-label slot="label" for="domain-id">Domain ID</uui-label>
                        <span slot="description">The UUID from your domain in the GetCookies dashboard. Empty: free standalone banner.</span>
                        <uui-input
                            id="domain-id"
                            label="Domain ID"
                            .value=${this._form.domainId}
                            placeholder="Empty: free standalone banner"
                            @input=${(event) => (this._form = { ...this._form, domainId: event.target.value })}
                        ></uui-input>
                        ${this._fieldError ? html`<p class="error">${this._fieldError}</p>` : nothing}
                    </uui-form-layout-item>

                    <uui-form-layout-item>
                        <uui-label slot="label" for="plugin-token">Plugin API Token (gcpat_... or olc_...)</uui-label>
                        <span slot="description">
                            ${settings.hasPluginToken
                                ? html`Active token: <code>${settings.pluginTokenPreview}</code> (source: ${settings.pluginTokenSource}).`
                                : html`Captured automatically by 1-Click Connect or paste a token for Paid Mode controls.`}
                        </span>
                        <uui-input
                            id="plugin-token"
                            type="password"
                            label="Plugin API Token"
                            .value=${this._form.pluginToken}
                            placeholder=${settings.hasPluginToken
                                ? `Saved (${settings.pluginTokenPreview}) — enter to replace`
                                : 'Captured by 1-Click Connect or paste gcpat_...'}
                            @input=${(event) => (this._form = { ...this._form, pluginToken: event.target.value })}
                        ></uui-input>
                        ${settings.pluginTokenSource === 'backoffice'
                            ? html`<uui-button look="placeholder" label="Clear saved token" @click=${() => this._save('')}></uui-button>`
                            : nothing}
                        ${this._fieldErrorToken ? html`<p class="error">${this._fieldErrorToken}</p>` : nothing}
                    </uui-form-layout-item>

                    <uui-form-layout-item>
                        <uui-toggle
                            label="Hold known trackers back until consent (automatic blocking)"
                            .checked=${this._form.enableAutoBlocking}
                            @change=${(event) => (this._form = { ...this._form, enableAutoBlocking: event.target.checked })}
                        ></uui-toggle>
                    </uui-form-layout-item>
                    <uui-form-layout-item>
                        <uui-toggle
                            label="Pass consent on to Microsoft UET Consent Mode"
                            .checked=${this._form.enableUetConsentMode}
                            @change=${(event) => (this._form = { ...this._form, enableUetConsentMode: event.target.checked })}
                        ></uui-toggle>
                    </uui-form-layout-item>
                    <div class="actions">
                        <uui-button type="submit" look="primary" color="positive" label="Save" .state=${this._saving ? 'waiting' : undefined}></uui-button>
                        <uui-button
                            look="secondary"
                            label=${settings.mode === 'cloud' ? 'Reconnect GetCookies (1-Click)' : 'Connect to GetCookies (1-Click)'}
                            @click=${this._connect}
                        ></uui-button>
                        <uui-button look="secondary" label="Preview banner" href=${previewUrl} target="_blank"></uui-button>
                        ${settings.source === 'backoffice'
                            ? html`<uui-button look="placeholder" label="Use appsettings.json instead" @click=${this._reset}></uui-button>`
                            : nothing}
                    </div>
                </form>
                <p class="hint">
                    ${settings.source === 'backoffice'
                        ? html`Saved ${settings.updatedAt ? new Date(settings.updatedAt).toLocaleString() : ''}${settings.updatedBy
                              ? ` by ${settings.updatedBy}`
                              : ''}. These values override the <code>GetCookie</code> section of appsettings.json.`
                        : html`Using the <code>GetCookie</code> section of appsettings.json. Saving here overrides it.`}
                </p>
            </uui-box>
            ${this._renderPaidStudio()}
            ${this._renderFreePreview()}
            ${this._renderStatus()}
            <uui-box headline="Layout">
                <p>
                    Put <code>@await Html.PartialAsync("_GetCookieHead")</code> (or <code>&lt;get-cookie-head /&gt;</code>) first in
                    <code>&lt;head&gt;</code>. It prints:
                </p>
                <pre>${settings.headScript}</pre>
                <p>
                    On your Cookie Policy page, add <code>&lt;get-cookie-declaration /&gt;</code> (or
                    <code>@await Html.PartialAsync("_GetCookieDeclaration")</code>) for your always-updated Cookie Page.
                </p>
                <p class="hint">
                    <a href="https://getcookies.co/help/umbraco-setup" target="_blank" rel="noopener">Umbraco setup guide</a> ·
                    <a href="mailto:support@getcookies.co">support@getcookies.co</a>
                </p>
            </uui-box>
        `;
    }

    static styles = css`
        :host {
            display: grid;
            gap: var(--uui-size-layout-1, 20px);
            padding: var(--uui-size-layout-1, 20px);
            max-width: 960px;
        }
        uui-box {
            border-radius: 14px;
            box-shadow: 0 1px 2px rgba(15, 23, 42, 0.05), 0 8px 24px -8px rgba(15, 23, 42, 0.08);
        }
        uui-input {
            width: 100%;
            max-width: 440px;
            font-family: ui-monospace, SFMono-Regular, Menlo, monospace;
        }
        uui-button {
            min-height: 40px;
            transition: transform 120ms ease;
        }
        uui-button:active {
            transform: scale(0.96);
        }
        .selling-banner {
            padding: 14px 16px;
            margin-bottom: 14px;
            border-radius: 10px;
            background: linear-gradient(135deg, #f0f9ff 0%, #eef2ff 100%);
            border: 1px solid #c7d2fe;
        }
        .selling-title {
            font-weight: 700;
            font-size: 14px;
            color: #1e1b4b;
            margin-bottom: 4px;
        }
        .selling-copy {
            margin: 0;
            font-size: 13px;
            color: #3730a3;
        }
        .snippet-row {
            display: flex;
            flex-wrap: wrap;
            align-items: center;
            gap: 8px;
            margin-top: 10px;
        }
        .snippet-pill {
            padding: 8px 12px;
            border-radius: 8px;
            background: #ffffff;
            border: 1px solid #c7d2fe;
            font-family: ui-monospace, SFMono-Regular, Menlo, monospace;
            font-size: 12px;
        }
        .studio-panel {
            background: #f9fafb;
            border: 1px solid #e5e7eb;
            border-radius: 10px;
            padding: 14px;
            margin-bottom: 14px;
        }
        .studio-panel h4 {
            margin: 0 0 8px 0;
            font-size: 14px;
            font-weight: 700;
        }
        .panel-header {
            display: flex;
            flex-wrap: wrap;
            align-items: center;
            justify-content: space-between;
            gap: 10px;
        }
        .studio-grid {
            display: grid;
            grid-template-columns: repeat(auto-fit, minmax(210px, 1fr));
            gap: 12px;
            margin: 12px 0;
        }
        .field-label {
            display: flex;
            flex-direction: column;
            gap: 4px;
            font-size: 12px;
            font-weight: 600;
        }
        .native-select,
        .native-input {
            min-height: 40px;
            padding: 0 10px;
            border: 1px solid #d1d5db;
            border-radius: 8px;
            background: #ffffff;
            font-size: 13px;
        }
        .color-row {
            display: flex;
            align-items: center;
            gap: 8px;
        }
        .color-row span {
            flex: 1 1 110px;
            font-size: 12px;
            font-weight: 600;
        }
        .color-row input[type='color'] {
            width: 40px;
            height: 40px;
            padding: 2px;
            border-radius: 8px;
            border: 1px solid #d1d5db;
            background: #ffffff;
            cursor: pointer;
        }
        .hex-input {
            width: 92px;
            font-family: ui-monospace, SFMono-Regular, Menlo, monospace;
        }
        .banner-preview {
            padding: 14px;
            border: 1px solid rgba(15, 23, 42, 0.12);
            box-shadow: 0 6px 18px -6px rgba(15, 23, 42, 0.16);
            margin: 12px 0;
            display: flex;
            flex-wrap: wrap;
            align-items: center;
            justify-content: space-between;
            gap: 12px;
        }
        .preview-sub {
            font-size: 12px;
            opacity: 0.85;
        }
        .preview-btn {
            padding: 8px 14px;
            font-size: 13px;
            font-weight: 600;
        }
        .cookie-toolbar {
            display: flex;
            flex-wrap: wrap;
            align-items: center;
            justify-content: space-between;
            gap: 10px;
            margin: 10px 0;
        }
        .toolbar-inputs {
            display: flex;
            flex-wrap: wrap;
            gap: 8px;
        }
        .cookie-counter {
            font-weight: 700;
            font-size: 13px;
            font-variant-numeric: tabular-nums;
            color: #1b264f;
        }
        .cookie-list {
            max-height: 300px;
            overflow-y: auto;
            border: 1px solid #e5e7eb;
            border-radius: 10px;
            background: #ffffff;
        }
        .cookie-row {
            display: grid;
            grid-template-columns: auto 1fr auto;
            align-items: center;
            gap: 12px;
            padding: 10px 14px;
            min-height: 44px;
            border-bottom: 1px solid #f3f4f6;
            cursor: pointer;
        }
        .cookie-row:last-child {
            border-bottom: none;
        }
        .cookie-name {
            font-family: ui-monospace, SFMono-Regular, Menlo, monospace;
            font-weight: 600;
            font-size: 13px;
        }
        .cookie-meta {
            font-size: 12px;
            color: #6b7280;
        }
        .locked-overlay {
            border: 1px dashed #cbd5e1;
            border-radius: 10px;
            padding: 14px;
            background: linear-gradient(180deg, #f8fafc 0%, #f1f5f9 100%);
        }
        .link-btn {
            font-size: 13px;
            font-weight: 600;
        }
        .actions {
            display: flex;
            flex-wrap: wrap;
            gap: var(--uui-size-space-3, 9px);
            margin-top: var(--uui-size-space-5, 18px);
        }
        .hint {
            color: var(--uui-color-text-alt, #515054);
            font-size: 13px;
        }
        .error {
            color: var(--uui-color-danger, #d42054);
        }
        .stats {
            display: grid;
            grid-template-columns: repeat(auto-fit, minmax(150px, 1fr));
            gap: var(--uui-size-space-5, 18px);
            margin-bottom: var(--uui-size-space-5, 18px);
        }
        .stats div {
            display: flex;
            flex-direction: column;
            align-items: center;
            padding: var(--uui-size-space-5, 18px);
            background: var(--uui-color-surface-alt, #f3f3f5);
            border-radius: 10px;
        }
        .stats strong {
            font-size: 24px;
            font-variant-numeric: tabular-nums;
        }
        .stats span {
            font-size: 12px;
            text-transform: uppercase;
            color: var(--uui-color-text-alt, #515054);
        }
        pre {
            background: var(--uui-color-surface-alt, #f3f3f5);
            padding: var(--uui-size-space-4, 12px);
            border-radius: 8px;
            white-space: pre-wrap;
            word-break: break-all;
            font-size: 12px;
        }
    `;
}

export default GetCookiesDashboardElement;

if (!customElements.get('getcookies-dashboard')) {
    customElements.define('getcookies-dashboard', GetCookiesDashboardElement);
}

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

function extractDomainId(raw) {
    const match = String(raw || '').match(DOMAIN_ID_PATTERN);
    return match ? match[0].toLowerCase() : '';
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
        _error: { state: true },
        _fieldError: { state: true },
        _settings: { state: true },
        _form: { state: true },
        _status: { state: true },
    };

    constructor() {
        super();
        this._loading = true;
        this._saving = false;
        this._error = '';
        this._fieldError = '';
        this._settings = null;
        this._form = { domainId: '', enableAutoBlocking: true, enableUetConsentMode: true };
        this._status = null;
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

    _apply(settings) {
        this._settings = settings;
        this._form = {
            domainId: settings.domainId || '',
            enableAutoBlocking: settings.enableAutoBlocking,
            enableUetConsentMode: settings.enableUetConsentMode,
        };
        this._status = null;
        if (settings.mode === 'cloud') {
            this._request('GET', '/status')
                .then((status) => {
                    this._status = status;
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
            const connected = this._takeCallbackDomainId();
            if (connected) {
                this._form = { ...this._form, domainId: connected };
                await this._save();
            }
        } catch (error) {
            this._error = `Could not load the GetCookies settings (${error.message}).`;
        } finally {
            this._loading = false;
        }
    }

    async _save() {
        this._saving = true;
        this._fieldError = '';
        try {
            this._apply(await this._request('PUT', '/settings', this._form));
            this._notify('positive', 'Settings saved. They apply to the next page view.');
        } catch (error) {
            const errors = error.data && error.data.errors;
            this._fieldError = errors && errors.domainId ? errors.domainId[0] : '';
            this._notify('danger', this._fieldError || `Saving failed (${error.message}).`);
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

    _takeCallbackDomainId() {
        const params = new URLSearchParams(window.location.search);
        const domainId = extractDomainId(params.get('gc_connected_domain_id'));
        if (!domainId || params.get('gc_state') !== this._state) return '';
        params.delete('gc_connected_domain_id');
        params.delete('gc_state');
        const query = params.toString();
        window.history.replaceState({}, '', window.location.pathname + (query ? `?${query}` : '') + window.location.hash);
        window.sessionStorage.removeItem(STATE_KEY);
        return domainId;
    }

    _handleMessage(event) {
        if (event.origin !== CONNECT_ORIGIN) return;
        const data = event.data;
        if (!data || data.type !== 'getcookies:cms-connected' || data.state !== this._state) return;
        const domainId = extractDomainId(data.domainId);
        if (!domainId) return;
        this._form = { ...this._form, domainId };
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

    _renderStatus() {
        if (this._settings.mode !== 'cloud') return nothing;
        const domainPath = `https://app.getcookies.co/domains/${encodeURIComponent(this._settings.domainId)}`;
        const status = this._status;
        return html`
            <uui-box headline="Scan">
                ${status && status.reachable
                    ? html`<div class="stats">
                          <div><strong>${status.cookiesDetected}</strong><span>Cookies detected</span></div>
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
                ${settings.mode === 'standalone'
                    ? html`<p class="hint">
                          Without a domain ID the package prints a local GDPR and Google Consent Mode v2 banner with a small
                          "Powered by GetCookies" link. Connect a GetCookies account for cookie scans, consent logs and banner
                          settings.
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
                            label=${settings.mode === 'cloud' ? 'Reconnect GetCookies' : 'Connect to GetCookies'}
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
            ${this._renderStatus()}
            <uui-box headline="Layout">
                <p>
                    Put <code>@await Html.PartialAsync("_GetCookieHead")</code> (or <code>&lt;get-cookie-head /&gt;</code>) first in
                    <code>&lt;head&gt;</code>. It prints:
                </p>
                <pre>${settings.headScript}</pre>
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
            max-width: 900px;
        }
        uui-input {
            width: 100%;
            max-width: 420px;
            font-family: ui-monospace, SFMono-Regular, Menlo, monospace;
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
            border-radius: var(--uui-border-radius, 3px);
        }
        .stats strong {
            font-size: 24px;
        }
        .stats span {
            font-size: 12px;
            text-transform: uppercase;
            color: var(--uui-color-text-alt, #515054);
        }
        pre {
            background: var(--uui-color-surface-alt, #f3f3f5);
            padding: var(--uui-size-space-4, 12px);
            border-radius: var(--uui-border-radius, 3px);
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

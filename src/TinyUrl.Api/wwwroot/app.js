(() => {
    'use strict';

    const POLL_MS = 4000;
    const HEALTH_MS = 30000;
    const MAX_LINKS = 20;
    const KEYS = { token: 'tinyurl_token', email: 'tinyurl_email', links: 'tinyurl_links' };

    const $ = (id) => document.getElementById(id);
    const el = {
        healthPill: $('healthPill'), sessionBox: $('sessionBox'), sessionEmail: $('sessionEmail'), logoutBtn: $('logoutBtn'),
        shortenForm: $('shortenForm'), longUrl: $('longUrl'), shortenBtn: $('shortenBtn'), formError: $('formError'),
        resultBox: $('resultBox'), shortLink: $('shortLink'), openLink: $('openLink'), copyBtn: $('copyBtn'),
        resultOriginal: $('resultOriginal'), copyStatus: $('copyStatus'),
        authDetails: $('authDetails'), authForm: $('authForm'), email: $('email'), password: $('password'), authError: $('authError'),
        livePill: $('livePill'), analyticsEmpty: $('analyticsEmpty'), analyticsNeedLogin: $('analyticsNeedLogin'),
        analyticsBody: $('analyticsBody'), activeCode: $('activeCode'),
        totalClicks: $('totalClicks'), last24h: $('last24h'), lastClick: $('lastClick'),
        refererList: $('refererList'), agentList: $('agentList'),
        linkList: $('linkList'), linksEmpty: $('linksEmpty'), clearLinksBtn: $('clearLinksBtn')
    };

    const store = {
        get(key) { try { return sessionStorage.getItem(key); } catch { return null; } },
        set(key, value) { try { sessionStorage.setItem(key, value); } catch { /* storage unavailable */ } },
        remove(key) { try { sessionStorage.removeItem(key); } catch { /* storage unavailable */ } }
    };

    let token = store.get(KEYS.token) || '';
    let userEmail = store.get(KEYS.email) || '';
    let links = loadLinks();
    let activeCode = '';
    let pollTimer = null;
    let statsInFlight = false;

    /* ---------- helpers ---------- */

    function loadLinks() {
        try {
            const parsed = JSON.parse(store.get(KEYS.links) || '[]');
            return Array.isArray(parsed)
                ? parsed.filter((l) => l && typeof l.code === 'string' && typeof l.url === 'string').slice(0, MAX_LINKS)
                : [];
        } catch { return []; }
    }

    function saveLinks() { store.set(KEYS.links, JSON.stringify(links)); }

    async function api(path, options = {}) {
        const headers = { Accept: 'application/json', ...(options.headers || {}) };
        if (options.body) headers['Content-Type'] = 'application/json';
        if (token && options.auth !== false) headers.Authorization = `Bearer ${token}`;
        const response = await fetch(path, { ...options, headers });
        let data = null;
        try { data = await response.json(); } catch { /* empty or non-JSON body */ }
        return { ok: response.ok, status: response.status, data, headers: response.headers };
    }

    function errorText(res, fallback) {
        if (res.status === 429) {
            const wait = Number.parseInt(res.headers.get('Retry-After') || '', 10);
            return Number.isFinite(wait) && wait > 0
                ? `Çok fazla istek gönderdin. ${wait} saniye sonra tekrar dene.`
                : 'Çok fazla istek gönderdin. Biraz bekleyip tekrar dene.';
        }
        if (res.status === 401) return 'Oturumun sona ermiş olabilir. Yeniden giriş yap.';
        if (res.status === 422) return (res.data && res.data.detail) || 'Bağlantı işlenemedi. Adresi kontrol et.';
        const detail = res.data && (res.data.detail || res.data.title);
        return detail || fallback;
    }

    function show(node, text) { node.textContent = text; node.hidden = !text; }

    function relativeTime(iso) {
        const t = new Date(iso).getTime();
        if (!Number.isFinite(t)) return 'Henüz yok';
        const sec = Math.max(0, Math.round((Date.now() - t) / 1000));
        if (sec < 10) return 'Az önce';
        if (sec < 60) return `${sec} saniye önce`;
        const min = Math.round(sec / 60);
        if (min < 60) return `${min} dakika önce`;
        const hr = Math.round(min / 60);
        if (hr < 24) return `${hr} saat önce`;
        return new Date(t).toLocaleString('tr-TR', { dateStyle: 'medium', timeStyle: 'short' });
    }

    function shortUrlFor(code) { return `${window.location.origin}/${code}`; }

    async function copyText(text) {
        try {
            await navigator.clipboard.writeText(text);
            el.copyStatus.textContent = `Kopyalandı: ${text}`;
            return true;
        } catch {
            el.copyStatus.textContent = 'Kopyalanamadı. Bağlantıyı elle seçip kopyala.';
            return false;
        }
    }

    function flashButton(button, text) {
        const original = button.dataset.label || button.textContent;
        button.dataset.label = original;
        button.textContent = text;
        window.setTimeout(() => { button.textContent = original; }, 1500);
    }

    /* ---------- health ---------- */

    async function checkHealth() {
        try {
            const res = await api('/health', { auth: false });
            el.healthPill.dataset.state = res.ok ? 'ok' : 'bad';
            el.healthPill.textContent = res.ok ? 'Sistem sağlıklı' : 'Sistem sorunlu';
        } catch {
            el.healthPill.dataset.state = 'bad';
            el.healthPill.textContent = 'Sunucuya ulaşılamıyor';
        }
    }

    /* ---------- session ---------- */

    function renderSession() {
        const loggedIn = Boolean(token);
        el.sessionBox.hidden = !loggedIn;
        el.sessionEmail.textContent = userEmail;
        el.authDetails.hidden = loggedIn;
    }

    async function handleAuth(event) {
        event.preventDefault();
        show(el.authError, '');
        const email = el.email.value.trim();
        const password = el.password.value;
        if (!email || !password) { show(el.authError, 'E-posta ve parola gerekli.'); return; }

        const body = JSON.stringify({ email, password });
        let res = await api('/api/auth/login', { method: 'POST', body, auth: false });
        if (!res.ok && res.status !== 429) {
            res = await api('/api/auth/register', { method: 'POST', body, auth: false });
        }
        if (res.ok && res.data && res.data.accessToken) {
            token = res.data.accessToken;
            userEmail = email;
            store.set(KEYS.token, token);
            store.set(KEYS.email, email);
            el.password.value = '';
            renderSession();
            renderAnalyticsState();
            if (activeCode) startPolling();
        } else {
            show(el.authError, errorText(res, 'Oturum açılamadı. Bilgilerini kontrol et.'));
        }
    }

    function logout() {
        token = '';
        userEmail = '';
        store.remove(KEYS.token);
        store.remove(KEYS.email);
        stopPolling();
        renderSession();
        renderAnalyticsState();
    }

    /* ---------- shorten ---------- */

    async function handleShorten(event) {
        event.preventDefault();
        show(el.formError, '');
        const originalUrl = el.longUrl.value.trim();
        if (!originalUrl) { show(el.formError, 'Bir bağlantı gir.'); el.longUrl.focus(); return; }

        el.shortenBtn.disabled = true;
        el.shortenBtn.textContent = 'Kısaltılıyor';
        try {
            const res = await api('/api/urls', { method: 'POST', body: JSON.stringify({ originalUrl }) });
            if (!res.ok || !res.data || !res.data.shortCode) {
                show(el.formError, errorText(res, 'Bağlantı kısaltılamadı. Adresin http:// veya https:// ile başladığından emin ol.'));
                return;
            }
            const code = res.data.shortCode;
            links = [{ code, url: originalUrl, createdAt: Date.now() }, ...links.filter((l) => l.code !== code)].slice(0, MAX_LINKS);
            saveLinks();
            showResult(code, originalUrl);
            renderLinks();
            selectLink(code);
        } catch {
            show(el.formError, 'Sunucuya ulaşılamadı. Bağlantını kontrol edip tekrar dene.');
        } finally {
            el.shortenBtn.disabled = false;
            el.shortenBtn.textContent = 'Kısalt';
        }
    }

    function showResult(code, originalUrl) {
        const full = shortUrlFor(code);
        el.shortLink.href = full;
        el.shortLink.textContent = full;
        el.openLink.href = full;
        el.resultOriginal.textContent = `Hedef: ${originalUrl}`;
        el.resultBox.hidden = false;
    }

    /* ---------- link list ---------- */

    function renderLinks() {
        el.linkList.replaceChildren();
        el.linksEmpty.hidden = links.length > 0;
        el.clearLinksBtn.hidden = links.length === 0;

        for (const link of links) {
            const li = document.createElement('li');
            li.className = 'link-item';

            const select = document.createElement('button');
            select.type = 'button';
            select.className = 'link-select';
            select.dataset.code = link.code;
            if (link.code === activeCode) select.setAttribute('aria-current', 'true');
            const code = document.createElement('span');
            code.className = 'link-code';
            code.textContent = `/${link.code}`;
            const url = document.createElement('span');
            url.className = 'link-url';
            url.textContent = link.url;
            select.append(code, url);

            const copy = document.createElement('button');
            copy.type = 'button';
            copy.className = 'btn link-copy';
            copy.dataset.copy = link.code;
            copy.textContent = 'Kopyala';
            copy.setAttribute('aria-label', `/${link.code} bağlantısını kopyala`);

            li.append(select, copy);
            el.linkList.appendChild(li);
        }
    }

    function selectLink(code) {
        activeCode = code;
        renderLinks();
        renderAnalyticsState();
        resetMetrics();
        startPolling();
    }

    /* ---------- analytics ---------- */

    function renderAnalyticsState() {
        const hasActive = Boolean(activeCode);
        el.analyticsEmpty.hidden = hasActive;
        el.analyticsNeedLogin.hidden = !(hasActive && !token);
        el.analyticsBody.hidden = !(hasActive && token);
        el.activeCode.textContent = hasActive ? `/${activeCode}` : '';
        setLive(hasActive && token ? 'live' : 'idle');
    }

    function setLive(state) {
        el.livePill.dataset.state = state === 'live' ? 'live' : 'idle';
        el.livePill.textContent = { live: 'Canlı', idle: 'Beklemede', paused: 'Duraklatıldı', error: 'Bağlantı sorunu' }[state] || 'Beklemede';
        if (state === 'error') el.livePill.dataset.state = 'bad';
    }

    function resetMetrics() {
        el.totalClicks.textContent = '0';
        el.last24h.textContent = '0';
        el.lastClick.textContent = 'Henüz yok';
        renderBars(el.refererList, []);
        renderBars(el.agentList, []);
    }

    function renderBars(list, items) {
        list.replaceChildren();
        const rows = (Array.isArray(items) ? items : [])
            .map((x) => ({ name: String(x && x.name != null && x.name !== '' ? x.name : 'Bilinmiyor'), count: Number(x && x.count) || 0 }))
            .filter((x) => x.count > 0);

        if (rows.length === 0) {
            const li = document.createElement('li');
            li.className = 'none';
            li.textContent = 'Henüz veri yok. Kısa linki yeni sekmede aç.';
            list.appendChild(li);
            return;
        }

        const max = Math.max(...rows.map((r) => r.count));
        for (const row of rows) {
            const li = document.createElement('li');
            li.className = 'bar-row';

            const meta = document.createElement('div');
            meta.className = 'bar-meta';
            const name = document.createElement('span');
            name.className = 'bar-name';
            name.textContent = row.name;
            name.title = row.name;
            const count = document.createElement('span');
            count.className = 'bar-count';
            count.textContent = String(row.count);
            meta.append(name, count);

            const track = document.createElement('div');
            track.className = 'bar-track';
            const fill = document.createElement('div');
            fill.className = 'bar-fill';
            fill.style.width = `${Math.max(4, Math.round((row.count / max) * 100))}%`;
            track.appendChild(fill);

            li.append(meta, track);
            list.appendChild(li);
        }
    }

    async function refreshStats() {
        if (!activeCode || !token || statsInFlight || document.hidden) return;
        statsInFlight = true;
        const codeAtStart = activeCode;
        try {
            const res = await api(`/api/urls/${encodeURIComponent(codeAtStart)}/analytics`);
            if (codeAtStart !== activeCode) return;
            if (res.status === 401) { logout(); show(el.authError, 'Oturumun sona erdi. Yeniden giriş yap.'); return; }
            if (!res.ok || !res.data) { setLive('error'); return; }
            const s = res.data;
            el.totalClicks.textContent = String(s.totalClicks ?? 0);
            el.last24h.textContent = String(s.last24HoursClicks ?? 0);
            el.lastClick.textContent = s.lastClickedAtUtc ? relativeTime(s.lastClickedAtUtc) : 'Henüz yok';
            renderBars(el.refererList, s.topReferers);
            renderBars(el.agentList, s.topUserAgents);
            setLive('live');
        } catch {
            setLive('error');
        } finally {
            statsInFlight = false;
        }
    }

    function startPolling() {
        stopPolling();
        if (!activeCode || !token) return;
        refreshStats();
        pollTimer = window.setInterval(refreshStats, POLL_MS);
    }

    function stopPolling() {
        if (pollTimer) { window.clearInterval(pollTimer); pollTimer = null; }
    }

    /* ---------- events ---------- */

    el.shortenForm.addEventListener('submit', handleShorten);
    el.authForm.addEventListener('submit', handleAuth);
    el.logoutBtn.addEventListener('click', logout);

    el.copyBtn.addEventListener('click', async () => {
        const ok = await copyText(el.shortLink.textContent);
        flashButton(el.copyBtn, ok ? 'Kopyalandı' : 'Kopyalanamadı');
    });

    el.linkList.addEventListener('click', async (event) => {
        const target = event.target instanceof Element ? event.target : null;
        if (!target) return;
        const copyBtn = target.closest('[data-copy]');
        if (copyBtn) {
            const ok = await copyText(shortUrlFor(copyBtn.dataset.copy));
            flashButton(copyBtn, ok ? 'Kopyalandı' : 'Hata');
            return;
        }
        const selectBtn = target.closest('[data-code]');
        if (selectBtn) {
            const link = links.find((l) => l.code === selectBtn.dataset.code);
            if (link) showResult(link.code, link.url);
            selectLink(selectBtn.dataset.code);
        }
    });

    el.clearLinksBtn.addEventListener('click', () => {
        links = [];
        saveLinks();
        activeCode = '';
        stopPolling();
        el.resultBox.hidden = true;
        renderLinks();
        renderAnalyticsState();
    });

    document.addEventListener('visibilitychange', () => {
        if (document.hidden) {
            stopPolling();
            if (activeCode && token) setLive('paused');
        } else if (activeCode && token) {
            setLive('live');
            startPolling();
        }
    });

    /* ---------- init ---------- */

    renderSession();
    renderLinks();
    renderAnalyticsState();
    checkHealth();
    window.setInterval(checkHealth, HEALTH_MS);
})();
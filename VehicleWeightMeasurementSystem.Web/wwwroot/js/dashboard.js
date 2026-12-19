(function () {
    'use strict';

    const MAX_CLIENT_ROWS = 1200;
    const pollInterval = 5000; // 5 seconds
    const HTML_ESCAPES = {
        '&': '&amp;',
        '<': '&lt;',
        '>': '&gt;',
        '"': '&quot;',
        "'": '&#39;'
    };

    const state = {
        rows: new Map(),
        sortKey: 'timestamp',
        sortDir: 'desc',
        search: '',
        violation: 'all',
        hls: null,
        camera: null,
        signalRConnection: null,
        signalRStarting: false,
        signalRRetryTimer: null,
        fallbackTimer: null,
        fallbackPollInFlight: false,
        cameraTimer: null,
        renderScheduled: false,
        lastRenderAt: 0
    };

    const els = {};

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', init);
    } else {
        init();
    }

    function init() {
        cacheElements();
        bindControls();
        updateSortIndicators();
        bootstrap();
        state.cameraTimer = window.setInterval(refreshCameraStatus, 3000);
    }

    function cacheElements() {
        els.tbody = document.getElementById('vehicleRows');
        els.search = document.getElementById('searchInput');
        els.violation = document.getElementById('violationFilter');
        els.visibleCount = document.getElementById('visibleCount');
        els.statTotal = document.getElementById('statTotal');
        els.statSpeed = document.getElementById('statSpeed');
        els.statWeight = document.getElementById('statWeight');
        els.dbChip = document.getElementById('dbChip');
        els.dbChipText = document.getElementById('dbChipText');
        els.cameraChip = document.getElementById('cameraChip');
        els.cameraChipText = document.getElementById('cameraChipText');
        els.signalrChip = document.getElementById('signalrChip');
        els.signalrChipText = document.getElementById('signalrChipText');
        els.lastUpdate = document.getElementById('lastUpdate');
        els.lastVehicle = document.getElementById('lastVehicle');
        els.pollInterval = document.getElementById('pollInterval');
        els.video = document.getElementById('cameraVideo');
        els.videoOverlay = document.getElementById('videoOverlay');
        els.videoOverlayText = document.getElementById('videoOverlayText');
        els.cameraHint = document.getElementById('cameraHint');
        els.cameraMessage = document.getElementById('cameraMessage');
        els.cameraReconnect = document.getElementById('cameraReconnect');
        els.antiforgery = document.querySelector('input[name="__RequestVerificationToken"]');
    }

    function bindControls() {
        document.querySelectorAll('th[data-sort]').forEach(function (th) {
            th.addEventListener('click', function () {
                const key = th.dataset.sort;
                if (!key) return;

                if (state.sortKey === key) {
                    state.sortDir = state.sortDir === 'asc' ? 'desc' : 'asc';
                } else {
                    state.sortKey = key;
                    state.sortDir = key === 'timestamp' ? 'desc' : 'asc';
                }

                updateSortIndicators();
                scheduleRender();
            });
        });

        if (els.search) {
            let timer = null;
            const applySearch = function () {
                state.search = normalizePlateForSearch(els.search.value);
                scheduleRender();
            };
            const scheduleSearch = function () {
                window.clearTimeout(timer);
                timer = window.setTimeout(applySearch, 120);
            };
            els.search.addEventListener('input', scheduleSearch);
            els.search.addEventListener('search', scheduleSearch);
        }

        if (els.violation) {
            els.violation.addEventListener('change', function () {
                state.violation = els.violation.value;
                scheduleRender();
            });
        }

        if (els.cameraReconnect) {
            els.cameraReconnect.addEventListener('click', onReconnectClick);
        }

        // Numbers/times are formatted with the Persian locale by the browser.
        window.addEventListener('beforeunload', function () {
            stopFallbackPolling();
            destroyHls();
            if (state.cameraTimer) {
                window.clearInterval(state.cameraTimer);
            }
            if (state.signalRConnection) {
                try { state.signalRConnection.stop(); } catch (ignored) { /* noop */ }
            }
        });
    }

    async function bootstrap() {
        await loadInitialRows();
        await startSignalR();
        await refreshCameraStatus();
    }

    async function loadInitialRows() {
        try {
            const response = await fetch('/api/vehicles/latest?count=300', { cache: 'no-store' });
            if (!response.ok) {
                throw new Error('HTTP ' + response.status);
            }

            const rows = await response.json();
            if (Array.isArray(rows) && rows.length > 0) {
                replaceRows(rows);
            }
        } catch (error) {
            console.warn('Initial vehicle load failed', error);
        }
    }

    /* ---------------------------------------------------------------- data */

    function replaceRows(rows) {
        state.rows.clear();
        upsertRows(rows, false);
        scheduleRender();
    }

    function upsertRows(rows, trim) {
        if (!Array.isArray(rows)) {
            return;
        }

        rows.forEach(function (row) {
            if (!row || typeof row.id !== 'number') {
                return;
            }
            state.rows.set(row.id, row);
        });

        if (trim !== false) {
            trimRows();
        }

        scheduleRender();
    }

    function trimRows() {
        if (state.rows.size <= MAX_CLIENT_ROWS) {
            return;
        }

        const sorted = Array.from(state.rows.values()).sort(function (a, b) {
            return timestampOf(b) - timestampOf(a) || b.id - a.id;
        });

        const keep = new Set(sorted.slice(0, MAX_CLIENT_ROWS).map(function (row) {
            return row.id;
        }));

        Array.from(state.rows.keys()).forEach(function (id) {
            if (!keep.has(id)) {
                state.rows.delete(id);
            }
        });
    }

    function timestampOf(row) {
        const value = new Date(row.timestamp).getTime();
        return Number.isNaN(value) ? 0 : value;
    }

    function violationRank(row) {
        if (row.speedViolation && row.weightViolation) return 3;
        if (row.speedViolation) return 2;
        if (row.weightViolation) return 1;
        return 0;
    }

    function matchesFilters(row) {
        if (state.violation === 'speed' && !row.speedViolation) return false;
        if (state.violation === 'weight' && !row.weightViolation) return false;
        if (state.violation === 'none' && (row.speedViolation || row.weightViolation)) return false;

        if (state.search) {
            const keys = plateSearchKeys(row.plateNumber);
            if (keys[0].indexOf(state.search) === -1 && keys[1].indexOf(state.search) === -1) {
                return false;
            }
        }

        return true;
    }

    function compareRows(a, b) {
        let av;
        let bv;

        switch (state.sortKey) {
            case 'timestamp':
                av = timestampOf(a);
                bv = timestampOf(b);
                break;
            case 'plate':
                av = a.plateNumber || '';
                bv = b.plateNumber || '';
                break;
            case 'violation':
                av = violationRank(a);
                bv = violationRank(b);
                break;
            default:
                av = a[state.sortKey];
                bv = b[state.sortKey];
                break;
        }

        let comparison;
        if (typeof av === 'string' || typeof bv === 'string') {
            comparison = String(av == null ? '' : av)
                .localeCompare(String(bv == null ? '' : bv), 'fa');
        } else {
            comparison = (Number(av) || 0) - (Number(bv) || 0);
        }

        if (comparison === 0) {
            comparison = a.id - b.id;
        }

        return state.sortDir === 'asc' ? comparison : -comparison;
    }

    function scheduleRender() {
        if (state.renderScheduled) {
            return;
        }

        state.renderScheduled = true;
        const elapsed = Date.now() - state.lastRenderAt;
        const delay = Math.max(0, 120 - elapsed);

        window.setTimeout(function () {
            state.renderScheduled = false;
            state.lastRenderAt = Date.now();
            renderRows();
        }, delay);
    }

    function renderRows() {
        if (!els.tbody) {
            return;
        }

        const rows = Array.from(state.rows.values())
            .filter(matchesFilters)
            .sort(compareRows);

        const emptyMessage = state.rows.size === 0
            ? 'در انتظار دریافت داده از پایگاه داده...'
            : 'هیچ رکوردی مطابق جستجو یا فیلتر یافت نشد.';

        els.tbody.innerHTML = rows.length > 0
            ? rows.map(rowHtml).join('')
            : emptyRowHtml(emptyMessage);

        if (els.visibleCount) {
            els.visibleCount.textContent = formatInt(rows.length);
        }

        updateStats();
    }

    function rowHtml(row) {
        const rowClass = row.speedViolation && row.weightViolation
            ? 'row-both'
            : row.speedViolation
                ? 'row-speed'
                : row.weightViolation
                    ? 'row-weight'
                    : '';

        const maxAxle = formatNumber(row.maxAxleWeight, 0);
        const axleTitle = 'حداکثر وزن محور: ' + maxAxle + ' kg | محور اضافه‌بار: ' + formatInt(row.overweightAxleCount);

        return '<tr class="' + rowClass + '" data-id="' + row.id + '">' +
            '<td class="nowrap">' + formatTime(row.timestamp) + '</td>' +
            '<td class="plate">' + escapeHtml(normalizePlate(row.plateNumber) || '—') + '</td>' +
            '<td class="num">' + formatNumber(row.speed, 1) + '</td>' +
            '<td class="num">' + formatNumber(row.grossWeight, 0) + '</td>' +
            '<td class="num">' + formatNumber(row.standardWeight, 0) + '</td>' +
            '<td class="num">' + (Number(row.totalOverWeight) > 0 ? formatNumber(row.totalOverWeight, 0) : '—') + '</td>' +
            '<td class="num" title="' + escapeHtml(axleTitle) + '">' + formatInt(row.axleCount) + '</td>' +
            '<td class="codes">' + escapeHtml(row.crimeCodes || '—') + '</td>' +
            '<td class="badges">' + badges(row) + '</td>' +
            '</tr>';
    }

    function emptyRowHtml(message) {
        return '<tr class="empty-row"><td colspan="9">' + escapeHtml(message) + '</td></tr>';
    }

    function badges(row) {
        const result = [];

        if (row.speedViolation) {
            result.push('<span class="badge badge-speed">سرعت</span>');
        }
        if (row.weightViolation) {
            result.push('<span class="badge badge-weight">وزن</span>');
        }
        if (!row.speedViolation && !row.weightViolation) {
            result.push('<span class="badge badge-ok">سالم</span>');
        }

        return result.join('');
    }

    function updateStats() {
        let speed = 0;
        let weight = 0;

        state.rows.forEach(function (row) {
            if (row.speedViolation) speed++;
            if (row.weightViolation) weight++;
        });

        setText(els.statTotal, formatInt(state.rows.size));
        setText(els.statSpeed, formatInt(speed));
        setText(els.statWeight, formatInt(weight));
    }

    function updateSortIndicators() {
        document.querySelectorAll('th[data-sort]').forEach(function (th) {
            th.removeAttribute('data-dir');
            th.removeAttribute('aria-sort');

            if (th.dataset.sort === state.sortKey) {
                th.dataset.dir = state.sortDir;
                th.setAttribute('aria-sort', state.sortDir === 'asc' ? 'ascending' : 'descending');
            }
        });
    }

    /* -------------------------------------------------------------- SignalR */

    async function startSignalR() {
        if (!window.signalR) {
            setSignalR(false, 'SignalR در دسترس نیست');
            startFallbackPolling();
            return;
        }

        if (state.signalRStarting) {
            return;
        }

        if (state.signalRConnection &&
            state.signalRConnection.state === window.signalR.HubConnectionState.Connected) {
            return;
        }

        state.signalRStarting = true;

        const connection = new window.signalR.HubConnectionBuilder()
            .withUrl('/hubs/vehicles')
            .withAutomaticReconnect([0, 1000, 3000, 5000, 10000])
            .configureLogging(window.signalR.LogLevel.Warning)
            .build();

        connection.on('Snapshot', function (rows) {
            replaceRows(rows);
            setSignalR(true, 'اتصال زنده');
        });

        connection.on('VehiclesUpdated', function (rows) {
            upsertRows(rows, true);
        });

        connection.on('StatusUpdated', function (status) {
            applyVehicleStatus(status);
        });

        connection.onreconnecting(function () {
            setSignalR(false, 'اتصال مجدد...');
        });

        connection.onreconnected(function () {
            stopFallbackPolling();
            setSignalR(true, 'اتصال زنده');
            refreshCameraStatus();
        });

        connection.onclose(function () {
            setSignalR(false, 'قطع شد');
            startFallbackPolling();
            scheduleSignalRRetry();
        });

        try {
            await connection.start();
            state.signalRConnection = connection;
            stopFallbackPolling();
            setSignalR(true, 'اتصال زنده');
        } catch (error) {
            console.warn('SignalR connection failed', error);
            setSignalR(false, 'اتصال برقرار نشد');
            startFallbackPolling();
            scheduleSignalRRetry();
        } finally {
            state.signalRStarting = false;
        }
    }

    function scheduleSignalRRetry() {
        if (state.signalRRetryTimer) {
            return;
        }

        state.signalRRetryTimer = window.setTimeout(function () {
            state.signalRRetryTimer = null;
            startSignalR();
        }, 8000);
    }

    function setSignalR(connected, text) {
        if (els.signalrChip) {
            els.signalrChip.classList.remove('online', 'offline', 'warn');
            els.signalrChip.classList.add(connected ? 'online' : 'warn');
        }

        setText(els.signalrChipText, text);
    }

    function startFallbackPolling() {
        if (state.fallbackTimer) {
            return;
        }

        const poll = async function () {
            if (state.fallbackPollInFlight) {
                return;
            }
            state.fallbackPollInFlight = true;
            try {
                const responses = await Promise.all([
                    fetch('/api/vehicles/latest?count=500', { cache: 'no-store' }),
                    fetch('/api/vehicles/status', { cache: 'no-store' })
                ]);

                if (responses[0].ok) {
                    replaceRows(await responses[0].json());
                }
                if (responses[1].ok) {
                    applyVehicleStatus(await responses[1].json());
                }
            } catch (error) {
                console.warn('Fallback polling failed', error);
            } finally {
                state.fallbackPollInFlight = false;
            }
        };

        poll();
        state.fallbackTimer = window.setInterval(poll, pollInterval);
    }

    function stopFallbackPolling() {
        if (state.fallbackTimer) {
            window.clearInterval(state.fallbackTimer);
            state.fallbackTimer = null;
        }
    }

    function applyVehicleStatus(status) {
        if (!status) {
            return;
        }

        if (els.dbChip) {
            els.dbChip.classList.remove('online', 'offline');
            els.dbChip.classList.add(status.databaseOnline ? 'online' : 'offline');
            els.dbChip.title = status.databaseError || '';
        }

        setText(els.dbChipText, status.databaseOnline ? 'پایگاه داده متصل' : 'پایگاه داده قطع');
        setText(els.lastUpdate, formatTime(status.lastSuccessAt));
        setText(els.lastVehicle, formatTime(status.lastVehicleAt));

        if (els.pollInterval) {
            const seconds = status.pollIntervalMs ? status.pollIntervalMs / 1000 : pollInterval / 1000;
            els.pollInterval.textContent = formatNumber(seconds, 1) + ' ثانیه';
        }
    }

    /* --------------------------------------------------------------- camera */

    async function refreshCameraStatus() {
        try {
            const response = await fetch('/camera/status', { cache: 'no-store' });
            if (!response.ok) {
                throw new Error('HTTP ' + response.status);
            }

            applyCameraStatus(await response.json());
        } catch (error) {
            console.warn('Camera status failed', error);
            if (els.cameraChip) {
                els.cameraChip.classList.remove('online', 'offline', 'warn');
                els.cameraChip.classList.add('warn');
            }
            setText(els.cameraChipText, 'وضعیت دوربین نامشخص');
        }
    }

    function applyCameraStatus(status) {
        if (!status) {
            return;
        }

        state.camera = status;

        if (els.cameraChip) {
            els.cameraChip.classList.remove('online', 'offline', 'warn');

            if (!status.enabled) {
                els.cameraChip.classList.add('offline');
            } else if (status.state === 'streaming') {
                els.cameraChip.classList.add('online');
            } else if (status.state === 'connecting' || status.state === 'reconnecting') {
                els.cameraChip.classList.add('warn');
            } else {
                els.cameraChip.classList.add('offline');
            }
        }

        setText(els.cameraChipText, cameraLabel(status));
        setText(els.cameraMessage, status.message || '');

        if (els.cameraReconnect) {
            els.cameraReconnect.disabled = !status.enabled;
        }

        if (status.state === 'streaming') {
            hideOverlay();
            ensureVideo(status);
        } else {
            destroyHls();
            showOverlay(
                status.message || 'دوربین در دسترس نیست',
                status.lastError || cameraHint(status)
            );
        }
    }

    function cameraLabel(status) {
        if (!status.enabled) {
            return 'دوربین غیرفعال';
        }

        switch (status.state) {
            case 'streaming': return 'دوربین متصل';
            case 'connecting': return 'در حال اتصال';
            case 'reconnecting': return 'اتصال مجدد';
            case 'no-credentials': return 'نیازمند رمز دوربین';
            case 'ffmpeg-missing': return 'FFmpeg یافت نشد';
            case 'error': return 'خطای دوربین';
            case 'disabled': return 'دوربین غیرفعال';
            default: return 'وضعیت دوربین';
        }
    }

    function cameraHint(status) {
        switch (status.state) {
            case 'ffmpeg-missing':
                return 'FFmpeg روی سرور نصب نیست. آن را نصب کنید یا مسیر Camera:FfmpegPath را تنظیم کنید.';
            case 'no-credentials':
                return 'رمز دوربین را با User Secrets یا متغیر محیطی Camera__Password تنظیم کنید.';
            case 'disabled':
                return 'برای فعال‌سازی، Camera:Enabled را true کنید.';
            default:
                return status.lastError || '';
        }
    }

    function ensureVideo(status) {
        const video = els.video;
        if (!video) {
            return;
        }

        if (video.dataset.streaming === '1') {
            return;
        }

        const baseUrl = status.streamUrl || video.dataset.streamUrl || '/camera/hls/index.m3u8';
        const url = baseUrl + '?t=' + Date.now();
        video.dataset.streaming = '1';

        if (window.Hls && window.Hls.isSupported()) {
            destroyHlsInstanceOnly();

            const hls = new window.Hls({
                lowLatencyMode: true,
                backBufferLength: 30,
                liveDurationInfinity: true,
                maxLiveSyncPlaybackRate: 1.5
            });

            hls.loadSource(url);
            hls.attachMedia(video);

            hls.on(window.Hls.Events.MANIFEST_PARSED, function () {
                video.play().catch(function () { /* autoplay may be blocked until user interaction */ });
            });

            hls.on(window.Hls.Events.ERROR, function (_, data) {
                if (!data || !data.fatal) {
                    return;
                }

                if (data.type === window.Hls.ErrorTypes.NETWORK_ERROR) {
                    hls.startLoad();
                    return;
                }

                if (data.type === window.Hls.ErrorTypes.MEDIA_ERROR) {
                    hls.recoverMediaError();
                    return;
                }

                destroyHls();
                showOverlay('خطا در پخش زنده دوربین', 'در حال تلاش مجدد...');
            });

            state.hls = hls;
            return;
        }

        if (video.canPlayType('application/vnd.apple.mpegurl')) {
            video.src = url;
            video.play().catch(function () { /* noop */ });
            return;
        }

        video.dataset.streaming = '0';
        showOverlay(
            'مرورگر شما از پخش HLS پشتیبانی نمی‌کند.',
            'از Chrome، Edge یا Safari جدید استفاده کنید.'
        );
    }

    function destroyHlsInstanceOnly() {
        if (state.hls) {
            try {
                state.hls.destroy();
            } catch (ignored) {
                /* noop */
            }
            state.hls = null;
        }
    }

    function destroyHls() {
        destroyHlsInstanceOnly();

        const video = els.video;
        if (!video) {
            return;
        }

        if (video.dataset.streaming === '1') {
            try {
                video.pause();
            } catch (ignored) {
                /* noop */
            }
            video.removeAttribute('src');
            try {
                video.load();
            } catch (ignored) {
                /* noop */
            }
        }

        video.dataset.streaming = '0';
    }

    function showOverlay(message, hint) {
        if (els.videoOverlay) {
            els.videoOverlay.classList.remove('hidden');
        }
        setText(els.videoOverlayText, message || 'در انتظار اتصال دوربین...');
        setText(els.cameraHint, hint || '');
    }

    function hideOverlay() {
        if (els.videoOverlay) {
            els.videoOverlay.classList.add('hidden');
        }
    }

    async function onReconnectClick() {
        if (!els.cameraReconnect) {
            return;
        }

        els.cameraReconnect.disabled = true;

        try {
            const token = els.antiforgery ? els.antiforgery.value : '';
            const response = await fetch('/camera/reconnect', {
                method: 'POST',
                headers: token ? { 'RequestVerificationToken': token } : {}
            });

            if (response.ok) {
                applyCameraStatus(await response.json());
            }
        } catch (error) {
            console.warn('Camera reconnect failed', error);
        } finally {
            window.setTimeout(function () {
                if (els.cameraReconnect) {
                    els.cameraReconnect.disabled = false;
                }
            }, 1200);
        }
    }

    /* -------------------------------------------------------------- helpers */

    const PERSIAN_DIGITS = '\u06F0\u06F1\u06F2\u06F3\u06F4\u06F5\u06F6\u06F7\u06F8\u06F9';

    function normalizePlateCharacters(value) {
        return String(value == null ? '' : value)
            // Strip bidi controls, zero-width characters, BOM, tatweel and Arabic diacritics.
            .replace(/[\u061C\u200B-\u200F\u202A-\u202E\u2060\u2066-\u2069\uFEFF\u0640\u064B-\u065F\u0670]/g, '')
            // English and Arabic-Indic digits -> Persian digits.
            .replace(/[0-9]/g, function (digit) {
                return PERSIAN_DIGITS.charAt(digit.charCodeAt(0) - 0x30);
            })
            .replace(/[\u0660-\u0669]/g, function (digit) {
                return PERSIAN_DIGITS.charAt(digit.charCodeAt(0) - 0x0660);
            })
            // Arabic letter variants -> Persian forms.
            .replace(/\u064A/g, '\u06CC') // ي -> ی
            .replace(/\u0649/g, '\u06CC') // ى -> ی
            .replace(/\u0643/g, '\u06A9') // ك -> ک
            .replace(/\u0629/g, '\u0647'); // ة -> ه
    }

    // Display form: keeps the meaningful plate components separated by single spaces.
    function normalizePlate(value) {
        return normalizePlateCharacters(value)
            .replace(/\s+/g, ' ')
            .trim();
    }

    function plateSearchTokens(value) {
        return normalizePlateCharacters(value)
            .toLowerCase()
            .replace(/iran/g, '\u0627\u06CC\u0631\u0627\u0646')
            .split(/\s+/)
            .filter(Boolean);
    }

    // Search form: comparison-friendly key. Spaces are ignored so partial queries
    // can span adjacent plate components, e.g. "ع ۹۸" matches "۶۸ ایران ۱۱۴ ع ۹۸".
    function normalizePlateForSearch(value) {
        return plateSearchTokens(value).join('');
    }

    // Users may enter plate components in either display order or right-to-left
    // reading order, so search against both compact component orders.
    function plateSearchKeys(value) {
        const tokens = plateSearchTokens(value);
        return [
            tokens.join(''),
            tokens.slice().reverse().join('')
        ];
    }

    function formatInt(value) {
        if (value === null || value === undefined || Number.isNaN(Number(value))) {
            return '—';
        }

        return Number(value).toLocaleString('fa-IR', { maximumFractionDigits: 0 });
    }

    function formatNumber(value, digits) {
        if (value === null || value === undefined || value === '' || Number.isNaN(Number(value))) {
            return '—';
        }

        return Number(value).toLocaleString('fa-IR', {
            maximumFractionDigits: digits
        });
    }

    function formatTime(value) {
        if (!value) {
            return '—';
        }

        const date = new Date(value);
        if (Number.isNaN(date.getTime())) {
            return '—';
        }

        return date.toLocaleString('fa-IR', {
            year: 'numeric',
            month: '2-digit',
            day: '2-digit',
            hour: '2-digit',
            minute: '2-digit',
            second: '2-digit',
            hour12: false
        });
    }

    function escapeHtml(value) {
        return String(value == null ? '' : value).replace(/[&<>"']/g, function (character) {
            return HTML_ESCAPES[character];
        });
    }

    function setText(element, value) {
        if (element) {
            element.textContent = value == null ? '' : value;
        }
    }
})();

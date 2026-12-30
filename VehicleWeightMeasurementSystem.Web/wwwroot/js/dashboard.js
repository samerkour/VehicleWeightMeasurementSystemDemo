(function () {
    'use strict';

    const plateSearch = window.IranianPlateSearch;
    const pollInterval = 5000; // 5 seconds
    const IMAGE_MESSAGES = {
        noImage: 'تصویری برای این خودرو ثبت نشده است.',
        unavailable: 'فایل تصویر این خودرو در دسترس نیست.',
        serverError: 'خطا در دریافت تصویر خودرو.',
        networkError: 'خطا در ارتباط با سرور برای دریافت تصویر خودرو.'
    };
    const AXLE_MESSAGES = {
        empty: 'اطلاعات محوری برای این خودرو ثبت نشده است.',
        notFound: 'خودروی مورد نظر یافت نشد.',
        invalidId: 'شناسه خودرو نامعتبر است.',
        serverError: 'خطا در دریافت اطلاعات محورها؛ لطفاً دوباره تلاش کنید.',
        networkError: 'خطا در ارتباط با سرور برای دریافت اطلاعات محورها.',
        invalidResponse: 'پاسخ نامعتبر از سرور دریافت شد؛ لطفاً دوباره تلاش کنید.'
    };
    const SORT_KEYS = {
        timestamp: 'timestamp',
        time: 'timestamp',
        date: 'timestamp',
        plate: 'plate',
        platenumber: 'plate',
        speed: 'speed',
        grossweight: 'grossWeight',
        totalweight: 'grossWeight',
        weight: 'grossWeight',
        allowedweight: 'standardWeight',
        standardweight: 'standardWeight',
        maxallowedweight: 'standardWeight',
        overweight: 'totalOverWeight',
        totaloverweight: 'totalOverWeight',
        excessweight: 'totalOverWeight',
        axlecount: 'axleCount',
        axles: 'axleCount',
        crimecodes: 'crimeCodes',
        codes: 'crimeCodes',
        violation: 'violation',
        violationstatus: 'violation'
    };
    const HTML_ESCAPES = {
        '&': '&amp;',
        '<': '&lt;',
        '>': '&gt;',
        '"': '&quot;',
        "'": '&#39;'
    };

    const state = {
        page: 1,
        pageSize: 25,
        totalCount: 0,
        totalPages: 0,
        dayTotal: 0,
        daySpeed: 0,
        dayWeight: 0,
        sortKey: 'timestamp',
        sortDir: 'desc',
        search: { part1: '', letter: '', part2: '', part3: '' },
        violation: 'all',
        loading: false,
        requestSeq: 0,
        pageAbort: null,
        refreshTimer: null,
        refreshQueued: false,
        hls: null,
        camera: null,
        signalRConnection: null,
        signalRStarting: false,
        signalRRetryTimer: null,
        fallbackTimer: null,
        fallbackPollInFlight: false,
        cameraTimer: null,
        imageRequestId: 0,
        imageAbort: null,
        imageObjectUrl: null,
        imageLastFocus: null,
        axleRequestId: 0,
        axleAbort: null,
        axleLastFocus: null
    };

    const els = {};

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', init);
    } else {
        init();
    }

    function init() {
        cacheElements();
        readInitialState();
        bindControls();
        updateSortIndicators();
        updatePager();
        bootstrap();
        state.cameraTimer = window.setInterval(refreshCameraStatus, 3000);
    }

    function cacheElements() {
        els.page = document.getElementById('dashboardPage');
        els.tbody = document.getElementById('vehicleRows');
        els.tableWrap = document.getElementById('dashboardTableWrap');
        els.pageError = document.getElementById('dashboardError');
        els.summary = document.getElementById('dashboardSummary');
        els.pageSize = document.getElementById('pageSize');
        els.firstPage = document.getElementById('firstPage');
        els.prevPage = document.getElementById('prevPage');
        els.nextPage = document.getElementById('nextPage');
        els.lastPage = document.getElementById('lastPage');
        els.pageInfo = document.getElementById('pageInfo');
        els.plateSearch = document.querySelector('[data-plate-search]');
        els.plateInputs = els.plateSearch
            ? Array.prototype.slice.call(els.plateSearch.querySelectorAll('input[data-plate-section]'))
            : [];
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
        els.imageModal = document.getElementById('vehicleImageModal');
        els.imageDialog = els.imageModal ? els.imageModal.querySelector('.image-modal-dialog') : null;
        els.imageClose = document.getElementById('vehicleImageClose');
        els.imageLoader = document.getElementById('vehicleImageLoader');
        els.imageImg = document.getElementById('vehicleImage');
        els.imageMessage = document.getElementById('vehicleImageMessage');
        els.imageMeta = document.getElementById('vehicleImageMeta');
        els.axleModal = document.getElementById('vehicleAxleModal');
        els.axleDialog = els.axleModal ? els.axleModal.querySelector('.image-modal-dialog') : null;
        els.axleClose = document.getElementById('vehicleAxleClose');
        els.axleLoader = document.getElementById('vehicleAxleLoader');
        els.axleError = document.getElementById('vehicleAxleError');
        els.axleEmpty = document.getElementById('vehicleAxleEmpty');
        els.axleIncomplete = document.getElementById('vehicleAxleIncomplete');
        els.axleContent = document.getElementById('vehicleAxleContent');
        els.axleRows = document.getElementById('vehicleAxleRows');
        els.axleMeta = document.getElementById('vehicleAxleMeta');
        els.weightSummary = document.getElementById('vehicleWeightSummary');
        els.maxAllowedWeight = document.getElementById('vehicleMaxAllowedWeight');
        els.grossWeight = document.getElementById('vehicleGrossWeight');
        els.overWeight = document.getElementById('vehicleOverWeight');
    }

    function readInitialState() {
        const data = els.page ? els.page.dataset : {};
        state.page = parsePositiveInt(data.page) || 1;
        state.pageSize = parsePositiveInt(data.pageSize) || 25;
        state.totalCount = parseNonNegativeInt(data.totalCount);
        state.totalPages = parseNonNegativeInt(data.totalPages);
        state.dayTotal = parseNonNegativeInt(data.dayTotal);
        state.daySpeed = parseNonNegativeInt(data.daySpeed);
        state.dayWeight = parseNonNegativeInt(data.dayWeight);
        state.sortKey = normalizeSortKey(data.sort) || 'timestamp';
        state.sortDir = data.sortDir === 'asc' ? 'asc' : 'desc';

        if (plateSearch && els.plateSearch) {
            state.search = plateSearch.getSectionFilterFrom(els.plateSearch);
        }
        if (els.violation && els.violation.value) {
            state.violation = els.violation.value;
        }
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
                loadPage(1, { userInitiated: true });
            });
        });

        if (els.plateInputs && els.plateInputs.length > 0) {
            let timer = null;
            const applySearch = function () {
                if (plateSearch) {
                    state.search = plateSearch.getSectionFilterFrom(els.plateSearch);
                }
                loadPage(1, { userInitiated: true });
            };
            const scheduleSearch = function () {
                window.clearTimeout(timer);
                timer = window.setTimeout(applySearch, 220);
            };
            els.plateInputs.forEach(function (input) {
                input.addEventListener('input', scheduleSearch);
                input.addEventListener('search', scheduleSearch);
                input.addEventListener('change', scheduleSearch);
            });
            if (els.plateSearch) {
                els.plateSearch.addEventListener('plate-search:clear', function () {
                    window.clearTimeout(timer);
                    timer = window.setTimeout(applySearch, 0);
                });
            }
        }

        if (els.violation) {
            els.violation.addEventListener('change', function () {
                state.violation = els.violation.value || 'all';
                loadPage(1, { userInitiated: true });
            });
        }

        if (els.pageSize) {
            els.pageSize.addEventListener('change', function () {
                const size = parsePositiveInt(els.pageSize.value);
                if (!size) return;
                state.pageSize = size;
                // Keep the current page when possible; the server clamps to the
                // last available page if the new page size shrinks the range.
                loadPage(state.page, { userInitiated: true });
            });
        }

        bindPagerButton(els.firstPage, function () { loadPage(1, { userInitiated: true }); });
        bindPagerButton(els.prevPage, function () {
            loadPage(Math.max(1, state.page - 1), { userInitiated: true });
        });
        bindPagerButton(els.nextPage, function () {
            loadPage(state.page + 1, { userInitiated: true });
        });
        bindPagerButton(els.lastPage, function () {
            loadPage(Math.max(1, state.totalPages), { userInitiated: true });
        });

        if (els.cameraReconnect) {
            els.cameraReconnect.addEventListener('click', onReconnectClick);
        }

        if (els.tbody) {
            els.tbody.addEventListener('click', function (event) {
                const target = event.target;
                if (!target || !target.closest) {
                    return;
                }

                const axleButton = target.closest('.btn-axle');
                if (axleButton && els.tbody.contains(axleButton)) {
                    event.preventDefault();
                    event.stopPropagation();
                    const vehicleId = Number(axleButton.dataset.vehicleId);
                    if (Number.isInteger(vehicleId) && vehicleId > 0) {
                        openVehicleAxles(vehicleId, axleButton.dataset.plate || '');
                    }
                    return;
                }

                const button = target.closest('.btn-image');
                if (!button || !els.tbody.contains(button)) {
                    return;
                }

                event.preventDefault();
                event.stopPropagation();

                const vehicleId = Number(button.dataset.vehicleId);
                if (Number.isInteger(vehicleId) && vehicleId > 0) {
                    openVehicleImage(vehicleId);
                }
            });
        }

        if (els.imageClose) {
            els.imageClose.addEventListener('click', function () { closeVehicleImage(); });
        }

        if (els.imageModal) {
            els.imageModal.addEventListener('click', function (event) {
                if (event.target === els.imageModal ||
                    (event.target.hasAttribute && event.target.hasAttribute('data-image-close'))) {
                    closeVehicleImage();
                }
            });
        }

        if (els.axleClose) {
            els.axleClose.addEventListener('click', function () { closeVehicleAxles(); });
        }

        if (els.axleModal) {
            els.axleModal.addEventListener('click', function (event) {
                if (event.target === els.axleModal ||
                    (event.target.hasAttribute && event.target.hasAttribute('data-axle-close'))) {
                    closeVehicleAxles();
                }
            });
        }

        document.addEventListener('keydown', function (event) {
            const axleOpen = els.axleModal && !els.axleModal.hidden;
            const imageOpen = els.imageModal && !els.imageModal.hidden;
            if (!axleOpen && !imageOpen) {
                return;
            }

            const activeDialog = axleOpen ? els.axleDialog : els.imageDialog;
            if (event.key === 'Escape') {
                event.preventDefault();
                if (axleOpen) {
                    closeVehicleAxles();
                } else {
                    closeVehicleImage();
                }
                return;
            }

            if (event.key === 'Tab' && activeDialog) {
                const focusable = activeDialog.querySelectorAll('button, [href], input, select, textarea, [tabindex]:not([tabindex="-1"])');
                if (!focusable.length) {
                    return;
                }

                const first = focusable[0];
                const last = focusable[focusable.length - 1];
                if (event.shiftKey && document.activeElement === first) {
                    event.preventDefault();
                    last.focus();
                } else if (!event.shiftKey && document.activeElement === last) {
                    event.preventDefault();
                    first.focus();
                }
            }
        });

        // Numbers/times are formatted with the Persian locale by the browser.
        window.addEventListener('beforeunload', function () {
            clearRefreshTimer();
            stopFallbackPolling();
            destroyHls();
            closeVehicleImage(true);
            closeVehicleAxles(true);
            if (state.cameraTimer) {
                window.clearInterval(state.cameraTimer);
            }
            if (state.signalRConnection) {
                try { state.signalRConnection.stop(); } catch (ignored) { /* noop */ }
            }
        });
    }

    function bindPagerButton(button, handler) {
        if (!button) {
            return;
        }
        button.addEventListener('click', function () {
            if (button.disabled) {
                return;
            }
            handler();
        });
    }

    async function bootstrap() {
        await startSignalR();
        await refreshCameraStatus();
    }

    /* ---------------------------------------------------------------- data */

    function buildQueryParams(page) {
        const params = new URLSearchParams();
        const search = state.search || {};
        ['part1', 'letter', 'part2', 'part3'].forEach(function (key) {
            const value = search[key];
            if (typeof value === 'string' && value.length > 0) {
                params.set(key, value);
            }
        });

        if (state.violation && state.violation !== 'all') {
            params.set('violationStatus', state.violation);
        }

        params.set('page', String(page));
        params.set('pageSize', String(state.pageSize));
        params.set('sort', state.sortKey);
        params.set('sortDir', state.sortDir);
        return params;
    }

    async function loadPage(page, options) {
        const userInitiated = !!(options && options.userInitiated);
        let target = parsePositiveInt(page) || 1;
        if (state.totalPages > 0 && target > state.totalPages) {
            target = state.totalPages;
        }

        if (userInitiated) {
            clearRefreshTimer();
            state.refreshQueued = false;
        }

        if (state.pageAbort) {
            try { state.pageAbort.abort(); } catch (ignored) { /* noop */ }
        }

        const controller = new AbortController();
        state.pageAbort = controller;
        const seq = ++state.requestSeq;
        state.loading = true;

        if (userInitiated) {
            setTableLoading(true);
            hideDashboardError();
        }
        updatePager();

        const params = buildQueryParams(target);

        try {
            const response = await fetch('/api/dashboard/vehicles?' + params.toString(), {
                method: 'GET',
                cache: 'no-store',
                headers: { 'Accept': 'application/json' },
                signal: controller.signal
            });

            let body = null;
            try {
                body = await response.json();
            } catch (ignored) {
                /* status/fallback message below */
            }

            if (seq !== state.requestSeq) {
                return;
            }

            if (!response.ok) {
                const serverMessage = body && typeof body.error === 'string' && body.error.trim()
                    ? body.error.trim()
                    : null;
                showDashboardError(serverMessage || 'خطا در دریافت رکوردهای ۲۴ ساعت گذشته؛ لطفاً دوباره تلاش کنید.');
                return;
            }

            try {
                applyPage(body);
                hideDashboardError();
            } catch (ignored) {
                showDashboardError('پاسخ نامعتبر از سرور دریافت شد؛ لطفاً دوباره تلاش کنید.');
            }
        } catch (error) {
            if (error && error.name === 'AbortError') {
                return;
            }
            if (seq !== state.requestSeq) {
                return;
            }
            showDashboardError('خطا در ارتباط با سرور برای دریافت رکوردهای ۲۴ ساعت گذشته.');
        } finally {
            if (seq !== state.requestSeq) {
                return;
            }

            state.loading = false;
            state.pageAbort = null;
            if (userInitiated) {
                setTableLoading(false);
            }
            updatePager();

            if (state.refreshQueued) {
                state.refreshQueued = false;
                schedulePageRefresh(0);
            }
        }
    }

    function applyPage(page) {
        if (!page || !Array.isArray(page.items)) {
            throw new Error('Invalid payload');
        }

        state.page = parsePositiveInt(page.page) || 1;
        state.pageSize = parsePositiveInt(page.pageSize) || state.pageSize;
        state.totalCount = parseNonNegativeInt(page.totalCount);
        state.totalPages = parseNonNegativeInt(page.totalPages);
        state.dayTotal = parseNonNegativeInt(page.dayTotalCount);
        state.daySpeed = parseNonNegativeInt(page.daySpeedViolationCount);
        state.dayWeight = parseNonNegativeInt(page.dayWeightViolationCount);

        const mappedSort = normalizeSortKey(page.sort);
        if (mappedSort) {
            state.sortKey = mappedSort;
        }
        state.sortDir = page.sortDir === 'asc' ? 'asc' : 'desc';

        syncPageSizeSelect();
        renderRows(page.items);
        updateStats(page.items.length);
        updateSummary();
        updateSortIndicators();
        updatePager();
    }

    function syncPageSizeSelect() {
        if (!els.pageSize) {
            return;
        }

        const value = String(state.pageSize);
        let exists = false;
        for (let i = 0; i < els.pageSize.options.length; i++) {
            if (els.pageSize.options[i].value === value) {
                exists = true;
                break;
            }
        }
        if (!exists) {
            const option = document.createElement('option');
            option.value = value;
            option.textContent = formatInt(state.pageSize);
            els.pageSize.appendChild(option);
        }
        els.pageSize.value = value;
    }

    function renderRows(items) {
        if (!els.tbody) {
            return;
        }

        const rows = Array.isArray(items)
            ? items.filter(function (row) { return row && typeof row === 'object'; })
            : [];

        els.tbody.innerHTML = rows.length > 0
            ? rows.map(rowHtml).join('')
            : emptyRowHtml(emptyTableMessage());
    }

    function emptyTableMessage() {
        return state.dayTotal === 0
            ? 'رکوردی در ۲۴ ساعت گذشته ثبت نشده است.'
            : 'هیچ رکوردی مطابق جستجو یا فیلتر یافت نشد.';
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
        const rawPlate = row.plateNumber;
        const plateDisplay = (plateSearch && rawPlate
            ? plateSearch.normalizeDisplay(rawPlate)
            : rawPlate) || '—';
        const vehicleId = Number(row.id);

        return '<tr class="' + rowClass + '" data-id="' + vehicleId + '">' +
            '<td class="nowrap">' + formatTime(row.timestamp) + '</td>' +
            '<td class="plate">' + escapeHtml(plateDisplay) + '</td>' +
            '<td class="num">' + formatNumber(row.speed, 1) + '</td>' +
            '<td class="num">' + formatNumber(row.grossWeight, 0) + '</td>' +
            '<td class="num">' + formatNumber(row.standardWeight, 0) + '</td>' +
            '<td class="num">' + (Number(row.totalOverWeight) > 0 ? formatNumber(row.totalOverWeight, 0) : '—') + '</td>' +
            '<td class="num" title="' + escapeHtml(axleTitle) + '">' + formatInt(row.axleCount) + '</td>' +
            '<td class="codes">' + escapeHtml(row.crimeCodes || '—') + '</td>' +
            '<td class="badges">' + badges(row) + '</td>' +
            '<td class="axle-cell">' +
                '<button type="button" class="btn-axle" data-vehicle-id="' + vehicleId + '" data-plate="' + escapeHtml(plateDisplay) + '" aria-label="جزئیات محورهای خودرو">جزئیات محورها</button>' +
            '</td>' +
            '<td class="image-cell">' +
                '<button type="button" class="btn-image" data-vehicle-id="' + vehicleId + '" aria-label="نمایش تصویر خودرو">نمایش تصویر</button>' +
            '</td>' +
            '</tr>';
    }

    function emptyRowHtml(message) {
        return '<tr class="empty-row"><td colspan="11">' + escapeHtml(message) + '</td></tr>';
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

    function updateStats(pageRowCount) {
        setText(els.statTotal, formatInt(state.dayTotal));
        setText(els.statSpeed, formatInt(state.daySpeed));
        setText(els.statWeight, formatInt(state.dayWeight));
        setText(els.visibleCount, formatInt(pageRowCount));
    }

    function updateSummary() {
        let text;
        if (state.totalCount === 0) {
            text = state.dayTotal === 0
                ? 'رکوردی در ۲۴ ساعت گذشته ثبت نشده است'
                : 'هیچ رکوردی مطابق جستجو یا فیلتر یافت نشد';
        } else {
            const start = ((state.page - 1) * state.pageSize) + 1;
            const end = Math.min(state.totalCount, state.page * state.pageSize);
            text = 'نمایش ' + formatInt(start) + ' تا ' + formatInt(end) + ' از ' + formatInt(state.totalCount) + ' رکورد';
            if (state.totalCount !== state.dayTotal) {
                text += ' (کل ۲۴ ساعت گذشته: ' + formatInt(state.dayTotal) + ')';
            }
        }
        setText(els.summary, text);
    }

    function updatePager() {
        const displayedPage = Math.max(1, state.page || 1);
        const displayedPages = Math.max(1, state.totalPages || 0);
        const hasRows = state.totalCount > 0 && state.totalPages > 0;
        const busy = !!state.loading;

        setText(els.pageInfo, 'صفحه ' + formatInt(displayedPage) + ' از ' + formatInt(displayedPages));

        if (els.firstPage) {
            els.firstPage.disabled = busy || !hasRows || state.page <= 1;
        }
        if (els.prevPage) {
            els.prevPage.disabled = busy || !hasRows || state.page <= 1;
        }
        if (els.nextPage) {
            els.nextPage.disabled = busy || !hasRows || state.page >= state.totalPages;
        }
        if (els.lastPage) {
            els.lastPage.disabled = busy || !hasRows || state.page >= state.totalPages;
        }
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

    function setTableLoading(isLoading) {
        if (!els.tableWrap) {
            return;
        }
        els.tableWrap.classList.toggle('is-loading', !!isLoading);
        els.tableWrap.setAttribute('aria-busy', isLoading ? 'true' : 'false');
    }

    function showDashboardError(message) {
        if (!els.pageError) {
            return;
        }
        els.pageError.textContent = message || 'خطا در دریافت رکوردهای ۲۴ ساعت گذشته؛ لطفاً دوباره تلاش کنید.';
        els.pageError.hidden = false;
    }

    function hideDashboardError() {
        if (!els.pageError) {
            return;
        }
        els.pageError.hidden = true;
        els.pageError.textContent = '';
    }

    function schedulePageRefresh(delay) {
        if (state.refreshTimer) {
            return;
        }

        const wait = typeof delay === 'number' && delay >= 0 ? delay : 120;
        state.refreshTimer = window.setTimeout(function () {
            state.refreshTimer = null;
            if (state.loading) {
                state.refreshQueued = true;
                return;
            }
            loadPage(state.page, { userInitiated: false });
        }, wait);
    }

    function clearRefreshTimer() {
        if (state.refreshTimer) {
            window.clearTimeout(state.refreshTimer);
            state.refreshTimer = null;
        }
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

        connection.on('Snapshot', function () {
            // The push snapshot is capped for realtime fan-out; the dashboard
            // always refreshes the current server page instead of using it.
            setSignalR(true, 'اتصال زنده');
            schedulePageRefresh(100);
        });

        connection.on('VehiclesUpdated', function () {
            schedulePageRefresh(100);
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
            schedulePageRefresh(0);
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
            schedulePageRefresh(150);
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
                const statusPromise = fetch('/api/vehicles/status', { cache: 'no-store' })
                    .catch(function () { return null; });
                if (!state.loading) {
                    await loadPage(state.page, { userInitiated: false });
                }
                const statusResponse = await statusPromise;
                if (statusResponse && statusResponse.ok) {
                    applyVehicleStatus(await statusResponse.json());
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

    /* --------------------------------------------------------- vehicle image */

    function openVehicleImage(vehicleId) {
        if (!els.imageModal) {
            return;
        }

        if (els.axleModal && !els.axleModal.hidden) {
            closeVehicleAxles(true);
        }

        cancelVehicleImageRequest();
        revokeImageObjectUrl();

        const requestId = ++state.imageRequestId;
        const controller = new AbortController();
        state.imageAbort = controller;
        state.imageLastFocus = document.activeElement;

        resetImageContent();
        if (els.imageLoader) {
            els.imageLoader.hidden = false;
        }
        setText(els.imageMeta, 'شناسه رکورد: ' + formatInt(vehicleId));

        els.imageModal.hidden = false;
        syncBodyModalOpen();

        window.setTimeout(function () {
            if (requestId === state.imageRequestId && els.imageClose) {
                els.imageClose.focus();
            }
        }, 0);

        loadVehicleImage(vehicleId, requestId, controller);
    }

    async function loadVehicleImage(vehicleId, requestId, controller) {
        try {
            const response = await fetch(
                '/api/vehicles/' + encodeURIComponent(String(vehicleId)) + '/image',
                {
                    cache: 'no-store',
                    signal: controller.signal,
                    headers: {
                        'Accept': 'image/jpeg, image/png, image/bmp, application/json'
                    }
                });

            if (requestId !== state.imageRequestId) {
                return;
            }

            if (!response.ok) {
                let message = response.status === 404
                    ? IMAGE_MESSAGES.noImage
                    : response.status >= 500
                        ? IMAGE_MESSAGES.serverError
                        : IMAGE_MESSAGES.unavailable;

                try {
                    const data = await response.json();
                    if (data && typeof data.message === 'string' && data.message.trim()) {
                        message = data.message;
                    }
                } catch (ignored) {
                    /* keep the status-based fallback message */
                }

                if (requestId === state.imageRequestId) {
                    showImageMessage(requestId, message);
                }
                return;
            }

            const blob = await response.blob();
            if (requestId !== state.imageRequestId) {
                return;
            }

            if (!blob || blob.size === 0 || (blob.type && blob.type.indexOf('image/') !== 0)) {
                showImageMessage(requestId, IMAGE_MESSAGES.unavailable);
                return;
            }

            revokeImageObjectUrl();
            const objectUrl = URL.createObjectURL(blob);
            state.imageObjectUrl = objectUrl;

            if (!els.imageImg) {
                revokeImageObjectUrl();
                showImageMessage(requestId, IMAGE_MESSAGES.unavailable);
                return;
            }

            els.imageImg.onload = function () {
                if (requestId !== state.imageRequestId) {
                    return;
                }
                if (els.imageLoader) {
                    els.imageLoader.hidden = true;
                }
                els.imageImg.hidden = false;
            };

            els.imageImg.onerror = function () {
                if (requestId !== state.imageRequestId) {
                    return;
                }
                revokeImageObjectUrl();
                showImageMessage(requestId, IMAGE_MESSAGES.unavailable);
            };

            els.imageImg.alt = 'تصویر خودرو';
            els.imageImg.src = objectUrl;
        } catch (error) {
            if (error && error.name === 'AbortError') {
                return;
            }
            if (requestId !== state.imageRequestId) {
                return;
            }
            showImageMessage(requestId, IMAGE_MESSAGES.networkError);
        }
    }

    function showImageMessage(requestId, message) {
        if (requestId !== state.imageRequestId) {
            return;
        }

        if (els.imageLoader) {
            els.imageLoader.hidden = true;
        }

        if (els.imageImg) {
            els.imageImg.onload = null;
            els.imageImg.onerror = null;
            els.imageImg.hidden = true;
        }

        if (els.imageMessage) {
            els.imageMessage.textContent = message;
            els.imageMessage.hidden = false;
        }
    }

    function resetImageContent() {
        revokeImageObjectUrl();

        if (els.imageImg) {
            els.imageImg.onload = null;
            els.imageImg.onerror = null;
            els.imageImg.hidden = true;
            els.imageImg.removeAttribute('src');
        }

        if (els.imageMessage) {
            els.imageMessage.hidden = true;
            els.imageMessage.textContent = '';
        }
    }

    function closeVehicleImage(skipFocusRestore) {
        state.imageRequestId++;
        cancelVehicleImageRequest();
        resetImageContent();

        if (els.imageLoader) {
            els.imageLoader.hidden = true;
        }

        if (els.imageModal) {
            els.imageModal.hidden = true;
        }

        syncBodyModalOpen();

        const lastFocus = state.imageLastFocus;
        state.imageLastFocus = null;
        if (skipFocusRestore !== true && lastFocus && typeof lastFocus.focus === 'function') {
            try {
                lastFocus.focus();
            } catch (ignored) {
                /* the row may have been re-rendered while the modal was open */
            }
        }
    }

    function cancelVehicleImageRequest() {
        if (state.imageAbort) {
            try {
                state.imageAbort.abort();
            } catch (ignored) {
                /* noop */
            }
            state.imageAbort = null;
        }
    }

    function revokeImageObjectUrl() {
        if (state.imageObjectUrl) {
            try {
                URL.revokeObjectURL(state.imageObjectUrl);
            } catch (ignored) {
                /* noop */
            }
            state.imageObjectUrl = null;
        }
    }

    /* ---------------------------------------------------------- axle details */

    function openVehicleAxles(vehicleId, plate) {
        if (!els.axleModal) {
            return;
        }

        if (els.imageModal && !els.imageModal.hidden) {
            closeVehicleImage(true);
        }

        cancelAxleRequest();

        const requestId = ++state.axleRequestId;
        const controller = new AbortController();
        state.axleAbort = controller;
        state.axleLastFocus = document.activeElement;

        let plateDisplay = plate;
        if (plateSearch && plateDisplay) {
            plateDisplay = plateSearch.normalizeDisplay(plateDisplay);
        }
        if (!plateDisplay) {
            plateDisplay = '—';
        }

        resetAxleContent();
        setText(els.axleMeta, formatAxleMeta(plateDisplay, vehicleId, null, 0, false));
        if (els.axleLoader) {
            els.axleLoader.hidden = false;
        }

        els.axleModal.hidden = false;
        syncBodyModalOpen();

        window.setTimeout(function () {
            if (requestId === state.axleRequestId && els.axleClose) {
                els.axleClose.focus();
            }
        }, 0);

        loadVehicleAxles(vehicleId, plateDisplay, requestId, controller);
    }

    async function loadVehicleAxles(vehicleId, plateDisplay, requestId, controller) {
        try {
            const response = await fetch(
                '/api/vehicles/' + encodeURIComponent(String(vehicleId)) + '/axles',
                {
                    method: 'GET',
                    cache: 'no-store',
                    signal: controller.signal,
                    headers: { 'Accept': 'application/json' }
                });

            let body = null;
            try {
                body = await response.json();
            } catch (ignored) {
                /* fallback message below */
            }

            if (requestId !== state.axleRequestId) {
                return;
            }

            if (!response.ok) {
                const serverMessage = body && typeof body.message === 'string' && body.message.trim()
                    ? body.message.trim()
                    : null;
                const fallback = response.status === 400
                    ? AXLE_MESSAGES.invalidId
                    : response.status === 404
                        ? AXLE_MESSAGES.notFound
                        : response.status >= 500
                            ? AXLE_MESSAGES.serverError
                            : AXLE_MESSAGES.networkError;
                showAxleError(requestId, serverMessage || fallback);
                return;
            }

            if (!body || !Array.isArray(body.axles)) {
                showAxleError(requestId, AXLE_MESSAGES.invalidResponse);
                return;
            }

            const plate = body.plateNumber && plateSearch
                ? (plateSearch.normalizeDisplay(body.plateNumber) || plateDisplay)
                : plateDisplay;
            const expectedCount = parseExpectedAxleCount(body.expectedAxleCount);
            const validAxles = body.axles.filter(function (item) {
                return item && typeof item === 'object';
            });
            if (body.axles.length > 0 && validAxles.length === 0) {
                showAxleError(requestId, AXLE_MESSAGES.invalidResponse);
                return;
            }

            renderVehicleWeights(body);

            const sortedAxles = sortAxleRows(validAxles);
            // Vehicles.AxleCount is authoritative. Never render more rows than
            // the expected count, even if a response contains extra rows.
            const displayedAxles = expectedCount !== null && expectedCount > 0
                ? sortedAxles.slice(0, expectedCount)
                : [];
            const displayedCount = displayedAxles.length;
            const incomplete = expectedCount !== null &&
                expectedCount > 0 &&
                displayedCount < expectedCount;
            const warning = incomplete
                ? 'اطلاعات محورها ناقص است: ' +
                    formatInt(displayedCount) + ' از ' + formatInt(expectedCount) +
                    ' محور ثبت شده است.'
                : null;

            setText(
                els.axleMeta,
                formatAxleMeta(plate || plateDisplay || '—', vehicleId, expectedCount, displayedCount, true)
            );

            if (displayedCount === 0) {
                showAxleEmpty(requestId, warning);
                return;
            }

            renderAxleRows(displayedAxles);
            setAxleWarning(warning);

            if (els.axleLoader) {
                els.axleLoader.hidden = true;
            }
            if (els.axleError) {
                els.axleError.hidden = true;
                els.axleError.textContent = '';
            }
            if (els.axleEmpty) {
                els.axleEmpty.hidden = true;
            }
            if (els.axleContent) {
                els.axleContent.hidden = false;
            }
        } catch (error) {
            if (error && error.name === 'AbortError') {
                return;
            }
            if (requestId !== state.axleRequestId) {
                return;
            }
            showAxleError(requestId, AXLE_MESSAGES.networkError);
        }
    }

    function showAxleError(requestId, message) {
        if (requestId !== state.axleRequestId) {
            return;
        }

        if (els.axleLoader) {
            els.axleLoader.hidden = true;
        }
        if (els.axleContent) {
            els.axleContent.hidden = true;
        }
        if (els.axleEmpty) {
            els.axleEmpty.hidden = true;
        }
        hideVehicleWeights();
        setAxleWarning(null);
        if (els.axleError) {
            els.axleError.textContent = message || AXLE_MESSAGES.serverError;
            els.axleError.hidden = false;
        }
    }

    function showAxleEmpty(requestId, warningMessage) {
        if (requestId !== state.axleRequestId) {
            return;
        }

        if (els.axleLoader) {
            els.axleLoader.hidden = true;
        }
        if (els.axleContent) {
            els.axleContent.hidden = true;
        }
        if (els.axleError) {
            els.axleError.hidden = true;
            els.axleError.textContent = '';
        }
        setAxleWarning(warningMessage);
        if (els.axleEmpty) {
            els.axleEmpty.textContent = AXLE_MESSAGES.empty;
            els.axleEmpty.hidden = false;
        }
    }

    function setAxleWarning(message) {
        if (!els.axleIncomplete) {
            return;
        }

        if (message) {
            els.axleIncomplete.textContent = message;
            els.axleIncomplete.hidden = false;
        } else {
            els.axleIncomplete.textContent = '';
            els.axleIncomplete.hidden = true;
        }
    }

    function parseExpectedAxleCount(value) {
        if (value === null || value === undefined || value === '') {
            return null;
        }

        const number = Number(value);
        return Number.isFinite(number) && number >= 0 ? Math.floor(number) : null;
    }

    function sortAxleRows(axles) {
        return axles.slice().map(function (axle, index) {
            return { axle: axle, index: index };
        }).sort(function (a, b) {
            const aIndex = Number(a.axle.axleIndex);
            const bIndex = Number(b.axle.axleIndex);
            const av = Number.isFinite(aIndex) ? aIndex : Number.MAX_SAFE_INTEGER;
            const bv = Number.isFinite(bIndex) ? bIndex : Number.MAX_SAFE_INTEGER;
            return av - bv || a.index - b.index;
        }).map(function (entry) {
            return entry.axle;
        });
    }

    function renderVehicleWeights(details) {
        const maxAllowedWeight = toPopupNumber(details && details.maxAllowedWeightForClass);
        const grossWeight = details && details.grossWeight;
        const overWeight = toPopupNumber(details && details.totalOverWeight);

        setText(els.maxAllowedWeight, formatPopupNumber(maxAllowedWeight));
        setText(els.grossWeight, formatNumber(grossWeight, 0));
        setText(els.overWeight, formatPopupNumber(overWeight));
        if (els.weightSummary) {
            els.weightSummary.hidden = false;
        }
    }

    function hideVehicleWeights() {
        if (els.weightSummary) {
            els.weightSummary.hidden = true;
        }
        setText(els.maxAllowedWeight, formatPopupNumber(0));
        setText(els.grossWeight, formatPopupNumber(0));
        setText(els.overWeight, formatPopupNumber(0));
    }

    function renderAxleRows(axles) {
        if (!els.axleRows) {
            return;
        }

        els.axleRows.innerHTML = axles.map(function (axle) {
            return '<tr>' +
                '<td class="num">' + formatPopupInt(axle.axleIndex) + '</td>' +
                '<td class="num">' + formatAxleNumber(axle.weight) + '</td>' +
                '<td class="num">' + formatAxleNumber(axle.lengthToNext) + '</td>' +
                '</tr>';
        }).join('');
    }

    function formatAxleMeta(plate, vehicleId, expectedCount, displayedCount, loaded) {
        const expectedText = !loaded
            ? 'در حال دریافت...'
            : formatPopupInt(expectedCount);
        const parts = [
            'پلاک: ' + (plate || '—'),
            'شناسه خودرو: ' + formatPopupInt(vehicleId),
            'تعداد محورهای مورد انتظار: ' + expectedText
        ];
        if (loaded) {
            parts.push('تعداد محورهای نمایش‌داده‌شده: ' + formatPopupInt(displayedCount));
        }
        return parts.join(' • ');
    }

    function resetAxleContent() {
        if (els.axleLoader) {
            els.axleLoader.hidden = true;
        }
        if (els.axleError) {
            els.axleError.hidden = true;
            els.axleError.textContent = '';
        }
        if (els.axleEmpty) {
            els.axleEmpty.hidden = true;
            els.axleEmpty.textContent = AXLE_MESSAGES.empty;
        }
        setAxleWarning(null);
        if (els.axleContent) {
            els.axleContent.hidden = true;
        }
        hideVehicleWeights();
        if (els.axleRows) {
            els.axleRows.innerHTML = '';
        }
        setText(els.axleMeta, '');
    }

    function closeVehicleAxles(skipFocusRestore) {
        state.axleRequestId++;
        cancelAxleRequest();
        resetAxleContent();

        if (els.axleLoader) {
            els.axleLoader.hidden = true;
        }

        if (els.axleModal) {
            els.axleModal.hidden = true;
        }

        syncBodyModalOpen();

        const lastFocus = state.axleLastFocus;
        state.axleLastFocus = null;
        if (skipFocusRestore !== true && lastFocus && typeof lastFocus.focus === 'function') {
            try {
                lastFocus.focus();
            } catch (ignored) {
                /* the row may have been re-rendered while the modal was open */
            }
        }
    }

    function cancelAxleRequest() {
        if (state.axleAbort) {
            try {
                state.axleAbort.abort();
            } catch (ignored) {
                /* noop */
            }
            state.axleAbort = null;
        }
    }

    function syncBodyModalOpen() {
        const imageOpen = !!(els.imageModal && !els.imageModal.hidden);
        const axleOpen = !!(els.axleModal && !els.axleModal.hidden);
        document.body.classList.toggle('image-modal-open', imageOpen || axleOpen);
    }

    /* -------------------------------------------------------------- helpers */

    function normalizeSortKey(value) {
        if (typeof value !== 'string') {
            return null;
        }
        return SORT_KEYS[value.trim().toLowerCase()] || null;
    }

    function parsePositiveInt(value) {
        const number = Number(value);
        return Number.isInteger(number) && number > 0 ? number : 0;
    }

    function parseNonNegativeInt(value) {
        const number = Number(value);
        return Number.isFinite(number) && number >= 0 ? Math.floor(number) : 0;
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

    function toPopupNumber(value) {
        if (value === null || value === undefined) {
            return 0;
        }

        if (typeof value === 'string' && value.trim() === '') {
            return 0;
        }

        const number = Number(value);
        return Number.isFinite(number) ? number : 0;
    }

    function formatPopupNumber(value) {
        return toPopupNumber(value).toLocaleString('fa-IR', {
            maximumFractionDigits: 6
        });
    }

    function formatPopupInt(value) {
        return Math.trunc(toPopupNumber(value)).toLocaleString('fa-IR', {
            maximumFractionDigits: 0
        });
    }

    function formatAxleNumber(value) {
        return formatPopupNumber(value);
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

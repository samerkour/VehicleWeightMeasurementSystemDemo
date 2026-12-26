(function () {
    'use strict';

    const PERSIAN_DIGITS = '\u06F0\u06F1\u06F2\u06F3\u06F4\u06F5\u06F6\u06F7\u06F8\u06F9';
    const HTML_ESCAPES = {
        '&': '&amp;',
        '<': '&lt;',
        '>': '&gt;',
        '"': '&quot;',
        "'": '&#39;'
    };

    const JALALI_MONTHS = [
        'فروردین', 'اردیبهشت', 'خرداد', 'تیر', 'مرداد', 'شهریور',
        'مهر', 'آبان', 'آذر', 'دی', 'بهمن', 'اسفند'
    ];

    const FILTER_FIELDS = [
        'fromDate', 'fromTime', 'toDate', 'toTime',
        'part1', 'letter', 'part2', 'part3',
        'lineId', 'violationStatus', 'crimeCodes',
        'minGrossWeight', 'maxGrossWeight',
        'minAllowedWeight', 'maxAllowedWeight',
        'minOverWeight', 'maxOverWeight',
        'minSpeed', 'maxSpeed',
        'minAxleCount', 'maxAxleCount'
    ];

    const state = {
        applied: {},
        sort: 'timestamp',
        sortDir: 'desc',
        page: 1,
        pageSize: 25,
        totalPages: 0,
        totalCount: 0,
        loading: false,
        exporting: false,
        requestSeq: 0,
        controller: null,
        successTimer: null,
        calendar: {
            targetId: null,
            year: 1400,
            month: 1
        }
    };

    const els = {};

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', init);
    } else {
        init();
    }

    function init() {
        els.page = document.getElementById('reportsPage');
        if (!els.page) {
            return;
        }

        cacheElements();
        readDefaults();
        bindControls();
        setupJalaliCalendar();

        state.applied = readFiltersFromForm();
        updateSortHeaders();
        updatePager();

        if (els.pageSize) {
            state.pageSize = parsePositiveInt(els.pageSize.value) || state.pageSize;
        }

        loadPage(1);
    }

    function cacheElements() {
        els.form = document.getElementById('reportFilterForm');
        els.tbody = document.getElementById('reportRows');
        els.error = document.getElementById('reportError');
        els.summary = document.getElementById('reportSummary');
        els.pageInfo = document.getElementById('pageInfo');
        els.pageSize = document.getElementById('pageSize');
        els.apply = document.getElementById('applyFilters');
        els.clear = document.getElementById('clearFilters');
        els.export = document.getElementById('exportExcel');
        els.first = document.getElementById('firstPage');
        els.prev = document.getElementById('prevPage');
        els.next = document.getElementById('nextPage');
        els.last = document.getElementById('lastPage');
        els.table = document.getElementById('reportTable');
        els.tableWrap = document.querySelector('.report-table-wrap');
        els.calendar = document.getElementById('jalaliCalendar');
        els.calDays = document.getElementById('calDays');
        els.calMonthLabel = document.getElementById('calMonthLabel');
        els.calYearLabel = document.getElementById('calYearLabel');
        els.calToday = document.getElementById('calTodayBtn');
        els.calClear = document.getElementById('calClearBtn');
    }

    function readDefaults() {
        state.pageSize = parsePositiveInt(els.page.dataset.defaultPageSize) || 25;
        state.sort = els.page.dataset.defaultSort || 'timestamp';
        state.sortDir = els.page.dataset.defaultSortDir === 'asc' ? 'asc' : 'desc';
        state.todayJalali = parseJalaliDate(els.page.dataset.todayJalali) || currentJalaliToday();
    }

    function bindControls() {
        if (els.form) {
            els.form.addEventListener('submit', function (event) {
                event.preventDefault();
                state.applied = readFiltersFromForm();
                state.page = 1;
                hideMessage();
                loadPage(1);
            });

            els.form.querySelectorAll('input').forEach(function (input) {
                input.addEventListener('blur', function () {
                    prettifyInput(input);
                });
                input.addEventListener('keydown', function (event) {
                    if (event.key === 'Enter') {
                        event.preventDefault();
                        els.form.dispatchEvent(new Event('submit', { cancelable: true }));
                    }
                });
            });
        }

        if (els.clear) {
            els.clear.addEventListener('click', function () {
                if (els.form) {
                    els.form.reset();
                }
                state.applied = readFiltersFromForm();
                state.page = 1;
                hideMessage();
                loadPage(1);
            });
        }

        if (els.export) {
            els.export.addEventListener('click', exportExcel);
        }

        if (els.pageSize) {
            els.pageSize.addEventListener('change', function () {
                const size = parsePositiveInt(els.pageSize.value) || state.pageSize;
                state.pageSize = size;
                state.page = 1;
                hideMessage();
                loadPage(1);
            });
        }

        document.querySelectorAll('#reportTable thead th[data-sort]').forEach(function (th) {
            th.addEventListener('click', function () {
                onSortClick(th);
            });
            th.addEventListener('keydown', function (event) {
                if (event.key === 'Enter' || event.key === ' ') {
                    event.preventDefault();
                    onSortClick(th);
                }
            });
        });

        bindPagerButton(els.first, function () { loadPage(1); });
        bindPagerButton(els.prev, function () { loadPage(Math.max(1, state.page - 1)); });
        bindPagerButton(els.next, function () { loadPage(Math.min(Math.max(1, state.totalPages), state.page + 1)); });
        bindPagerButton(els.last, function () { loadPage(Math.max(1, state.totalPages)); });

        window.addEventListener('beforeunload', function () {
            if (state.controller) {
                state.controller.abort();
            }
        });

        window.addEventListener('resize', function () {
            if (els.calendar && !els.calendar.hidden) {
                positionCalendar();
            }
        });

        window.addEventListener('scroll', function () {
            if (els.calendar && !els.calendar.hidden) {
                positionCalendar();
            }
        }, true);
    }

    function bindPagerButton(button, action) {
        if (!button) {
            return;
        }

        button.addEventListener('click', function () {
            if (button.disabled) {
                return;
            }
            hideMessage();
            action();
        });
    }

    function onSortClick(th) {
        const key = th.dataset.sort;
        if (!key) {
            return;
        }

        if (state.sort === key) {
            state.sortDir = state.sortDir === 'asc' ? 'desc' : 'asc';
        } else {
            state.sort = key;
            state.sortDir = key === 'timestamp' ? 'desc' : 'asc';
        }

        state.page = 1;
        updateSortHeaders();
        hideMessage();
        loadPage(1);
    }

    /* ------------------------------------------------------------- filters */

    function readFiltersFromForm() {
        const result = {};
        FILTER_FIELDS.forEach(function (id) {
            const element = document.getElementById(id);
            result[id] = element ? String(element.value || '').trim() : '';
        });
        result.violationStatus = result.violationStatus || 'all';
        return result;
    }

    function buildQueryParams(filters, includePaging) {
        const params = new URLSearchParams();

        FILTER_FIELDS.forEach(function (id) {
            const value = filters[id];
            if (value !== undefined && value !== null && String(value).length > 0) {
                params.set(id, value);
            }
        });

        params.set('violationStatus', filters.violationStatus || 'all');
        params.set('sort', state.sort);
        params.set('sortDir', state.sortDir);

        if (includePaging) {
            params.set('page', String(state.page));
            params.set('pageSize', String(state.pageSize));
        }

        return params;
    }

    /* --------------------------------------------------------------- query */

    async function loadPage(page) {
        if (state.controller) {
            state.controller.abort();
        }

        const controller = new AbortController();
        state.controller = controller;
        const seq = ++state.requestSeq;

        state.page = page;
        state.loading = true;
        setTableLoading(true);
        updatePager();
        hideMessage();

        const params = buildQueryParams(state.applied, true);
        params.set('page', String(page));

        try {
            const response = await fetch('/api/reports/vehicles?' + params.toString(), {
                method: 'GET',
                cache: 'no-store',
                headers: { 'Accept': 'application/json' },
                signal: controller.signal
            });

            let body = null;
            try {
                body = await response.json();
            } catch (ignored) {
                body = null;
            }

            if (seq !== state.requestSeq) {
                return;
            }

            if (!response.ok) {
                throw new Error((body && body.error) || 'دریافت اطلاعات گزارش با خطا روبه‌رو شد.');
            }

            applyPage(body);
        } catch (error) {
            if (error && error.name === 'AbortError') {
                return;
            }
            if (seq !== state.requestSeq) {
                return;
            }

            state.totalPages = 0;
            state.totalCount = 0;
            renderErrorRows();
            updateSummary();
            updatePager();
            showMessage(error && error.message ? error.message : 'ارتباط با سرور برقرار نشد؛ لطفاً دوباره تلاش کنید.');
        } finally {
            if (seq === state.requestSeq) {
                state.loading = false;
                state.controller = null;
                setTableLoading(false);
                updatePager();
            }
        }
    }

    function applyPage(data) {
        if (!data || !Array.isArray(data.items)) {
            throw new Error('پاسخ سرور نامعتبر است.');
        }

        state.page = parseInt(data.page, 10) || 1;
        state.pageSize = parseInt(data.pageSize, 10) || state.pageSize;
        state.totalCount = parseInt(data.totalCount, 10) || 0;
        state.totalPages = parseInt(data.totalPages, 10) || 0;
        state.sort = data.sort || state.sort;
        state.sortDir = data.sortDir === 'asc' ? 'asc' : 'desc';

        if (els.pageSize && String(state.pageSize) !== els.pageSize.value) {
            els.pageSize.value = String(state.pageSize);
        }

        updateSortHeaders();
        renderRows(data.items);
        updateSummary();
        updatePager();
    }

    /* -------------------------------------------------------------- render */

    function renderRows(rows) {
        if (!els.tbody) {
            return;
        }

        if (!rows || rows.length === 0) {
            els.tbody.innerHTML = '<tr class="empty-row"><td colspan="12">رکوردی با فیلترهای انتخاب‌شده یافت نشد.</td></tr>';
            return;
        }

        const html = rows.map(function (row) {
            const status = row.violationStatus || 'none';
            const rowClass = status === 'both'
                ? 'row-both'
                : status === 'speed'
                    ? 'row-speed'
                    : status === 'weight'
                        ? 'row-weight'
                        : '';

            return '<tr class="' + rowClass + '" data-id="' + escapeHtml(row.id) + '">' +
                '<td class="nowrap">' + escapeHtml(row.timestampJalali || '—') + '</td>' +
                '<td class="plate">' + escapeHtml(row.plateDisplay || row.plateNumber || '—') + '</td>' +
                '<td class="line-cell">' + escapeHtml(row.lineName || '—') + '</td>' +
                '<td class="num">' + formatNumber(row.speed, 1) + '</td>' +
                '<td class="num">' + formatNumber(row.averageSpeed, 1) + '</td>' +
                '<td class="num">' + formatNumber(row.grossWeight, 1) + '</td>' +
                '<td class="num">' + formatNumber(row.allowedWeight, 1) + '</td>' +
                '<td class="num">' + formatNumber(row.overWeight, 1) + '</td>' +
                '<td class="num">' + formatInt(row.axleCount) + '</td>' +
                '<td class="num">' + formatInt(row.vehicleClass) + '</td>' +
                '<td class="codes">' + escapeHtml(row.crimeCodes || '—') + '</td>' +
                '<td class="badges">' + renderViolationBadge(status) + '</td>' +
                '</tr>';
        }).join('');

        els.tbody.innerHTML = html;
    }

    function renderViolationBadge(status) {
        switch (status) {
            case 'both':
                return '<span class="badge badge-both">هر دو</span>';
            case 'speed':
                return '<span class="badge badge-speed">سرعت</span>';
            case 'weight':
                return '<span class="badge badge-weight">وزن</span>';
            default:
                return '<span class="badge badge-ok">بدون تخلف</span>';
        }
    }

    function renderErrorRows() {
        if (!els.tbody) {
            return;
        }
        els.tbody.innerHTML = '<tr class="empty-row"><td colspan="12">دریافت اطلاعات گزارش ناموفق بود.</td></tr>';
    }

    function updateSummary() {
        if (els.summary) {
            if (state.totalCount <= 0) {
                els.summary.textContent = 'رکوردی یافت نشد';
            } else {
                const start = (state.page - 1) * state.pageSize + 1;
                const end = Math.min(state.page * state.pageSize, state.totalCount);
                els.summary.textContent =
                    'نمایش ' + toPersianDigits(start) + ' تا ' + toPersianDigits(end) +
                    ' از ' + formatInt(state.totalCount) + ' رکورد';
            }
        }

        if (els.pageInfo) {
            if (state.totalCount <= 0 || state.totalPages <= 0) {
                els.pageInfo.textContent = 'بدون نتیجه';
            } else {
                els.pageInfo.textContent =
                    'صفحه ' + toPersianDigits(state.page) + ' از ' + toPersianDigits(state.totalPages);
            }
        }
    }

    function updatePager() {
        const locked = state.loading || state.exporting;
        const hasPages = state.totalPages > 0;

        if (els.first) {
            els.first.disabled = locked || !hasPages || state.page <= 1;
        }
        if (els.prev) {
            els.prev.disabled = locked || !hasPages || state.page <= 1;
        }
        if (els.next) {
            els.next.disabled = locked || !hasPages || state.page >= state.totalPages;
        }
        if (els.last) {
            els.last.disabled = locked || !hasPages || state.page >= state.totalPages;
        }
    }

    function updateSortHeaders() {
        document.querySelectorAll('#reportTable thead th[data-sort]').forEach(function (th) {
            const active = th.dataset.sort === state.sort;
            if (active) {
                th.dataset.dir = state.sortDir;
                th.setAttribute('aria-sort', state.sortDir === 'asc' ? 'ascending' : 'descending');
            } else {
                delete th.dataset.dir;
                th.setAttribute('aria-sort', 'none');
            }
        });
    }

    function setTableLoading(loading) {
        if (els.table) {
            els.table.classList.toggle('is-loading', loading);
            els.table.setAttribute('aria-busy', loading ? 'true' : 'false');
        }
        if (els.tableWrap) {
            els.tableWrap.classList.toggle('is-loading', loading);
        }
    }

    /* -------------------------------------------------------------- export */

    async function exportExcel() {
        if (state.exporting) {
            return;
        }

        state.exporting = true;
        hideMessage();
        updateExportButton(true);

        try {
            const params = buildQueryParams(state.applied, false);
            const response = await fetch('/Reports/Export?' + params.toString(), {
                method: 'GET',
                cache: 'no-store',
                signal: undefined
            });

            if (!response.ok) {
                let message = 'تهیه خروجی اکسل با خطا روبه‌رو شد.';
                try {
                    const body = await response.json();
                    if (body && body.error) {
                        message = body.error;
                    }
                } catch (ignored) {
                    /* non-JSON error body */
                }
                throw new Error(message);
            }

            const blob = await response.blob();
            const fileName = extractFileName(response.headers.get('Content-Disposition')) || 'VehicleReport.xlsx';
            downloadBlob(blob, fileName);
            showMessage('فایل «' + fileName + '» با فیلترهای فعال تهیه و دریافت شد.', 'success');
        } catch (error) {
            if (error && error.name === 'AbortError') {
                return;
            }
            showMessage(error && error.message ? error.message : 'تهیه خروجی اکسل با خطا روبه‌رو شد.');
        } finally {
            state.exporting = false;
            updateExportButton(false);
            updatePager();
        }
    }

    function updateExportButton(exporting) {
        if (!els.export) {
            return;
        }

        els.export.disabled = exporting;
        els.export.textContent = exporting ? 'در حال تهیه خروجی…' : 'خروجی اکسل';
    }

    function extractFileName(disposition) {
        if (!disposition) {
            return null;
        }

        const utfMatch = /filename\*=UTF-8''([^;]+)/i.exec(disposition);
        if (utfMatch && utfMatch[1]) {
            try {
                return decodeURIComponent(utfMatch[1].trim());
            } catch (ignored) {
                return utfMatch[1].trim();
            }
        }

        const plainMatch = /filename="?([^";]+)"?/i.exec(disposition);
        return plainMatch && plainMatch[1] ? plainMatch[1].trim() : null;
    }

    function downloadBlob(blob, fileName) {
        const url = URL.createObjectURL(blob);
        const anchor = document.createElement('a');
        anchor.href = url;
        anchor.download = fileName;
        anchor.style.display = 'none';
        document.body.appendChild(anchor);
        anchor.click();
        document.body.removeChild(anchor);
        window.setTimeout(function () {
            URL.revokeObjectURL(url);
        }, 2000);
    }

    /* ------------------------------------------------------------- messages */

    function showMessage(message, kind) {
        if (!els.error) {
            return;
        }

        if (state.successTimer) {
            window.clearTimeout(state.successTimer);
            state.successTimer = null;
        }

        els.error.textContent = message;
        els.error.classList.toggle('success', kind === 'success');
        els.error.classList.toggle('error', kind !== 'success');
        els.error.hidden = false;

        if (kind === 'success') {
            state.successTimer = window.setTimeout(function () {
                if (els.error) {
                    els.error.hidden = true;
                }
            }, 5000);
        }
    }

    function hideMessage() {
        if (els.error) {
            els.error.hidden = true;
            els.error.textContent = '';
        }
        if (state.successTimer) {
            window.clearTimeout(state.successTimer);
            state.successTimer = null;
        }
    }

    /* ------------------------------------------------------- input helpers */

    function prettifyInput(input) {
        // Plate section fields are intentionally left untouched: users may type
        // or paste Persian, Arabic or English digits without the UI rewriting
        // their input.
        if (input.closest && input.closest('[data-plate-search]')) {
            return;
        }

        const id = input.id;
        const raw = String(input.value || '').trim();
        if (!raw) {
            input.value = '';
            return;
        }

        if (id === 'fromDate' || id === 'toDate') {
            const parsed = parseJalaliDate(raw);
            if (parsed) {
                input.value = toPersianDigits(formatJalaliDate(parsed));
            }
            return;
        }

        if (id === 'fromTime' || id === 'toTime') {
            const parsed = parseTimeInput(raw);
            if (parsed) {
                input.value = toPersianDigits(parsed);
            }
            return;
        }

        if (input.inputMode === 'decimal' || input.inputMode === 'numeric') {
            let normalized = normalizeDigitsToAscii(raw)
                .replace(/[\s,\u066C]/g, '')
                .replace(/\u066B/g, '.');
            const isInteger = input.inputMode === 'numeric';
            const valid = isInteger ? /^\d+$/.test(normalized) : /^\d+(?:\.\d+)?$/.test(normalized);
            if (valid) {
                input.value = toPersianDigits(normalized);
            }
        }
    }

    /* -------------------------------------------------------------- helpers */

    function escapeHtml(value) {
        return String(value == null ? '' : value).replace(/[&<>"']/g, function (character) {
            return HTML_ESCAPES[character];
        });
    }

    function normalizeDigitsToAscii(value) {
        return String(value == null ? '' : value)
            .replace(/[\u06F0-\u06F9]/g, function (digit) {
                return String.fromCharCode(48 + digit.charCodeAt(0) - 0x06F0);
            })
            .replace(/[\u0660-\u0669]/g, function (digit) {
                return String.fromCharCode(48 + digit.charCodeAt(0) - 0x0660);
            });
    }

    function toPersianDigits(value) {
        return String(value == null ? '' : value)
            .replace(/[0-9]/g, function (digit) {
                return PERSIAN_DIGITS.charAt(digit.charCodeAt(0) - 48);
            })
            .replace(/[\u0660-\u0669]/g, function (digit) {
                return PERSIAN_DIGITS.charAt(digit.charCodeAt(0) - 0x0660);
            });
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
            maximumFractionDigits: digits === undefined ? 1 : digits
        });
    }

    function parsePositiveInt(value) {
        const parsed = parseInt(normalizeDigitsToAscii(value), 10);
        return Number.isFinite(parsed) && parsed > 0 ? parsed : 0;
    }

    /* ---------------------------------------------------- Jalali calendar */

    function parseJalaliDate(value) {
        if (value === null || value === undefined) {
            return null;
        }
        const normalized = normalizeDigitsToAscii(String(value).trim());
        const parts = normalized.split(/[\/\-\.]/);
        if (parts.length !== 3) {
            return null;
        }
        const year = parseInt(parts[0], 10);
        const month = parseInt(parts[1], 10);
        const day = parseInt(parts[2], 10);
        if (!Number.isFinite(year) || !Number.isFinite(month) || !Number.isFinite(day)) {
            return null;
        }
        if (year < 1 || year > 9377 || month < 1 || month > 12) {
            return null;
        }
        if (day < 1 || day > daysInJalaliMonth(year, month)) {
            return null;
        }
        return { jy: year, jm: month, jd: day };
    }

    function formatJalaliDate(parts) {
        return pad(parts.jy, 4) + '/' + pad(parts.jm, 2) + '/' + pad(parts.jd, 2);
    }

    function parseTimeInput(value) {
        const normalized = normalizeDigitsToAscii(String(value).trim())
            .replace(/\uFF1A/g, ':');
        const match = /^(\d{1,2}):(\d{1,2})$/.exec(normalized);
        if (!match) {
            return null;
        }
        const hour = parseInt(match[1], 10);
        const minute = parseInt(match[2], 10);
        if (hour > 23 || minute > 59) {
            return null;
        }
        return pad(hour, 2) + ':' + pad(minute, 2);
    }

    function pad(value, width) {
        return String(value).padStart(width, '0');
    }

    function currentJalaliToday() {
        const now = new Date();
        const j = toJalaali(now.getFullYear(), now.getMonth() + 1, now.getDate());
        return { jy: j.jy, jm: j.jm, jd: j.jd };
    }

    function setupJalaliCalendar() {
        if (!els.calendar) {
            return;
        }

        document.querySelectorAll('.calendar-trigger').forEach(function (trigger) {
            trigger.addEventListener('click', function (event) {
                event.preventDefault();
                event.stopPropagation();
                toggleCalendar(trigger.dataset.calendarTarget);
            });
        });

        document.querySelectorAll('.jalali-input').forEach(function (input) {
            input.addEventListener('click', function (event) {
                event.stopPropagation();
                openCalendarForInput(input.id);
            });
        });

        els.calendar.addEventListener('click', function (event) {
            event.stopPropagation();
        });

        els.calendar.querySelectorAll('[data-cal-nav]').forEach(function (button) {
            button.addEventListener('click', function () {
                navigateCalendar(button.dataset.calNav);
            });
        });

        if (els.calDays) {
            els.calDays.addEventListener('click', function (event) {
                const button = event.target.closest('button[data-jy]');
                if (!button) {
                    return;
                }
                selectCalendarDate({
                    jy: parseInt(button.dataset.jy, 10),
                    jm: parseInt(button.dataset.jm, 10),
                    jd: parseInt(button.dataset.jd, 10)
                });
            });
        }

        if (els.calToday) {
            els.calToday.addEventListener('click', function () {
                const today = parseJalaliDate(els.page.dataset.todayJalali) || currentJalaliToday();
                selectCalendarDate(today);
            });
        }

        if (els.calClear) {
            els.calClear.addEventListener('click', function () {
                const target = getCalendarTarget();
                if (target) {
                    target.value = '';
                    target.focus();
                }
                closeCalendar();
            });
        }

        document.addEventListener('click', function (event) {
            if (!els.calendar || els.calendar.hidden) {
                return;
            }
            if (els.calendar.contains(event.target)) {
                return;
            }
            closeCalendar();
        });

        document.addEventListener('keydown', function (event) {
            if (event.key === 'Escape' && els.calendar && !els.calendar.hidden) {
                closeCalendar();
                const target = getCalendarTarget();
                if (target) {
                    target.focus();
                }
            }
        });
    }

    function getCalendarTarget() {
        return state.calendar.targetId ? document.getElementById(state.calendar.targetId) : null;
    }

    function toggleCalendar(targetId) {
        if (!targetId) {
            return;
        }
        if (!els.calendar.hidden && state.calendar.targetId === targetId) {
            closeCalendar();
            return;
        }
        openCalendarForInput(targetId);
    }

    function openCalendarForInput(targetId) {
        const target = document.getElementById(targetId);
        if (!target || !els.calendar) {
            return;
        }

        state.calendar.targetId = targetId;

        const selected = parseJalaliDate(target.value);
        const initial = selected || parseJalaliDate(els.page.dataset.todayJalali) || currentJalaliToday();
        state.calendar.year = initial.jy;
        state.calendar.month = initial.jm;

        renderCalendar();
        els.calendar.hidden = false;
        positionCalendar();
    }

    function closeCalendar() {
        if (els.calendar) {
            els.calendar.hidden = true;
        }
        state.calendar.targetId = null;
    }

    function navigateCalendar(action) {
        let year = state.calendar.year;
        let month = state.calendar.month;

        switch (action) {
            case 'prevMonth':
                month -= 1;
                if (month < 1) {
                    month = 12;
                    year -= 1;
                }
                break;
            case 'nextMonth':
                month += 1;
                if (month > 12) {
                    month = 1;
                    year += 1;
                }
                break;
            case 'prevYear':
                year -= 1;
                break;
            case 'nextYear':
                year += 1;
                break;
            default:
                return;
        }

        if (year < 1 || year > 9377) {
            return;
        }

        state.calendar.year = year;
        state.calendar.month = month;
        renderCalendar();
        positionCalendar();
    }

    function renderCalendar() {
        if (!els.calendar || !els.calDays) {
            return;
        }

        const year = state.calendar.year;
        const month = state.calendar.month;
        const today = parseJalaliDate(els.page.dataset.todayJalali) || currentJalaliToday();
        const target = getCalendarTarget();
        const selected = target ? parseJalaliDate(target.value) : null;

        if (els.calMonthLabel) {
            els.calMonthLabel.textContent = JALALI_MONTHS[month - 1] + ' ' + toPersianDigits(year);
        }
        if (els.calYearLabel) {
            els.calYearLabel.textContent = toPersianDigits(year);
        }

        const days = daysInJalaliMonth(year, month);
        const firstGregorian = toGregorian(year, month, 1);
        const firstDayUtc = new Date(Date.UTC(firstGregorian.gy, firstGregorian.gm - 1, firstGregorian.gd));
        const offset = (firstDayUtc.getUTCDay() + 1) % 7;

        let html = '';
        for (let i = 0; i < offset; i++) {
            html += '<span class="jalali-cal-empty" aria-hidden="true"></span>';
        }

        for (let day = 1; day <= days; day++) {
            const isToday = today && today.jy === year && today.jm === month && today.jd === day;
            const isSelected = selected && selected.jy === year && selected.jm === month && selected.jd === day;
            const classes = ['jalali-cal-day'];
            if (isToday) classes.push('is-today');
            if (isSelected) classes.push('is-selected');

            const label = JALALI_MONTHS[month - 1] + ' ' + toPersianDigits(day) + ' ' + toPersianDigits(year);
            html += '<button type="button" class="' + classes.join(' ') + '"' +
                ' data-jy="' + year + '" data-jm="' + month + '" data-jd="' + day + '"' +
                ' aria-label="' + label + '"' +
                (isSelected ? ' aria-pressed="true"' : '') + '>' +
                toPersianDigits(day) + '</button>';
        }

        els.calDays.innerHTML = html;
    }

    function selectCalendarDate(parts) {
        const target = getCalendarTarget();
        if (!target) {
            return;
        }

        target.value = toPersianDigits(formatJalaliDate(parts));
        target.dispatchEvent(new Event('change', { bubbles: true }));
        closeCalendar();
        target.focus();
    }

    function positionCalendar() {
        if (!els.calendar || els.calendar.hidden) {
            return;
        }
        const target = getCalendarTarget();
        if (!target) {
            return;
        }

        const rect = target.getBoundingClientRect();
        const width = els.calendar.offsetWidth || 300;
        const height = els.calendar.offsetHeight || 320;
        const margin = 8;

        let left = rect.right - width;
        left = Math.max(margin, Math.min(left, window.innerWidth - width - margin));

        let top = rect.bottom + 6;
        if (top + height > window.innerHeight - margin && rect.top - height - 6 >= margin) {
            top = rect.top - height - 6;
        }
        top = Math.max(margin, Math.min(top, window.innerHeight - height - margin));

        els.calendar.style.left = Math.round(left) + 'px';
        els.calendar.style.top = Math.round(top) + 'px';
    }

    function daysInJalaliMonth(jy, jm) {
        if (jm <= 6) {
            return 31;
        }
        if (jm <= 11) {
            return 30;
        }
        return j2d(jy + 1, 1, 1) - j2d(jy, 12, 1);
    }

    /* ------------------------------------------------------ Jalaali math */

    function div(a, b) {
        return ~~(a / b);
    }

    function mod(a, b) {
        return a - ~~(a / b) * b;
    }

    const JALALI_BREAKS = [
        -61, 9, 38, 199, 426, 686, 756, 818, 1111, 1181, 1210,
        1635, 2060, 2097, 2192, 2262, 2324, 2394, 2456, 3178
    ];

    function jalCal(jy, withoutLeap) {
        const bl = JALALI_BREAKS.length;
        const gy = jy + 621;
        let leapJ = -14;
        let jp = JALALI_BREAKS[0];
        let jm;
        let jump = 0;
        let leap = -1;

        if (jy < jp || jy >= JALALI_BREAKS[bl - 1]) {
            throw new Error('Invalid Jalaali year ' + jy);
        }

        for (let i = 1; i < bl; i += 1) {
            jm = JALALI_BREAKS[i];
            jump = jm - jp;
            if (jy < jm) {
                break;
            }
            leapJ = leapJ + div(jump, 33) * 8 + div(mod(jump, 33), 4);
            jp = jm;
        }

        let n = jy - jp;
        leapJ = leapJ + div(n, 33) * 8 + div(mod(n, 33) + 3, 4);

        if (mod(jump, 33) === 4 && jump - n === 4) {
            leapJ += 1;
        }

        const leapG = div(gy, 4) - div((div(gy, 100) + 1) * 3, 4) - 150;
        const march = 20 + leapJ - leapG;

        if (!withoutLeap) {
            if (jump - n < 6) {
                n = n - jump + div(jump + 4, 33) * 33;
            }
            leap = mod(mod(n + 1, 33) - 1, 4);
            if (leap === -1) {
                leap = 4;
            }
        }

        return { leap: leap, gy: gy, march: march };
    }

    function g2d(gy, gm, gd) {
        let d = div((gy + div(gm - 8, 6) + 100100) * 1461, 4) +
            div(153 * mod(gm + 9, 12) + 2, 5) + gd - 34840408;
        d = d - div(div(gy + 100100 + div(gm - 8, 6), 100) * 3, 4) + 752;
        return d;
    }

    function d2g(jdn) {
        let j = 4 * jdn + 139361631;
        j = j + div(div(4 * jdn + 183187720, 146097) * 3, 4) * 4 - 3908;
        const i = div(mod(j, 1461), 4) * 5 + 308;
        const gd = div(mod(i, 153), 5) + 1;
        const gm = mod(div(i, 153), 12) + 1;
        const gy = div(j, 1461) - 100100 + div(8 - gm, 6);
        return { gy: gy, gm: gm, gd: gd };
    }

    function j2d(jy, jm, jd) {
        const r = jalCal(jy, true);
        return g2d(r.gy, 3, r.march) + (jm - 1) * 31 - div(jm, 7) * (jm - 7) + jd - 1;
    }

    function d2j(jdn) {
        const gy = d2g(jdn).gy;
        let jy = gy - 621;
        const r = jalCal(jy, false);
        const jdn1f = g2d(gy, 3, r.march);
        let k = jdn - jdn1f;
        let jm;
        let jd;

        if (k >= 0) {
            if (k <= 185) {
                jm = 1 + div(k, 31);
                jd = mod(k, 31) + 1;
                return { jy: jy, jm: jm, jd: jd };
            }
            k -= 186;
        } else {
            jy -= 1;
            k += 179;
            if (r.leap === 1) {
                k += 1;
            }
        }

        jm = 7 + div(k, 30);
        jd = mod(k, 30) + 1;
        return { jy: jy, jm: jm, jd: jd };
    }

    function toJalaali(gy, gm, gd) {
        return d2j(g2d(gy, gm, gd));
    }

    function toGregorian(jy, jm, jd) {
        return d2g(j2d(jy, jm, jd));
    }
})();

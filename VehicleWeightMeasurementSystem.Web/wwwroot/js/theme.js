(function () {
    'use strict';

    var STORAGE_KEY = 'vwms.theme';
    var DEFAULT_THEME = 'dark';
    var root = document.documentElement;
    var buttons = Array.prototype.slice.call(document.querySelectorAll('[data-theme-option]'));

    function normalizeTheme(value) {
        return value === 'light' || value === 'dark' ? value : null;
    }

    function getCurrentTheme() {
        return normalizeTheme(root.getAttribute('data-theme')) || DEFAULT_THEME;
    }

    function syncButtons(theme) {
        buttons.forEach(function (button) {
            var option = normalizeTheme(button.getAttribute('data-theme-option'));
            button.setAttribute('aria-pressed', option === theme ? 'true' : 'false');
        });
    }

    function persistTheme(theme) {
        try {
            window.localStorage.setItem(STORAGE_KEY, theme);
        } catch (e) {
            // Storage can be unavailable (private mode / blocked cookies); switching still works for this page.
        }
    }

    function applyTheme(theme, shouldPersist) {
        var nextTheme = normalizeTheme(theme) || DEFAULT_THEME;
        root.setAttribute('data-theme', nextTheme);
        syncButtons(nextTheme);
        if (shouldPersist) {
            persistTheme(nextTheme);
        }
        return nextTheme;
    }

    document.addEventListener('click', function (event) {
        var trigger = event.target && event.target.closest
            ? event.target.closest('[data-theme-option]')
            : null;
        if (!trigger) {
            return;
        }
        applyTheme(trigger.getAttribute('data-theme-option'), true);
    });

    window.addEventListener('storage', function (event) {
        if (event.key === null) {
            applyTheme(DEFAULT_THEME, false);
            return;
        }
        if (event.key !== STORAGE_KEY) {
            return;
        }
        applyTheme(normalizeTheme(event.newValue) || DEFAULT_THEME, false);
    });

    applyTheme(getCurrentTheme(), false);
})();

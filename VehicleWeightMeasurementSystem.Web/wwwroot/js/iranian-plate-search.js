(function () {
    'use strict';

    const PERSIAN_DIGITS = '\u06F0\u06F1\u06F2\u06F3\u06F4\u06F5\u06F6\u06F7\u06F8\u06F9';
    const IRAN_LABEL = '\u0627\u06CC\u0631\u0627\u0646';
    const INVISIBLE_PATTERN = /[\u061C\u200B-\u200F\u202A-\u202E\u2060\u2066-\u2069\uFEFF\u0640\u064B-\u065F\u0670]/g;
    const LETTER_NORMALIZATIONS = [
        ['\u064A', '\u06CC'], // Arabic yeh -> Persian yeh
        ['\u0649', '\u06CC'], // Alef maksura -> Persian yeh
        ['\u0626', '\u06CC'], // Hamza-on-yeh -> Persian yeh
        ['\u0643', '\u06A9'], // Arabic kaf -> Persian kaf
        ['\u0629', '\u0647'], // Teh marbuta -> heh
        ['\u06C0', '\u0647'],
        ['\u06C1', '\u0647'],
        ['\u06BE', '\u0647'],
        ['\u0623', '\u0627'],
        ['\u0625', '\u0627'],
        ['\u0622', '\u0627'],
        ['\u0671', '\u0627'],
        ['\u0624', '\u0648']
    ];
    const LETTER_OR_DIGIT_PATTERN = /[\p{L}\p{N}]/u;

    function stripInvisible(value) {
        return String(value == null ? '' : value).replace(INVISIBLE_PATTERN, '');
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
                return PERSIAN_DIGITS.charAt(digit.charCodeAt(0) - 0x30);
            })
            .replace(/[\u0660-\u0669]/g, function (digit) {
                return PERSIAN_DIGITS.charAt(digit.charCodeAt(0) - 0x0660);
            });
    }

    function unifyLetters(value) {
        let result = value;
        for (let i = 0; i < LETTER_NORMALIZATIONS.length; i++) {
            const from = LETTER_NORMALIZATIONS[i][0];
            const to = LETTER_NORMALIZATIONS[i][1];
            result = result.split(from).join(to);
        }
        return result;
    }

    // Search characters: invisible marks removed, digits -> ASCII, letters
    // unified, lower-cased, and Latin "iran" mapped to the Persian label.
    function normalizeSearchCharacters(value) {
        let cleaned = stripInvisible(value);
        cleaned = normalizeDigitsToAscii(cleaned);
        cleaned = unifyLetters(cleaned);
        cleaned = cleaned.toLowerCase();
        return cleaned.replace(/iran/g, IRAN_LABEL);
    }

    // Display form: Persian digits, unified letters and single spaces.
    function normalizeDisplay(value) {
        if (value == null || !String(value).trim()) {
            return '';
        }

        let cleaned = stripInvisible(value);
        cleaned = toPersianDigits(cleaned);
        cleaned = unifyLetters(cleaned);
        return cleaned.replace(/\s+/g, ' ').trim();
    }

    // Stored plate comparison form: keep only meaningful letters/digits.
    function normalizeSearchComparison(value) {
        const normalized = normalizeSearchCharacters(value);
        if (!normalized) {
            return '';
        }

        let result = '';
        for (const character of normalized) {
            if (LETTER_OR_DIGIT_PATTERN.test(character)) {
                result += character;
            }
        }
        return result;
    }

    // Mirrors the server's tokenization: separators/spaces split tokens and
    // compact input is also split at digit/letter transitions and around the
    // "ایران" label, making section order irrelevant during matching.
    function buildSearchTokens(value) {
        const normalized = normalizeSearchCharacters(value);
        if (!normalized) {
            return [];
        }

        const tokens = [];
        const seen = new Set();
        let current = '';
        let currentIsDigit = null;

        function addToken(token) {
            if (token && !seen.has(token)) {
                seen.add(token);
                tokens.push(token);
            }
        }

        function flushCurrent() {
            if (!current) {
                return;
            }

            const token = current;
            const wasDigit = currentIsDigit === true;
            if (wasDigit && token.length === 4) {
                // Adjacent two-digit end sections can touch in a compact
                // reordered query; no Iranian section contains four digits.
                addToken(token.slice(0, 2));
                addToken(token.slice(2));
            } else {
                addToken(token);
            }

            current = '';
            currentIsDigit = null;
        }

        for (let i = 0; i < normalized.length;) {
            if (normalized.startsWith(IRAN_LABEL, i)) {
                flushCurrent();
                addToken(IRAN_LABEL);
                i += IRAN_LABEL.length;
                continue;
            }

            const character = normalized.charAt(i);
            const isDigit = character >= '0' && character <= '9';
            if (!LETTER_OR_DIGIT_PATTERN.test(character)) {
                flushCurrent();
                i++;
                continue;
            }

            if (current.length > 0 && currentIsDigit !== isDigit) {
                flushCurrent();
            }

            current += character;
            currentIsDigit = isDigit;
            i++;
        }

        flushCurrent();
        return tokens;
    }

    function matchesTokens(storedPlate, tokens) {
        if (!tokens || tokens.length === 0) {
            return true;
        }

        const normalizedPlate = normalizeSearchComparison(storedPlate);
        if (!normalizedPlate) {
            return false;
        }

        return tokens.every(function (token) {
            return normalizedPlate.indexOf(token) !== -1;
        });
    }

    function matches(storedPlate, searchInput) {
        return matchesTokens(storedPlate, buildSearchTokens(searchInput));
    }

    function syncComponent(wrapper) {
        if (!wrapper) {
            return;
        }

        const input = wrapper.querySelector('.plate-search-input');
        if (!input) {
            return;
        }

        wrapper.classList.toggle('has-value', String(input.value || '').trim().length > 0);
    }

    function initialize(root) {
        const scope = root && typeof root.querySelectorAll === 'function' ? root : document;
        scope.querySelectorAll('[data-plate-search]').forEach(function (wrapper) {
            if (wrapper.dataset.plateSearchBound === 'true') {
                syncComponent(wrapper);
                return;
            }

            const input = wrapper.querySelector('.plate-search-input');
            if (!input) {
                return;
            }

            wrapper.dataset.plateSearchBound = 'true';
            const sync = function () {
                syncComponent(wrapper);
            };

            input.addEventListener('input', sync);
            input.addEventListener('change', sync);
            input.addEventListener('search', sync);

            const form = input.form;
            if (form && form.dataset.plateSearchResetBound !== 'true') {
                form.dataset.plateSearchResetBound = 'true';
                form.addEventListener('reset', function () {
                    window.setTimeout(function () {
                        form.querySelectorAll('[data-plate-search]').forEach(syncComponent);
                    }, 0);
                });
            }

            sync();
        });
    }

    window.IranianPlateSearch = {
        IRAN_LABEL: IRAN_LABEL,
        normalizeDisplay: normalizeDisplay,
        normalizeSearchCharacters: normalizeSearchCharacters,
        normalizeSearchComparison: normalizeSearchComparison,
        normalizeDigitsToAscii: normalizeDigitsToAscii,
        buildSearchTokens: buildSearchTokens,
        matchesTokens: matchesTokens,
        matches: matches,
        initialize: initialize
    };

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', function () {
            initialize(document);
        });
    } else {
        initialize(document);
    }
})();

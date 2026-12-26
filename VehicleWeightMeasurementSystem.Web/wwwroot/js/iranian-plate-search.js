(function () {
    'use strict';

    const PERSIAN_DIGITS = '\u06F0\u06F1\u06F2\u06F3\u06F4\u06F5\u06F6\u06F7\u06F8\u06F9';
    const IRAN_LABEL = '\u0627\u06CC\u0631\u0627\u0646';
    const SECTION_KEYS = ['part1', 'letter', 'part2', 'part3'];
    const INVISIBLE_PATTERN = /[\u061C\u200B-\u200F\u202A-\u202E\u2060\u2066-\u2069\uFEFF\u0640\u064B-\u065F\u0670]/g;
    const SECTION_SEPARATOR_PATTERN = /[\s\u00A0\u00AD\u00B7\u2022\u2013\u2014\-\/\\|_.,\u060C;\u061B:\u066C\u066B]/g;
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

    // Query form for one plate section: digits/letters normalized, optional
    // whitespace and separator characters ignored. The raw input field is never
    // rewritten; this is only used for matching.
    function normalizeSectionQuery(value) {
        return normalizeSearchCharacters(value).replace(SECTION_SEPARATOR_PATTERN, '');
    }

    function emptyPlateSections() {
        return { part1: '', letter: '', part2: '', part3: '' };
    }

    // Standard stored compact form: part1(2) + ایران(5) + part2(3) + letter(1)
    // + part3(2). Positions match the SQL predicate in VehicleReportQuery.
    function extractPlateSections(storedPlate) {
        const compact = normalizeSearchComparison(storedPlate);
        if (compact.length < 13) {
            return emptyPlateSections();
        }

        return {
            part1: compact.slice(0, 2),
            letter: compact.slice(10, 11),
            part2: compact.slice(7, 10),
            part3: compact.slice(11, 13)
        };
    }

    function buildSectionFilter(values) {
        const source = values || {};
        return {
            part1: normalizeSectionQuery(source.part1),
            letter: normalizeSectionQuery(source.letter),
            part2: normalizeSectionQuery(source.part2),
            part3: normalizeSectionQuery(source.part3)
        };
    }

    function readSectionValues(root) {
        const values = emptyPlateSections();
        const scope = root && typeof root.querySelectorAll === 'function' ? root : document;
        const inputs = scope.querySelectorAll('input[data-plate-section]');
        inputs.forEach(function (input) {
            const key = input.dataset.plateSection;
            if (SECTION_KEYS.indexOf(key) !== -1) {
                values[key] = String(input.value == null ? '' : input.value);
            }
        });
        return values;
    }

    function getSectionFilterFrom(root) {
        return buildSectionFilter(readSectionValues(root));
    }

    function hasSectionFilter(filter) {
        if (!filter) {
            return false;
        }
        return SECTION_KEYS.some(function (key) {
            return typeof filter[key] === 'string' && filter[key].length > 0;
        });
    }

    // Every populated section must match only its own stored section. Numeric
    // fields use substring matching for partial queries; empty sections are
    // ignored and the populated ones are combined with AND.
    function matchesSectionFilter(storedPlate, filter) {
        if (!hasSectionFilter(filter)) {
            return true;
        }

        const sections = extractPlateSections(storedPlate);
        if (!SECTION_KEYS.some(function (key) { return sections[key].length > 0; })) {
            return false;
        }

        return SECTION_KEYS.every(function (key) {
            const query = filter[key];
            return !query || sections[key].indexOf(query) !== -1;
        });
    }

    function matchesSections(storedPlate, values) {
        return matchesSectionFilter(storedPlate, buildSectionFilter(values));
    }

    // Legacy token-based helpers retained for compatibility with older callers.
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

        const inputs = wrapper.querySelectorAll('input[data-plate-section]');
        let hasValue = false;
        inputs.forEach(function (input) {
            if (String(input.value || '').trim().length > 0) {
                hasValue = true;
            }
        });
        wrapper.classList.toggle('has-value', hasValue);

        const clear = wrapper.querySelector('[data-plate-clear]');
        if (clear) {
            clear.disabled = !hasValue;
        }
    }

    function clearComponent(wrapper) {
        if (!wrapper) {
            return;
        }

        const inputs = wrapper.querySelectorAll('input[data-plate-section]');
        inputs.forEach(function (input) {
            if (input.value === '') {
                return;
            }
            input.value = '';
            input.dispatchEvent(new Event('input', { bubbles: true }));
            input.dispatchEvent(new Event('change', { bubbles: true }));
        });

        syncComponent(wrapper);
        if (inputs.length > 0) {
            inputs[0].focus();
        }
        wrapper.dispatchEvent(new Event('plate-search:clear', { bubbles: true }));
    }

    function initialize(root) {
        const scope = root && typeof root.querySelectorAll === 'function' ? root : document;
        scope.querySelectorAll('[data-plate-search]').forEach(function (wrapper) {
            if (wrapper.dataset.plateSearchBound === 'true') {
                syncComponent(wrapper);
                return;
            }

            const inputs = wrapper.querySelectorAll('input[data-plate-section]');
            if (!inputs.length) {
                return;
            }

            wrapper.dataset.plateSearchBound = 'true';
            const sync = function () {
                syncComponent(wrapper);
            };

            inputs.forEach(function (input) {
                input.addEventListener('input', sync);
                input.addEventListener('change', sync);
            });

            const clear = wrapper.querySelector('[data-plate-clear]');
            if (clear) {
                clear.addEventListener('click', function (event) {
                    event.preventDefault();
                    clearComponent(wrapper);
                });
            }

            const form = inputs[0].form;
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
        SECTION_KEYS: SECTION_KEYS,
        normalizeDisplay: normalizeDisplay,
        normalizeSearchCharacters: normalizeSearchCharacters,
        normalizeSearchComparison: normalizeSearchComparison,
        normalizeDigitsToAscii: normalizeDigitsToAscii,
        normalizeSectionQuery: normalizeSectionQuery,
        extractPlateSections: extractPlateSections,
        buildSectionFilter: buildSectionFilter,
        readSectionValues: readSectionValues,
        getSectionFilterFrom: getSectionFilterFrom,
        hasSectionFilter: hasSectionFilter,
        matchesSectionFilter: matchesSectionFilter,
        matchesSections: matchesSections,
        buildSearchTokens: buildSearchTokens,
        matchesTokens: matchesTokens,
        matches: matches,
        clearComponent: clearComponent,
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

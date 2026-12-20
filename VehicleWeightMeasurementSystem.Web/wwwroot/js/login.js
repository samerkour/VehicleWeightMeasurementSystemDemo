(function () {
    'use strict';

    const toggle = document.querySelector('[data-password-toggle]');
    const password = document.getElementById('Password');

    if (!toggle || !password) {
        return;
    }

    toggle.addEventListener('click', function () {
        const isHidden = password.type === 'password';
        password.type = isHidden ? 'text' : 'password';
        toggle.textContent = isHidden ? 'پنهان' : 'نمایش';
        toggle.setAttribute('aria-pressed', isHidden ? 'true' : 'false');
        password.focus({ preventScroll: true });
    });
})();

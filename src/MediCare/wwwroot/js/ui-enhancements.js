// MediCare — Dark Mode Toggle & Global Password Visibility Eye
(function() {
    const THEME_KEY = "mc-theme";

    function applyTheme(theme) {
        if (theme === "dark") {
            document.documentElement.setAttribute("data-theme", "dark");
        } else {
            document.documentElement.removeAttribute("data-theme");
        }
        document.querySelectorAll("[data-theme-toggle]").forEach(btn => {
            btn.setAttribute("aria-pressed", theme === "dark" ? "true" : "false");
        });
    }

    function initThemeToggle() {
        const current = document.documentElement.getAttribute("data-theme") === "dark" ? "dark" : "light";
        applyTheme(current);

        document.addEventListener("click", function(e) {
            const btn = e.target.closest("[data-theme-toggle]");
            if (!btn) return;
            const next = document.documentElement.getAttribute("data-theme") === "dark" ? "light" : "dark";
            try { localStorage.setItem(THEME_KEY, next); } catch { }
            applyTheme(next);
        });
    }

    const EYE_OPEN = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M2 12s3-7 10-7 10 7 10 7-3 7-10 7-10-7-10-7Z"/><circle cx="12" cy="12" r="3"/></svg>';
    const EYE_OFF = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M9.88 9.88a3 3 0 1 0 4.24 4.24"/><path d="M10.73 5.08A10.43 10.43 0 0 1 12 5c7 0 10 7 10 7a13.16 13.16 0 0 1-1.67 2.68"/><path d="M6.61 6.61A13.526 13.526 0 0 0 2 12s3 7 10 7a9.74 9.74 0 0 0 5.39-1.61"/><line x1="2" x2="22" y1="2" y2="22"/></svg>';

    function enhancePasswordInputs(root) {
        const isAr = (document.documentElement.lang || "").startsWith("ar");
        const showLabel = isAr ? "إظهار كلمة المرور" : "Show password";
        const hideLabel = isAr ? "إخفاء كلمة المرور" : "Hide password";

        (root || document).querySelectorAll('input[type="password"]:not([data-pwd-enhanced])').forEach(input => {
            input.setAttribute("data-pwd-enhanced", "1");

            const wrap = document.createElement("div");
            wrap.className = "mc-pwd-wrap";
            input.parentNode.insertBefore(wrap, input);
            wrap.appendChild(input);

            const btn = document.createElement("button");
            btn.type = "button";
            btn.className = "mc-pwd-eye";
            btn.setAttribute("aria-label", showLabel);
            btn.title = showLabel;
            btn.innerHTML = EYE_OPEN;

            btn.addEventListener("click", function() {
                const showing = input.type === "text";
                input.type = showing ? "password" : "text";
                btn.innerHTML = showing ? EYE_OPEN : EYE_OFF;
                btn.setAttribute("aria-label", showing ? showLabel : hideLabel);
                btn.title = showing ? showLabel : hideLabel;
                input.focus();
            });

            wrap.appendChild(btn);
        });
    }

    document.addEventListener("DOMContentLoaded", function() {
        initThemeToggle();
        enhancePasswordInputs(document);
    });
})();
// MediCare — Dark Mode Toggle, Password Eye, Fast DOB Picker & Mobile Menus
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

    function initFastDobPickers() {
        const isAr = (document.documentElement.lang || "").startsWith("ar");
        const labels = isAr
            ? { day: "اليوم", month: "الشهر", year: "السنة" }
            : { day: "Day", month: "Month", year: "Year" };
        const months = isAr
            ? ["يناير", "فبراير", "مارس", "أبريل", "مايو", "يونيو", "يوليو", "أغسطس", "سبتمبر", "أكتوبر", "نوفمبر", "ديسمبر"]
            : ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
        const CHEVRON = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="6 9 12 15 18 9"/></svg>';

        let openMenu = null;
        let openTrigger = null;

        function closeAll() {
            if (openMenu) openMenu.classList.remove("is-open");
            if (openTrigger) openTrigger.classList.remove("is-open");
            openMenu = null;
            openTrigger = null;
        }

        document.addEventListener("click", function (e) {
            if (!e.target.closest(".mc-dob-picker")) closeAll();
        });

        document.querySelectorAll("[data-dob-picker]").forEach(wrap => {
            const hiddenId = wrap.getAttribute("data-dob-picker");
            const hidden = document.getElementById(hiddenId);
            if (!hidden) return;

            const maxStr = hidden.getAttribute("data-dob-max") || new Date().toISOString().slice(0, 10);
            const maxYear = parseInt(maxStr.slice(0, 4), 10) || new Date().getFullYear();

            const state = { day: "", month: "", year: "" };
            const initVal = (hidden.value || "").trim();
            if (/^\d{4}-\d{2}-\d{2}$/.test(initVal)) {
                const [iy, im, id] = initVal.split("-");
                state.year = iy;
                state.month = im;
                state.day = id;
            }

            function makeTrigger(placeholder) {
                const btn = document.createElement("button");
                btn.type = "button";
                btn.className = "mc-dob-trigger is-placeholder";
                btn.innerHTML = `<span class="mc-dob-val">${placeholder}</span>${CHEVRON}`;
                wrap.appendChild(btn);
                return btn;
            }

            const dayBtn = makeTrigger(labels.day);
            const monthBtn = makeTrigger(labels.month);
            const yearBtn = makeTrigger(labels.year);

            const menu = document.createElement("div");
            menu.className = "mc-dob-menu";
            wrap.appendChild(menu);

            function updateTriggers() {
                const setVal = (btn, text, hasVal) => {
                    btn.querySelector(".mc-dob-val").textContent = text;
                    btn.classList.toggle("is-placeholder", !hasVal);
                };
                setVal(dayBtn, state.day ? String(parseInt(state.day, 10)) : labels.day, !!state.day);
                setVal(monthBtn, state.month ? months[parseInt(state.month, 10) - 1] : labels.month, !!state.month);
                setVal(yearBtn, state.year || labels.year, !!state.year);

                if (state.year && state.month && state.day) {
                    hidden.value = `${state.year}-${state.month}-${state.day}`;
                } else {
                    hidden.value = "";
                }
                hidden.dispatchEvent(new Event("change", { bubbles: true }));
            }

            function clampDay() {
                if (!state.day) return;
                const y = parseInt(state.year, 10) || 2000;
                const m = parseInt(state.month, 10) || 1;
                const maxD = new Date(y, m, 0).getDate();
                if (parseInt(state.day, 10) > maxD) {
                    state.day = String(maxD).padStart(2, "0");
                }
            }

            function openPicker(kind, btn) {
                if (openTrigger === btn) { closeAll(); return; }
                closeAll();

                menu.className = "mc-dob-menu is-open" +
                    (kind === "day" ? " mc-dob-menu--days" : kind === "month" ? " mc-dob-menu--months" : "");
                menu.innerHTML = "";

                let items = [];
                if (kind === "day") {
                    const y = parseInt(state.year, 10) || 2000;
                    const m = parseInt(state.month, 10) || 1;
                    const maxD = new Date(y, m, 0).getDate();
                    for (let d = 1; d <= maxD; d++) {
                        items.push({ val: String(d).padStart(2, "0"), text: String(d) });
                    }
                } else if (kind === "month") {
                    items = months.map((name, i) => ({ val: String(i + 1).padStart(2, "0"), text: name }));
                } else {
                    for (let y = maxYear; y >= 1920; y--) {
                        items.push({ val: String(y), text: String(y) });
                    }
                }

                items.forEach(item => {
                    const opt = document.createElement("button");
                    opt.type = "button";
                    opt.className = "mc-dob-opt" + (state[kind] === item.val ? " is-selected" : "");
                    opt.textContent = item.text;
                    opt.addEventListener("click", function () {
                        state[kind] = item.val;
                        clampDay();
                        updateTriggers();
                        closeAll();
                    });
                    menu.appendChild(opt);
                });

                btn.classList.add("is-open");
                openMenu = menu;
                openTrigger = btn;
            }

            dayBtn.addEventListener("click", () => openPicker("day", dayBtn));
            monthBtn.addEventListener("click", () => openPicker("month", monthBtn));
            yearBtn.addEventListener("click", () => openPicker("year", yearBtn));

            updateTriggers();
        });
    }

    function initMobileMenus() {
        const sidebarBtn = document.getElementById("mcSidebarToggle");
        const backdrop = document.getElementById("mcSidebarBackdrop");
        const closeSidebar = () => {
            document.body.classList.remove("mc-sidebar-open");
            if (sidebarBtn) sidebarBtn.setAttribute("aria-expanded", "false");
        };

        if (sidebarBtn) {
            sidebarBtn.addEventListener("click", function () {
                const open = document.body.classList.toggle("mc-sidebar-open");
                sidebarBtn.setAttribute("aria-expanded", open ? "true" : "false");
            });
        }
        if (backdrop) backdrop.addEventListener("click", closeSidebar);

        document.querySelectorAll(".mc-sidebar a").forEach(a => {
            a.addEventListener("click", closeSidebar);
        });

        const navBtn = document.getElementById("mcNavToggle");
        const navbar = document.querySelector(".mc-navbar");
        if (navBtn && navbar) {
            navBtn.addEventListener("click", function () {
                const open = navbar.classList.toggle("is-open");
                navBtn.setAttribute("aria-expanded", open ? "true" : "false");
            });
            navbar.querySelectorAll(".mc-navbar__links a").forEach(a => {
                a.addEventListener("click", () => {
                    navbar.classList.remove("is-open");
                    navBtn.setAttribute("aria-expanded", "false");
                });
            });
        }

        document.addEventListener("keydown", function (e) {
            if (e.key === "Escape") {
                closeSidebar();
                if (navbar) navbar.classList.remove("is-open");
            }
        });
        window.addEventListener("resize", function () {
            if (window.innerWidth >= 992) {
                closeSidebar();
                if (navbar) navbar.classList.remove("is-open");
            }
        });
    }

    document.addEventListener("DOMContentLoaded", function() {
        initThemeToggle();
        enhancePasswordInputs(document);
        initFastDobPickers();
        initMobileMenus();
    });
})();
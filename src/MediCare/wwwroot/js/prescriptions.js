// Doctor - New / Renew prescription forms:
// add/remove medicines and times, stop/undo existing medicines (Renew), new conditions (New),
// keep the summary up to date, and give every input its model-binding name before submit
(() => {
    const form = document.getElementById("rx-form");
    if (!form) return;

    const $ = (sel, root = document) => root.querySelector(sel);
    const $$ = (sel, root = document) => Array.from(root.querySelectorAll(sel));
    const setText = (sel, value) => { const el = $(sel); if (el) el.textContent = value; };
    const medicines = $("#rx-medicines");
    const conditions = $("#rx-conditions"); // New page only
    const labels = ($("#rx-labels") || {}).dataset || {};

    const icons = () => window.lucide && window.lucide.createIcons();
    const fromTemplate = id => $("#" + id).content.firstElementChild.cloneNode(true);

    const addTime = row => {
        const chip = fromTemplate("rx-time-template");
        $("[data-rx-add-time]", row).before(chip);
        $("input", chip).focus();
        icons();
    };

    // ---------- Add ----------
    $("#rx-add-medicine").addEventListener("click", () => {
        const row = fromTemplate("rx-medicine-template");
        row.classList.add("rx-medicine--new");
        medicines.append(row);
        addTime(row); // A medicine needs at least one time
        $("[data-rx-field=MedicineName]", row).focus();
        update();
    });

    const scans = $("#rx-scans"); // New page only
    const addScan = $("#rx-add-scan");
    if (addScan) {
        addScan.addEventListener("click", () => {
            const row = fromTemplate("rx-scan-template");
            scans.append(row);
            $("select", row).focus();
            icons();
            update();
        });
    }

    const addCondition = $("#rx-add-condition");
    if (addCondition) {
        addCondition.addEventListener("click", () => {
            const item = fromTemplate("rx-condition-template");
            $("#rx-new-conditions").append(item);
            $("input", item).focus();
            icons();
            update();
        });
    }

    // ---------- Clicks: add time, remove, stop / undo ----------
    const setStopped = (row, stopped) => {
        row.classList.toggle("is-stopped", stopped);
        $("[data-rx-field=Stop]", row).value = stopped ? "true" : "false";
        update();
    };

    form.addEventListener("click", e => {
        const addTimeBtn = e.target.closest("[data-rx-add-time]");
        if (addTimeBtn) addTime(addTimeBtn.closest(".rx-medicine"));

        const removeBtn = e.target.closest("[data-rx-remove]");
        if (removeBtn) {
            removeBtn.closest(".rx-time, .rx-new-condition, .rx-scan, .rx-medicine").remove();
            update();
        }

        const stopBtn = e.target.closest("[data-rx-stop]");
        if (stopBtn) setStopped(stopBtn.closest(".rx-medicine"), true);

        const undoBtn = e.target.closest("[data-rx-undo]");
        if (undoBtn) setStopped(undoBtn.closest(".rx-medicine"), false);
    });

    // ---------- Treatment type (New page): conditions belong to Chronic only ----------
    const selectedType = () => ($("input[data-rx-type]:checked") || {}).value || "";
    $$("input[data-rx-type]").forEach(r => r.addEventListener("change", () => {
        const chronic = selectedType() === "Chronic";
        conditions.hidden = !chronic;
        if (!chronic) {
            // NonChronic can't send conditions (the service would reject them)
            $$("input[name=ExistingConditionIds]", conditions).forEach(c => (c.checked = false));
            $$(".rx-new-condition", conditions).forEach(c => c.remove());
        }
        update();
    }));
    form.addEventListener("input", update);

    // ---------- Renew: compare an existing medicine with its original values ----------
    const currentValues = row => {
        const field = name => $(`[data-rx-field=${name}]`, row).value.trim();
        const times = $$("[data-rx-time]", row).map(i => i.value).filter(Boolean).sort().join(",");
        return `${field("Dose")}|${field("DurationDays")}|${field("Instructions")}|${times}`;
    };

    // ---------- Summary ----------
    function update() {
        const rows = $$(".rx-medicine", medicines);
        const hint = $("#rx-no-medicines");
        if (hint) hint.hidden = rows.length > 0;

        // New page
        if (conditions) {
            const type = selectedType();
            setText("#rx-sum-type", type === "Chronic" ? labels.chronic : type === "NonChronic" ? labels.nonchronic : "—");
            const linked = $$("input[name=ExistingConditionIds]:checked", conditions).length;
            const added = $$("[data-rx-name=NewConditionNames]", conditions).filter(i => i.value.trim()).length;
            setText("#rx-sum-conditions", linked + added);
            setText("#rx-sum-medicines", rows.length);
        }
        if (scans) {
            const count = $$(".rx-scan", scans).length;
            setText("#rx-sum-scans", count);
            $("#rx-no-scans").hidden = count > 0;
        }

        // Renew page
        const counts = { unchanged: 0, changed: 0, stopped: 0, added: 0 };
        rows.forEach(row => {
            if (!row.classList.contains("rx-medicine--existing")) { counts.added++; return; }
            const state = row.classList.contains("is-stopped") ? "stopped"
                : currentValues(row) === row.dataset.original ? "unchanged" : "changed";
            row.dataset.state = state;
            counts[state]++;
        });
        Object.keys(counts).forEach(k => setText("#rx-sum-" + k, counts[k]));
    }

    // ---------- Names for model binding: Medicines[i].Field, Medicines[i].Times[j], NewConditionNames[k] ----------
    form.addEventListener("submit", () => {
        $$(".rx-medicine", medicines).forEach((row, i) => {
            $$("[data-rx-field]", row).forEach(input => (input.name = `Medicines[${i}].${input.dataset.rxField}`));
            $$("[data-rx-time]", row)
                .filter(input => input.value) // Empty times are not sent
                .forEach((input, j) => (input.name = `Medicines[${i}].Times[${j}]`));
        });
        if (scans) {
            $$(".rx-scan", scans).forEach((row, i) =>
                $$("[data-rx-scan]", row).forEach(input => (input.name = `ScanOrders[${i}].${input.dataset.rxScan}`)));
        }
        if (conditions) {
            $$("[data-rx-name=NewConditionNames]", conditions)
                .filter(input => input.value.trim())
                .forEach((input, k) => (input.name = `NewConditionNames[${k}]`));
        }
    });

    update();
})();

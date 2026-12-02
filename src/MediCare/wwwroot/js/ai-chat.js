// Module 8 - AI assistant (P10) and Emergency assistant (P11) temporary chats.
// The conversation is kept only in this page's memory (never in localStorage, cookies or the database):
// closing or reloading the page ends it (Design Doc §11.1). Every request sends the recent history back.
// All text from the AI or the user is inserted with textContent (no HTML injection).
(function () {
    "use strict";

    const cfg = window.mcAI;
    if (!cfg) return;

    const isEmergency = cfg.mode === "emergency";
    const T = cfg.text || {};

    const messagesEl = document.getElementById("aiMessages");
    const form = document.getElementById("aiForm");
    const input = document.getElementById("aiText");
    const sendBtn = document.getElementById("aiSend");
    const token = form.querySelector('input[name="__RequestVerificationToken"]').value;

    const history = []; // [{ role: "user" | "assistant", content }]
    let busy = false;
    let attachment = null; // { id, name } - a report attached to the next message

    // ---------- Small DOM helpers ----------

    function el(tag, className, text) {
        const node = document.createElement(tag);
        if (className) node.className = className;
        if (text !== undefined && text !== null) node.textContent = text;
        return node;
    }

    function icon(name, className) {
        const i = document.createElement("i");
        i.setAttribute("data-lucide", name);
        i.className = className || "mc-icon-sm";
        return i;
    }

    function refreshIcons() {
        if (window.lucide) window.lucide.createIcons();
    }

    function scrollToEnd() {
        messagesEl.scrollTop = messagesEl.scrollHeight;
    }

    function format(template, value) {
        return String(template || "").replace("{0}", value);
    }

    function hideEmpty() {
        const empty = document.getElementById("aiEmpty");
        if (empty) empty.remove();
    }

    // ---------- Messages ----------

    function addUserMessage(text, attachmentName) {
        hideEmpty();
        const row = el("div", "ai-msg ai-msg--user");
        const bubble = el("div", "ai-bubble ai-bubble--user");

        if (attachmentName) {
            const chip = el("div", "ai-bubble__file");
            chip.append(icon("file-text"), el("span", "", attachmentName));
            bubble.append(chip);
        }
        if (text) bubble.append(el("p", "", text));

        row.append(bubble, el("span", "ai-msg__avatar", cfg.initials || ""));
        messagesEl.append(row);
        refreshIcons();
        scrollToEnd();
    }

    function botRow() {
        const row = el("div", "ai-msg ai-msg--bot" + (isEmergency ? " ai-msg--emergency" : ""));
        const avatar = el("span", "ai-msg__bot");
        avatar.append(icon(isEmergency ? "siren" : "sparkles"));
        const bubble = el("div", "ai-bubble ai-bubble--bot");
        row.append(avatar, bubble);
        return { row, bubble };
    }

    function addThinking() {
        const { row, bubble } = botRow();
        const thinking = el("div", "ai-thinking");
        const dots = el("span", "ai-dots");
        dots.append(el("span"), el("span"), el("span"));
        thinking.append(dots, el("span", "", T.thinking));
        bubble.append(thinking);
        messagesEl.append(row);
        refreshIcons();
        scrollToEnd();
        return row;
    }

    function disclaimer() {
        const box = el("div", "ai-disclaimer");
        box.append(icon("circle-alert"), el("span", "", T.disclaimer));
        return box;
    }

    // Plain text from the AI: paragraphs separated by new lines, "- " lines become a bullet list
    function renderText(container, text) {
        let list = null;
        String(text || "").split(/\r?\n/).forEach(function (raw) {
            const line = raw.trim();
            if (!line) { list = null; return; }
            const bullet = line.match(/^[-•*]\s+(.*)$/);
            if (bullet) {
                if (!list) { list = el("ul"); container.append(list); }
                list.append(el("li", "", bullet[1]));
            } else {
                list = null;
                container.append(el("p", "", line));
            }
        });
    }

    function addAssistantReply(reply) {
        const { row, bubble } = botRow();
        renderText(bubble, reply);
        bubble.append(disclaimer());
        messagesEl.append(row);
        refreshIcons();
        scrollToEnd();
    }

    function addEmergencyReply(data) {
        const { row, bubble } = botRow();

        bubble.append(el("p", "em-first", data.firstSentence));
        bubble.append(el("p", "em-waiting", T.whileWaiting));

        const steps = el("ol", "em-steps");
        (data.steps || []).forEach(function (s) { steps.append(el("li", "", s)); });
        bubble.append(steps);

        if (data.dangerSigns && data.dangerSigns.length) {
            const danger = el("div", "em-danger");
            danger.append(el("div", "em-danger__title", T.dangerTitle));
            const ul = el("ul");
            data.dangerSigns.forEach(function (s) { ul.append(el("li", "", s)); });
            danger.append(ul);
            bubble.append(danger);
        }

        if (data.conditions && data.conditions.length) {
            const line = el("div", "em-conditions");
            line.append(icon("activity"), el("span", "", format(T.basedOnConditions, data.conditions.join("، "))));
            bubble.append(line);
        }

        bubble.append(disclaimer());
        messagesEl.append(row);
        refreshIcons();
        scrollToEnd();
    }

    function emergencyHistoryText(data) {
        const parts = [data.firstSentence];
        (data.steps || []).forEach(function (s, i) { parts.push((i + 1) + ". " + s); });
        if (data.dangerSigns && data.dangerSigns.length) parts.push("Danger signs: " + data.dangerSigns.join("; "));
        return parts.join("\n");
    }

    function addError(message) {
        const box = el("div", "ai-error");
        box.append(icon("circle-alert"), el("span", "", message || T.genericError));
        messagesEl.append(box);
        refreshIcons();
        scrollToEnd();
    }

    // ---------- Sending ----------

    function setBusy(value) {
        busy = value;
        sendBtn.disabled = value;
        document.querySelectorAll("[data-ai-medicine],[data-ai-report],[data-ai-attach],[data-ai-upload],[data-em-topic],#aiAttachButton")
            .forEach(function (b) { b.disabled = value; });
    }

    // opts: { message, display, historyText, attachmentName, medicineId, documentId }
    async function send(opts) {
        if (busy) return;
        setBusy(true);
        addUserMessage(opts.display, opts.attachmentName);
        const pending = addThinking();

        const body = isEmergency
            ? { history: history.slice(), message: opts.message }
            : {
                history: history.slice(),
                message: opts.message,
                prescriptionMedicineId: opts.medicineId || null,
                medicalDocumentId: opts.documentId || null
            };

        try {
            const res = await fetch(cfg.sendUrl, {
                method: "POST",
                credentials: "same-origin",
                headers: { "Content-Type": "application/json", "RequestVerificationToken": token },
                body: JSON.stringify(body)
            });

            let data = null;
            try { data = await res.json(); } catch (e) { data = null; }
            pending.remove();

            if (!res.ok || !data) {
                addError(data && data.error);
                return;
            }

            history.push({ role: "user", content: opts.historyText || opts.message });
            if (isEmergency) {
                addEmergencyReply(data);
                history.push({ role: "assistant", content: emergencyHistoryText(data) });
            } else {
                addAssistantReply(data.reply);
                history.push({ role: "assistant", content: data.reply });
            }
        } catch (e) {
            pending.remove();
            addError(T.genericError);
        } finally {
            setBusy(false);
            input.focus();
        }
    }

    function askMedicine(id, name) {
        const question = format(T.medicineQuestion, name);
        send({ message: question, display: question, historyText: question, medicineId: id });
    }

    function explainReport(id, name, text) {
        const question = text || T.reportQuestion;
        send({
            message: question,
            display: question,
            historyText: "[" + name + "] " + question,
            attachmentName: name,
            documentId: id
        });
    }

    // ---------- Attachment (AI assistant only) ----------

    const attachmentBox = document.getElementById("aiAttachment");

    function setAttachment(value) {
        attachment = value;
        if (!attachmentBox) return;
        attachmentBox.hidden = !value;
        document.getElementById("aiAttachmentName").textContent = value ? value.name : "";
        if (value) setTab("report");
    }

    // ---------- Tabs (AI assistant only) ----------

    function setTab(tab) {
        document.querySelectorAll("[data-ai-tab]").forEach(function (b) {
            const active = b.getAttribute("data-ai-tab") === tab;
            b.classList.toggle("is-active", active);
            b.setAttribute("aria-selected", active ? "true" : "false");
        });
        const placeholder = tab === "report" ? T.reportPlaceholder : T.medicinePlaceholder;
        input.placeholder = placeholder;
        input.setAttribute("aria-label", placeholder);
        const medicines = document.getElementById("aiMedicinesCard");
        const reports = document.getElementById("aiReportsCard");
        if (medicines) medicines.classList.toggle("is-focus", tab === "medicine");
        if (reports) reports.classList.toggle("is-focus", tab === "report");
    }

    // ---------- Events ----------

    form.addEventListener("submit", function (e) {
        e.preventDefault();
        if (busy) return;
        const text = input.value.trim();

        if (attachment) {
            const a = attachment;
            input.value = "";
            autoGrow();
            setAttachment(null);
            explainReport(a.id, a.name, text);
            return;
        }

        if (!text) return;
        input.value = "";
        autoGrow();
        send({ message: text, display: text, historyText: text });
    });

    // Enter sends, Shift+Enter adds a new line
    input.addEventListener("keydown", function (e) {
        if (e.key === "Enter" && !e.shiftKey && !e.isComposing) {
            e.preventDefault();
            form.requestSubmit();
        }
    });

    function autoGrow() {
        input.style.height = "auto";
        input.style.height = Math.min(input.scrollHeight, 140) + "px";
    }
    input.addEventListener("input", autoGrow);

    document.querySelectorAll("[data-ai-tab]").forEach(function (b) {
        b.addEventListener("click", function () { setTab(b.getAttribute("data-ai-tab")); });
    });

    document.querySelectorAll("[data-ai-medicine]").forEach(function (b) {
        b.addEventListener("click", function () {
            setTab("medicine");
            askMedicine(b.getAttribute("data-ai-medicine"), b.getAttribute("data-ai-name"));
        });
    });

    function bindReportButton(b) {
        b.addEventListener("click", function () {
            setTab("report");
            explainReport(b.getAttribute("data-ai-report"), b.getAttribute("data-ai-name"));
        });
    }

    function bindAttachButton(b) {
        b.addEventListener("click", function () {
            setAttachment({ id: b.getAttribute("data-ai-attach"), name: b.getAttribute("data-ai-name") });
            input.focus();
        });
    }

    document.querySelectorAll("[data-ai-report]").forEach(bindReportButton);
    document.querySelectorAll("[data-ai-attach]").forEach(bindAttachButton);

    // ---------- Upload a new PDF report (saved in the medical profile, then attached) ----------

    const fileInput = document.getElementById("aiFileInput");
    const uploadBtn = document.querySelector("[data-ai-upload]");

    // Adds the new report to the side list and to the paperclip menu
    function addReportToLists(id, name) {
        const empty = document.getElementById("aiReportsEmpty");
        if (empty) empty.remove();

        const card = document.getElementById("aiReportsCard");
        if (card) {
            const item = el("button", "ai-item");
            item.type = "button";
            item.title = T.explainWithAI || "";
            item.setAttribute("data-ai-report", id);
            item.setAttribute("data-ai-name", name);
            item.append(icon("file-text", "mc-icon-sm ai-item__icon ai-item__icon--muted"), el("span", "ai-item__name", name), icon("sparkles", "mc-icon-sm ai-item__ask"));
            card.querySelector(".ai-card__title").after(item);
            bindReportButton(item);
        }

        const menu = document.getElementById("aiAttachMenu");
        const divider = document.getElementById("aiAttachDivider");
        if (menu && divider) {
            divider.hidden = false;
            const li = el("li");
            const option = el("button", "dropdown-item");
            option.type = "button";
            option.setAttribute("data-ai-attach", id);
            option.setAttribute("data-ai-name", name);
            option.append(icon("file-text"), document.createTextNode(" " + name));
            li.append(option);
            divider.parentElement.after(li);
            bindAttachButton(option);
        }
        refreshIcons();
    }

    async function uploadReport(file) {
        if (busy || !file) return;
        setBusy(true);
        attachmentBox.hidden = false;
        document.getElementById("aiAttachmentName").textContent = file.name + " · " + (T.uploading || "");

        const data = new FormData();
        data.append("file", file);

        try {
            const res = await fetch(cfg.uploadUrl, {
                method: "POST",
                credentials: "same-origin",
                headers: { "RequestVerificationToken": token },
                body: data
            });
            let json = null;
            try { json = await res.json(); } catch (e) { json = null; }

            if (!res.ok || !json || !json.id) {
                setAttachment(null);
                addError(json && json.error);
                return;
            }
            addReportToLists(json.id, json.name);
            setAttachment({ id: json.id, name: json.name });
        } catch (e) {
            setAttachment(null);
            addError(T.genericError);
        } finally {
            setBusy(false);
            fileInput.value = "";
            input.focus();
        }
    }

    if (uploadBtn && fileInput) {
        uploadBtn.addEventListener("click", function () { fileInput.click(); });
        fileInput.addEventListener("change", function () {
            if (fileInput.files && fileInput.files[0]) uploadReport(fileInput.files[0]);
        });
    }

    const removeBtn = document.getElementById("aiAttachmentRemove");
    if (removeBtn) removeBtn.addEventListener("click", function () { setAttachment(null); });

    document.querySelectorAll("[data-em-topic]").forEach(function (b) {
        b.addEventListener("click", function () {
            const topic = b.getAttribute("data-em-topic");
            send({ message: topic, display: topic, historyText: topic });
        });
    });

    // ---------- Opened from an Ask AI button ----------

    if (!isEmergency) {
        if (cfg.startReport) {
            setTab("report");
            explainReport(cfg.startReport.id, cfg.startReport.name);
        } else if (cfg.startMedicine) {
            askMedicine(cfg.startMedicine.id, cfg.startMedicine.name);
        } else {
            setTab("medicine");
        }
    }
})();

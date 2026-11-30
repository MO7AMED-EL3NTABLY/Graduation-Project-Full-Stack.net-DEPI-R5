// MediCare - Support chat (Patient/Doctor <-> Admin) in real time with SignalR
// - New messages show up on the other side without a refresh, with a sound
// - The form is sent with fetch, so the page doesn't reload while typing
window.MediCareSupport = (function () {
    function escapeHtml(text) {
        const div = document.createElement("div");
        div.textContent = text ?? "";
        return div.innerHTML;
    }

    function formatTime(iso, todayLabel) {
        const d = new Date(iso);
        const lang = document.documentElement.lang || "en";
        const time = d.toLocaleTimeString(lang === "ar" ? "ar-EG" : "en-US", { hour: "numeric", minute: "2-digit", timeZone: "Africa/Cairo" });
        return `${todayLabel} · ${time}`;
    }

    function init(options) {
        const box = document.getElementById("supportMessages");
        const form = document.getElementById("supportForm");
        const activeId = (options.conversationId || "").toLowerCase();

        if (box) box.scrollTop = box.scrollHeight;

        function appendMessage(msg) {
            if (!box) return;
            box.querySelector(".js-empty")?.remove();

            // On the admin page the admin's messages are "mine"; on the patient/doctor page it's the opposite
            const isMine = options.isAdminPage ? msg.isFromAdmin : !msg.isFromAdmin;

            const row = document.createElement("div");
            row.className = "mc-msg-row" + (isMine ? " is-mine" : "");
            row.innerHTML =
                `<div class="mc-bubble mc-bubble--wide">
                    <div>${escapeHtml(msg.text)}</div>
                    <div class="mc-bubble-meta"><span>${formatTime(msg.sentAtUtc, options.todayLabel)}</span></div>
                </div>`;
            box.appendChild(row);
            box.scrollTop = box.scrollHeight;
        }

        // Admin page: update the conversations list (preview + "awaiting reply" dot)
        function updateList(msg) {
            const row = document.querySelector(`[data-conversation-id="${msg.conversationId}" i]`);
            if (!row) { window.location.reload(); return; } // A brand-new conversation
            const preview = row.querySelector(".js-preview");
            if (preview) preview.textContent = msg.text;
            const dot = row.querySelector(".js-awaiting");
            const isActive = (msg.conversationId || "").toLowerCase() === activeId;
            if (dot) dot.style.display = (!msg.isFromAdmin && !isActive) ? "" : "none";
            row.parentElement.insertBefore(row, row.parentElement.querySelector(".mc-thread-row"));
        }

        let connected = false;
        if (typeof signalR !== "undefined") {
            const connection = new signalR.HubConnectionBuilder()
                .withUrl("/hubs/support")
                .withAutomaticReconnect()
                .build();

            connection.on("SupportMessage", msg => {
                const sameConversation = (msg.conversationId || "").toLowerCase() === activeId;
                if (sameConversation) appendMessage(msg);
                if (options.isAdminPage) updateList(msg);

                // Sound only for messages coming from the other side
                const fromOtherSide = options.isAdminPage ? !msg.isFromAdmin : msg.isFromAdmin;
                if (fromOtherSide && window.MediCareSound) window.MediCareSound.play();
            });

            connection.onreconnected(() => { if (activeId) connection.invoke("JoinConversation", activeId); });

            connection.start()
                .then(() => activeId ? connection.invoke("JoinConversation", activeId) : null)
                .then(() => { connected = true; })
                .catch(err => console.warn("SignalR (support):", err));
        }

        // Send without reloading the page
        if (form) {
            form.addEventListener("submit", async e => {
                if (!connected) return; // No live connection: normal post + redirect
                e.preventDefault();
                const input = form.querySelector("input[name='text']");
                const button = form.querySelector("button[type='submit']");
                if (!input.value.trim()) return;

                button.disabled = true;
                try {
                    const res = await fetch(form.action, {
                        method: "POST",
                        body: new FormData(form),
                        headers: { "X-Requested-With": "XMLHttpRequest" }
                    });
                    const data = res.ok ? await res.json() : { ok: false };
                    if (data.ok) {
                        input.value = ""; // The message itself arrives through SignalR
                    } else {
                        alert(data.error || options.errorLabel);
                    }
                } catch {
                    form.submit();
                } finally {
                    button.disabled = false;
                    input.focus();
                }
            });
        }
    }

    return { init };
})();

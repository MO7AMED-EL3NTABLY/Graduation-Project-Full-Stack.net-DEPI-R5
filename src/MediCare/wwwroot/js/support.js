// MediCare - Support chat (Patient/Doctor <-> Admin) in real time with SignalR
window.MediCareSupport = (function () {
    function escapeHtml(text) {
        const div = document.createElement("div");
        div.textContent = text ?? "";
        return div.innerHTML;
    }

    function formatTime(iso, todayLabel) {
        const d = new Date(iso);
        const lang = document.documentElement.lang || "en";
        const time = d.toLocaleTimeString(lang === "ar" ? "ar-EG" : "en-US", {
            hour: "numeric",
            minute: "2-digit",
            timeZone: "Africa/Cairo"
        });
        return `${todayLabel} · ${time}`;
    }

    function init(options) {
        const box = document.getElementById("supportMessages");
        const form = document.getElementById("supportForm");
        const activeId = (options.conversationId || "").toLowerCase();
        const seenKeys = new Set();

        function scrollToBottom() {
            if (!box) return;
            requestAnimationFrame(() => {
                box.scrollTop = box.scrollHeight;
            });
        }

        scrollToBottom();

        function appendMessage(msg) {
            if (!box) return;
            const msgKey = msg.supportMessageId || msg.messageId || msg.id || `${msg.sentAtUtc}|${msg.text}|${msg.isFromAdmin}`;
            if (seenKeys.has(msgKey)) return;
            seenKeys.add(msgKey);

            box.querySelector(".js-empty")?.remove();

            const isMine = options.isAdminPage ? msg.isFromAdmin : !msg.isFromAdmin;

            const row = document.createElement("div");
            row.className = "mc-msg-row" + (isMine ? " is-mine" : "");
            row.innerHTML =
                `<div class="mc-bubble mc-bubble--wide">
                    <div>${escapeHtml(msg.text)}</div>
                    <div class="mc-bubble-meta"><span>${formatTime(msg.sentAtUtc, options.todayLabel)}</span></div>
                </div>`;
            box.appendChild(row);
            scrollToBottom();
        }

        function updateList(msg) {
            const row = document.querySelector(`[data-conversation-id="${msg.conversationId}" i]`);
            if (!row) { window.location.reload(); return; }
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

                const fromOtherSide = options.isAdminPage ? !msg.isFromAdmin : msg.isFromAdmin;
                if (fromOtherSide && window.MediCareSound) window.MediCareSound.play();
            });

            connection.onreconnected(() => {
                if (activeId) connection.invoke("JoinConversation", activeId);
            });

            connection.start()
                .then(() => activeId ? connection.invoke("JoinConversation", activeId) : null)
                .then(() => { connected = true; })
                .catch(err => console.warn("SignalR (support):", err));
        }

        if (form) {
            let sending = false;
            form.addEventListener("submit", async e => {
                if (!connected) return;
                e.preventDefault();
                if (sending) return;

                const input = form.querySelector("input[name='text']");
                const button = form.querySelector("button[type='submit']");
                if (!input.value.trim()) return;

                sending = true;
                button.disabled = true;
                try {
                    const res = await fetch(form.action, {
                        method: "POST",
                        body: new FormData(form),
                        headers: { "X-Requested-With": "XMLHttpRequest" }
                    });

                    if (!res.ok) {
                        alert(options.errorLabel);
                        return;
                    }

                    const ct = (res.headers.get("content-type") || "").toLowerCase();
                    if (ct.includes("application/json")) {
                        const data = await res.json();
                        if (data.ok) {
                            input.value = "";
                            scrollToBottom();
                        } else {
                            alert(data.error || options.errorLabel);
                        }
                    } else {
                        // السيرفر حفظ الرسالة ورجّع Redirect بدل JSON - ممنوع نعمل form.submit تاني!
                        input.value = "";
                        scrollToBottom();
                    }
                } catch {
                    alert(options.errorLabel);
                } finally {
                    sending = false;
                    button.disabled = false;
                    input.focus();
                }
            });
        }
    }

    return { init };
})();
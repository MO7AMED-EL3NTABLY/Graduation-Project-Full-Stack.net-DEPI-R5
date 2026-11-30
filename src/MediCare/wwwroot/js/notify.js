// MediCare - notification sound + live bell counter
// The browser blocks sound until the user clicks/types once on the page (autoplay policy),
// so the sound is "unlocked" on the first interaction.
window.MediCareSound = (function () {
    let ctx = null;

    function getContext() {
        if (!ctx) {
            const AudioCtx = window.AudioContext || window.webkitAudioContext;
            if (!AudioCtx) return null;
            ctx = new AudioCtx();
        }
        return ctx;
    }

    function unlock() {
        const c = getContext();
        if (c && c.state === "suspended") c.resume();
    }
    ["click", "keydown", "touchstart"].forEach(evt =>
        document.addEventListener(evt, unlock, { once: true, passive: true }));

    // Two short soft tones (no audio file needed)
    // Cooldown: the live support message and the bell counter can report the same event - play it once
    let lastPlayed = 0;
    function play() {
        const c = getContext();
        if (!c || c.state !== "running") return;
        if (Date.now() - lastPlayed < 16000) return;
        lastPlayed = Date.now();
        [[880, 0], [1320, 0.14]].forEach(([freq, delay]) => {
            const osc = c.createOscillator();
            const gain = c.createGain();
            osc.type = "sine";
            osc.frequency.value = freq;
            const start = c.currentTime + delay;
            gain.gain.setValueAtTime(0.0001, start);
            gain.gain.exponentialRampToValueAtTime(0.25, start + 0.02);
            gain.gain.exponentialRampToValueAtTime(0.0001, start + 0.25);
            osc.connect(gain).connect(c.destination);
            osc.start(start);
            osc.stop(start + 0.3);
        });
    }

    return { play, unlock };
})();

// The bell in the topbar: reads the count every few seconds, updates the badge and plays the sound when it goes up
window.MediCareBell = (function () {
    function start(countUrl, badgeId, storageKey, intervalMs) {
        const badge = document.getElementById(badgeId);
        if (!badge || !countUrl) return;

        function show(count) {
            if (count > 0) {
                badge.textContent = count > 99 ? "99+" : count;
                badge.style.display = "inline-block";
            } else {
                badge.style.display = "none";
            }
        }

        function check() {
            fetch(countUrl, { headers: { "X-Requested-With": "XMLHttpRequest" }, cache: "no-store" })
                .then(r => r.ok ? r.json() : null)
                .then(data => {
                    if (!data) return;
                    const count = data.count || 0;
                    const last = parseInt(sessionStorage.getItem(storageKey) ?? "-1", 10);
                    if (last >= 0 && count > last) window.MediCareSound.play();
                    sessionStorage.setItem(storageKey, String(count));
                    show(count);
                })
                .catch(() => { });
        }

        check();
        setInterval(check, intervalMs || 15000);
    }

    return { start };
})();

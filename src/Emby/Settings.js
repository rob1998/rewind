define(["emby-button", "emby-input", "emby-checkbox"], function () {
    "use strict";
    const pluginId = "bf594fbd-5811-46c0-a47c-9576241f0643";

    function address(value) {
        try {
            const url = new URL(value);
            if (!/^https?:$/.test(url.protocol) || url.username || url.password || url.search || url.hash)
                return null;
            return url.origin + url.pathname.replace(/\/+$/, "");
        } catch { return null; }
    }

    return function (page) {
        const form = page.querySelector(".rewind-form");
        const fields = form.elements;
        const link = page.querySelector(".rewind-link");
        const status = page.querySelector('[role="status"]');
        const save = form.querySelector('[type="submit"]');
        let settings, remote;

        function updateLink() {
            const override = fields.address.value.trim();
            const base = location.pathname.match(/^(.*?)\/web(?:\/|$)/i)?.[1] || "";
            const publicBase = address(remote);
            const server = override ? address(override) :
                publicBase ? publicBase + (new URL(publicBase).pathname === "/" ? base : "")
                    : location.origin + base;
            fields.address.setCustomValidity(server ? "" : "Use an HTTP or HTTPS address without credentials, parameters or fragments.");
            link.textContent = server ? server + "/rewind/" : "";
            if (server) link.href = link.textContent;
            else link.removeAttribute("href");
        }
        function updateDay() {
            fields.day.max = String(new Date(2000, Number(fields.month.value), 0).getDate());
        }
        fields.address.addEventListener("input", updateLink);
        fields.month.addEventListener("input", updateDay);
        const rebuild = form.querySelector(".rewind-regenerate");
        const last = form.querySelector(".rewind-last");
        const count = form.querySelector(".rewind-count");
        const activity = form.querySelector(".rewind-activity");
        let epoch = 0, timer, saving = false, running = false, requesting = false;

        function controls() {
            save.disabled = !settings || saving || requesting || running;
            rebuild.disabled = save.disabled;
        }

        function admin(action, type) {
            return ApiClient.ajax({
                type,
                url: ApiClient.getUrl("rewind/admin/" + action),
                dataType: "json"
            });
        }

        async function refresh(id, manual = false) {
            clearTimeout(timer);
            if (manual) {
                requesting = true;
                activity.textContent = "Starting generation…";
                controls();
            }
            try {
                const state = await (manual ? admin("rebuild", "POST") : admin("status", "GET"));
                if (id !== epoch) return;
                const read = key => state[key] ?? state[key[0].toUpperCase() + key.slice(1)];
                running = !!read("running");
                const finished = read("finishedUtc");
                const year = read("year");
                const result = read("result");
                last.textContent = running ? "In progress" : finished
                    ? [year, new Date(finished).toLocaleString(), result].filter(Boolean).join(" · ")
                    : "No generation recorded yet. Recaps created before history tracking remain available.";
                const generated = read("generated");
                const total = read("total");
                const showCount = (finished || running) && generated != null && total > 0;
                count.hidden = count.previousElementSibling.hidden = !showCount;
                count.textContent = showCount ? generated + " of " + total + " accounts" : "";
                activity.textContent = running ? "Generating recaps…"
                    : result === "Failed" ? "Generation failed. Check Playback Reporting and the server logs."
                    : result === "Cancelled" ? "Generation cancelled." : "";
                if (running) timer = setTimeout(() => refresh(id), 1500);
            } catch {
                if (id !== epoch) return;
                activity.textContent = manual ? "Could not confirm the rebuild. Checking status…" : "Could not load generation status. Retrying…";
                timer = setTimeout(() => refresh(id), 5000);
            } finally {
                if (id === epoch) {
                    requesting = false;
                    controls();
                }
            }
        }

        rebuild.addEventListener("click", () => {
            if (rebuild.disabled) return;
            if (window.confirm("Regenerate the published edition for every account using the saved settings? This replaces existing recaps using only the history still available in Playback Reporting.")) {
                refresh(++epoch, true);
            }
        });
        page.addEventListener("viewhide", () => {
            ++epoch;
            clearTimeout(timer);
        });
        page.addEventListener("viewshow", async function () {
            const id = ++epoch;
            clearTimeout(timer);
            settings = null;
            requesting = saving = running = false;
            controls();
            last.textContent = count.textContent = "Loading…";
            activity.textContent = "";
            status.textContent = "Loading settings…";
            try {
                const config = await ApiClient.getPluginConfiguration(pluginId);
                const info = await ApiClient.getSystemInfo().catch(() => ({}));
                if (id !== epoch) return;
                remote = info.WanAddress;
                settings = config;
                fields.automatic.checked = settings.Automatic !== false;
                fields.month.value = settings.Month || 12;
                fields.day.value = settings.Day || 1;
                fields.address.value = settings.PublicAddress || "";
                updateDay();
                updateLink();
                status.textContent = "";
                refresh(id);
            } catch {
                if (id === epoch) status.textContent = "Could not load Rewind settings. Reopen this page to retry.";
            }
        });
        form.addEventListener("submit", async function (event) {
            event.preventDefault();
            if (save.disabled || !form.reportValidity()) return;
            const id = epoch;
            saving = true;
            controls();
            try {
                const latest = await ApiClient.getPluginConfiguration(pluginId);
                if (id !== epoch) return;
                const next = Object.assign({}, latest, {
                    Automatic: fields.automatic.checked,
                    Month: Number(fields.month.value),
                    Day: Number(fields.day.value),
                    PublicAddress: fields.address.value.trim()
                });
                await ApiClient.updatePluginConfiguration(pluginId, next);
                if (id !== epoch) return;
                settings = next;
                status.textContent = "Rewind settings saved.";
                refresh(id);
            } catch {
                if (id === epoch) status.textContent = "Could not save your settings. Try again.";
            } finally {
                if (id === epoch) {
                    saving = false;
                    controls();
                }
            }
        });
    };
});

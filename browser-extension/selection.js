(() => {
    if (document.contentType !== "text/html") {
        return;
    }

    const host = document.createElement("offline-speech-selection-toolbar");
    host.hidden = true;
    host.style.cssText = "position:fixed!important;z-index:2147483647!important;margin:0!important";
    const shadow = host.attachShadow({ mode: "closed" });
    const style = document.createElement("style");
    style.textContent = `
        :host([hidden]) { display: none !important; }
        .toolbar { box-sizing: border-box; position: relative; display: flex; align-items: center;
            flex-wrap: wrap; gap: 5px; max-width: calc(100vw - 16px); padding: 5px; background: #fff;
            border: 1px solid #b7c3d6; border-radius: 8px; color: #1c2738; box-shadow: 0 4px 14px #18253a35;
            font: 13px/1.35 system-ui, sans-serif; }
        button { background: #1653c6; color: #fff; border: 0; border-radius: 5px; padding: 6px 10px;
            cursor: pointer; font: 600 13px/1.35 system-ui, sans-serif; }
        button.secondary { background: #e8eef8; color: #1c2738; }
        button:disabled { opacity: .55; cursor: default; }
        button:focus-visible { outline: 2px solid #1471de; outline-offset: 2px; }
        span { max-width: 245px; padding: 2px 4px; overflow-wrap: anywhere; }
        span:empty { display: none; }
        @media (prefers-color-scheme: dark) {
            .toolbar { background: #202838; color: #f3f6fc; border-color: #68758c; }
            button.secondary { background: #39465b; color: #fff; }
        }
    `;
    const toolbar = document.createElement("div");
    toolbar.className = "toolbar";
    toolbar.setAttribute("role", "group");
    toolbar.setAttribute("aria-label", "Offline Speech selection");
    const speak = document.createElement("button");
    speak.type = "button";
    speak.textContent = "Read aloud";
    const stop = document.createElement("button");
    stop.type = "button";
    stop.textContent = "Stop";
    stop.className = "secondary";
    stop.hidden = true;
    const status = document.createElement("span");
    status.setAttribute("role", "status");
    toolbar.append(speak, stop, status);
    shadow.append(style, toolbar);

    let dragging = false;
    let selectionText = "";
    let suppressedText = "";
    let frame = 0;

    function update() {
        frame = 0;
        const selection = document.getSelection();
        const anchor = selection?.anchorNode;
        const anchorElement = anchor?.nodeType === Node.ELEMENT_NODE ? anchor : anchor?.parentElement;

        if (dragging || !selection?.rangeCount || selection.isCollapsed ||
            anchorElement?.closest("input,textarea,[contenteditable]")) {
            host.hidden = true;
            if (selection?.isCollapsed) {
                suppressedText = "";
            }
            return;
        }

        const text = selection.toString().trim();
        if (!text || text === suppressedText) {
            host.hidden = true;
            return;
        }

        const rectangles = Array.from(selection.getRangeAt(0).getClientRects());
        const anchorRect = rectangles.findLast(rect =>
            rect.width > 0 && rect.height > 0 && rect.bottom >= 0 && rect.top <= innerHeight
        );

        if (!anchorRect) {
            host.hidden = true;
            return;
        }

        if (text !== selectionText) {
            status.textContent = "";
        }

        selectionText = text;
        host.hidden = false;
        if (!host.isConnected) {
            document.documentElement.append(host);
        }

        const bounds = toolbar.getBoundingClientRect();
        const left = Math.max(8, Math.min(anchorRect.left, innerWidth - bounds.width - 8));
        const below = anchorRect.bottom + 8;
        const top = below + bounds.height > innerHeight
            ? Math.max(8, anchorRect.top - bounds.height - 8)
            : below;
        host.style.left = `${left}px`;
        host.style.top = `${top}px`;
    }

    function scheduleUpdate() {
        cancelAnimationFrame(frame);
        frame = requestAnimationFrame(update);
    }

    // A pointer click on the controls should leave the webpage selection intact.
    toolbar.addEventListener("pointerdown", event => event.preventDefault());
    document.addEventListener("pointerdown", event => {
        if (event.composedPath().includes(host)) {
            return;
        }
        dragging = true;
        suppressedText = "";
        host.hidden = true;
    }, true);
    for (const type of ["pointerup", "pointercancel"]) {
        document.addEventListener(type, () => {
            dragging = false;
            scheduleUpdate();
        }, true);
    }
    document.addEventListener("selectionchange", scheduleUpdate);
    document.addEventListener("keyup", event => {
        if (event.key === "Escape" && !host.hidden) {
            suppressedText = selectionText;
            host.hidden = true;
        }
    });
    window.addEventListener("resize", scheduleUpdate);
    window.addEventListener("scroll", scheduleUpdate, { capture: true, passive: true });

    speak.addEventListener("click", async event => {
        if (!event.isTrusted || !selectionText || speak.disabled) {
            return;
        }

        speak.disabled = true;
        status.textContent = "Opening Offline Speech…";
        try {
            const reply = await chrome.runtime.sendMessage({ action: "speak", text: selectionText });
            if (reply?.success) {
                stop.hidden = false;
            }
            status.textContent = reply?.success ? "Sent to Offline Speech." : reply?.error ?? "Could not start reading.";
        } catch {
            status.textContent = "Could not reach Offline Speech.";
        } finally {
            speak.disabled = false;
            scheduleUpdate();
        }
    });

    stop.addEventListener("click", async event => {
        if (!event.isTrusted || stop.disabled) {
            return;
        }

        stop.disabled = true;
        try {
            const reply = await chrome.runtime.sendMessage({ action: "stop" });
            stop.hidden = Boolean(reply?.success);
            status.textContent = reply?.success ? "Stopped." : reply?.error ?? "Could not stop playback.";
        } catch {
            status.textContent = "Could not reach Offline Speech.";
        } finally {
            stop.disabled = false;
            scheduleUpdate();
        }
    });
})();

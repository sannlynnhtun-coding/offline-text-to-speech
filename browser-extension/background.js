const host = "com.offline_speech.reader";
const maxMessageBytes = 1024 * 1024;

chrome.runtime.onMessage.addListener((message, sender, respond) => {
    if (sender.id !== chrome.runtime.id || !sender.tab || !/^https?:\/\//.test(sender.url ?? "")) {
        return;
    }

    if (message?.action !== "speak" && message?.action !== "stop") {
        return;
    }

    const request = { action: message.action };
    if (message.action === "speak") {
        if (typeof message.text !== "string" || !message.text.trim()) {
            respond({ success: false, error: "Select some text first." });
            return;
        }

        request.text = message.text;
        if (new TextEncoder().encode(JSON.stringify(request)).byteLength > maxMessageBytes) {
            respond({ success: false, error: "Select a shorter passage." });
            return;
        }
    }

    chrome.runtime.sendNativeMessage(host, request).then(
        reply => respond(reply),
        () => respond({ success: false, error: "Install or update the Offline Speech Windows app, then try again." })
    );
    return true;
});

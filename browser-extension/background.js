const API_URL = "http://127.0.0.1:8642/add";

chrome.runtime.onMessage.addListener((message, _sender, sendResponse) => {
  if (message?.type !== "ADD_VIDEO") return false;

  fetch(API_URL, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ url: message.url }),
  })
    .then((res) => sendResponse({ ok: res.ok }))
    .catch(() => sendResponse({ ok: false, notRunning: true }));

  return true; // keep the message channel open for the async sendResponse above
});

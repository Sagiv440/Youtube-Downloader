const WIDGET_ID = "musicdownloader-widget";
const IDLE_LABEL = "⬇ Add to Youtube Downloader";

// Player container selectors, most specific first. If none match (a YouTube redesign, or a page
// we didn't anticipate), positionWidget() falls back to the frame's own top-right corner rather
// than failing — on an embed iframe the frame *is* the player anyway, so the fallback is correct
// there by construction.
const PLAYER_SELECTORS = ["#movie_player", "ytmusic-player", ".html5-video-player"];

// Returns the canonical watch URL for whatever kind of YouTube document this script is running
// in, or null if this isn't a single-video page/frame at all. Covers two shapes:
//  - a normal watch page: https://www.youtube.com/watch?v=ID
//  - an embedded player iframe on a third-party site: https://www.youtube.com/embed/ID
// (an embed is still a youtube.com/youtube-nocookie.com document — just loaded inside someone
// else's page — so this content script runs inside that iframe the same way it runs on the main
// site, without needing permission to touch the host page at all.)
function getCurrentVideoUrl() {
  const params = new URLSearchParams(location.search);

  if (/\/watch/.test(location.pathname) && params.has("v")) {
    return `https://www.youtube.com/watch?v=${params.get("v")}`;
  }

  const embedMatch = location.pathname.match(/^\/embed\/([\w-]+)/);
  if (embedMatch) {
    return `https://www.youtube.com/watch?v=${embedMatch[1]}`;
  }

  return null;
}

function positionWidget(widget) {
  const player = PLAYER_SELECTORS.map((s) => document.querySelector(s)).find(Boolean);

  if (!player) {
    widget.style.top = "12px";
    widget.style.right = "12px";
    return;
  }

  const rect = player.getBoundingClientRect();
  widget.style.top = `${Math.max(rect.top, 0) + 12}px`;
  widget.style.right = `${Math.max(window.innerWidth - rect.right, 0) + 12}px`;
}

function setExpanded(widget, expanded) {
  widget.classList.toggle("expanded", expanded);
  widget.querySelector("#musicdownloader-toggle").setAttribute("aria-expanded", String(expanded));
  // Keep the hidden button out of tab order while collapsed — it's still in the DOM (for the
  // expand/collapse animation) rather than display:none, so this needs doing explicitly.
  widget.querySelector("#musicdownloader-add-button").tabIndex = expanded ? 0 : -1;
}

function setButtonState(button, label, disabled) {
  button.textContent = label;
  button.disabled = disabled;
}

// Only resets the label back to idle; expand/collapse is governed by hover (see createWidget),
// not by a timer, so this doesn't force-collapse a widget the user is still pointing at.
function resetSoon(button) {
  setTimeout(() => setButtonState(button, IDLE_LABEL, false), 2000);
}

function onAddClick(button) {
  const videoUrl = getCurrentVideoUrl();
  if (!videoUrl) return;

  setButtonState(button, "Adding…", true);

  chrome.runtime.sendMessage({ type: "ADD_VIDEO", url: videoUrl }, (response) => {
    if (chrome.runtime.lastError || !response) {
      setButtonState(button, "Extension error", false);
    } else if (response.notRunning) {
      setButtonState(button, "Not running", false);
    } else if (response.ok) {
      setButtonState(button, "✓ Added", false);
    } else {
      setButtonState(button, "Failed — retry?", false);
    }
    resetSoon(button);
  });
}

function createWidget() {
  const widget = document.createElement("div");
  widget.id = WIDGET_ID;

  const toggle = document.createElement("button");
  toggle.id = "musicdownloader-toggle";
  toggle.type = "button";
  toggle.title = "Youtube Downloader";
  toggle.setAttribute("aria-expanded", "false");
  toggle.textContent = "▾";
  // Click/focus as a fallback for touch and keyboard use, where hover doesn't apply.
  toggle.addEventListener("click", (e) => {
    e.stopPropagation();
    setExpanded(widget, !widget.classList.contains("expanded"));
  });
  toggle.addEventListener("focus", () => setExpanded(widget, true));

  const addButton = document.createElement("button");
  addButton.id = "musicdownloader-add-button";
  addButton.type = "button";
  addButton.tabIndex = -1;
  addButton.textContent = IDLE_LABEL;
  addButton.addEventListener("click", (e) => {
    e.stopPropagation();
    onAddClick(addButton);
  });

  widget.append(toggle, addButton);

  widget.addEventListener("mouseenter", () => setExpanded(widget, true));
  widget.addEventListener("mouseleave", () => setExpanded(widget, false));

  return widget;
}

function ensureButton() {
  const existing = document.getElementById(WIDGET_ID);
  const videoUrl = getCurrentVideoUrl();

  if (!videoUrl) {
    existing?.remove();
    return;
  }

  const widget = existing ?? createWidget();
  if (!existing) document.body.appendChild(widget);

  positionWidget(widget);
}

// Registered once (not per-widget) so re-creating the widget across SPA navigations never
// accumulates duplicate listeners over a long browsing session.
document.addEventListener("click", (e) => {
  const widget = document.getElementById(WIDGET_ID);
  if (widget && !widget.contains(e.target)) setExpanded(widget, false);
});

// YouTube is a single-page app; watch-page navigations don't reload the document. (Embed frames
// don't fire this event, but they also don't need to — the video ID is fixed for the frame's
// lifetime, so the initial ensureButton() call below is enough for those.) The interval also
// keeps the widget's position in sync with the player as the page scrolls/resizes/re-renders,
// without needing dedicated scroll/resize listeners.
document.addEventListener("yt-navigate-finish", ensureButton);
setInterval(ensureButton, 1000);

ensureButton();

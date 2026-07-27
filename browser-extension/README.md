# MusicDownloader browser extension

Adds a small arrow button to the top-right of YouTube video players — including YouTube videos
*embedded on other sites* (news articles, blogs, forums, anywhere with a YouTube iframe player).
Hovering over it expands to reveal "⬇ Add to MusicDownloader"; clicking that sends the video's URL
to the MusicDownloader desktop app, which must already be running (the app listens on
`http://127.0.0.1:8642` while open).

## Install (Chrome, unpacked)

1. Open `chrome://extensions`.
2. Turn on **Developer mode** (top-right toggle).
3. Click **Load unpacked** and select this `browser-extension/` folder.
4. Open any `youtube.com`/`music.youtube.com` video, or any other site with an embedded YouTube
   player — a small red arrow appears in the top-right corner of the player. Hover over it to
   reveal the Add button, then click that to add the video to MusicDownloader's queue.

## How it works

- `content.js` injects the widget into any document whose own URL is a YouTube watch page
  (`youtube.com/watch?v=...`) or a YouTube embed player (`youtube.com/embed/...` or the
  `youtube-nocookie.com` equivalent), and re-injects it on YouTube's SPA navigations. It's
  positioned against the actual player element's bounding box (`#movie_player` and a couple of
  fallback selectors), not just the page corner — on a normal youtube.com watch page the player
  sits below YouTube's own header, so anchoring to the page corner would land on top of their UI
  instead of the player's.
- An embedded player on a third-party site is still, technically, a `youtube.com` document — it's
  just displayed inside someone else's page via an `<iframe>`. The manifest sets
  `"all_frames": true` on the content script, so Chrome injects it into that iframe directly, based
  on the iframe's *own* URL. This is why the extension only needs `host_permissions` for
  `127.0.0.1` and never needs "read and change data on every site you visit" — it never touches
  the third-party host page at all, only the YouTube-owned iframe sitting inside it.
- Hovering the widget expands it (animated via CSS) to reveal the Add button; clicking it messages
  `background.js` (the extension's service worker).
- `background.js` does the actual `fetch()` to `http://127.0.0.1:8642/add` — routing the request
  through the background worker (rather than `content.js` directly) means it runs with the
  extension's declared `host_permissions`, so it isn't subject to the page's CORS restrictions and
  the desktop app doesn't need to implement CORS headers at all.
- The desktop app (`Services/LocalApiServer.cs`) only binds to the loopback interface
  (`127.0.0.1`), so nothing outside this machine can reach it.

## Limitations

- The app has to already be open — the browser can't launch a desktop app on its own. If it's not
  running, the button shows "MusicDownloader not running".
- The button always shows "✓ Added" once the app accepts the request, even if that video was
  already in the queue (the app itself just no-ops on duplicates rather than treating it as an
  error, same as pasting a duplicate URL into the app's own URL box).
- Only works for standard `<iframe src="youtube.com/embed/...">` embeds — a site that builds its
  own custom player against YouTube's IFrame API in some non-standard way, or sandboxes the iframe
  without `allow-scripts`, won't get the button.
- The button is a fixed overlay in the corner of the player frame, not a control merged into
  YouTube's own player UI — YouTube's internal player DOM changes too often to inject into
  reliably, so this trades a slightly less "native" look for something that won't silently break.

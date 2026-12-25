// Window around the web client that the Unity package serves. Everything else lives in index.html.
const { app, BrowserWindow, Menu, protocol } = require("electron");
const path = require("path");

// Rejects when the form connects by itself before it finishes loading: not an error.
const showForm = (win, hash) => win.loadFile(path.join(__dirname, "ui", "connect.html"), { hash }).catch(() => {});

// Chromium only decodes video in hardware on secure pages and the server has no https. This window opens nothing else.
protocol.registerSchemesAsPrivileged([{ scheme: "http", privileges: { standard: true, secure: true, supportFetchAPI: true } }]);

app.whenReady().then(() => {
  Menu.setApplicationMenu(null); // its shortcuts (Ctrl+R, Ctrl+W…) belong to the game
  const win = new BrowserWindow({
    width: 1280, height: 800, backgroundColor: "#111111",
    webPreferences: { autoplayPolicy: "no-user-gesture-required", backgroundThrottling: false },
  });
  const page = win.webContents;

  page.session.setPermissionRequestHandler((_, permission, done) => done(false)); // a secure page could use the microphone or camera
  page.setWindowOpenHandler(() => ({ action: "deny" }));
  // Loaded from here, or the server takes the form for a foreign website and answers 403.
  page.on("will-navigate", (e, url) => { e.preventDefault(); if (url.startsWith("http://")) win.loadURL(url).catch(() => {}); });
  page.on("did-fail-load", (e, code, text, url, isMainFrame) => {
    if (isMainFrame && code !== -3) showForm(win, "error"); // -3: replaced by another load
  });
  page.on("did-finish-load", () => { if (page.getURL().startsWith("http://")) page.executeJavaScript("toggleSound()").catch(() => {}); });
  page.on("before-input-event", (e, key) => {
    if (key.type !== "keyDown" || (key.key !== "F10" && key.key !== "F11")) return;
    e.preventDefault();
    if (key.key === "F11") win.setFullScreen(!win.isFullScreen()); else showForm(win, "change");
  });
  showForm(win);
});
app.on("window-all-closed", () => app.quit());

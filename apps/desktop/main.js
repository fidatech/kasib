/*
 * Kasib for Windows: the live system of the business in its own window.
 *
 * - The first time it opens kasib.af/app, where the user types the address of the business; after that it opens
 *   that business directly ("Another business" on the sign-in page, or the Kasib menu, goes back to the first screen).
 * - Pages of kasib.af stay in the app; WhatsApp, phone, email and other sites open in the programs of the computer.
 * - Excel files are saved where the user chooses; PDF pages open in their own window and print as in a browser.
 * - The page adds "KasibApp/<version> (Desktop)" to the browser name, so the system knows it is inside the app.
 */
const { app, BrowserWindow, Menu, shell, session, dialog } = require('electron');
const fs = require('fs');
const path = require('path');

const BASE = 'kasib.af';
const FIRST = `https://${BASE}/app`;

// ---------------------------------------------------------------- remembered: the business and the window
const settingsFile = () => path.join(app.getPath('userData'), 'settings.json');
let settings = {};
const load = () => { try { settings = JSON.parse(fs.readFileSync(settingsFile(), 'utf8')); } catch (e) { settings = {}; } };
const save = () => { try { fs.writeFileSync(settingsFile(), JSON.stringify(settings)); } catch (e) { /* the next time, then */ } };

const isOurs = (url) => {
    try {
        const u = new URL(url);
        return u.protocol === 'https:' && (u.hostname === BASE || u.hostname.endsWith('.' + BASE));
    } catch (e) { return false; }
};

/** true when the link stays in the app; the first screen and the jump to a business stay, the rest of the website opens in the browser */
const staysHere = (url) => {
    if (!isOurs(url)) return false;
    const u = new URL(url);
    if (u.hostname !== BASE) return true;
    return /^\/(app|open|language)(\/|$)/.test(u.pathname);
};

const remember = (url) => {
    if (!isOurs(url)) return;
    const u = new URL(url);
    if (u.hostname === BASE && u.pathname.startsWith('/app') && u.searchParams.has('switch')) {
        delete settings.host; save();
    } else if (u.hostname !== BASE && u.hostname !== 'www.' + BASE && settings.host !== u.hostname) {
        settings.host = u.hostname; save();
    }
};

const startUrl = () => (settings.host ? `https://${settings.host}/` : FIRST);

// ---------------------------------------------------------------- the window
let win = null;

function offline(view, failed) {
    view.loadFile(path.join(__dirname, 'offline.html'), { query: { u: failed || startUrl() } });
}

function guard(contents) {
    contents.on('will-navigate', (event, url) => {
        if (url.startsWith('file:')) return;
        if (!staysHere(url)) { event.preventDefault(); shell.openExternal(url); }
    });
    contents.on('did-navigate', (event, url) => remember(url));
    contents.setWindowOpenHandler(({ url }) => {
        // a PDF or a receipt of the system opens in a window of its own; everything else outside
        if (isOurs(url)) {
            return { action: 'allow', overrideBrowserWindowOptions: { width: 1000, height: 800, autoHideMenuBar: true, backgroundColor: '#ffffff', icon: path.join(__dirname, 'assets', 'icon.png') } };
        }
        shell.openExternal(url);
        return { action: 'deny' };
    });
    contents.on('did-create-window', (child) => guard(child.webContents));
    contents.on('did-fail-load', (event, code, description, url, isMainFrame) => {
        // -3: the load was replaced by another one, not a failure
        if (isMainFrame && code !== -3 && isOurs(url)) offline(contents, url);
    });
}

function createWindow() {
    const bounds = settings.bounds || { width: 1280, height: 820 };
    win = new BrowserWindow({
        ...bounds,
        minWidth: 960,
        minHeight: 600,
        title: 'Kasib',
        backgroundColor: '#f6efe2',
        icon: path.join(__dirname, 'assets', 'icon.png'),
        autoHideMenuBar: true,
        show: false,
        webPreferences: { contextIsolation: true, sandbox: true, nodeIntegration: false, spellcheck: false },
    });
    if (settings.maximized) win.maximize();
    win.once('ready-to-show', () => win.show());
    const keep = () => {
        if (!win.isMaximized() && !win.isMinimized()) settings.bounds = win.getBounds();
        settings.maximized = win.isMaximized();
        save();
    };
    win.on('resize', keep);
    win.on('move', keep);
    win.on('close', keep);
    guard(win.webContents);
    win.loadURL(startUrl());
}

// ---------------------------------------------------------------- the menu (Alt shows it)
function menu() {
    const go = (url) => win && win.loadURL(url);
    Menu.setApplicationMenu(Menu.buildFromTemplate([
        {
            label: 'Kasib',
            submenu: [
                { label: 'Home of my business', accelerator: 'Alt+Home', click: () => go(startUrl()) },
                { label: 'Another business', click: () => { delete settings.host; save(); go(FIRST + '?switch=1'); } },
                { label: 'Open in the browser', click: () => win && shell.openExternal(win.webContents.getURL()) },
                { type: 'separator' },
                { label: 'kasib.af', click: () => shell.openExternal(`https://${BASE}`) },
                { label: 'About Kasib', click: () => dialog.showMessageBox(win, { type: 'info', title: 'Kasib', message: `Kasib ${app.getVersion()}`, detail: 'Simple accounting for every business.\nMade by Fida Technologies, Kabul.\ninfo@fida.af · +93 785 115 124' }) },
                { type: 'separator' },
                { role: 'quit', label: 'Quit' },
            ],
        },
        { label: 'Edit', submenu: [{ role: 'undo' }, { role: 'redo' }, { type: 'separator' }, { role: 'cut' }, { role: 'copy' }, { role: 'paste' }, { role: 'selectAll' }] },
        {
            label: 'View',
            submenu: [
                { label: 'Back', accelerator: 'Alt+Left', click: () => win && win.webContents.navigationHistory.canGoBack() && win.webContents.navigationHistory.goBack() },
                { label: 'Forward', accelerator: 'Alt+Right', click: () => win && win.webContents.navigationHistory.canGoForward() && win.webContents.navigationHistory.goForward() },
                { role: 'reload', accelerator: 'F5' },
                { type: 'separator' },
                { role: 'zoomIn' }, { role: 'zoomOut' }, { role: 'resetZoom' },
                { type: 'separator' },
                { role: 'togglefullscreen' },
            ],
        },
    ]));
}

// ---------------------------------------------------------------- start
if (!app.requestSingleInstanceLock()) {
    app.quit();
} else {
    app.on('second-instance', () => {
        if (win) { if (win.isMinimized()) win.restore(); win.focus(); }
    });
    app.whenReady().then(() => {
        load();
        session.defaultSession.setUserAgent(`${session.defaultSession.getUserAgent()} KasibApp/${app.getVersion()} (Desktop)`);
        // nothing of the system asks for the camera, the microphone or the location
        session.defaultSession.setPermissionRequestHandler((contents, permission, callback) => callback(permission === 'clipboard-sanitized-write' || permission === 'fullscreen'));
        menu();
        createWindow();
    });
    app.on('window-all-closed', () => app.quit());
}

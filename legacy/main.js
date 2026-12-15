// Hlavní proces: okno aplikace, online přístup ke katalogům, datasheety, uložená data uživatele.
const { app, BrowserWindow, ipcMain, shell, dialog, Menu, net } = require('electron');
const path = require('path');
const fs = require('fs');
const { SERIES, pdfText, parseText } = require('./oez-parse');

// Aplikace smí online přistupovat jen k webům výrobců a jejich CDN.
const ALLOWED = ['oez.cz', 'oez.com', 'schrack.com', 'schrackcdn.com', 'schrack.cz', 'siemens.com', 'cicservice.siemens.com',
  'eaton.com', 'lapp.com', 'lappkabel.cz', 'hornbach.cz'];
const allowed = u => { try { const h = new URL(u).hostname; return ALLOWED.some(d => h === d || h.endsWith('.' + d)); } catch { return false; } };
const UA = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) KonfiguratorJisteni/1.0';
const userFile = () => path.join(app.getPath('userData'), 'db-user.json');

async function get(url, as = 'text') {
  if (!allowed(url)) throw new Error('Nepovolený server: ' + url);
  const res = await net.fetch(url, { headers: { 'User-Agent': UA, 'Accept-Language': 'cs-CZ,cs;q=0.9,en;q=0.8' } });
  if (!res.ok) throw new Error(`HTTP ${res.status} – ${url}`);
  return as === 'buf' ? Buffer.from(await res.arrayBuffer()) : await res.text();
}

let win;
function createWindow() {
  win = new BrowserWindow({
    width: 1480, height: 960, minWidth: 980, minHeight: 640, backgroundColor: '#f5f4f0', show: false,
    title: 'Konfigurátor jištění a kabeláže',
    webPreferences: { preload: path.join(__dirname, 'preload.js'), contextIsolation: true, nodeIntegration: false, sandbox: true }
  });
  win.loadFile(path.join(__dirname, 'src', 'index.html'));
  win.once('ready-to-show', () => win.show());
  // Odkazy z aplikace otevírat ve výchozím prohlížeči.
  win.webContents.setWindowOpenHandler(({ url }) => { if (/^https?:/.test(url)) shell.openExternal(url); return { action: 'deny' }; });
  win.webContents.on('will-navigate', (e, url) => { if (!url.startsWith('file:')) { e.preventDefault(); shell.openExternal(url); } });
}

Menu.setApplicationMenu(Menu.buildFromTemplate([
  { label: 'Soubor', submenu: [{ role: 'reload', label: 'Obnovit' }, { type: 'separator' }, { role: 'quit', label: 'Konec' }] },
  { label: 'Zobrazení', submenu: [{ role: 'zoomIn', label: 'Přiblížit' }, { role: 'zoomOut', label: 'Oddálit' }, { role: 'resetZoom', label: 'Původní velikost' }, { role: 'togglefullscreen', label: 'Celá obrazovka' }, { type: 'separator' }, { role: 'toggleDevTools', label: 'Vývojářské nástroje' }] }
]));

app.whenReady().then(() => {
  createWindow();
  app.on('activate', () => { if (BrowserWindow.getAllWindows().length === 0) createWindow(); });
});
app.on('window-all-closed', () => { if (process.platform !== 'darwin') app.quit(); });

/* ---------- uložená data uživatele ---------- */
ipcMain.handle('store:load', () => { try { return JSON.parse(fs.readFileSync(userFile(), 'utf8')); } catch { return null; } });
ipcMain.handle('store:save', (_e, data) => { fs.mkdirSync(path.dirname(userFile()), { recursive: true }); fs.writeFileSync(userFile(), JSON.stringify(data)); return true; });

/* ---------- aktualizace katalogu OEZ z oficiálních PDF ---------- */
ipcMain.handle('oez:refresh', async (e) => {
  const out = { mcb: [], rcd: [], errors: [], date: new Date().toISOString() };
  for (const [ser, cfg] of Object.entries(SERIES)) {
    try {
      e.sender.send('progress', `Stahuji katalog OEZ ${ser}…`);
      const buf = await get(cfg.url, 'buf');
      e.sender.send('progress', `Zpracovávám katalog OEZ ${ser} (${(buf.length / 1e6).toFixed(1)} MB)…`);
      const r = parseText(ser, await pdfText(buf));
      out.mcb.push(...r.mcb); out.rcd.push(...r.rcd);
    } catch (err) { out.errors.push(`${ser}: ${err.message}`); }
  }
  return out;
});

/* ---------- Schrack: aktuální cena a datasheet z e-shopu výrobce ---------- */
function schrackUrl(it) {
  const ch = it.ch.toLowerCase();
  return `https://www.schrack.com/shop/miniature-circuit-breaker-mcb-${ch}-${it.In}a-${it.p}-pole-6ka-${it.code.toLowerCase()}.html`;
}
ipcMain.handle('schrack:item', async (_e, it) => {
  const url = it.doc && it.doc.includes('schrack.com/shop') ? it.doc : schrackUrl(it);
  const html = await get(url);
  const m = html.match(/"id":"([A-Z0-9]+)--","brand":"[^"]*","category":"[^"]*","price":([0-9.]+)/);
  if (!m || m[1] !== it.code.toUpperCase()) throw new Error('Produkt nenalezen: ' + it.code);
  const ds = [...new Set((html.match(/https:\/\/image\.schrackcdn\.com\/datenblaetter\/[^"']+\.pdf/g) || []))];
  return { price: { v: Math.round(parseFloat(m[2]) * 100) / 100, cur: 'EUR', vat: false, src: 'Schrack e-shop (ceník)', url, date: new Date().toISOString().slice(0, 10) }, datasheets: ds, url };
});

/* ---------- datasheety ---------- */
ipcMain.handle('ds:schrack', async (_e, url) => {
  const html = await get(url);
  return [...new Set((html.match(/https:\/\/image\.schrackcdn\.com\/datenblaetter\/[^"']+\.pdf/g) || []))];
});
ipcMain.handle('ds:open', async (_e, url, inApp) => {
  if (!allowed(url)) throw new Error('Nepovolený server');
  if (!inApp) { await shell.openExternal(url); return true; }
  const w = new BrowserWindow({ width: 1000, height: 1100, title: 'Datasheet', autoHideMenuBar: true, webPreferences: { plugins: true, sandbox: true, contextIsolation: true } });
  w.webContents.setWindowOpenHandler(({ url: u }) => { shell.openExternal(u); return { action: 'deny' }; });
  await w.loadURL(url, { userAgent: UA });
  return true;
});
ipcMain.handle('open:external', (_e, url) => { if (/^https?:/.test(url)) shell.openExternal(url); });

/* ---------- soubory ---------- */
ipcMain.handle('file:save', async (_e, name, content, kind) => {
  const json = kind === 'json', kjz = /\.kjz$/i.test(String(name));
  const r = await dialog.showSaveDialog(win, { defaultPath: name, filters: [json ? (kjz ? { name: 'Zakázka konfigurátoru', extensions: ['kjz'] } : { name: 'Projekt konfigurátoru', extensions: ['kjp', 'json'] }) : { name: 'CSV', extensions: ['csv'] }] });
  if (r.canceled || !r.filePath) return null;
  fs.writeFileSync(r.filePath, (json ? '' : '\ufeff') + content, 'utf8'); return r.filePath;
});
ipcMain.handle('file:open', async (_e, kind) => {
  const r = await dialog.showOpenDialog(win, { properties: ['openFile'], filters: kind === 'json' ? [{ name: 'Zakázka nebo projekt konfigurátoru', extensions: ['kjz', 'kjp', 'json'] }] : [{ name: 'Ceník CSV', extensions: ['csv', 'txt'] }] });
  if (r.canceled || !r.filePaths[0]) return null;
  const buf = fs.readFileSync(r.filePaths[0]);
  let txt = buf.toString('utf8');
  if (txt.includes('�')) txt = new TextDecoder('windows-1250').decode(buf); // české ceníky bývají v CP1250
  return { name: path.basename(r.filePaths[0]), text: txt.replace(/^﻿/, '') };
});

// Tisk / PDF kusovníku – vytiskne aktuální okno (CSS @media print zobrazí jen tiskovou sestavu)
ipcMain.handle('print:pdf', async (e, name) => {
  const r = await dialog.showSaveDialog(win, { defaultPath: name || 'kusovnik.pdf', filters: [{ name: 'PDF', extensions: ['pdf'] }] });
  if (r.canceled || !r.filePath) return null;
  const data = await e.sender.printToPDF({ pageSize: 'A4', printBackground: true, margins: { marginType: 'default' } });
  fs.writeFileSync(r.filePath, data); return r.filePath;
});
ipcMain.handle('print:dialog', (e) => new Promise(res => e.sender.print({ printBackground: true }, (ok, err) => res(ok ? true : (err || false)))));

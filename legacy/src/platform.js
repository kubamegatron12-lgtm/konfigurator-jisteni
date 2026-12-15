'use strict';
/* Platformní vrstva pro Android (Capacitor). V desktopové verzi (Electron) je window.api
   definováno v preload.js a tento skript nic nedělá; v běžném prohlížeči také ne. */
(() => {
  const C = window.Capacitor;
  if (window.api || !C || typeof C.isNativePlatform !== 'function' || !C.isNativePlatform()) return;
  const P = (plugin, method, opt) => C.nativePromise(plugin, method, opt || {});
  const ONLY_DESKTOP = 'Funkce je dostupná jen ve verzi pro Windows (online čtení katalogů výrobce).';
  const STORE_FILE = 'kj-store.json';

  const pickFile = accept => new Promise(resolve => {
    const i = document.createElement('input'); i.type = 'file'; i.accept = accept; i.style.display = 'none';
    document.body.appendChild(i);
    i.addEventListener('change', async () => {
      const f = i.files && i.files[0]; i.remove();
      if (!f) { resolve(null); return; }
      const buf = await f.arrayBuffer();
      let text;
      try { text = new TextDecoder('utf-8', { fatal: true }).decode(buf); } catch (e) { text = new TextDecoder('windows-1250').decode(buf); }
      resolve({ name: f.name, text: text.replace(/^﻿/, '') });
    }, { once: true });
    i.click();
  });

  window.api = {
    desktop: false,
    mobile: true,
    async loadStore() {
      try { const r = await P('Filesystem', 'readFile', { path: STORE_FILE, directory: 'DATA', encoding: 'utf8' }); return JSON.parse(r.data); }
      catch (e) { try { return JSON.parse(localStorage.getItem('kj-store') || 'null'); } catch (e2) { return null; } }
    },
    saveStore(s) {
      const data = JSON.stringify(s);
      try { localStorage.setItem('kj-store', data); } catch (e) { /* kvóta */ }
      return P('Filesystem', 'writeFile', { path: STORE_FILE, directory: 'DATA', encoding: 'utf8', data }).catch(() => null);
    },
    /* Uložení souboru: zapíše se do mezipaměti aplikace a otevře se systémová nabídka Sdílet
       (Uložit na Disk, Soubory, e-mail…). Kopie zůstává i v Dokumentech aplikace. */
    async saveFile(name, content, kind) {
      const data = kind === 'json' ? content : '﻿' + content;
      const w = await P('Filesystem', 'writeFile', { path: name, directory: 'CACHE', encoding: 'utf8', data });
      try { await P('Filesystem', 'writeFile', { path: 'Konfigurator/' + name, directory: 'DOCUMENTS', encoding: 'utf8', data, recursive: true }); } catch (e) { /* bez oprávnění – nevadí */ }
      try { await P('Share', 'share', { title: name, dialogTitle: 'Uložit nebo odeslat ' + name, files: [w.uri] }); }
      catch (e) { if (!/cancel/i.test(String(e && e.message))) throw e; return null; }
      return name;
    },
    openFile(kind) { return pickFile(kind === 'json' ? '.kjz,.kjp,.json,application/json,application/octet-stream' : '.csv,.txt,text/csv,text/plain'); },
    async print() {
      try { await P('KjPrint', 'print', { name: 'Kusovník' }); return true; } catch (e) { return String(e && e.message || e); }
    },
    async printPdf(name) {
      await P('KjPrint', 'print', { name: String(name || 'kusovnik').replace(/\.pdf$/i, '') });
      return 'tiskový dialog Androidu – zvolte „Uložit jako PDF“';
    },
    async openDatasheet(url) { await P('Browser', 'open', { url }); },
    async openExternal(url) { await P('Browser', 'open', { url }); },
    async schrackDatasheets() { return []; },
    async refreshOez() { throw new Error(ONLY_DESKTOP); },
    async schrackItem() { throw new Error(ONLY_DESKTOP); },
    onProgress() {}
  };
  document.documentElement.classList.add('mobile');
})();

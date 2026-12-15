// Generátor referenčních („golden“) dat z původní JS verze 1.6.0 (legacy/src) pro porovnávací testy jádra v Rustu.
// Spuštění: node tools/golden/gen-golden.js  (vyžaduje Playwright s Chromiem)
// Výstup: crates/kj-core/tests/fixtures/golden.json.gz
// Kopie legacy/src se v dočasné složce doplní o testovací přístup k vnitřnímu stavu (WS, UI, kusovník, CSV, tisk);
// výpočty ani kresba se nemění.
const fs = require('fs'), path = require('path'), os = require('os'), zlib = require('zlib'), crypto = require('crypto');
const { chromium } = require('playwright');
const ROOT = path.resolve(__dirname, '../..');
const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'kj-golden-'));
for (const f of fs.readdirSync(path.join(ROOT, 'legacy/src'))) fs.copyFileSync(path.join(ROOT, 'legacy/src', f), path.join(tmp, f));
let app = fs.readFileSync(path.join(tmp, 'app.js'), 'utf8');
const rep = (a, b) => { if (!app.includes(a)) throw new Error('patch: ' + a); app = app.replace(a, b); };
rep('get SUM() { return SUM; },', 'get SUM() { return SUM; }, get WS() { return WS; }, setWs(w) { WS = w; }, UI, bomAgg, wsAgg, buildPrint, exportBom, get DB() { return DB; }, wsInit, get STORE() { return STORE; },');
rep("try { const p = await saveFileAny(name, csv, 'csv');", "if (window.__CSV) { window.__CSV.push([name, csv]); return; } try { const p = await saveFileAny(name, csv, 'csv');");
fs.writeFileSync(path.join(tmp, 'app.js'), app);
const URL = 'file://' + path.join(tmp, 'index.html') + '?selftest';

(async () => {
  const b = await chromium.launch(); const p = await b.newPage({ viewport: { width: 1500, height: 950 }, locale: 'cs-CZ' });
  await p.clock.setFixedTime(new Date(2026, 11, 15, 12, 0, 0));
  const errs = []; p.on('pageerror', e => errs.push(e.message));
  await p.goto(URL); await p.waitForFunction(() => window.__KT, null, { timeout: 15000 });
  const out = await p.evaluate(() => {
    const K = window.__KT, txt = h => { const d = document.createElement('div'); d.innerHTML = h || ''; return d.textContent; };
    let seed = 12345; const rnd = () => { seed |= 0; seed = seed + 0x6D2B79F5 | 0; let t = Math.imul(seed ^ seed >>> 15, 1 | seed); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296; };
    const pickR = a => a[Math.floor(rnd() * a.length)];
    const r6 = v => v == null || typeof v !== 'number' ? v : Math.round(v * 1e6) / 1e6;
    const prL = pr => pr ? [r6(pr.vat), pr.st] : null;
    function runCase(name, prjIn, opts = {}) {
      K.loadPrj(prjIn); K.PRJ.items.forEach(it => { it.id = 'i' + it.num; });
      K.setWs({ v: 1, name: 'Golden', customer: '', site: '', note: '', active: 0, projects: [K.PRJ] });
      const prj = JSON.parse(JSON.stringify(K.PRJ));
      K.recalc(); K.showTab('AC'); K.drawPage(); const svgAC = document.getElementById('sch').getAttribute('viewBox') + '|' + document.getElementById('sch').innerHTML;
      K.showTab('DC'); K.drawPage(); const svgDC = document.getElementById('sch').getAttribute('viewBox') + '|' + document.getElementById('sch').innerHTML; K.showTab('AC');
      const items = K.PRJ.items.map(it => {
        const e = K.EV[it.id];
        return { id: it.id, item: JSON.parse(JSON.stringify(it)), ib: r6(e.ib), P: r6(e.P), pass: e.pass, err: e.err, warn: e.warn, phase: e.phase, short: e.short, total: r6(e.total),
          msgs: (e.msgs || []).map(m => [m.cls, m.t, m.p, m.std]),
          bom: (e.bom || []).map(l => [l.bmk, l.desc, l.m, l.code, l.ord, r6(l.q), l.unit, ...prL(l.pr), l.ver]),
          txt: { kpis: txt(e.kpis), meters: txt(e.meters), reco: txt(e.reco), mfr: txt(e.mfr), norm: txt(e.norm), dc: txt(e.dcHtml), cmp: txt(e.cmp) } };
      });
      const S = K.SUM, A = K.bomAgg();
      const sum = { Lph: S.Lph, pv: S.pv, beta: S.beta, Imax: r6(S.Imax), mainIn: S.mainIn, Pac: r6(S.Pac), Ppv: r6(S.Ppv), tot: prL(S.tot), bad: S.bad.map(x => x.id), err: S.err, warn: S.warn,
        groups: S.groups.map(g => [g.U, g.items.map(x => x.id), r6(g.I), r6(g.src)]) };
      const bom = { rows: A.rows.map(r => [r.pos, r.bmk, r.desc, r.m, r.code, r.ord, r6(r.q), r.unit, ...prL(r.pr), r.ver, r.bmks]), known: r6(A.known), missing: A.missing };
      let csv = null, print = null;
      if (opts.io) { window.__CSV = []; K.UI.bomScope = 'prj'; K.exportBom(); csv = window.__CSV[0]; K.buildPrint(); print = document.getElementById('printArea').innerHTML; }
      return { name, prj, items, sum, bom, svgAC, svgDC, csv, print };
    }
    const cases = [];
    for (const earth of Object.keys(K.EARTH)) for (const supply of Object.keys(K.NET)) for (const category of ['domestic', 'industrial']) for (const prot of Object.keys(K.PROT)) {
      const name = `${earth}/${supply}/${category}/${prot}`;
      K.loadPrj({ name: 'T', supply, earth, category, prot, ra: 30, items: [] });
      const types = Object.entries(K.LOAD).filter(([, v]) => v.cats.includes(category)).map(([k]) => ['ac', k]);
      Object.keys(K.DCT).forEach(k => types.push(['dc', k])); types.push(['pv', 'pv']);
      types.forEach(([kind, t]) => K.add(kind, t));
      const made = K.PRJ.items.map(it => ({ kind: it.kind, type: it.type, item: JSON.parse(JSON.stringify(it)) }));
      const c = runCase(name, JSON.parse(JSON.stringify(K.PRJ)), { io: cases.length % 17 === 0 });
      c.made = made; cases.push(c);
    }
    // náhodné varianty parametrů
    const DBm = K.DB;
    for (let n = 0; n < 160; n++) {
      const earth = pickR(Object.keys(K.EARTH)), supply = pickR(Object.keys(K.NET)), category = pickR(['domestic', 'industrial']), prot = pickR(Object.keys(K.PROT));
      const mfrMode = pickR(['auto', 'auto', 'fixed']), manufacturer = pickR(['OEZ', 'Eaton', 'Siemens', 'Schrack Technik']);
      K.loadPrj({ name: 'R' + n, code: n % 3 ? '+R' + n : '', supply, earth, category, prot, mfrMode, manufacturer, ra: pickR([10, 30, 100, 1700, 2000]), ik: pickR([3, 6, 10, 15, 25]), zs0: pickR([0.1, 0.35, 0.8, 1.5]), beta: pickR([0.5, 0.7, 1]), items: [] });
      const cnt = 1 + Math.floor(rnd() * 5);
      for (let k = 0; k < cnt; k++) {
        const kind = pickR(['ac', 'ac', 'ac', 'dc', 'pv']);
        const type = kind === 'ac' ? pickR(Object.keys(K.LOAD)) : kind === 'dc' ? pickR(Object.keys(K.DCT)) : 'pv';
        const it = K.add(kind, type);
        if (kind === 'ac') {
          it.power = pickR([0.1, 0.5, 2.3, 3.7, 7.5, 11, 22, 45, 90]); it.length = pickR([2, 10, 25, 60, 150, 400]); it.installMethod = pickR(Object.keys(K.LOAD) && ['C', 'B2', 'A2', 'E', 'D1']);
          it.temp = pickR([10, 25, 30, 40, 55]); it.grouping = pickR([1, 2, 3, 6, 9]); it.humidity = pickR(['normal', 'elevated', 'wet']); it.cableFamily = pickR(['CYKY', 'CXKH', 'OLFLEX']);
          it.maxDrop = pickR([1, 3, 5, 8]); it.upCable = rnd() < .3; it.upBreaker = rnd() < .3; it.rcdDemand = pickR(['no', 'no', '30mA', 'rcbo']); it.dcKind = pickR(['auto', 'auto', 'none', 'pulse', 'mixed', 'smooth', 'ev']);
          it.currentMode = rnd() < .2 ? 'manual' : 'calc'; it.ibManual = pickR([3, 10, 16, 40, 80]); it.cosphi = pickR([0.6, 0.85, 0.95, 1]); it.phase = pickR(['auto', 'auto', 'L1', 'L2', 'L3']);
          it.ik = pickR([3, 6, 10, 20]); it.zs0 = pickR([0.1, 0.35, 1.2]);
          if (rnd() < .25) { const c = DBm.mcb.filter(x => !x.dc); it.selBr = pickR(c).code; }
          if (rnd() < .2) it.selBr = pickR(DBm.fuse).code;
          if (rnd() < .25) it.selRcd = rnd() < .3 ? 'none' : pickR(DBm.rcd).code;
          if (rnd() < .25) it.selCab = String(pickR([1.5, 2.5, 4, 6, 10, 16, 25, 35]));
        } else if (kind === 'dc') {
          it.U = pickR([12, 24, 48, 110, 230, 400, 600]); it.power = pickR([5, 60, 500, 2000, 8000]); it.length = pickR([2, 10, 40, 120]); it.ins = pickR(['PVC', 'XLPE']); it.mat = pickR(['Cu', 'Al']);
          it.tripChar = pickR(['B', 'C']); it.upCable = rnd() < .3; it.upBreaker = rnd() < .3; it.currentMode = rnd() < .2 ? 'manual' : 'calc'; it.ibManual = pickR([1, 6, 20, 70]); it.ik = pickR([1, 6, 15]);
          if (rnd() < .25) it.selBr = pickR(DBm.mcb.filter(x => x.dc)).code;
          if (rnd() < .25) it.selCab = String(pickR([1.5, 4, 10, 35]));
        } else {
          it.ns = pickR([4, 10, 14, 20, 28]); it.np = pickR([1, 2, 3, 4]); it.L = pickR([10, 30, 80]); it.Lmain = pickR([5, 30]); it.pac = pickR([3, 5, 10, 20]); it.invIso = pickR(['iso', 'noiso', 'none']);
          it.minS = pickR(['2.5', '4', '6']); it.upCable = rnd() < .3; it.irm = pickR([15, 20, 25, 30]); it.tamb = pickR([30, 60, 70, 90]); it.acLen = pickR([5, 15, 60]);
          if (rnd() < .25) it.selCab = String(pickR([2.5, 4, 6, 10]));
        }
        if (rnd() < .3) { it.x = 160 + Math.floor(rnd() * 3000); it.y = Math.floor(rnd() * 800); }
      }
      cases.push(runCase('rand' + n, JSON.parse(JSON.stringify(K.PRJ)), { io: n % 10 === 0 }));
    }
    // zakázka se dvěma projekty – souhrnný kusovník, CSV a tisk
    K.loadPrj({ name: 'Hlavní', code: '+RH', supply: '3f400NPE', earth: 'TN-C-S', category: 'domestic', prot: 'mcb', items: [] });
    ['light', 'socket', 'socket', 'heating', 'ev'].forEach(t => K.add('ac', t)); K.add('dc', 'dcLed'); K.PRJ.items.forEach(it => { it.id = 'a' + it.num; });
    const p1 = K.PRJ;
    K.loadPrj({ name: 'Garáž', code: '', supply: '1f230', earth: 'TT', category: 'domestic', prot: 'fuseD', ra: 50, items: [] });
    ['light', 'socket', 'boiler'].forEach(t => K.add('ac', t)); K.add('pv', 'pv'); K.PRJ.items.forEach(it => { it.id = 'b' + it.num; });
    const p2 = K.PRJ;
    const ws = { v: 1, name: 'Zakázka G', customer: 'Investor', site: 'Brno', note: '', active: 0, projects: [p1, p2] };
    const wsJson = JSON.parse(JSON.stringify(ws));
    K.setWs(ws); K.loadPrj(p1); ws.projects[0] = K.PRJ; K.recalc();
    K.UI.bomScope = 'ws'; window.__CSV = []; K.exportBom(); const wsCsv = window.__CSV[0]; K.buildPrint(); const wsPrint = document.getElementById('printArea').innerHTML;
    const W = K.wsAgg();
    const wsAggOut = { rows: W.rows.map(r => [r.pos, r.desc, r.m, r.code, r6(r.q), r.qp.map(r6), r.unit, r.bmks]), known: r6(W.known), missing: W.missing };
    K.UI.bomScope = 'prj';
    return { cases, ws: { json: wsJson, csv: wsCsv, print: wsPrint, agg: wsAggOut } };
  });
  const sha = s => crypto.createHash('sha256').update(s).digest('hex');
  out.cases.forEach((c, i) => { if (i > 1) { c.svgAC = sha(c.svgAC); c.svgDC = sha(c.svgDC); } });
  const dir = path.join(ROOT, 'crates/kj-core/tests/fixtures'); fs.mkdirSync(dir, { recursive: true });
  fs.writeFileSync(path.join(dir, 'golden.json.gz'), zlib.gzipSync(JSON.stringify(out), { level: 9 }));
  console.log('případů', out.cases.length, 'chyby stránky:', errs.length ? errs.join(' | ') : 'žádné');
  await b.close(); fs.rmSync(tmp, { recursive: true, force: true });
})();

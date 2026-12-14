'use strict';
{
const APP_VER = '1.6.0';
const API = window.api || null;            // v .exe přítomné, v prohlížeči (náhled/test) chybí
const BASE = window.DB || { mcb: [], rcd: [], cables: [], fuse: [], fuseHolder: [], date: '' };
const E = ENG, VAT = 0.21;
const $ = id => document.getElementById(id);
const esc = v => String(v ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]);
const fmt = (v, d = 2) => v == null || isNaN(v) ? '—' : new Intl.NumberFormat('cs-CZ', { minimumFractionDigits: d, maximumFractionDigits: d }).format(v);
const czk = v => v == null ? '—' : new Intl.NumberFormat('cs-CZ', { style: 'currency', currency: 'CZK', maximumFractionDigits: 0 }).format(v);
const sz = s => String(s).replace('.', ',');
const pcount = p => ({ '1': 1, '1N': 2, '2': 2, '3': 3, '3N': 4, '4': 4 })[p] || 1;
const today = () => { const d = new Date(); return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`; };
const TR = { AC: 0, A: 1, F: 2, B: 3 };

/* ================= úložiště ================= */
let STORE = { prices: {}, oez: null, eurRate: 24.3, dsMode: 'app', theme: null, log: {}, ui: {}, prj: null, ws: null };
async function loadStore() {
  let s = null;
  try { s = API ? await API.loadStore() : JSON.parse(localStorage.getItem('kj-store') || 'null'); } catch (e) {}
  if (s) STORE = { ...STORE, ...s, prices: s.prices || {}, log: s.log || {}, ui: s.ui || {} };
}
let saveT = null;
function saveStore() { clearTimeout(saveT); saveT = setTimeout(() => { try { API ? API.saveStore(STORE) : localStorage.setItem('kj-store', JSON.stringify(STORE)); } catch (e) {} }, 300); }
const UI = { color: true, grid: true, drawing: true, nav: true, right: true, bottom: false, zoom: 0, bottomH: 250, btab: 'msg', onlyBad: true, open: {}, bomScope: 'prj' };

/* ================= databáze ================= */
let DB;
function buildDb() {
  const withP = x => { const u = STORE.prices[x.code]; return u ? { ...x, price: u, user: true } : x; };
  let mcb = BASE.mcb, rcd = BASE.rcd;
  if (STORE.oez && STORE.oez.mcb && STORE.oez.mcb.length) {
    const bp = Object.fromEntries([...BASE.mcb, ...BASE.rcd].filter(x => x.m === 'OEZ' && x.price).map(x => [x.code, x.price]));
    mcb = [...STORE.oez.mcb.map(x => ({ ...x, price: bp[x.code] || null })), ...BASE.mcb.filter(x => x.m !== 'OEZ')];
    rcd = [...STORE.oez.rcd.map(x => ({ ...x, price: bp[x.code] || null })), ...BASE.rcd.filter(x => x.m !== 'OEZ'), ...BASE.rcd.filter(x => x.m === 'OEZ' && !STORE.oez.rcd.some(y => y.code === x.code))];
  }
  DB = { mcb: mcb.map(withP), rcd: rcd.map(withP), fuse: (BASE.fuse || []).map(withP), fuseHolder: (BASE.fuseHolder || []).map(withP),
    cables: BASE.cables.map(c => { const u = STORE.prices[c.name]; return u ? { ...c, price: u, user: true } : c; }) };
  DB.mfrs = [...new Set(DB.mcb.filter(x => !x.dc).map(x => x.m))];
  DB.rcdMfrs = [...new Set(DB.rcd.map(x => x.m))];
  const n = DB.mcb.length + DB.rcd.length + DB.fuse.length + DB.fuseHolder.length;
  $('dbInfo').textContent = `${n} přístrojů · ${DB.cables.length} kabelů · ${STORE.oez ? 'OEZ online ' + new Date(STORE.oez.date).toLocaleDateString('cs-CZ') : 'data ' + new Date(BASE.date + 'T12:00').toLocaleDateString('cs-CZ')}`;
}
const mfrsFor = prot => prot === 'mcb' ? DB.mfrs : [...new Set(DB.fuse.filter(x => x.sys === (prot === 'fuseD' ? 'D' : 'C')).map(x => x.m))];

/* ================= ceny ================= */
const toVat = pr => { if (!pr) return null; const v = pr.cur === 'EUR' ? pr.v * STORE.eurRate : pr.v; return pr.vat ? v : v * (1 + VAT); };
function priceOf(item, list, tiers) {
  if (item.price) return { vat: toVat(item.price), st: item.user ? 'vaše' : 'ověřeno', src: item.price };
  for (const same of tiers) {
    const peers = list.filter(x => x.price && same(x)); if (!peers.length) continue;
    peers.sort((a, b) => Math.abs(pcount(a.p) - pcount(item.p)) - Math.abs(pcount(b.p) - pcount(item.p)) || Math.abs(a.In - item.In) - Math.abs(b.In - item.In));
    const b = peers[0];
    return { vat: toVat(b.price) * Math.pow(pcount(item.p) / pcount(b.p), .7), st: 'odhad', src: b.price, basis: b.m !== item.m ? `${b.m} ${b.code}` : b.code };
  }
  return { vat: null, st: 'chybí' };
}
const mcbPrice = x => priceOf(x, DB.mcb, [y => y.m === x.m && y.s === x.s && pcount(y.p) === pcount(x.p), y => y.m === x.m && pcount(y.p) === pcount(x.p) && !!y.dc === !!x.dc, y => y.m === x.m && y.s === x.s]);
const rcdPrice = x => priceOf(x, DB.rcd, [y => y.m === x.m && y.kind === x.kind && y.t === x.t && pcount(y.p) === pcount(x.p), y => y.m === x.m && y.kind === x.kind && y.t === x.t, y => y.kind === x.kind && y.t === x.t && pcount(y.p) === pcount(x.p)]);
const fusePrice = x => priceOf(x, DB.fuse, [y => y.m === x.m && y.s === x.s]);
const holderPrice = x => priceOf(x, DB.fuseHolder, [y => y.s === x.s]);
function cablePrice(c) {
  if (!c) return { vat: null, st: 'chybí' };
  if (c.price) return { vat: toVat(c.price), st: c.user ? 'vaše' : 'ověřeno', src: c.price };
  const cu = x => parseInt(x.fmt) * x.S, peers = DB.cables.filter(x => x.price && x.fam === c.fam);
  if (!peers.length) return { vat: null, st: 'chybí' };
  peers.sort((a, b) => Math.abs(Math.log(cu(a) / cu(c))) - Math.abs(Math.log(cu(b) / cu(c))));
  const b = peers[0]; return { vat: toVat(b.price) * Math.pow(cu(c) / cu(b), .85), st: 'odhad', src: b.price, basis: b.name };
}
const tag = st => st === 'ověřeno' ? '<span class="tag ok">ověřená cena</span>' : st === 'vaše' ? '<span class="tag">vaše cena</span>' : st === 'odhad' ? '<span class="tag warn">odhad</span>' : '<span class="tag nil">cena chybí</span>';
const srcLink = p => p && p.src ? `<a href="${esc(p.src.url)}" target="_blank" rel="noopener">${esc(p.src.src)}</a>${p.basis ? ` <span class="faint">(dle ${esc(p.basis)})</span>` : ''}` : '<span class="faint">—</span>';
const sumPr = (...ps) => { const v = ps.every(p => p && p.vat != null) ? ps.reduce((a, p) => a + p.vat, 0) : null; const sts = ps.map(p => p ? p.st : 'chybí'); return { vat: v, st: sts.includes('chybí') ? 'chybí' : sts.includes('odhad') ? 'odhad' : 'ověřeno' }; };
const mulPr = (p, q) => ({ ...p, vat: p.vat != null ? p.vat * q : null });

/* ================= datasheety ================= */
const IC_DOC = '<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M14 3H6a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V9z"/><path d="M14 3v6h6M8 13h8M8 17h5"/></svg>';
function dsLinks(it) {
  if (!it) return [];
  const c = encodeURIComponent(it.code || '');
  if (it.m === 'OEZ' && it.doc) return [{ l: it.kind === 'OPVP' ? 'Katalog OEZ OPVP' : it.cls ? 'Tabulky OEZ Varius' : 'Katalogový list OEZ', u: it.doc }];
  if (it.m === 'Siemens') return [{ l: 'Datasheet Siemens (PDF)', u: `https://tableeditor.cicservice.siemens.com/teddatasheet/?format=PDF&mlfbs=${c}&language=cs&caller=documentservice` }, { l: 'SiePortal', u: `https://sieportal.siemens.com/cs-cz/products-services/detail/${c}` }];
  if (it.m === 'Eaton') return it.eaton ? [{ l: `Eaton ${it.eaton}`, u: `https://www.eaton.com/cz/cs-cz/skuPage.${it.eaton}.html` }] : [{ l: 'Vyhledat na eaton.com', u: `https://www.eaton.com/cz/cs-cz/site-search.html.searchTerm$${c}.tabs$all.html` }];
  if (it.m === 'Schrack Technik') return [{ l: 'Datasheet Schrack', u: it.doc, schrack: true }, { l: 'Datový list řady BM6', u: 'https://image.schrackcdn.com/datenblaetter/h_bm61xxxx--_de.pdf' }];
  if (it.fam === 'OLFLEX') return [{ l: 'LAPP ÖLFLEX CLASSIC 100', u: 'https://www.lapp.com/cs/cz/oelflex-classic-100-450/750-v/p/0010087' }];
  return [];
}
const dsHtml = (...its) => { const L = its.flatMap(dsLinks); return L.length ? `<div class="links">${L.map(x => `<button class="lbtn" data-ds="${esc(x.u)}" data-schrack="${x.schrack ? 1 : ''}">${IC_DOC}${esc(x.l)}</button>`).join('')}</div>` : ''; };
document.addEventListener('click', async e => {
  const b = e.target.closest('[data-ds]'); if (!b) return;
  let url = b.dataset.ds; b.disabled = true;
  try {
    if (b.dataset.schrack && API) { const l = await API.schrackDatasheets(url); if (l.length) url = l[0]; }
    if (API) await API.openDatasheet(url, STORE.dsMode !== 'ext'); else window.open(url, '_blank', 'noopener');
    status(`Otevřen datasheet: ${url}`);
  } catch (err) { b.title = err.message; status('Datasheet nedostupný – ' + err.message); }
  b.disabled = false;
});

/* ================= definice ================= */
const NET = {
  '1f230': { label: '1f 230 V AC (L + N + PE)', short: '1/N/PE AC 50 Hz 230 V', U: 230, U0: 230, ph: 1, ld: 2, p: '1', rp: '2', fmt: '3G', pe: true, n: true },
  '3f400NPE': { label: '3f 3×400/230 V AC + N + PE', short: '3/N/PE AC 50 Hz 400/230 V', U: 400, U0: 230, ph: 3, ld: 3, p: '3', rp: '4', fmt: '5G', pe: true, n: true },
  '3f400PE': { label: '3f 3×400 V AC + PE (bez N)', short: '3/PE AC 50 Hz 400 V', U: 400, U0: 230, ph: 3, ld: 3, p: '3', rp: '4', fmt: '4G', pe: true, n: false },
  '3f230PE': { label: '3f 3×230 V AC + PE (bez N)', short: '3/PE AC 50 Hz 230 V', U: 230, U0: 133, ph: 3, ld: 3, p: '3', rp: '4', fmt: '4G', pe: true, n: false }
};
// Soustavy podle uzemnění – ČSN 33 2000-1 ed. 2, čl. 312.2 (IEC 60364-1)
const EARTH = {
  'TN-C-S': { label: 'TN-C-S – PEN rozdělen v rozvaděči na PE + N', short: 'TN-C-S', tn: true },
  'TN-S': { label: 'TN-S – samostatný PE a N od zdroje', short: 'TN-S', tn: true },
  'TN-C': { label: 'TN-C – společný vodič PEN (min. 10 mm² Cu)', short: 'TN-C', tn: true },
  'TT': { label: 'TT – neživé části na místním zemniči (RA)', short: 'TT', tt: true },
  'IT': { label: 'IT – izolovaná soustava, hlídač izolace', short: 'IT', it: true }
};
// Síť větve se zohledněním soustavy uzemnění (TN-C: N a PE sloučeny do PEN)
function netFor(key, earth) {
  const e = EARTH[earth] ? earth : (typeof PRJ !== 'undefined' && PRJ && EARTH[PRJ.earth] ? PRJ.earth : 'TN-C-S');
  const n = NET[key] || NET['1f230'], pen = e === 'TN-C' && n.n;
  const short = (pen ? n.short.replace('N/PE', 'PEN') : n.short) + ' · ' + e;
  return { ...n, key, earth: e, pen, fmt: pen ? (n.ph === 3 ? '4G' : '2G') : n.fmt, short };
}
const NX = s => netFor(s.network, s.earth);
const supNet = (p = PRJ) => netFor(p.supply, p.earth);
const LOAD = {
  light: { label: 'Osvětlení', cats: ['domestic', 'industrial'], chars: ['B', 'C'], def: 'B', minS: 1.5, rcd: 'dom', dcK: 'pulse', drop: 3, sym: 'lamp', bmk: '-E1' },
  socket: { label: 'Zásuvkový okruh', cats: ['domestic'], chars: ['B'], def: 'B', minS: 2.5, rcd: 'all', dcK: 'pulse', drop: 5, sym: 'socket', bmk: '-XD1' },
  socketInd: { label: 'Zásuvky / průmyslové vývodky', cats: ['industrial'], chars: ['B', 'C'], def: 'C', minS: 2.5, rcd: 'all', dcK: 'pulse', drop: 5, sym: 'socket', bmk: '-XD1' },
  heating: { label: 'Pec / sporák / topení', cats: ['domestic', 'industrial'], chars: ['B', 'C'], def: 'B', minS: 1.5, rcd: 'no', dcK: 'none', drop: 5, sym: 'heat', bmk: '-E1' },
  general: { label: 'Obecný spotřebič', cats: ['domestic', 'industrial'], chars: ['B', 'C'], def: 'B', minS: 1.5, rcd: 'no', dcK: 'pulse', drop: 5, sym: 'box', bmk: '-E1' },
  heatpump: { label: 'Tepelné čerpadlo / klimatizace', cats: ['domestic', 'industrial'], chars: ['C'], def: 'C', minS: 1.5, rcd: 'no', dcK: 'mixed', drop: 5, motor: 1, inv: 1, sym: 'hp', bmk: '-E1' },
  ev: { label: 'Nabíjecí stanice EV (wallbox)', cats: ['domestic', 'industrial'], chars: ['B', 'C'], def: 'B', minS: 2.5, rcd: 'all', dcK: 'ev', drop: 5, sym: 'ev', bmk: '-E1' },
  motorDol: { label: 'Motor 3f – přímý rozběh (DOL)', cats: ['domestic', 'industrial'], chars: ['C', 'D'], def: 'D', minS: 1.5, rcd: 'no', dcK: 'none', drop: 5, motor: 1, ist: 7, sym: 'motor', bmk: '-M1' },
  motor1f: { label: 'Motor 1f (kompresor, pila, vrata)', cats: ['domestic', 'industrial'], chars: ['C', 'D'], def: 'C', minS: 1.5, rcd: 'no', dcK: 'none', drop: 5, motor: 1, ist: 6, sym: 'motor', bmk: '-M1' },
  motorVfd: { label: 'Motor s frekvenčním měničem', cats: ['domestic', 'industrial'], chars: ['B', 'C'], def: 'C', minS: 1.5, rcd: 'no', dcK: 'smooth', drop: 5, motor: 1, inv: 1, sym: 'vfd', bmk: '-T1' },
  pump: { label: 'Čerpadlo (oběhové, ponorné, studna)', cats: ['domestic', 'industrial'], chars: ['C', 'D'], def: 'C', minS: 1.5, rcd: 'no', dcK: 'none', drop: 5, motor: 1, ist: 6, sym: 'motor', bmk: '-M1' },
  fan: { label: 'Ventilátor / vzduchotechnika', cats: ['domestic', 'industrial'], chars: ['B', 'C'], def: 'C', minS: 1.5, rcd: 'no', dcK: 'pulse', drop: 5, motor: 1, ist: 5, sym: 'fan', bmk: '-M1' },
  boiler: { label: 'Ohřívač vody (bojler)', cats: ['domestic', 'industrial'], chars: ['B', 'C'], def: 'B', minS: 1.5, rcd: 'no', dcK: 'none', drop: 5, sym: 'boiler', bmk: '-E1' },
  ekotel: { label: 'Elektrokotel / průtokový ohřívač', cats: ['domestic', 'industrial'], chars: ['B', 'C'], def: 'B', minS: 1.5, rcd: 'no', dcK: 'none', drop: 5, sym: 'kotel', bmk: '-E1' },
  socket3: { label: 'Zásuvka 400 V CEE (dílna, garáž)', cats: ['domestic'], chars: ['B', 'C'], def: 'C', minS: 2.5, rcd: 'all', dcK: 'pulse', drop: 5, sym: 'socket', bmk: '-XD1' },
  subdist: { label: 'Podružný rozvaděč', cats: ['domestic', 'industrial'], chars: ['B', 'C'], def: 'C', minS: 2.5, rcd: 'no', dcK: 'pulse', drop: 3, sym: 'grid', bmk: '-RP1' },
  trafo: { label: 'Řídicí transformátor 230/24 V AC', cats: ['domestic', 'industrial'], chars: ['C', 'D'], def: 'C', minS: 1.5, rcd: 'no', dcK: 'none', drop: 5, ist: 12, sym: 'trafo', bmk: '-T1' },
  psu: { label: 'Napájecí zdroj 24 V DC', cats: ['domestic', 'industrial'], chars: ['B', 'C'], def: 'C', minS: 1.5, rcd: 'no', dcK: 'pulse', drop: 5, sym: 'psu', bmk: '-T1' }
};
// Násobek záběrového proudu (motor DOL ≈ 6–8·In dle IEC 60034-12; transformátor – předpoklad, ověřte v datasheetu)
const istOf = L => L.ist ?? (L.motor && !L.inv ? 7 : 0);
const HUM = { normal: { label: 'Normální (do 75 %)', ip: 'min. IP20 podle prostoru', rcd: false }, elevated: { label: 'Zvýšená (koupelna, sklep, venku)', ip: 'doporučeno min. IP44; koupelna – RCD 30 mA (ČSN 33 2000-7-701)', rcd: true }, wet: { label: 'Mokré prostředí', ip: 'doporučeno IPX4 až IPX5 podle zóny', rcd: true } };
const FAM = { CYKY: { label: 'CYKY (Cu/PVC, pevné)', ins: 'PVC', ground: true }, CXKH: { label: '1-CXKH-R (Cu/XLPE, bezhalogenový)', ins: 'XLPE', ground: true }, OLFLEX: { label: 'LAPP ÖLFLEX CLASSIC 100', ins: 'PVC', ground: false } };
const PROT = { mcb: 'Jistič (MCB)', fuseD: 'Pojistka závitová (D, D0)', fuseC: 'Pojistka válcová (odpínač)' };
const METH = () => Object.entries(E.METHODS);
const GRP = () => [1, 2, 3, 4, 5, 6, 7, 8, 9].map(n => [String(n), String(n)]);

/* ================= projekt: spotřebiče a výchozí parametry ================= */
// Které připojení spotřebiče lze odebrat z dané napájecí soustavy
const SUPPLY_ALLOWED = { '3f400NPE': ['1f230', '3f400NPE', '3f400PE'], '1f230': ['1f230'], '3f400PE': ['3f400PE'], '3f230PE': ['3f230PE'] };
const DEF = {
  acDomestic: { network: '1f230', loadType: 'socket', currentMode: 'calc', power: 2.3, ibManual: 10, cosphi: .95, eta: .9, dcKind: 'auto', length: 20, installMethod: 'C', temp: 30, grouping: 1, humidity: 'normal', cableFamily: 'CYKY', maxDrop: 5, prot: 'mcb', tripChar: 'B', ik: 6, zs0: .35, rcdDemand: 'no', upCable: false, upBreaker: false, selBr: '', selRcd: '', selCab: '' },
  acIndustrial: { network: '3f400NPE', loadType: 'motorDol', currentMode: 'calc', power: 7.5, ibManual: 16, cosphi: .85, eta: .9, dcKind: 'auto', length: 30, installMethod: 'E', temp: 30, grouping: 3, humidity: 'normal', cableFamily: 'CYKY', maxDrop: 5, prot: 'mcb', tripChar: 'D', ik: 10, zs0: .2, rcdDemand: 'no', upCable: false, upBreaker: false, selBr: '', selRcd: '', selCab: '' },
  dc: { U: 24, currentMode: 'calc', power: 500, ibManual: 10, ik: 1, tripChar: 'C', length: 10, installMethod: 'C', temp: 30, grouping: 1, ins: 'PVC', mat: 'Cu', maxDrop: 3, upCable: false, upBreaker: false, selBr: '', selCab: '' },
  pv: { pmax: 450, voc: 41.5, isc: 13.9, vmp: 34.5, imp: 13.05, betaVoc: -0.27, irm: 25, umod: 1500, ns: 12, np: 1, tmin: -20, tcell: 70, tamb: 60, L: 30, Lmain: 10, grouping: 2, maxDrop: 1, minS: '4', udcMax: 1000, mpptMin: 200, mpptMax: 850, idcMax: 20, pac: 5, acNet: '3f400NPE', acLen: 15, invIso: 'iso', upCable: false, selCab: '' }
};
// Výchozí štítkové hodnoty jednotlivých druhů (předpoklad – po vložení je upravte podle štítku spotřebiče)
const ACDEF = {
  light: { net: 1, power: .5, cosphi: .95, length: 25 },
  socket: { net: 1, power: 2.3, cosphi: .95, length: 20 },
  socketInd: { net: 3, power: 6, cosphi: .9, length: 25 },
  heating: { net: 3, power: 7, cosphi: 1, length: 15 },
  general: { net: 1, power: 2, cosphi: .95, length: 15 },
  heatpump: { net: 3, power: 4, cosphi: .9, length: 15 },
  ev: { net: 3, power: 11, cosphi: 1, length: 20 },
  motorDol: { net: 3, noN: 1, power: 7.5, cosphi: .85, eta: .9, length: 30 },
  motorVfd: { net: 3, noN: 1, power: 5.5, cosphi: .95, eta: .95, length: 30 },
  motor1f: { net: 1, power: 1.5, cosphi: .8, eta: .75, length: 20 },
  pump: { net: 1, power: .75, cosphi: .8, eta: .7, length: 25 },
  fan: { net: 1, power: .37, cosphi: .8, eta: .7, length: 20 },
  boiler: { net: 1, power: 2, cosphi: 1, length: 15 },
  ekotel: { net: 3, power: 9, cosphi: 1, length: 10 },
  socket3: { net: 3, power: 11, cosphi: .9, length: 20 },
  subdist: { net: 3, power: 15, cosphi: .9, length: 25 },
  trafo: { net: 1, power: .25, cosphi: .9, length: 5 },
  psu: { net: 1, power: .24, cosphi: .95, length: 5 }
};
const DCT = {
  dcGeneric: { label: 'Obecná DC zátěž', U: 24, power: 240, sym: 'dc', bmk: '-E', maxDrop: 3 },
  dcLed: { label: 'LED osvětlení DC', U: 24, power: 100, sym: 'lamp', bmk: '-E', maxDrop: 3 },
  dcCtrl: { label: 'Řídicí systém / PLC 24 V DC', U: 24, power: 60, sym: 'plc', bmk: '-A', maxDrop: 3 },
  dcMotor: { label: 'DC motor / pohon', U: 48, power: 500, sym: 'dcm', bmk: '-M', maxDrop: 5 },
  dcFan: { label: 'Ventilátor DC', U: 24, power: 40, sym: 'fan', bmk: '-M', maxDrop: 5 },
  dcCoil: { label: 'Cívka relé / elektromagnetický ventil', U: 24, power: 8, sym: 'coil', bmk: '-Y', maxDrop: 5 }
};
const PVT = { pv: { label: 'FV elektrárna (string + střídač)', bmk: '-G' } };
const newPid = () => 'p' + Date.now().toString(36) + Math.random().toString(36).slice(2, 6);
const PRJ_DEF = () => ({ v: 1, id: newPid(), code: '', note: '', name: 'Projekt1', category: 'domestic', supply: '3f400NPE', earth: 'TN-C-S', ra: 30, ik: 6, zs0: .35, beta: .7, mfrMode: 'auto', manufacturer: 'OEZ', prot: 'mcb', seq: 0, items: [] });
let PRJ = PRJ_DEF();
const byId = id => PRJ.items.find(x => x.id === id);
const pageOf = it => it.kind === 'dc' ? 'DC' : 'AC';
const labelOf = it => it.kind === 'ac' ? (LOAD[it.loadType] || {}).label : it.kind === 'dc' ? (DCT[it.dcType] || {}).label : PVT.pv.label;
function bmkOf(it) {
  if (it.kind === 'ac') return (LOAD[it.loadType] || LOAD.general).bmk.replace(/\d+$/, '') + it.num;
  if (it.kind === 'dc') return (DCT[it.dcType] || DCT.dcGeneric).bmk + it.num;
  return '-G' + it.num;
}
function pickNet(want, noN) {
  const al = SUPPLY_ALLOWED[PRJ.supply] || ['1f230'];
  if (want === 1 && al.includes('1f230')) return '1f230';
  if (want === 3) { const t = (noN && al.find(k => NET[k].ph === 3 && !NET[k].n)) || al.find(k => NET[k].ph === 3 && NET[k].n) || al.find(k => NET[k].ph === 3); if (t) return t; }
  return al[0];
}
function itemDefaults(kind, type) {
  if (kind === 'ac') {
    const b = { ...DEF[PRJ.category === 'industrial' ? 'acIndustrial' : 'acDomestic'] }, t = ACDEF[type] || ACDEF.general, L = LOAD[type] || LOAD.general;
    const network = pickNet(t.net, t.noN);
    let power = t.power; if (NET[network].ph === 1 && t.net === 3) power = Math.min(power, 3.7);
    return { ...b, loadType: type, network, phase: 'auto', power, cosphi: t.cosphi, eta: t.eta || b.eta, length: t.length, tripChar: L.def, maxDrop: L.drop, ik: PRJ.ik, zs0: PRJ.zs0, prot: PRJ.prot };
  }
  if (kind === 'dc') { const t = DCT[type] || DCT.dcGeneric; return { ...DEF.dc, dcType: type, U: t.U, power: t.power, maxDrop: t.maxDrop }; }
  const al = SUPPLY_ALLOWED[PRJ.supply];
  return { ...DEF.pv, acNet: al.includes('3f400NPE') ? '3f400NPE' : al.includes('1f230') ? '1f230' : al[0], phase: 'auto', ik: PRJ.ik };
}
function makeItem(kind, type) {
  const num = ++PRJ.seq;
  const it = { id: 'i' + Date.now().toString(36) + Math.random().toString(36).slice(2, 6), num, kind, type, x: 0, y: 0, ...itemDefaults(kind, type) };
  it.name = labelOf(it); return it;
}
// Normalizace parametrů po změně projektu (napájení, kategorie, výrobce)
function normItem(it) {
  const al = SUPPLY_ALLOWED[PRJ.supply] || ['1f230'];
  if (it.kind === 'ac') {
    if (!LOAD[it.loadType]) it.loadType = 'general';
    if (!al.includes(it.network)) { it.network = pickNet(NET[it.network] ? NET[it.network].ph : 1); it.selBr = it.selRcd = it.selCab = ''; }
    if (!LOAD[it.loadType].chars.includes(it.tripChar)) it.tripChar = LOAD[it.loadType].def;
    if (it.rcdDemand === 'rcbo' && !(it.prot === 'mcb' && NET[it.network].ph === 1)) it.rcdDemand = '30mA';
  }
  if (it.kind === 'pv' && !al.includes(it.acNet)) it.acNet = pickNet(NET[it.acNet] ? NET[it.acNet].ph : 3);
  if ((it.kind === 'ac' && NET[it.network].ph !== 1) || (it.kind === 'pv' && NET[it.acNet].ph !== 1) || NET[PRJ.supply].ph !== 3) { if (it.phase && it.phase !== 'auto' && NET[PRJ.supply].ph !== 3) it.phase = 'auto'; }
  const my = minY(pageOf(it)); if (it.y < my) it.y = my;
}
const fixMfr = (m, prot) => { const l = mfrsFor(prot); return l.includes(m) ? m : l[0]; };
const acS = it => ({ ...it, earth: PRJ.earth, ra: PRJ.ra, category: PRJ.category, mfrMode: PRJ.mfrMode, manufacturer: fixMfr(PRJ.manufacturer, it.prot) });

/* ================= formuláře dialogu vlastností (záložky) ================= */
const PH_OPTS = () => [['auto', 'Automaticky (vyvážení fází)'], ['L1', 'L1'], ['L2', 'L2'], ['L3', 'L3']];
const NETS_ALLOWED = () => (SUPPLY_ALLOWED[PRJ.supply] || ['1f230']).map(k => [k, NET[k].label]);
const FORMS = {
  ac: [
    { t: 'Spotřebič', f: [
      { k: 'name', l: 'Popis spotřebiče', t: 'txt' },
      { k: 'loadType', l: 'Druh spotřebiče', t: 'sel', o: s => Object.entries(LOAD).filter(([k, v]) => v.cats.includes(PRJ.category) || k === s.loadType).map(([k, v]) => [k, v.label]) },
      { k: 'network', l: 'Připojení', t: 'sel', o: NETS_ALLOWED },
      { k: 'phase', l: 'Fáze', t: 'sel', o: PH_OPTS, show: s => NET[s.network].ph === 1 && NET[PRJ.supply].ph === 3, h: 'automaticky = na nejméně zatíženou fázi' },
      { k: 'currentMode', l: 'Určení proudu', t: 'rad', o: () => [['calc', 'Z příkonu'], ['manual', 'Ručně Ib']] },
      { k: 'power', l: 'Příkon P [kW]', t: 'num', step: .1, min: 0, show: s => s.currentMode === 'calc' },
      { k: 'ibManual', l: 'Proud Ib [A]', t: 'num', step: .1, min: 0, show: s => s.currentMode === 'manual' },
      { k: 'cosphi', l: 'Účiník cos φ', t: 'num', step: .01, min: .1, max: 1 },
      { k: 'eta', l: 'Účinnost η', t: 'num', step: .01, min: .5, max: 1, show: s => LOAD[s.loadType].motor && s.currentMode === 'calc', h: 'P = výkon na hřídeli' },
      { k: 'dcKind', l: 'DC složka reziduálního proudu', t: 'sel', o: () => [['auto', 'Automaticky podle druhu'], ...Object.entries(E.DC_KIND).map(([k, v]) => [k, v.label])] }
    ] },
    { t: 'Vedení a prostředí', f: [
      { k: 'length', l: 'Délka vedení L [m]', t: 'num', step: 1, min: 0 },
      { k: 'installMethod', l: 'Způsob uložení', t: 'sel', o: METH, hf: s => `${NET[s.network].ld} zatížené vodiče` },
      { k: 'temp', l: 'Teplota okolí [°C]', t: 'num', step: 1, hf: s => `kθ = ${fmt(E.kT(FAM[s.cableFamily].ins, s.installMethod, s.temp))} (${s.installMethod === 'D1' ? 'zemina, ref. 20 °C' : 'vzduch, ref. 30 °C'})` },
      { k: 'grouping', l: 'Obvodů vedle sebe', t: 'sel', o: GRP, hf: s => `kS = ${fmt(E.kS(s.installMethod, s.grouping))}` },
      { k: 'humidity', l: 'Vlhkost prostředí', t: 'sel', o: () => Object.entries(HUM).map(([k, v]) => [k, v.label]), hf: s => HUM[s.humidity].ip },
      { k: 'cableFamily', l: 'Kabel', t: 'sel', o: () => Object.entries(FAM).map(([k, v]) => [k, v.label]) },
      { k: 'maxDrop', l: 'Max. úbytek ΔU [%]', t: 'num', step: .1, min: .5 },
      { k: 'upCable', l: 'Kabel o jeden stupeň výš', t: 'chk', h: 'nižší úbytek a oteplení, rezerva pro budoucí zatížení' }
    ] },
    { t: 'Jištění a ochrana', f: [
      { k: 'prot', l: 'Jištění vedení', t: 'rad', col: 1, o: () => Object.entries(PROT) },
      { k: 'tripChar', l: 'Charakteristika', t: 'sel', o: s => LOAD[s.loadType].chars.map(c => [c, c]), show: s => s.prot === 'mcb' },
      { k: 'ik', l: 'Zkratový proud Ik [kA]', t: 'num', step: .1, min: 0 },
      { k: 'zs0', l: 'Impedance Zs₀ [Ω]', t: 'num', step: .01, min: 0, show: s => NET[s.network].pe && PRJ.earth !== 'TT', h: 'naměřená na začátku vedení (v rozvaděči)' },
      { k: 'rcdDemand', l: 'Proudový chránič', t: 'sel', o: s => PRJ.earth === 'TN-C' ? [['no', 'Dle norem (v TN-C nelze RCD)']] : [['no', 'Dle norem'], ['30mA', 'RCD 30 mA'], ...(s.prot === 'mcb' && NET[s.network].ph === 1 ? [['rcbo', 'RCBO']] : [])], hf: s => { const r = rcdReq(acS(s)); return r.must ? `Vynuceno: ${r.why.join(', ')} → typ ${r.t}` : `Typ při použití: ${r.t}`; } },
      { k: 'upBreaker', l: 'Jištění o jeden stupeň výš', t: 'chk', h: 'jen pokud stále platí In ≤ Iz,kor (kabel se případně zvětší)' }
    ] }
  ],
  dc: [
    { t: 'Spotřebič', f: [
      { k: 'name', l: 'Popis spotřebiče', t: 'txt' },
      { k: 'dcType', l: 'Druh spotřebiče', t: 'sel', o: () => Object.entries(DCT).map(([k, v]) => [k, v.label]) },
      { k: 'U', l: 'Napětí U [V DC]', t: 'num', step: 1, min: 1, h: 'spotřebiče se stejným napětím sdílí DC přípojnici' },
      { k: 'currentMode', l: 'Určení proudu', t: 'rad', o: () => [['calc', 'Z výkonu'], ['manual', 'Ručně I']] },
      { k: 'power', l: 'Výkon P [W]', t: 'num', step: 10, min: 0, show: s => s.currentMode === 'calc' },
      { k: 'ibManual', l: 'Proud I [A]', t: 'num', step: .1, min: 0, show: s => s.currentMode === 'manual' }
    ] },
    { t: 'Vedení', f: [
      { k: 'length', l: 'Délka L [m]', t: 'num', step: 1, min: 0, h: 'jedna cesta (úbytek se počítá pro 2·L)' },
      { k: 'installMethod', l: 'Způsob uložení', t: 'sel', o: METH },
      { k: 'temp', l: 'Teplota okolí [°C]', t: 'num', step: 1 },
      { k: 'grouping', l: 'Obvodů vedle sebe', t: 'sel', o: GRP },
      { k: 'ins', l: 'Izolace', t: 'rad', o: () => [['PVC', 'PVC 70 °C'], ['XLPE', 'XLPE 90 °C']] },
      { k: 'mat', l: 'Materiál', t: 'rad', o: () => [['Cu', 'Cu'], ['Al', 'Al']] },
      { k: 'maxDrop', l: 'Max. úbytek ΔU [%]', t: 'num', step: .1, min: .5 },
      { k: 'upCable', l: 'Vodič o jeden stupeň výš', t: 'chk' }
    ] },
    { t: 'Jištění', f: [
      { k: 'ik', l: 'Zkratový proud [kA]', t: 'num', step: .1, min: 0, h: 'u baterií i několik kA – viz datasheet zdroje / baterie' },
      { k: 'tripChar', l: 'Charakteristika', t: 'rad', o: () => [['C', 'C'], ['B', 'B']] },
      { k: 'upBreaker', l: 'Jistič o jeden stupeň výš', t: 'chk', h: 'jen pokud stále platí In ≤ Iz,kor' }
    ] }
  ],
  pv: [
    { t: 'FV panel', f: [
      { k: 'name', l: 'Popis', t: 'txt' },
      { k: 'pmax', l: 'Pmax [Wp]', t: 'num', step: 5, min: 1 },
      { k: 'voc', l: 'Voc [V]', t: 'num', step: .01, min: 1 },
      { k: 'isc', l: 'Isc [A]', t: 'num', step: .01, min: .1 },
      { k: 'vmp', l: 'Vmp [V]', t: 'num', step: .01, min: 1 },
      { k: 'imp', l: 'Imp [A]', t: 'num', step: .01, min: .1 },
      { k: 'betaVoc', l: 'Teplotní koef. Voc [%/K]', t: 'num', step: .01, max: 0 },
      { k: 'irm', l: 'Max. jištění IRM [A]', t: 'num', step: 1, min: 1, h: 'Maximum series fuse rating z datasheetu' },
      { k: 'umod', l: 'Max. systémové napětí [V]', t: 'num', step: 50, min: 100 }
    ] },
    { t: 'Pole a kabely', f: [
      { k: 'ns', l: 'Panelů ve stringu', t: 'num', step: 1, min: 1 },
      { k: 'np', l: 'Stringů na MPPT', t: 'num', step: 1, min: 1 },
      { k: 'tmin', l: 'Min. teplota [°C]', t: 'num', step: 1, h: 'ČR obvykle −20 °C' },
      { k: 'tcell', l: 'Max. teplota článku [°C]', t: 'num', step: 1 },
      { k: 'tamb', l: 'Okolí kabelu [°C]', t: 'num', step: 1, h: 'pod panely až 60–70 °C' },
      { k: 'L', l: 'Stringový kabel [m]', t: 'num', step: 1, min: 0, h: 'jedna cesta' },
      { k: 'Lmain', l: 'Hlavní DC kabel [m]', t: 'num', step: 1, min: 0, show: s => s.np > 1 },
      { k: 'grouping', l: 'Souběžných kabelů', t: 'sel', o: GRP },
      { k: 'maxDrop', l: 'Max. úbytek DC [%]', t: 'num', step: .1, min: .2 },
      { k: 'minS', l: 'Min. průřez [mm²]', t: 'rad', o: () => [['2.5', '2,5'], ['4', '4'], ['6', '6']] },
      { k: 'upCable', l: 'Kabely o jeden stupeň výš', t: 'chk' }
    ] },
    { t: 'Střídač a AC vývod', f: [
      { k: 'udcMax', l: 'Max. napětí DC [V]', t: 'num', step: 10 },
      { k: 'mpptMin', l: 'MPPT min [V]', t: 'num', step: 10 },
      { k: 'mpptMax', l: 'MPPT max [V]', t: 'num', step: 10 },
      { k: 'idcMax', l: 'Max. proud vstupu [A]', t: 'num', step: .5 },
      { k: 'pac', l: 'AC výkon [kW]', t: 'num', step: .1 },
      { k: 'acNet', l: 'AC připojení', t: 'sel', o: NETS_ALLOWED },
      { k: 'phase', l: 'Fáze', t: 'sel', o: PH_OPTS, show: s => NET[s.acNet].ph === 1 && NET[PRJ.supply].ph === 3 },
      { k: 'acLen', l: 'Délka AC kabelu [m]', t: 'num', step: 1 },
      { k: 'ik', l: 'Ik v místě připojení [kA]', t: 'num', step: .1, min: 0 },
      { k: 'invIso', l: 'DC svod střídače', t: 'rad', col: 1, o: () => [['iso', 'Nedodává hladký DC → RCD typ A'], ['noiso', 'Může dodávat hladký DC → RCD typ B'], ['none', 'RCD nevyžadován (dle výrobce)']] }
    ] }
  ],
  prj: [
    { t: 'Projekt', f: [
      { k: 'name', l: 'Název projektu', t: 'txt' },
      { k: 'code', l: 'Označení umístění', t: 'txt', h: 'např. +RH, +RG – v souhrnném kusovníku zakázky se předřadí BMK (+RH-F1)' },
      { k: 'note', l: 'Popis', t: 'txt' },
      { k: 'category', l: 'Kategorie instalace', t: 'rad', o: () => [['domestic', 'Domovní'], ['industrial', 'Průmyslová']], hf: s => s.category === 'domestic' ? 'RCD 30 mA pro zásuvky a svítidla (411.3.3, 411.3.4), jističe min. 6 kA.' : 'Motory, charakteristika D, vypínací schopnost min. 10 kA.' },
      { k: 'supply', l: 'Napájecí soustava', t: 'sel', o: () => Object.entries(NET).map(([k, v]) => [k, v.label]) },
      { k: 'earth', l: 'Soustava uzemnění', t: 'sel', o: () => Object.entries(EARTH).map(([k, v]) => [k, v.label]), hf: s => ({ 'TN-C-S': 'Nejčastější v ČR: PEN z distribuční sítě rozdělen v hlavním rozvaděči, za ním TN-S.', 'TN-S': 'Samostatný PE i N od zdroje (vlastní trafostanice).', 'TN-C': 'PEN jen pevně uložený a min. 10 mm² Cu (ČSN 33 2000-5-54, 543.4); RCD nelze použít (411.4.5).', 'TT': 'Odpojení zajišťují RCD: RA·IΔn ≤ 50 V (411.5.3).', 'IT': 'Hlídač izolace povinný (411.6.3); při 2. poruše Zs ≤ U/(2·Ia), resp. U0/(2·Ia) s N (411.6.4).' })[s.earth] || '' },
      { k: 'ra', l: 'Odpor zemniče RA [Ω]', t: 'num', step: 1, min: 0, show: s => s.earth === 'TT', h: 'součet odporu zemniče a ochranného vodiče k neživým částem' },
      { k: 'ik', l: 'Ik v rozvaděči [kA]', t: 'num', step: .1, min: 0, h: 'výchozí hodnota pro nově vložené spotřebiče' },
      { k: 'zs0', l: 'Zs₀ v rozvaděči [Ω]', t: 'num', step: .01, min: 0, show: s => s.earth !== 'TT', h: 'výchozí hodnota pro nově vložené spotřebiče' },
      { k: 'beta', l: 'Soudobost β [–]', t: 'num', step: .05, min: .1, max: 1, h: 'orientační; pro bytové domy viz ČSN 33 2130 ed. 3' }
    ] },
    { t: 'Výrobci a jištění', f: [
      { k: 'prot', l: 'Výchozí jištění', t: 'rad', col: 1, o: () => Object.entries(PROT) },
      { k: 'mfrMode', l: 'Volba výrobce', t: 'rad', o: () => [['auto', 'Automaticky (nejlevnější vyhovující)'], ['fixed', 'Jen zvolený']] },
      { k: 'manufacturer', l: 'Výrobce', t: 'sel', o: () => [...new Set([...DB.mfrs, ...mfrsFor('fuseD'), ...mfrsFor('fuseC')])].map(m => [m, m]), dis: s => s.mfrMode !== 'fixed' }
    ] }
  ],
  ws: [
    { t: 'Zakázka', f: [
      { k: 'name', l: 'Název zakázky', t: 'txt' },
      { k: 'customer', l: 'Zákazník / investor', t: 'txt' },
      { k: 'site', l: 'Místo instalace', t: 'txt' },
      { k: 'note', l: 'Poznámka', t: 'txt' }
    ] }
  ]
};
/* ================= společné vykreslení ================= */
const kv = (k, v, sub, hl) => `<div class="k">${esc(k)}</div><div class="v${hl ? ' hl' : ''}">${v}${sub ? ` <small>${esc(sub)}</small>` : ''}</div>`;
const meter = (lab, val, max, txt) => { const p = Math.min(val / max, 1.25), cls = p > 1 ? 'bad' : p > .9 ? 'warn' : ''; return `<div class="meter ${cls}"><div class="row"><span>${esc(lab)}</span><b class="num">${txt}</b></div><div class="trk"><div class="fill" style="width:${Math.min(p, 1) * 100}%"></div></div></div>`; };
const msg = (cls, t, p, std = '') => ({ cls, t, p, std });
const msgRows = L => L.map(m => `<tr><td class="ic"><span class="mi ${m.cls}">${{ ok: '✓', bad: '✕', warn: '!', info: 'i' }[m.cls]}</span></td><td><b>${esc(m.t)}</b></td><td>${esc(m.p)}</td><td class="std">${esc(m.std)}</td></tr>`).join('');
const verdictTag = ok => ok ? '<span class="tag ok">vyhovuje</span>' : '<span class="tag bad">nevyhovuje</span>';
const optList = (sel, groups, autoLabel = 'Automaticky (doporučeno)', extra = '') => `<option value="">${esc(autoLabel)}</option>${extra}` + groups.map(([g, items]) => `<optgroup label="${esc(g)}">${items.map(([v, t]) => `<option value="${esc(v)}"${String(v) === String(sel) ? ' selected' : ''}>${esc(t)}</option>`).join('')}</optgroup>`).join('');
const groupBy = (arr, key, lab) => { const m = new Map(); arr.forEach(x => { const k = key(x); if (!m.has(k)) m.set(k, []); m.get(k).push(lab(x)); }); return [...m.entries()]; };
function devBlock({ bmk, fn, rows, ov, its = [], extra = '', pr }) {
  return `<div class="dev"><div class="dh"><span class="bmk">${esc(bmk)}</span><span>${esc(fn)}</span><span class="sp"></span>${pr ? tag(pr.st) : ''}</div>
  <div class="pg">${rows.map(([k, v]) => kv(k, v)).join('')}${pr ? kv('Cena s DPH', czk(pr.vat)) : ''}</div>
  ${ov ? `<label class="ov${ov.val ? ' on' : ''}"><span>${ov.val ? 'Ruční volba' : 'Volba'}</span><select data-ov="${ov.key}" aria-label="Ruční volba ${esc(fn)}">${ov.opts}</select></label>` : ''}
  ${dsHtml(...its)}${extra}</div>`;
}

// Tabulka „vodič dle norem“
function normTable(base, fmtStr, cat, upOn) {
  const rows = E.normTypes(fmtStr, cat).map(t => {
    if (t.type.startsWith('H05VV-F') && base.In > 16) return null;
    const c = E.conductor({ ...base, ins: t.ins, mat: t.mat });
    const p = E.pick(c, false), u = E.pick(c, true);
    if (!p) return `<tr><td>${esc(t.type.replace('S', '?'))}</td><td>${t.mat}/${t.ins}</td><td colspan="4"><span class="tag bad">nevyhovuje v rozsahu do 120 mm²</span></td><td>${esc(t.std)}</td></tr>`;
    if (t.type.startsWith('H05VV-F') && p.S > 2.5) return null;
    return `<tr><td class="c">${esc(t.type.replace('S', sz(p.S)))}</td><td>${t.mat} / ${t.ins}</td><td class="r num"><b>${sz(p.S)} mm²</b></td><td class="r num">${fmt(p.izk, 1)} A</td><td class="r num">${fmt(p.du)} %</td><td class="r num">${u && u.up ? `${upOn ? '<b>' : ''}${sz(u.S)} mm²${upOn ? '</b>' : ''} · ${fmt(u.du)} %` : '—'}</td><td>${esc(t.cls)} · <span class="faint">${esc(t.std)} · ${esc(t.use)}</span></td></tr>`;
  }).filter(Boolean).join('');
  return `<table class="grid ntable"><thead><tr><th>Typ vodiče</th><th>Materiál / izolace</th><th class="r">Min. průřez</th><th class="r">Iz,kor</th><th class="r">ΔU</th><th class="r">+1 stupeň</th><th>Třída vodiče · norma · použití</th></tr></thead><tbody>${rows}</tbody></table>
  <p class="note">Iz dle ČSN 33 2000-5-52 ed. 2 příl. B (IEC 60364-5-52), uložení ${esc(base.method)}, ${base.loaded} zatížené vodiče, kθ a kS dle tab. B.52.14–B.52.19${base.fuseNote ? '; ' + base.fuseNote : ''}. Hliník: Iz orientačně ${fmt(E.AL_FACTOR * 100, 0)} % hodnoty Cu, min. 16 mm² – ověřte v tab. B.52 pro Al. Třída vodičů dle ČSN EN 60228.</p>`;
}

/* ================= jištění: jistič / pojistka ================= */
function holderFor(f, n) {
  if (f.sys === 'C') {
    const want = n.ph === 1 ? (n.n ? '1N' : '1') : (n.n ? '3N' : '3'), ser = f.s.replace('PV', 'OPVP');
    const h = DB.fuseHolder.find(x => x.s === ser && x.p === want) || DB.fuseHolder.find(x => x.s === ser && x.p === (n.ph === 1 ? '1' : '3'));
    return h ? { ...h, pr: holderPrice(h), q: 1 } : null;
  }
  return { generic: true, m: f.m, s: f.s, code: `spodek ${f.size}`, ord: '', p: n.ph === 1 ? '1' : '3', q: n.ph, pr: { vat: null, st: 'chybí' }, note: 'pojistkový spodek, kroužek, kalibrační vložka a hlavice' };
}
function protCands(s) {
  const n = NX(s), L = LOAD[s.loadType];
  if (s.prot === 'mcb') return DB.mcb.filter(x => !x.dc && x.p === n.p && L.chars.includes(x.ch)).sort((a, b) => a.m.localeCompare(b.m) || a.ch.localeCompare(b.ch) || a.In - b.In || a.icn - b.icn);
  const sys = s.prot === 'fuseD' ? 'D' : 'C';
  return DB.fuse.filter(x => x.sys === sys).sort((a, b) => a.m.localeCompare(b.m) || a.s.localeCompare(b.s) || a.In - b.In);
}
function asProt(s, x) {
  if (!x) return null; const n = NX(s);
  if (s.prot === 'mcb') return { ...x, kind: 'mcb', out: false, pr: mcbPrice(x), pool: [x] };
  return { ...x, kind: 'fuse', holder: holderFor(x, n), q: n.ph, out: false, pr: fusePrice(x), pool: [x] };
}
function pickProt(s, m, ib) {
  const n = NX(s), L = LOAD[s.loadType];
  if (s.prot === 'mcb') {
    const minIcn = Math.max(s.ik, s.category === 'industrial' ? 10 : 6);
    const c = DB.mcb.filter(x => x.m === m && !x.dc && x.ch === s.tripChar && x.p === n.p); if (!c.length) return null;
    let need = ib; if (istOf(L)) need = Math.max(ib, istOf(L) * ib / E.MAGLO[s.tripChar] + 1e-9);
    const ok = c.filter(x => x.icn >= minIcn), pool = ok.length ? ok : c.filter(x => x.icn === Math.max(...c.map(y => y.icn)));
    const sorted = pool.filter(x => x.In >= need).sort((a, b) => a.In - b.In || (mcbPrice(a).vat ?? 1e9) - (mcbPrice(b).vat ?? 1e9));
    if (!sorted.length) { const b = pool.sort((a, b) => b.In - a.In)[0]; return { ...b, kind: 'mcb', out: true, pr: mcbPrice(b), pool: [] }; }
    return { ...sorted[0], kind: 'mcb', out: false, pr: mcbPrice(sorted[0]), nextIn: [...new Set(sorted.map(x => x.In))][1], pool: sorted };
  }
  const sys = s.prot === 'fuseD' ? 'D' : 'C', rank = x => ['PV10', 'PV14', 'PV22', 'NEOZED D01', 'NEOZED D02', 'DIAZED DII', 'DIAZED DIII'].indexOf(x.s);
  const list = DB.fuse.filter(x => x.m === m && x.sys === sys); if (!list.length) return null;
  const need = istOf(L) ? 2 * ib : ib;
  const sorted = list.filter(x => x.In >= need && x.icn >= s.ik && (sys === 'D' || holderFor(x, n))).sort((a, b) => a.In - b.In || rank(a) - rank(b));
  if (!sorted.length) { const b = list.sort((a, b) => b.In - a.In)[0]; return { ...asProt(s, b), out: true, pool: [] }; }
  return { ...asProt(s, sorted[0]), nextIn: [...new Set(sorted.map(x => x.In))][1], pool: sorted };
}
const protIa = b => b.kind === 'mcb' ? { Ia: E.MAG[b.ch] * b.In, t: 0.1, est: false } : { ...E.fuse.Ia(b.In, b.In <= 32 ? 0.4 : 5), t: b.In <= 32 ? 0.4 : 5 };
const protIeff = b => b.kind === 'fuse' ? b.In * E.fuse.k2(b.In) / 1.45 : b.In;
const protName = b => b.kind === 'mcb' ? `${b.ch}${b.In} ${b.p}P` : `${b.In} A gG ×${b.q}`;

/* ================= AC ================= */
function rcdReq(s) {
  const L = LOAD[s.loadType], why = [];
  if (L.rcd === 'all') why.push('zásuvky / EV do 32 A (411.3.3)');
  if (L.rcd === 'dom' && s.category === 'domestic') why.push('svítidla v domácnosti (411.3.4)');
  if (HUM[s.humidity].rcd) why.push('zvýšená vlhkost / koupelna');
  const ea = NX(s).earth;
  if (ea === 'TT') why.push('soustava TT – samočinné odpojení zajišťuje RCD (411.5)');
  let mode = s.rcdDemand; if (why.length && mode === 'no') mode = '30mA';
  const forbid = ea === 'TN-C'; if (forbid) mode = 'no';
  if (mode === 'rcbo' && s.prot !== 'mcb') mode = '30mA';
  const dk = s.dcKind === 'auto' ? L.dcK : s.dcKind;
  let t = E.DC_KIND[dk].rcd; if (t === 'A+RDC-DD') t = 'A';
  if (t === 'B' && NX(s).ph === 1 && dk !== 'smooth') t = 'F';
  return { mode, why, t, must: why.length > 0, dk, forbid, earth: ea };
}
function rcdCands(s) {
  const n = NX(s);
  return DB.rcd.filter(x => (x.kind === 'RCCB' && (x.p === n.rp || (n.rp === '2' && x.p === '4' && x.t === 'B'))) || (x.kind === 'RCBO' && s.prot === 'mcb' && n.ph === 1)).sort((a, b) => a.m.localeCompare(b.m) || a.kind.localeCompare(b.kind) || TR[a.t] - TR[b.t] || a.In - b.In);
}
function pickRcd(s, m, br, req) {
  const n = NX(s);
  if (req.forbid) return { kind: 'none', note: 'V soustavě TN-C nelze použít proudový chránič (ČSN 33 2000-4-41, 411.4.5) – PEN neprochází RCD. Rozdělte PEN na PE + N (TN-C-S).' };
  if (req.mode === 'no' || !br) return { kind: 'none' };
  if (req.mode === 'rcbo' && n.ph === 1 && br.kind === 'mcb') {
    const r = DB.rcd.filter(x => x.m === m && x.kind === 'RCBO' && x.ch === br.ch && x.In >= br.In && TR[x.t] >= TR[req.t]).sort((a, b) => a.In - b.In || TR[a.t] - TR[b.t])[0];
    if (r) return { ...r, pr: rcdPrice(r), replaces: true, note: `RCBO nahrazuje jistič, Icn ${r.icn} kA.` };
  }
  const types = req.t === 'A' ? ['A', 'F', 'B'] : req.t === 'F' ? ['F', 'B'] : ['B'];
  const mlist = s.mfrMode === 'fixed' && s.prot === 'mcb' ? [m] : [m, ...DB.rcdMfrs.filter(x => x !== m)];
  for (const mm of mlist) {
    const cands = DB.rcd.filter(x => x.m === mm && x.kind === 'RCCB' && x.In >= br.In && types.includes(x.t) && (x.p === n.rp || (x.t === 'B' && x.p === '4')));
    const r = cands.sort((a, b) => types.indexOf(a.t) - types.indexOf(b.t) || (a.p !== n.rp) - (b.p !== n.rp) || a.In - b.In || (rcdPrice(a).vat ?? 1e9) - (rcdPrice(b).vat ?? 1e9))[0];
    if (r) return { ...r, pr: rcdPrice(r), note: [r.t !== req.t ? `Typ ${r.t} pokrývá požadavky typu ${req.t}.` : '', r.p !== n.rp ? '4pólový RCCB typ B v 1f obvodu – zapojení L/N dle návodu výrobce.' : '', !n.n && r.p === '4' ? '4pólový RCCB v síti bez N – zapojit dle návodu výrobce.' : '', r.ver === 'klíč' ? 'Kód sestaven z objednacího klíče – ověřte.' : ''].filter(Boolean).join(' ') };
  }
  return { kind: 'missing', note: `RCCB ${n.rp}P typ ${req.t} ≥ ${br.In} A není v databázi – doplňte z katalogu.` };
}
function acBase(s, ib, In) {
  const n = NX(s);
  return { method: s.installMethod, loaded: n.ld, temp: s.temp, grouping: s.grouping, In, ib, L: s.length, U: n.U, ph: n.ph, cos: s.cosphi, maxDrop: s.maxDrop, minS: Math.max(LOAD[s.loadType].minS, n.pen ? 10 : 0), zs0: n.pe && n.earth !== 'TT' ? s.zs0 : null, U0: n.U0, Ulim: n.earth === 'IT' ? (n.n ? n.U0 : n.U) / 2 : n.U0 };
}
function acEval(s, m, ib, req, ov) {
  const n = NX(s), fam = FAM[s.cableFamily];
  let br = null, upB = false;
  if (ov && s.selBr) { br = asProt(s, protCands(s).find(x => x.code === s.selBr)); if (br) { br.manual = true; m = br.m; } }
  if (!br) {
    br = pickProt(s, m, ib); if (!br) return null;
    if (s.upBreaker && br.nextIn) { const nb = br.pool.find(x => x.In === br.nextIn); if (nb) { br = { ...asProt(s, nb), pool: br.pool, baseIn: br.In }; upB = true; } }
  }
  let rc;
  if (req.forbid) rc = pickRcd(s, m, br, req);
  else if (ov && s.selRcd === 'none') rc = { kind: 'none', manual: true };
  else if (ov && s.selRcd) { const x = rcdCands(s).find(y => y.code === s.selRcd); rc = x ? { ...x, pr: rcdPrice(x), manual: true, replaces: x.kind === 'RCBO' } : pickRcd(s, m, br, req); }
  else rc = pickRcd(s, m, br, req);
  const hasR = rc.kind === 'RCCB' || rc.kind === 'RCBO';
  const pDev = rc.replaces ? { ...rc, kind: 'mcb' } : br;
  const ia = protIa(pDev), In = pDev.In, Ieff = protIeff(pDev);
  const base = { ...acBase(s, ib, Ieff), Ia: n.pe ? ia.Ia : null, ins: fam.ins, mat: 'Cu' };
  const c = E.conductor(base);
  if (hasR && c.idx < 0) c.idx = c.rows.findIndex(r => r.okMin && r.izk >= Ieff && r.du <= s.maxDrop);
  let cs = null;
  if (ov && s.selCab) { const row = c.rows.find(r => String(r.S) === String(s.selCab)); if (row) cs = { ...row, up: false, base: c.rows[c.idx] || row, manual: true }; }
  if (!cs) cs = E.pick(c, s.upCable) || { ...c.rows[c.rows.length - 1], base: c.rows[c.rows.length - 1] };
  const row = DB.cables.find(x => x.fam === s.cableFamily && x.fmt === n.fmt && x.S === cs.S) || { name: `${s.cableFamily} ${n.fmt}${sz(cs.S)}`, fam: s.cableFamily, fmt: n.fmt, S: cs.S };
  const cab = { ...cs, ...row, pr: cablePrice(row) };
  const icn = pDev.icn, d = cs.disc, ground = !(s.installMethod === 'D1' && !fam.ground);
  const typeOk = !hasR || TR[rc.t] >= TR[req.t];
  const ttOk = n.earth !== 'TT' || (hasR && (s.ra ?? 30) * 0.03 <= 50);
  const pass = !br.out && ib <= In && Ieff <= cab.izk && cab.du <= s.maxDrop && icn >= s.ik && rc.kind !== 'missing' && cab.okMin && (d !== false || hasR) && ground && !(req.must && !hasR) && typeOk && ttOk;
  // ceny a kusovník
  const B = [];
  if (!rc.replaces) {
    if (br.kind === 'mcb') B.push(['-F1', 'Jistič', br.code, br.ord, 1, br.pr]);
    else { B.push(['-F1', 'Pojistková vložka gG', br.code, br.ord, br.q, br.pr]); if (br.holder) B.push(['-F1', br.holder.generic ? 'Pojistkový spodek (komplet)' : 'Pojistkový odpínač', br.holder.generic ? `${br.s} ${br.size}` : br.holder.code, br.holder.ord, br.holder.q, br.holder.pr]); }
  }
  if (hasR) B.push([rc.replaces ? '-F1' : '-Q1', rc.kind, rc.code, rc.ord, 1, rc.pr]);
  B.push(['-W1', 'Kabel', cab.name, cab.art || '', s.length, cab.pr]);
  const tp = sumPr(...B.map(b => mulPr(b[5], b[4])));
  return { m, br, rc, cab, icn, d, ttOk, pass, total: tp.vat, pst: tp.st, upB, c, ground, ia, In, Ieff, hasR, typeOk, bom: B };
}
function computeAc(s) {
  const n = NX(s), L = LOAD[s.loadType];
  const ib = s.currentMode === 'manual' ? Math.max(s.ibManual, 0) : (() => { const P = Math.max(s.power, 0) * 1e3, c = Math.min(Math.max(s.cosphi, .1), 1), eta = L.motor ? Math.min(Math.max(s.eta, .5), 1) : 1; return n.ph === 3 ? P / (Math.sqrt(3) * n.U * c * eta) : P / (n.U * c * eta); })();
  const req = rcdReq(s), names = s.mfrMode === 'fixed' ? [s.manufacturer] : mfrsFor(s.prot);
  const rows = names.map(m => acEval(s, m, ib, req, false)).filter(Boolean).sort((a, b) => (b.pass - a.pass) || ((a.total == null) - (b.total == null)) || ((a.total ?? 0) - (b.total ?? 0)));
  let r = rows[0];
  if (s.selBr || s.selRcd || s.selCab) { const o = acEval(s, (rows[0] || {}).m || names[0], ib, req, true); if (o) { o.manual = true; r = o; } }
  return { ib, req, rows, r, n, L };
}
const pDevCh = r => r.rc.replaces ? r.rc.ch : r.br.ch;

/* ================= DC ================= */
function computeDc(s) {
  const ib = s.currentMode === 'manual' ? Math.max(s.ibManual, 0) : Math.max(s.power, 0) / Math.max(s.U, 1);
  const poles = s.U <= 220 ? '1' : s.U <= 440 ? '2' : null;
  const all = poles ? DB.mcb.filter(x => x.dc && x.p === poles).sort((a, b) => a.ch.localeCompare(b.ch) || a.In - b.In) : [];
  const cand = all.filter(x => x.ch === s.tripChar && x.In >= ib);
  let br = cand[0] || null, upB = false, manual = false;
  if (s.selBr) { const x = all.find(y => y.code === s.selBr); if (x) { br = x; manual = true; } }
  if (br && !manual && s.upBreaker) { const nb = cand.find(x => x.In > br.In); if (nb) { br = { ...nb, baseIn: br.In }; upB = true; } }
  const In = br ? br.In : ib * 1.25;
  const base = { method: s.installMethod, loaded: 2, temp: s.temp, grouping: s.grouping, In, ib, L: s.length, U: s.U, ph: 'dc', maxDrop: s.maxDrop, minS: 0, ins: s.ins, mat: s.mat };
  const c = E.conductor(base);
  let cs = null; if (s.selCab) { const row = c.rows.find(r => String(r.S) === String(s.selCab)); if (row) cs = { ...row, up: false, base: c.rows[c.idx] || row, manual: true }; }
  if (!cs) cs = E.pick(c, s.upCable);
  const ok = !!br && !!cs && ib <= In && In <= cs.izk && cs.du <= s.maxDrop && br.icn >= s.ik;
  return { ib, poles, all, br, upB, manual, In, base, c, cs, ok, pr: br ? mcbPrice(br) : null, cabName: cs ? `${s.mat === 'Cu' ? (s.ins === 'PVC' ? 'CYKY-O' : '1-CXKH-R-O') : 'AYKY-O'} 2×${sz(cs.S)}` : '—' };
}

/* ================= vyhodnocení spotřebičů ================= */
const bl = (bmk, desc, m, code, ord, q, unit, pr, ver) => ({ bmk, desc, m: m || '—', code, ord: ord && ord !== code ? ord : '', q, unit, pr: pr || { vat: null, st: 'chybí' }, ver: ver || '' });
const NOPR = { vat: null, st: 'chybí' };
const cabMfr = fam => fam === 'OLFLEX' ? 'LAPP' : fam === 'PV' ? '—' : '—';
const cnt = C => ({ err: C.filter(x => x.cls === 'bad').length, warn: C.filter(x => x.cls === 'warn').length });
const shortMsgs = C => `<div class="cmsg">${C.filter(m => m.cls !== 'ok').map(m => `<div><span class="mi ${m.cls}">${{ bad: '✕', warn: '!', info: 'i' }[m.cls]}</span><span><b>${esc(m.t)}</b><small>${esc(m.p)}</small></span></div>`).join('') || '<div><span class="mi ok">✓</span><span>Všechny kontroly vyhovují.</span></div>'}</div>`;

function acBomLines(r, s, num) {
  const L = [], { br, rc, cab } = r;
  if (!rc.replaces) {
    if (br.kind === 'mcb') L.push(bl(`-F${num}`, `Jistič ${br.ch}${br.In} ${br.p}P, ${br.icn} kA (${br.s})`, br.m, br.code, br.ord, 1, 'ks', br.pr, br.ver));
    else {
      L.push(bl(`-F${num}`, `Pojistková vložka gG ${br.In} A, ${br.size}`, br.m, br.code, br.ord, br.q, 'ks', br.pr, br.ver));
      if (br.holder) L.push(br.holder.generic ? bl(`-F${num}`, `Pojistkový spodek ${br.size} komplet (${br.holder.note})`, br.m, `${br.s} – spodek ${br.size}`, '', br.holder.q, 'ks', br.holder.pr, 'obecné') : bl(`-F${num}`, `Pojistkový odpínač ${br.holder.s} ${br.holder.p}P`, br.holder.m, br.holder.code, br.holder.ord, 1, 'ks', br.holder.pr, br.holder.ver));
    }
  }
  if (r.hasR) L.push(bl(rc.replaces ? `-F${num}` : `-Q${num}`, rc.kind === 'RCBO' ? `Chránič s nadproud. ochranou ${rc.ch}${rc.In}, 30 mA, typ ${rc.t}` : `Proudový chránič ${rc.p}P ${rc.In} A, 30 mA, typ ${rc.t}`, rc.m, rc.code, rc.ord, 1, 'ks', rc.pr, rc.ver));
  L.push(bl(`-W${num}`, `Kabel ${cab.name}`, cabMfr(cab.fam), cab.name, cab.art || '', s.length, 'm', cab.pr));
  return L;
}
function acShort(r) {
  if (!r) return { prot: '—', rcd: '—', cab: '—' };
  const { br, rc, cab } = r;
  return { prot: rc.replaces ? `RCBO ${rc.ch}${rc.In}` : br.kind === 'fuse' ? `${br.In} A gG ×${br.q}` : `${br.ch}${br.In} ${br.p}P`, rcd: r.hasR ? (rc.replaces ? `RCBO typ ${rc.t}` : `${rc.In} A typ ${rc.t}`) : '—', cab: cab.name, du: cab.du };
}

function evalAc(it) {
  const s = acS(it), num = it.num;
  const { ib, req, rows, r, n, L } = computeAc(s);
  const P = (n.ph === 3 ? Math.sqrt(3) * n.U : n.U) * ib * Math.min(Math.max(s.cosphi, .1), 1) / 1e3;
  const base = { kind: 'ac', it, s, ib, P, n, L, req, rows, r, ph: n.ph };
  if (!r) {
    const m = msg('bad', 'Návrh nelze provést', `Výrobce ${s.manufacturer} nemá v databázi ${s.prot === 'mcb' ? `jistič ${n.p}P s charakteristikou ${s.tripChar}` : 'zvolený typ pojistek'}.`);
    return { ...base, pass: false, msgs: [m], err: 1, warn: 0, kpis: kv('Proud Ib', `${fmt(ib)} A`), meters: '', reco: `<div class="empty">${esc(m.p)}</div>`, mfr: '', norm: '', dcHtml: '', cmp: '', bom: [], short: acShort(null) };
  }
  const { br, rc, cab, d } = r, isF = br.kind === 'fuse', ov = k => `${it.id}:${k}`;
  const mfr = r.manual ? '<span class="tag warn">ruční volba</span> výsledky platí pro vybrané přístroje' : (s.mfrMode === 'fixed' ? `Jen výrobce ${esc(r.m)}` : `Automaticky nejlevnější vyhovující: <b>${esc(r.m)}</b>`);
  const kpis = kv('Proud Ib', `${fmt(ib)} A`, s.currentMode === 'manual' ? 'zadáno' : `P ${fmt(s.power, 1)} kW`) + kv('Jištění', rc.replaces ? `RCBO ${rc.ch}${rc.In}` : isF ? `${br.In} A gG` : `${br.ch}${br.In} ${br.p}P`, `${r.icn} kA${r.upB ? ' · +1' : ''}`, 1) + kv('Kabel', `${sz(cab.S)} mm²`, cab.name + (cab.up ? ' · +1' : ''), 1) + kv('Úbytek ΔU', `${fmt(cab.du)} %`, `limit ${fmt(s.maxDrop, 1)} %`) + (n.pe && n.earth !== 'TT' ? kv('Zs / Ik1', `${fmt(cab.zs, 3)} Ω`, `${fmt(cab.ik1, 0)} A`) : '') + kv('Cena s DPH', czk(r.total), r.pst === 'ověřeno' ? 'ověřené' : r.pst === 'odhad' ? 'obsahuje odhad' : 'neúplná');
  const meters = meter('Vytížení jištění Ib / In', ib, r.In, `${fmt(ib / r.In * 100, 0)} %`) + meter(isF ? 'Využití kabelu 1,6·In / 1,45·Iz' : 'Využití kabelu In / Iz,kor', r.Ieff, cab.izk, `${fmt(r.Ieff / cab.izk * 100, 0)} %`) + meter('Úbytek ΔU / limit', cab.du, s.maxDrop, `${fmt(cab.du / s.maxDrop * 100, 0)} %`);
  const cands = protCands(s), selBrOpts = optList(s.selBr, groupBy(cands, x => `${x.m} ${x.s}`, x => [x.code, s.prot === 'mcb' ? `${x.code} · ${x.ch}${x.In} · ${x.icn} kA` : `${x.code} · ${x.In} A · ${x.size}`]));
  let reco = '';
  if (!rc.replaces) {
    if (!isF) reco += devBlock({ bmk: `-F${num}`, fn: `Jistič · ${br.m} ${br.s}`, pr: br.pr, its: [br], ov: { key: ov('selBr'), val: s.selBr, opts: selBrOpts },
      rows: [['Typové číslo', `${esc(br.code)}`], ['Obj. číslo', esc(br.ord && br.ord !== br.code ? br.ord : br.ver === 'klíč' ? 'dle obj. klíče – ověřte' : br.ord || '—')], ['Parametry', `${br.p}P · ${br.In} A · char. ${br.ch}`], ['Vyp. schopnost Icn', `${br.icn} kA`], ...(r.upB ? [['Předimenzováno', `z ${br.baseIn} A`]] : []), ['Zdroj ceny', srcLink(br.pr)]],
      extra: br.m === 'Schrack Technik' ? `<div class="links"><button class="lbtn" data-live="${esc(br.code)}">↻ Aktuální cena z e-shopu</button></div>` : '' });
    else reco += devBlock({ bmk: `-F${num}`, fn: `Pojistky gG · ${br.m} ${br.s}`, pr: sumPr(mulPr(br.pr, br.q), br.holder ? mulPr(br.holder.pr, br.holder.q) : NOPR), its: [br, br.holder && !br.holder.generic ? br.holder : null], ov: { key: ov('selBr'), val: s.selBr, opts: selBrOpts },
      rows: [['Pojistková vložka', `${esc(br.code)} ×${br.q}`], ['Obj. číslo', esc(br.ord || 'dle ceníku výrobce')], ['Velikost', esc(br.size)], ['Charakteristika', `gG · I2 = ${fmt(E.fuse.k2(br.In), 1)}·In`], [br.holder && !br.holder.generic ? 'Odpínač' : 'Spodek', br.holder ? (br.holder.generic ? esc(br.holder.note) : `${esc(br.holder.code)} (${esc(br.holder.ord)})`) : '<span class="tag bad">chybí</span>'], ['Vyp. schopnost', `≥ ${br.icn} kA (dle datasheetu)`], ...(r.upB ? [['Předimenzováno', `z ${br.baseIn} A`]] : [])] });
  }
  const rcOpts = optList(s.selRcd, groupBy(rcdCands(s), x => `${x.m} ${x.s}`, x => [x.code, `${x.code} · ${x.kind} ${x.kind === 'RCBO' ? x.ch : ''}${x.In} A · typ ${x.t}`]), 'Automaticky (dle norem)', `<option value="none"${s.selRcd === 'none' ? ' selected' : ''}>Bez proudového chrániče</option>`);
  if (r.hasR) reco += devBlock({ bmk: rc.replaces ? `-F${num}` : `-Q${num}`, fn: `${rc.kind} · ${rc.m} ${rc.s}`, pr: rc.pr, its: [rc], ov: { key: ov('selRcd'), val: s.selRcd, opts: rcOpts },
    rows: [['Typové číslo', esc(rc.code)], ['Parametry', `${rc.p}P · ${rc.kind === 'RCBO' ? rc.ch : ''}${rc.In} A · IΔn 30 mA`], ['Typ', `${rc.t}${r.typeOk ? '' : ` <span class="tag bad">požadován ${req.t}</span>`}`], ...(rc.note ? [['Poznámka', `<small>${esc(rc.note)}</small>`]] : []), ['Zdroj ceny', srcLink(rc.pr)]] });
  else reco += devBlock({ bmk: `-Q${num}`, fn: 'Proudový chránič', ov: { key: ov('selRcd'), val: s.selRcd, opts: rcOpts }, rows: [['Stav', rc.kind === 'missing' ? `<span class="tag bad">není v databázi</span>` : req.must ? '<span class="tag bad">povinný – nezvolen</span>' : '<small>nepožaduje se</small>'], ...(rc.note ? [['Poznámka', `<small>${esc(rc.note)}</small>`]] : [])] });
  const cabOpts = optList(s.selCab, [[`${FAM[s.cableFamily].label} ${n.fmt}`, r.c.rows.map(x => [x.S, `${s.cableFamily} ${n.fmt}${sz(x.S)} · Iz,kor ${fmt(x.izk, 1)} A · ΔU ${fmt(x.du)} %`])]]);
  reco += devBlock({ bmk: `-W${num}`, fn: `Kabel · ${FAM[s.cableFamily].label}`, pr: mulPr(cab.pr, s.length), its: [cab], ov: { key: ov('selCab'), val: s.selCab, opts: cabOpts },
    rows: [['Typ', `${esc(cab.name)}`], ['Iz → Iz,kor', `${fmt(cab.iz, 1)} → ${fmt(cab.izk, 1)} A`], ['Uložení', `<small>${esc(E.METHODS[s.installMethod])}</small>`], ['Délka', `${fmt(s.length, 0)} m · ${czk(cab.pr.vat)}/m`], ...(cab.up ? [['Předimenzováno', `z ${sz(cab.base.S)} mm²`]] : [])] });
  const norm = normTable({ ...acBase(s, ib, r.Ieff), Ia: n.pe ? r.ia.Ia : null, fuseNote: isF && !rc.replaces ? `pojistky gG: vodič dimenzován na In·${fmt(E.fuse.k2(br.In), 1)}/1,45 = ${fmt(r.Ieff, 1)} A` : '' }, n.fmt, s.category, s.upCable);
  const dk = E.DC_KIND[req.dk];
  const dcHtml = `<table class="msg"><tbody>${msgRows([msg(req.t === 'B' ? 'warn' : 'info', `Očekávaná DC složka: ${dk.label}`, dk.note, 'ČSN EN 61008-1'), msg('info', `Požadovaný typ RCD: ${dk.rcd}`, req.dk === 'smooth' ? 'Hladký DC reziduální proud může „zaslepit“ RCD typu A/F. Typ B nesmí být za chráničem typu A/F.' : req.dk === 'ev' ? 'Ověřte v datasheetu wallboxu, zda obsahuje RDC-DD (detekce 6 mA DC).' : `Hladká DC složka nepřekročí mez typu ${req.t}.`, req.dk === 'ev' ? 'IEC 62955' : 'ČSN EN 62423')])}</tbody></table><p class="note">Typy: AC – jen sinusový; A – pulzující DC + hladký do 6 mA; F – smíšené frekvence, hladký do 10 mA; B – hladký DC (ČSN EN 61008-1, ČSN EN 62423, IEC 62955).</p>`;
  const C = [];
  if (r.manual) C.push(msg(r.pass ? 'info' : 'warn', 'Ruční volba přístrojů', r.pass ? 'Vybrané přístroje splňují všechny kontroly.' : 'Vybrané přístroje nesplňují některou kontrolu – viz níže.'));
  C.push(msg(ib <= r.In && !br.out ? 'ok' : 'bad', 'Ib ≤ In', `${fmt(ib)} A ≤ ${r.In} A${br.out ? ' – mimo rozsah řady' : ''}`, 'ČSN 33 2000-4-43, 433.1'));
  if (isF && !rc.replaces) C.push(msg(r.Ieff <= cab.izk ? 'ok' : 'bad', 'I2 ≤ 1,45·Iz (pojistka gG)', `I2 = ${fmt(E.fuse.k2(br.In), 1)}·${br.In} = ${fmt(E.fuse.k2(br.In) * br.In, 1)} A ≤ 1,45·${fmt(cab.izk, 1)} = ${fmt(1.45 * cab.izk, 1)} A`, 'ČSN EN 60269-1, tab. 2'));
  else C.push(msg(r.In <= cab.izk ? 'ok' : 'bad', 'In ≤ Iz,kor', `${r.In} A ≤ ${fmt(cab.izk, 1)} A (kθ ${fmt(r.c.kt)}, kS ${fmt(r.c.ks)}); I2 ≤ 1,45·Iz splněno pro MCB`, 'ČSN 33 2000-4-43'));
  C.push(msg(cab.du <= s.maxDrop ? 'ok' : 'bad', 'Úbytek napětí', `${fmt(cab.du)} % ≤ ${fmt(s.maxDrop, 1)} % (ρ = 0,0225 Ω·mm²/m)`, 'ČSN 33 2000-5-52, 525'));
  C.push(msg(r.icn >= s.ik ? 'ok' : 'bad', 'Vypínací schopnost', `${isF && !rc.replaces ? 'Pojistka' : 'Icn'} ${r.icn} kA ≥ Ik ${fmt(s.ik, 1)} kA${r.icn < s.ik ? ' – nutné předjištění (back-up)' : ''}`, 'ČSN 33 2000-4-43, 434.5'));
  C.push(msg('info', `Soustava ${n.earth}`, EARTH[n.earth].label, 'ČSN 33 2000-1 ed. 2, 312.2'));
  if (n.earth === 'TT') {
    const ra = s.ra ?? 30;
    C.push(msg(!r.hasR ? 'bad' : r.ttOk ? 'ok' : 'bad', 'Samočinné odpojení (TT)', r.hasR ? `RA·IΔn = ${fmt(ra, 0)}·0,03 = ${fmt(ra * .03, 1)} V ≤ 50 V; koncový obvod ≤ 32 A: t ≤ 0,2 s – RCD při 5·IΔn vypíná do 40 ms` : 'V soustavě TT musí být obvod chráněn proudovým chráničem.', 'ČSN 33 2000-4-41, 411.5.3, tab. 41.1'));
  } else if (n.earth === 'IT') {
    C.push(msg('warn', 'Hlídač izolace (IMD)', 'První porucha se nevypíná – musí být signalizována hlídačem izolace (ČSN EN 61557-8) a odstraněna co nejdříve.', 'ČSN 33 2000-4-41, 411.6.3'));
    C.push(msg(d ? (r.ia.est ? 'warn' : 'ok') : r.hasR ? 'warn' : 'bad', 'Odpojení při 2. poruše (IT)', `Zs·Ia = ${fmt(cab.zs, 3)}·${fmt(r.ia.Ia, 0)} = ${fmt(cab.zs * r.ia.Ia, 0)} V ≤ ${n.n ? 'U0/2' : 'U/2'} = ${fmt(n.n ? n.U0 / 2 : n.U / 2, 0)} V (neživé části propojeny PE)${!d && r.hasR ? ' – zajištěno RCD' : ''}`, 'ČSN 33 2000-4-41, 411.6.4 b)'));
  } else {
    if (n.pen) C.push(msg(cab.S >= 10 ? 'ok' : 'bad', 'Vodič PEN', `${sz(cab.S)} mm² ≥ 10 mm² Cu – PEN jen v pevném uložení, značení zelenožlutá + modrá na koncích`, 'ČSN 33 2000-5-54, 543.4'));
    if (n.earth === 'TN-C' && req.must) C.push(msg('bad', 'RCD v TN-C', 'Obvod vyžaduje proudový chránič, ten ale v TN-C nelze použít – rozdělte PEN v rozvaděči (TN-C-S).', 'ČSN 33 2000-4-41, 411.4.5'));
    C.push(msg(d ? (r.ia.est ? 'warn' : 'ok') : r.hasR ? 'warn' : 'bad', 'Samočinné odpojení', `Zs·Ia = ${fmt(cab.zs, 3)}·${fmt(r.ia.Ia, 0)} = ${fmt(cab.zs * r.ia.Ia, 0)} V ≤ U0 ${n.U0} V (t ≤ ${sz(r.ia.t >= 5 ? 5 : r.ia.t === .4 ? '0.4' : '0.1')} s${r.ia.est ? '; Ia gG odhadem z bran IEC 60269-1 – ověřte v charakteristice výrobce' : ''})${!d && r.hasR ? ' – zajištěno RCD' : ''}`, 'ČSN 33 2000-4-41, tab. 41.1'));
  }
  C.push(msg(cab.okMin ? 'ok' : 'bad', 'Minimální průřez', `${sz(cab.S)} mm² ≥ ${sz(L.minS)} mm²`, 'ČSN 33 2130 ed. 3'));
  C.push(msg(req.must && !r.hasR ? 'bad' : rc.kind === 'missing' ? 'bad' : !r.typeOk ? 'bad' : req.mode === 'no' && !r.hasR ? 'info' : 'ok', `Proudový chránič – ${req.must ? 'povinný' : req.mode === 'no' ? 'nepovinný' : 'zvolený'}`, req.must && !r.hasR ? (req.forbid ? 'Chránič je povinný, ale v TN-C jej nelze použít.' : 'Chránič je povinný – ruční volba „bez chrániče“ nevyhovuje.') : !r.typeOk ? `Zvolen typ ${rc.t}, požadován typ ${req.t}.` : req.mode === 'no' && !r.hasR ? 'Lze doplnit volitelně.' : `30 mA typ ${r.hasR ? rc.t : req.t}${req.why.length ? ' – ' + req.why.join(', ') : ''}`, 'ČSN 33 2000-4-41, 411.3.3'));
  if (istOf(L)) { const k = istOf(L), nm = L.motor ? 'Rozběh motoru' : 'Záběrový proud', ex = L.motor ? 'Doporučen motorový spouštěč.' : 'Ověřte záběrový proud v datasheetu výrobce.';
    C.push(isF && !rc.replaces ? msg('warn', `${nm} (gG)`, `Zvolena gG ≥ 2·Ib (orientační). Pro motory jsou vhodné pojistky aM nebo motorový spouštěč – ověřte v charakteristice při záběrovém proudu ~${k}·Ib = ${fmt(k * ib, 0)} A.`, 'ČSN EN 60947-4-1') : msg(k * ib < E.MAGLO[pDevCh(r)] * r.In ? 'ok' : 'warn', nm, `${k}·Ib = ${fmt(k * ib, 0)} A ${k * ib < E.MAGLO[pDevCh(r)] * r.In ? '<' : '≥'} ${E.MAGLO[pDevCh(r)]}·In = ${E.MAGLO[pDevCh(r)] * r.In} A (dolní mez okamžité spouště). ${ex}`, 'ČSN EN 60898-1')); }
  if (!r.ground) C.push(msg('bad', 'Vhodnost kabelu', 'ÖLFLEX CLASSIC 100 není určen do země – použijte CYKY nebo CXKH.', 'výrobce'));
  else C.push(msg('info', 'Prostředí', HUM[s.humidity].ip, 'ČSN EN 60529'));
  if (br.ver === 'klíč' || (rc.ver === 'klíč' && r.hasR)) C.push(msg('info', 'Ověření kódů', 'Některý kód je sestaven z objednacího klíče výrobce – před objednáním ověřte v katalogu.', ''));
  const cmpRows = r.manual ? [r, ...rows] : rows;
  const cmp = `<table class="grid"><thead><tr><th>Výrobce</th><th>Jištění</th><th class="r">Icn</th><th>Chránič</th><th>Kabel</th><th class="r">Cena s DPH</th><th>Ceny</th><th>Stav</th></tr></thead><tbody>${cmpRows.map(x => `<tr class="${x === r ? 'best' : ''}"><td><b>${esc(x.m)}</b>${x.manual ? ' <span class="tag warn">ruční</span>' : ''}</td><td class="c">${x.rc.replaces ? '—' : esc(x.br.code)}</td><td class="r">${x.icn} kA</td><td class="c">${!x.hasR ? (x.rc.kind === 'missing' ? '<span class="tag bad">chybí</span>' : '—') : esc(x.rc.code)}</td><td class="c">${esc(x.cab.name)}</td><td class="r num">${czk(x.total)}</td><td>${tag(x.pst)}</td><td>${x.pass ? `<span class="tag ok">${x === r ? 'zvoleno' : 'vyhovuje'}</span>` : '<span class="tag bad">nevyhovuje</span>'}</td></tr>`).join('')}</tbody></table>`;
  return { ...base, pass: r.pass, msgs: C, ...cnt(C), kpis, meters, reco, mfr, norm, dcHtml, cmp, bom: acBomLines(r, s, num), short: acShort(r), total: r.total };
}

function evalDc(it) {
  const s = it, num = it.num, R = computeDc(s), { ib, poles, br, cs, In } = R, ov = k => `${it.id}:${k}`;
  const kpis = kv('Proud I', `${fmt(ib)} A`, s.currentMode === 'manual' ? 'zadáno' : `P ${fmt(s.power, 0)} W / ${s.U} V`) + kv('DC jistič', br ? `${br.ch}${br.In} ${br.p}P` : '—', br ? `DC ${br.dc} V · ${br.icn} kA${R.upB ? ' · +1' : ''}` : 'mimo rozsah', 1) + kv('Vodič', cs ? `${sz(cs.S)} mm²` : '—', `${R.cabName}${cs && cs.up ? ' · +1' : ''}`, 1) + kv('Úbytek ΔU', cs ? `${fmt(cs.du)} %` : '—', cs ? `${fmt(cs.du * s.U / 100)} V` : '') + kv('Ztráty ve vedení', cs ? `${fmt(ib * ib * 2 * s.length * E.RHO[s.mat] / cs.S, 1)} W` : '—', 'P = I²·R');
  const meters = cs ? meter('Vytížení jističe', ib, In, `${fmt(ib / In * 100, 0)} %`) + meter('Využití vodiče In / Iz,kor', In, cs.izk, `${fmt(In / cs.izk * 100, 0)} %`) + meter('Úbytek / limit', cs.du, s.maxDrop, `${fmt(cs.du / s.maxDrop * 100, 0)} %`) : '';
  const brOpts = optList(s.selBr, groupBy(R.all, x => `${x.m} ${x.s} ${x.p}P`, x => [x.code, `${x.code} · ${x.ch}${x.In} · DC ${x.dc} V`]));
  const cabOpts = optList(s.selCab, [[`${s.mat}/${s.ins} 2 žíly`, R.c.rows.map(x => [x.S, `2×${sz(x.S)} mm² · Iz,kor ${fmt(x.izk, 1)} A · ΔU ${fmt(x.du)} %`])]]);
  const cabRow = cs ? (DB.cables.find(x => x.fam === (s.ins === 'PVC' ? 'CYKY' : 'CXKH') && /^2/.test(x.fmt) && x.S === cs.S) || { name: R.cabName, fam: s.mat === 'Cu' ? (s.ins === 'PVC' ? 'CYKY' : 'CXKH') : 'AYKY', fmt: '2X', S: cs.S }) : null;
  const cabPr = cabRow ? cablePrice(cabRow) : NOPR;
  const reco = (br ? devBlock({ bmk: `-F${num}`, fn: `DC jistič · ${br.m} ${br.s}`, pr: R.pr, its: [br], ov: { key: ov('selBr'), val: s.selBr, opts: brOpts }, rows: [['Typové číslo', esc(br.code)], ['Obj. číslo', esc(br.ord || '—')], ['Parametry', `${br.p}P · ${br.In} A · char. ${br.ch}`], ['DC napětí / Icn', `${br.dc} V DC · ${br.icn} kA`], ...(R.upB ? [['Předimenzováno', `z ${br.baseIn} A`]] : []), ['Poznámka', '<small>polarizovaný přístroj – dodržte polaritu</small>']] })
    : devBlock({ bmk: `-F${num}`, fn: 'DC jistič', ov: poles ? { key: ov('selBr'), val: s.selBr, opts: brOpts } : null, rows: [['Stav', `<small>${poles ? `Pro ${fmt(ib)} A není jistič LTN-UC (max. 63 A).` : `${s.U} V DC překračuje 440 V (LTN-UC 2P) – použijte DC odpojovač s pojistkami gPV/gR nebo DC jistič vyššího napětí.`}</small>`]] })) +
    (cs ? devBlock({ bmk: `-W${num}`, fn: 'Vodič', pr: mulPr(cabPr, s.length), ov: { key: ov('selCab'), val: s.selCab, opts: cabOpts }, rows: [['Typ', esc(R.cabName)], ['Alternativa', '<small>2× H07V-K (třída 5) v trubce</small>'], ['Iz → Iz,kor', `${fmt(cs.iz, 1)} → ${fmt(cs.izk, 1)} A`], ['Uložení', `<small>${esc(E.METHODS[s.installMethod])}</small>`], ...(cs.up ? [['Předimenzováno', `z ${sz(cs.base.S)} mm²`]] : [])] }) : '');
  const C = [];
  if (R.manual || (cs && cs.manual)) C.push(msg(R.ok ? 'info' : 'warn', 'Ruční volba přístrojů', R.ok ? 'Vybrané přístroje vyhovují.' : 'Vybrané přístroje nesplňují některou kontrolu.'));
  C.push(msg(br ? (br.dc >= s.U && br.icn >= s.ik ? 'ok' : 'bad') : 'bad', 'DC napětí a vypínací schopnost', br ? `${br.s} ${br.p}P: DC ${br.dc} V ${br.dc >= s.U ? '≥' : '<'} ${s.U} V, Icn ${br.icn} kA ${br.icn >= s.ik ? '≥' : '<'} ${fmt(s.ik, 1)} kA` : 'Není vhodný DC jistič v databázi.', 'ČSN EN 60898-2'));
  if (br) C.push(msg(ib <= In ? 'ok' : 'bad', 'Ib ≤ In', `${fmt(ib)} A ≤ ${In} A`, 'ČSN 33 2000-4-43'));
  if (cs) { C.push(msg(In <= cs.izk ? 'ok' : 'bad', 'In ≤ Iz,kor', `${fmt(In, 1)} A ≤ ${fmt(cs.izk, 1)} A`, 'ČSN 33 2000-4-43')); C.push(msg(cs.du <= s.maxDrop ? 'ok' : 'bad', 'Úbytek napětí DC', `ΔU = 2·I·L·ρ/(S·U) = ${fmt(cs.du)} % ≤ ${fmt(s.maxDrop, 1)} %`, 'ČSN 33 2000-5-52, 525')); }
  else C.push(msg('bad', 'Vodič', 'Žádný průřez do 120 mm² nevyhovuje.', 'ČSN 33 2000-5-52'));
  C.push(msg('info', 'Polarita a oblouk', 'DC oblouk nemá průchod nulou – jen přístroje s DC jmenovitými hodnotami; LTN-UC je polarizovaný.', 'ČSN EN 60898-2'));
  if (s.U <= 60) C.push(msg('info', 'SELV / PELV', 'Do 60 V DC lze řešit jako SELV/PELV při bezpečném zdroji.', 'ČSN 33 2000-4-41, 414'));
  const bom = [];
  if (br) bom.push(bl(`-F${num}`, `DC jistič ${br.ch}${br.In} ${br.p}P, ${br.dc} V DC`, br.m, br.code, br.ord, 1, 'ks', R.pr, br.ver));
  if (cs) bom.push(bl(`-W${num}`, `Kabel ${R.cabName}`, '—', R.cabName, '', s.length, 'm', cabPr));
  return { kind: 'dc', it, s, ib, P: ib * s.U / 1e3, R, pass: R.ok, msgs: C, ...cnt(C), kpis, meters, reco, mfr: '', norm: normTable(R.base, '2X', 'industrial', s.upCable), dcHtml: '', cmp: '', bom, short: { prot: br ? `${br.ch}${br.In} ${br.p}P DC` : '—', rcd: '—', cab: R.cabName, du: cs ? cs.du : null } };
}

function evalPv(it) {
  const s = it, num = it.num, r = E.pv({ ...s, minS: +s.minS });
  const okVoc = r.vocMax <= Math.min(s.udcMax, s.umod, 1500), okMin = r.vmpMin >= s.mpptMin, okMax = r.vmpMax <= s.mpptMax, okI = r.iArr <= s.idcMax;
  let ci = Math.min(r.ci + (s.upCable ? 1 : 0), r.cab.length - 1), manual = false;
  if (s.selCab) { const j = r.cab.findIndex(x => String(x.S) === String(s.selCab)); if (j >= 0) { ci = j; manual = true; } }
  const cab = r.cab[ci], cabOk = cab.izk >= r.reqI && cab.du <= s.maxDrop && cab.S >= +s.minS;
  const dcOk = okVoc && okMin && okMax && okI && cabOk && (!r.fuseNeeded || r.fuse);
  const acSide = { ...DEF.acDomestic, category: PRJ.category, network: s.acNet, loadType: 'general', currentMode: 'calc', power: s.pac, cosphi: 1, length: s.acLen, installMethod: 'C', rcdDemand: s.invIso === 'none' ? 'no' : '30mA', dcKind: s.invIso === 'noiso' ? 'smooth' : 'pulse', mfrMode: PRJ.mfrMode, manufacturer: fixMfr(PRJ.manufacturer, 'mcb'), tripChar: 'B', upCable: s.upCable, ik: s.ik ?? PRJ.ik, zs0: PRJ.zs0, earth: PRJ.earth, ra: PRJ.ra, prot: 'mcb' };
  const ac = computeAc(acSide), ar = ac.r;
  const kpis = kv('Výkon pole', `${fmt(r.pdc / 1000)} kWp`, `${s.ns}×${s.np} · DC/AC ${fmt(r.pdc / 1000 / Math.max(s.pac, .1))}`) + kv('Voc,max', `${fmt(r.vocMax, 0)} V`, `při ${s.tmin} °C`, 1) + kv('Vmp min–max', `${fmt(r.vmpMin, 0)}–${fmt(r.vmpMax, 0)} V`, `MPPT ${s.mpptMin}–${s.mpptMax}`) + kv('Proud stringu', `${fmt(r.iscStr)} A`, '1,25·Isc') + kv('Stringový kabel', `${sz(cab.S)} mm²`, `H1Z2Z2-K${ci > r.ci ? ' · +1' : ''}`, 1) + (ar ? kv('AC vývod', `${ar.br.ch}${ar.br.In} ${ar.br.p}P`, `${ar.cab.name} · Ib ${fmt(ac.ib, 1)} A`, 1) : '');
  const meters = meter('Voc,max / Udc,max', r.vocMax, s.udcMax, `${fmt(r.vocMax / s.udcMax * 100, 0)} %`) + meter('Proud pole / max. vstup', r.iArr, s.idcMax, `${fmt(r.iArr / s.idcMax * 100, 0)} %`) + meter('Úbytek DC / limit', cab.du, s.maxDrop, `${fmt(cab.du, 2)} %`);
  const C = [];
  if (manual) C.push(msg(cabOk ? 'info' : 'warn', 'Ruční volba kabelu', cabOk ? 'Zvolený průřez vyhovuje.' : 'Zvolený průřez nevyhovuje.'));
  C.push(msg(okVoc ? 'ok' : 'bad', 'Maximální napětí stringu', `Voc,max = ${s.ns}·${fmt(s.voc)}·(1 + ${fmt(s.betaVoc)}/100·(${s.tmin} − 25)) = ${fmt(r.vocMax, 0)} V ≤ ${Math.min(s.udcMax, s.umod)} V`, 'IEC 62548, 7.2'));
  C.push(msg(okMin ? 'ok' : 'warn', 'MPPT – minimum', `Vmp při ${s.tcell} °C = ${fmt(r.vmpMin, 0)} V ≥ ${s.mpptMin} V`, 'datasheet střídače'));
  C.push(msg(okMax ? 'ok' : 'warn', 'MPPT – maximum', `Vmp při ${s.tmin} °C = ${fmt(r.vmpMax, 0)} V ≤ ${s.mpptMax} V`, 'datasheet střídače'));
  C.push(msg(okI ? 'ok' : 'bad', 'Proud do MPPT', `${s.np} × 1,25·Isc = ${fmt(r.iArr)} A ≤ ${s.idcMax} A`, 'datasheet střídače'));
  C.push(msg(r.fuseNeeded ? (r.fuse ? 'warn' : 'bad') : 'ok', 'Stringové pojistky', r.fuseNeeded ? (r.fuse ? `Nutné: (Np−1)·1,25·Isc = ${fmt((s.np - 1) * r.iscStr, 1)} A > IRM ${s.irm} A → gPV ${r.fuse} A` : 'Nutné, ale žádná velikost gPV nesplní 1,5·Isc ≤ In ≤ min(2,4·Isc; IRM).') : `Nevyžadují se (Np = ${s.np})`, 'ČSN 33 2000-7-712, IEC 62548'));
  C.push(msg(cab.izk >= r.reqI ? 'ok' : 'bad', 'Zatížitelnost H1Z2Z2-K', `Iz,kor = ${fmt(cab.izk, 1)} A (kθ ${fmt(r.kta)}) ≥ ${fmt(r.reqI, 1)} A`, 'ČSN EN 50618, tab. A.3'));
  C.push(msg(cab.du <= s.maxDrop ? 'ok' : 'warn', 'Úbytek na stringu', `${fmt(cab.du, 2)} % ≤ ${fmt(s.maxDrop, 1)} % (Imp, 2·L)`, 'doporučení ≤ 1 %'));
  C.push(ar ? msg(ar.pass ? 'ok' : 'bad', 'AC vývod střídače', ar.pass ? `${ar.br.code} · ${ar.cab.name} · ΔU ${fmt(ar.cab.du)} % – jistič, RCD i kabel vyhovují.` : 'Některá kontrola AC vývodu nevyhovuje (Ib/In, Iz, ΔU, Icn nebo RCD).', 'ČSN 33 2000-4-43') : msg('bad', 'AC vývod střídače', 'AC vývod nelze navrhnout.'));
  C.push(msg('info', 'RCD a DC složka', s.invIso === 'noiso' ? 'Střídač může dodávat hladký DC poruchový proud → RCD typ B.' : s.invIso === 'iso' ? 'Výrobce deklaruje, že střídač nedodává hladký DC → postačí typ A.' : 'RCD není vyžadován – ověřte deklaraci výrobce střídače.', 'ČSN 33 2000-7-712, 712.531.3.101'));
  const pvRow = S => DB.cables.find(x => x.fam === 'PV' && x.S === S);
  const ov = k => `${it.id}:${k}`;
  const cabOpts = optList(s.selCab, [['H1Z2Z2-K 1×S', r.cab.map(x => [x.S, `1×${sz(x.S)} mm² · Iz,kor ${fmt(x.izk, 1)} A · ΔU ${fmt(x.du, 2)} %`])]]);
  const strPr = pvRow(cab.S) ? cablePrice(pvRow(cab.S)) : NOPR, ul = Math.ceil(r.vocMax / 100) * 100;
  let reco = devBlock({ bmk: `-W${num}.1`, fn: 'Stringový kabel', pr: mulPr(strPr, 2 * s.L * s.np), its: [pvRow(cab.S)], ov: { key: ov('selCab'), val: s.selCab, opts: cabOpts }, rows: [['Typ', `H1Z2Z2-K 1×${sz(cab.S)}`], ['Norma', '<small>ČSN EN 50618, 1,5 kV DC, 120 °C, třída 5</small>'], ['Iz (60 °C) → Iz,kor', `${cab.iz} → ${fmt(cab.izk, 1)} A`], ['Délka', `${s.np} × 2 × ${s.L} m = ${fmt(2 * s.L * s.np, 0)} m`], ...(ci > r.ci ? [['Předimenzováno', `z ${sz(r.cab[r.ci].S)} mm²`]] : [])] });
  let mm = null; if (r.main) { const mi = Math.min(r.mi + (s.upCable ? 1 : 0), r.main.length - 1); mm = r.main[mi]; reco += devBlock({ bmk: `-W${num}.2`, fn: 'Hlavní DC kabel', rows: [['Typ', `H1Z2Z2-K 1×${sz(mm.S)}`], ['I / Iz,kor', `${fmt(r.iArr, 1)} / ${fmt(mm.izk, 1)} A`], ['ΔU', `${fmt(mm.du, 2)} %`], ['Délka', `2 × ${s.Lmain} m`]] }); }
  reco += devBlock({ bmk: `-F${num}.1`, fn: 'Stringové pojistky gPV', rows: [['Volba', r.fuseNeeded ? (r.fuse ? `gPV ${r.fuse} A, 10×38, ≥ ${ul} V DC` : '<span class="tag bad">nelze zvolit</span>') : '<small>nevyžadují se</small>'], ...(r.fuseNeeded ? [['Počet', `+ i − pól, ${s.np * 2} ks`]] : [])] });
  reco += devBlock({ bmk: `-Q${num}.1`, fn: 'DC odpojovač', rows: [['Napětí / proud', `≥ ${ul} V DC · ≥ ${Math.ceil(r.iArr)} A`], ['Kategorie', 'DC-PV2 (ČSN EN 60947-3)']] });
  reco += devBlock({ bmk: `-F${num}.2`, fn: 'Přepěťová ochrana DC', rows: [['Typ', `SPD T2, Ucpv ≥ ${Math.ceil(r.vocMax / 50) * 50} V`], ['Norma', '<small>ČSN EN 61643-31; T1+T2 při hromosvodu bez dostatečné vzdálenosti (ČSN EN 62305-3)</small>']] });
  if (ar) {
    reco += devBlock({ bmk: `-F${num}`, fn: `Jistič AC · ${ar.br.m} ${ar.br.s}`, pr: ar.br.pr, its: [ar.br], rows: [['Typové číslo', esc(ar.br.code)], ['Parametry', `${ar.br.p}P · ${ar.br.ch}${ar.br.In} · Ib ${fmt(ac.ib, 1)} A`]] });
    if (ar.hasR) reco += devBlock({ bmk: `-Q${num}`, fn: `RCD · ${ar.rc.m}`, pr: ar.rc.pr, its: [ar.rc], rows: [['Typové číslo', esc(ar.rc.code)], ['Parametry', `${ar.rc.In} A · 30 mA · typ ${ar.rc.t}`], ...(ar.rc.note ? [['Poznámka', `<small>${esc(ar.rc.note)}</small>`]] : [])] });
    else if (ar.rc.kind === 'missing') reco += devBlock({ bmk: `-Q${num}`, fn: 'RCD', rows: [['Stav', `<span class="tag bad">typ ${esc(ac.req.t)} není v databázi</span>`]] });
    reco += devBlock({ bmk: `-W${num}`, fn: 'AC kabel', pr: mulPr(ar.cab.pr, s.acLen), its: [ar.cab], rows: [['Typ', esc(ar.cab.name)], ['Iz,kor / ΔU', `${fmt(ar.cab.izk, 1)} A · ${fmt(ar.cab.du)} %`], ['Délka', `${s.acLen} m`]] });
  }
  const bom = [bl(`-G${num}`, `FV panel ${s.pmax} Wp (dle zvoleného typu)`, '—', `FV panel ${s.pmax} Wp`, '', s.ns * s.np, 'ks', NOPR, 'obecné'),
    bl(`-W${num}.1`, `Solární kabel H1Z2Z2-K 1×${sz(cab.S)}`, '—', `H1Z2Z2-K 1x${sz(cab.S)}`, '', 2 * s.L * s.np, 'm', strPr)];
  if (mm) bom.push(bl(`-W${num}.2`, `Solární kabel H1Z2Z2-K 1×${sz(mm.S)}`, '—', `H1Z2Z2-K 1x${sz(mm.S)}`, '', 2 * s.Lmain, 'm', pvRow(mm.S) ? cablePrice(pvRow(mm.S)) : NOPR));
  if (r.fuseNeeded && r.fuse) bom.push(bl(`-F${num}.1`, `Pojistková vložka gPV ${r.fuse} A 10×38, ≥ ${ul} V DC (+ odpínač)`, '—', `gPV ${r.fuse} A 10x38`, '', 2 * s.np, 'ks', NOPR, 'obecné'));
  bom.push(bl(`-F${num}.2`, `Přepěťová ochrana DC T2, Ucpv ≥ ${Math.ceil(r.vocMax / 50) * 50} V`, '—', `SPD T2 DC ${Math.ceil(r.vocMax / 50) * 50} V`, '', 1, 'ks', NOPR, 'obecné'));
  bom.push(bl(`-Q${num}.1`, `DC odpojovač DC-PV2 ≥ ${ul} V, ≥ ${Math.ceil(r.iArr)} A`, '—', `DC odpojovač ${ul} V ${Math.ceil(r.iArr)} A`, '', 1, 'ks', NOPR, 'obecné'));
  bom.push(bl(`-U${num}`, `Střídač ${fmt(s.pac, 1)} kW AC (dle zvoleného typu)`, '—', `Střídač ${fmt(s.pac, 1)} kW`, '', 1, 'ks', NOPR, 'obecné'));
  if (ar) bom.push(...acBomLines(ar, acSide, num));
  return { kind: 'pv', it, s, acSide, ac, ar, r, cab, ci, mm, ib: ac.ib, P: s.pac, ph: NET[s.acNet].ph, pass: dcOk && !!ar && ar.pass, msgs: C, ...cnt(C), kpis, meters, reco, mfr: '', norm: '', dcHtml: '', cmp: ar ? '' : '', bom, short: { prot: ar ? acShort(ar).prot : '—', rcd: ar ? acShort(ar).rcd : '—', cab: `H1Z2Z2-K 1×${sz(cab.S)} / ${ar ? ar.cab.name : '—'}`, du: cab.du } };
}
const evalItem = it => it.kind === 'ac' ? evalAc(it) : it.kind === 'dc' ? evalDc(it) : evalPv(it);

/* ================= souhrn projektu ================= */
const MAIN_IN = [16, 20, 25, 32, 40, 50, 63, 80, 100, 125, 160, 200, 250, 315, 400];
let EV = {}, SUM = null, SELID = null;
function dcGroups() {
  const m = new Map(); PRJ.items.filter(x => x.kind === 'dc').forEach(x => { if (!m.has(x.U)) m.set(x.U, []); m.get(x.U).push(x); });
  if (!m.size) m.set(24, []);
  return [...m.entries()].sort((a, b) => a[0] - b[0]).map(([U, items]) => ({ U, items }));
}
function recalc() { recalcCore(); syncWs(); }
function recalcCore() {
  PRJ.items.forEach(normItem);
  EV = {};
  PRJ.items.forEach(it => { try { EV[it.id] = evalItem(it); } catch (e) { console.error(e); EV[it.id] = { kind: it.kind, it, pass: false, msgs: [msg('bad', 'Chyba výpočtu', e.message)], err: 1, warn: 0, kpis: '', meters: '', reco: '', bom: [], short: {}, ib: 0, P: 0 }; } });
  // přiřazení fází – jednofázové spotřebiče na nejméně zatíženou fázi (orientační vyvážení)
  const sup = supNet(), Lph = { L1: 0, L2: 0, L3: 0 }, pv = { L1: 0, L2: 0, L3: 0 };
  const order = [...PRJ.items].sort((a, b) => (a.phase === 'auto') - (b.phase === 'auto'));
  order.forEach(it => {
    const ev = EV[it.id]; if (it.kind === 'dc' || !ev) return;
    const tgt = it.kind === 'pv' ? pv : Lph, I = ev.ib || 0;
    if (ev.ph === 3) { ['L1', 'L2', 'L3'].forEach(p => tgt[p] += I); ev.phase = 'L1L2L3'; return; }
    let p = 'L1';
    if (sup.ph === 3) p = it.phase && it.phase !== 'auto' ? it.phase : ['L1', 'L2', 'L3'].sort((a, b) => (Lph[a] - Lph[b]) || a.localeCompare(b))[0];
    ev.phase = p; tgt[p] += I;
  });
  const beta = Math.min(Math.max(+PRJ.beta || 1, .1), 1);
  const Imax = Math.max(...(sup.ph === 3 ? ['L1', 'L2', 'L3'] : ['L1']).map(p => Lph[p])) * beta;
  const mainIn = MAIN_IN.find(x => x >= Imax) || null;
  const ac = PRJ.items.filter(x => x.kind === 'ac'), dc = PRJ.items.filter(x => x.kind === 'dc'), pvs = PRJ.items.filter(x => x.kind === 'pv');
  const groups = dcGroups().map(g => { const I = g.items.reduce((a, x) => a + (EV[x.id] ? EV[x.id].ib : 0), 0); return { ...g, I, P: I * g.U, src: I ? 1.25 * I : 0 }; });
  const allLines = PRJ.items.flatMap(x => (EV[x.id] || {}).bom || []);
  const tot = allLines.length ? sumPr(...allLines.map(l => mulPr(l.pr, l.q))) : { vat: 0, st: 'ověřeno' };
  const bad = PRJ.items.filter(x => EV[x.id] && !EV[x.id].pass);
  SUM = { Lph, pv, beta, Imax, mainIn, ac, dc, pvs, groups, Pac: ac.reduce((a, x) => a + (EV[x.id] ? EV[x.id].P : 0), 0), Ppv: pvs.reduce((a, x) => a + x.pac, 0), tot, bad, err: PRJ.items.reduce((a, x) => a + ((EV[x.id] || {}).err || 0), 0), warn: PRJ.items.reduce((a, x) => a + ((EV[x.id] || {}).warn || 0), 0) };
}
/* ================= schéma (vícepólové, značky ČSN podle výkresů DWG uživatele) ================= */
// Jistící, spínací a ochranné přístroje, svorky a motory se kreslí celými bloky výkresů DWG
// uživatele (csn.js, rastr 5 mm) – vícepólové přístroje jedním blokem (JS3P, PRCH4P …), beze změny
// kresby. Vodiče se k přípojům bloku připojují; liší-li se rozteč pólů bloku od rozteče vodičů,
// vede se vodič k přípoji vodorovnou odbočkou. 1 mm = K jednotek výkresu (A3 = 1680 j.).
const K = 4;
const COLOR = { L1: 'var(--L1)', L2: 'var(--L2)', L3: 'var(--L3)', N: 'var(--N)', 'L+': 'var(--LP)', 'L−': 'var(--LM)' };
const CODE = { L1: 'BN', L2: 'BK', L3: 'GY', N: 'BU', PE: 'GNYE', PEN: 'GNYE',  'L+': 'RD', 'L−': 'BK' };
const T = (x, y, t, o = {}) => `<text x="${x}" y="${y}" class="${o.c || 's-txt'}" font-size="${o.s || 11}" text-anchor="${o.a || 'start'}"${o.w ? ` font-weight="${o.w}"` : ''}${o.r ? ` transform="rotate(${o.r} ${x} ${y})"` : ''}>${esc(t)}</text>`;
const r2 = v => Math.round(v * 100) / 100;
/** Kresba bloku ČSN: `src` = kód z CSN nebo {g:[…]}; (x0, y0) = základní bod bloku ve výkresu.
 *  o.k = měřítko (j./mm), o.only(g, i) = výběr prvků, o.c = třída čar. */
function csnSvg(src, x0, y0, o = {}) {
  const d = typeof src === 'string' ? CSN[src] : src; if (!d) return '';
  const k = o.k || K, X = v => r2(x0 + v * k), Y = v => r2(y0 - v * k), cls = o.c || 's-sym';
  return d.g.map((g, i) => {
    if (o.only && !o.only(g, i)) return '';
    const p = g.p;
    switch (g.k) {
      case 'l': return `<line x1="${X(p[0])}" y1="${Y(p[1])}" x2="${X(p[2])}" y2="${Y(p[3])}" class="${cls}"/>`;
      case 'c': return `<circle cx="${X(p[0])}" cy="${Y(p[1])}" r="${r2(p[2] * k)}" class="${g.f ? 's-solid' : cls}"/>`;
      case 'p': return `<${g.c ? 'polygon' : 'polyline'} points="${p.map(q => X(q[0]) + ',' + Y(q[1])).join(' ')}" class="${g.f ? 's-solid' : cls}"/>`;
      case 'a': {
        const [cx, cy, r, a, b] = p, R = v => v * Math.PI / 180, sw = (((b - a) % 360) + 360) % 360;
        return `<path d="M${X(cx + r * Math.cos(R(a)))} ${Y(cy + r * Math.sin(R(a)))}A${r2(r * k)} ${r2(r * k)} 0 ${sw > 180 ? 1 : 0} 0 ${X(cx + r * Math.cos(R(b)))} ${Y(cy + r * Math.sin(R(b)))}" class="${cls}"/>`;
      }
      case 't': return `<text x="${X(p[0])}" y="${Y(p[1] - p[2] / 2)}" class="s-txt" font-size="${r2(p[2] * k * 1.4)}"${g.a === 'm' ? ' text-anchor="middle"' : ''}>${esc(g.t)}</text>`;
    }
    return '';
  }).join('');
}
/** Obalový obdélník bloku v mm (osa Y nahoru). */
function csnBox(src, only) {
  const d = typeof src === 'string' ? CSN[src] : src, b = [1e9, 1e9, -1e9, -1e9];
  const add = (x, y) => { b[0] = Math.min(b[0], x); b[1] = Math.min(b[1], y); b[2] = Math.max(b[2], x); b[3] = Math.max(b[3], y); };
  d.g.forEach((g, i) => {
    if (only && !only(g, i)) return; const p = g.p;
    if (g.k === 'l') { add(p[0], p[1]); add(p[2], p[3]); }
    else if (g.k === 'p') p.forEach(q => add(q[0], q[1]));
    else if (g.k === 'c' || g.k === 'a') { add(p[0] - p[2], p[1] - p[2]); add(p[0] + p[2], p[1] + p[2]); }
    else if (g.k === 't') { const w = p[2] * .8 * g.t.length, x = g.a === 'm' ? p[0] - w / 2 : p[0]; add(x, p[1] - p[2]); add(x + w, p[1]); }
  });
  return b;
}
/** Piktogram ČSN vepsaný do obdélníku se středem (cx, cy) a rozměry w × h (jednotky výkresu). */
function csnFit(src, cx, cy, w, h, only, cls, kmax = K) {
  const b = csnBox(src, only), bw = Math.max(b[2] - b[0], .1), bh = Math.max(b[3] - b[1], .1);
  const k = Math.min(kmax, w / bw, h / bh), mx = (b[0] + b[2]) / 2, my = (b[1] + b[3]) / 2;
  return csnSvg(src, cx - mx * k, cy + my * k, { k, only, c: cls });
}
/** Výběr prvků bloku bez svislých přívodů k přípojům (piktogram uvnitř rámečku přístroje). */
function noLeads(code) {
  const d = CSN[code], on = (x, y) => (Math.abs(y) < 1e-6 && d.t.includes(x)) || (Math.abs(y - d.yb) < 1e-6 && d.b.includes(x));
  return e => !(e.k === 'l' && e.p[0] === e.p[2] && (on(e.p[0], e.p[1]) || on(e.p[2], e.p[3])));
}
function wire(x, y1, y2, n) {
  if (y2 <= y1) return '';
  if (!UI.color) return `<line x1="${x}" y1="${y1}" x2="${x}" y2="${y2}" class="s-w"/>`;
  if (n === 'PE' || n === 'PEN') return `<line x1="${x}" y1="${y1}" x2="${x}" y2="${y2}" stroke="var(--PE1)" stroke-width="1.8"/><line x1="${x}" y1="${y1}" x2="${x}" y2="${y2}" stroke="var(--PE2)" stroke-width="1.8" stroke-dasharray="5 5"/>${n === 'PEN' ? `<line x1="${x}" y1="${y1}" x2="${x}" y2="${y2}" stroke="var(--N)" stroke-width=".7"/>` : ''}`;
  return `<line x1="${x}" y1="${y1}" x2="${x}" y2="${y2}" stroke="${COLOR[n] || 'var(--pen)'}" stroke-width="1.5"/>`;
}
function hwire(x1, x2, y, n) {
  if (x1 > x2) [x1, x2] = [x2, x1];
  if (x2 - x1 < .01) return '';
  if (!UI.color) return `<line x1="${x1}" y1="${y}" x2="${x2}" y2="${y}" class="s-w"/>`;
  if (n === 'PE' || n === 'PEN') return `<line x1="${x1}" y1="${y}" x2="${x2}" y2="${y}" stroke="var(--PE1)" stroke-width="1.8"/><line x1="${x1}" y1="${y}" x2="${x2}" y2="${y}" stroke="var(--PE2)" stroke-width="1.8" stroke-dasharray="5 5"/>${n === 'PEN' ? `<line x1="${x1}" y1="${y}" x2="${x2}" y2="${y}" stroke="var(--N)" stroke-width=".7"/>` : ''}`;
  return `<line x1="${x1}" y1="${y}" x2="${x2}" y2="${y}" stroke="${COLOR[n] || 'var(--pen)'}" stroke-width="1.5"/>`;
}
const dot = (x, y) => `<circle cx="${x}" cy="${y}" r="2.6" class="s-dot"/>`;
/** Blok ČSN přístroje podle druhu stupně a počtu pólů (vše z výkresu „Značky komplet“). */
function stageCode(st, n) {
  switch (st.t) {
    case 'mcb': return `JS${Math.min(Math.max(n, 1), 4)}P`;
    case 'rcd': return n <= 2 ? 'PRCH2P' : 'PRCH4P';
    case 'rcbo': return n <= 2 ? 'PRCH2PTO' : 'PRCH4PTO';
    case 'fuse': return `PO${Math.min(Math.max(n, 1), 3)}P`;
    case 'fsd': return `OD${Math.min(Math.max(n, 1), 3)}P`;
    case 'sw': return `SIVP${Math.min(Math.max(n, 1), 4)}P`;
    case 'spd': return `BJ${Math.min(Math.max(n, 1), 3)}P`;
  }
  return null;
}
/** Umístění bloku: přípoj top[0] bloku leží na prvním pólu; vrací x základního bodu a cílová x přípojů. */
function blockAt(code, px) {
  const d = CSN[code], bx = px[0][0] - d.t[0] * K;
  return { d, bx, top: d.t.map(x => r2(bx + x * K)), bot: d.b.map(x => r2(bx + x * K)) };
}
const JOG = 8;   // výška vodorovné odbočky k přípoji jiné rozteče
const needJog = (px, pos) => px.some(([x], i) => pos[i] != null && Math.abs(pos[i] - x) > .01);
function stageH(st, px) {
  const code = stageCode(st, px.length); if (!code || st.t === 'spd') return st.t === 'term' ? 44 : st.t === 'cable' ? 74 : st.t === 'spd' ? 100 : 72;
  const b = blockAt(code, px);
  return 12 + (-b.d.yb) * K + (needJog(px, b.top) ? JOG : 0) + (needJog(px, b.bot) ? JOG : 0);
}
/** Blok přístroje přes póly `px` ([x, vodič]) ve stupni y … y+h, přívody nad a pod blokem. */
function blockStage(code, px, y, h) {
  const b = blockAt(code, px), jt = needJog(px, b.top), jb = needJog(px, b.bot);
  const y0 = y + 6 + (jt ? JOG : 0), y1 = y0 + (-b.d.yb) * K;
  let g = csnSvg(code, b.bx, y0);
  px.forEach(([x, n], i) => {
    const t = b.top[i] ?? x, u = b.bot[i] ?? t;
    if (jt) g += wire(x, y, y + 4, n) + hwire(x, t, y + 4, n) + wire(t, y + 4, y0, n); else g += wire(x, y, y0, n);
    if (jb) g += wire(u, y1, y + h - 4, n) + hwire(u, x, y + h - 4, n) + wire(x, y + h - 4, y + h, n); else g += wire(x, y1, y + h, n);
  });
  const bb = csnBox(code);
  return { g, l: b.bx + bb[0] * K, r: b.bx + bb[2] * K };
}
function drawCol(col) {
  const d = col.d || 20, n = col.conds.length, xs = col.conds.map((c, i) => col.cx - (n - 1) * d / 2 + i * d);
  const X = nm => xs[col.conds.findIndex(c => c.n === nm)];
  const xL = xs[0], xR = xs[n - 1];
  let g = '', y = col.y0;
  const alive = new Set(col.conds.map(c => c.n));
  if (col.pots) {
    col.conds.forEach((c, i) => { const yy = y + i * 13; g += hwire(col.potX[0], col.potX[1], yy, c.n) + T(col.potX[0] + 2, yy - 3, c.n, { s: 10, c: 's-mono', w: 700 }) + T(col.potX[1] - 2, yy - 3, c.n, { s: 10, c: 's-mono', w: 700, a: 'end' }) + dot(xs[i], yy) + wire(xs[i], yy, y + n * 13 + 16, c.n); });
    if (col.potNote) g += T(col.potX[1] - 30, y - 10, col.potNote, { a: 'end', s: 10.5, c: 's-txt s-dim' });
    y += n * 13 + 16;
  }
  for (const st of col.stages) {
    if (st.t === 'load' || st.t === 'src' || st.t === 'gen') { const bk = st.t === 'load' && blkOf(st), h = (bk ? Math.max(92, 26 + Math.round(-CSN[bk[0]].yb * K) + (bk[2] ? 40 : 18)) : ({ load: 92, src: 58, gen: 74 })[st.t]) + (st.extraH || 0); g += symLoad(st, y, h, xs, col, alive); y += h; continue; }
    const P = new Set(st.t === 'term' || st.t === 'cable' ? [...alive] : (st.poles || []));
    const px = col.conds.map((c, i) => P.has(c.n) ? [xs[i], c.n] : null).filter(Boolean);
    const h = stageH(st, px) + (st.extraH || 0);
    const s = SYM[st.t](st, y, h, px, xL, xR, X, col);
    // procházející vodiče, které by protínaly kresbu bloku, se vedou vpravo kolem něj
    let k = 0, far = s.r ?? xR;
    col.conds.forEach((c, i) => {
      if (!alive.has(c.n) || P.has(c.n)) return;
      const x = xs[i];
      if (s.l != null && x > s.l - 4 && x < s.r + 4) {
        const xd = s.r + 12 + k * 10, ya = y + 2 + k * 3, yb = y + h - 2 - k * 3; k++; far = Math.max(far, xd);
        g += wire(x, y, ya, c.n) + hwire(x, xd, ya, c.n) + wire(xd, ya, yb, c.n) + hwire(xd, x, yb, c.n) + wire(x, yb, y + h, c.n);
      } else g += wire(x, y, y + h, c.n);
    });
    g += s.g;
    const left = Math.min(xL - 52, (s.l ?? xL) - 10), right = Math.max(xR + 30, far + 14);
    g += T(left, y + h / 2 + 4, st.bmk, { a: 'end', c: 's-bmk', s: 12 });
    (st.lines || []).forEach((l, i) => { g += T(right, y + h / 2 - ((st.lines.length - 1) * 13) / 2 + 4 + i * 13, l, { s: 11, c: i === 0 ? 's-mono' : 's-txt', w: i === 0 ? 700 : 0 }); });
    if (st.hl) g += `<rect x="${left - 30}" y="${y + 3}" width="${right - left + 60}" height="${h - 6}" class="s-hl"/>`;
    y += h;
  }
  return { g, y };
}
const SYM = {
  mcb(st, y, h, px) { return blockStage(stageCode(st, px.length), px, y, h); },
  rcd(st, y, h, px) { return blockStage(stageCode(st, px.length), px, y, h); },
  rcbo(st, y, h, px) { return blockStage(stageCode(st, px.length), px, y, h); },
  fuse(st, y, h, px) { return blockStage(stageCode(st, px.length), px, y, h); },
  fsd(st, y, h, px) { return blockStage(stageCode(st, px.length), px, y, h); },
  sw(st, y, h, px) { return blockStage(stageCode(st, px.length), px, y, h); },
  // svorky: blok „Svorka vertik. popis“ (SVVR30) na každém vodiči
  term(st, y, h, px) {
    let g = ''; const y0 = y + 14, y1 = y0 - CSN.SVVR30.yb * K;
    px.forEach(([x, n], i) => { g += wire(x, y, y0, n) + csnSvg('SVVR30', x, y0) + wire(x, y1, y + h, n) + T(x + 8, y0 + 12, n === 'PE' ? 'PE' : String(i + 1), { s: 9, c: 's-mono' }); });
    return { g };
  },
  cable(st, y, h, px, xL, xR) {
    let g = ''; px.forEach(([x, n]) => { g += wire(x, y, y + h, n) + T(x + 4, y + h - 6, (st.codes || CODE)[n] || '', { s: 8.5, c: 's-mono', r: -90 }); });
    g += `<path d="M${xL - 14} ${y + h / 2 - 2}C${xL - 5} ${y + h / 2 - 14} ${xR + 5} ${y + h / 2 - 14} ${xR + 14} ${y + h / 2 - 2}" class="s-sym"/>`;
    return { g };
  },
  // přepěťová ochrana: blok „Bleskojistka“ BJnP vpravo od vodičů, dolní přípoje spojené na PE (nebo na uzemnění)
  spd(st, y, h, px, xL, xR, X) {
    const code = stageCode(st, px.length), bx0 = xR + 30, d = CSN[code], bx = bx0 - d.t[0] * K, yT = y + 30, yB = yT - d.yb * K + 8;
    let g = csnSvg(code, bx, yT);
    const tops = d.t.map(x => bx + x * K), bots = d.b.map(x => bx + x * K);
    px.forEach(([x, n], i) => { const yy = y + 8 + i * 6, tx = tops[i]; g += wire(x, y, y + h, n) + dot(x, yy) + hwire(x, tx, yy, n) + wire(tx, yy, yT, n) + wire(bots[i], yT - d.yb * K, yB, 'PE'); });
    const pe = X('PE'), bl = bots[0], br = bots[px.length - 1];
    if (pe != null) g += hwire(pe, br, yB, 'PE') + dot(pe, yB);
    else g += hwire(bl, br, yB, 'PE') + csnSvg('PROFEL00C44W7A', br, yB, { k: 2.4 });
    const bb = csnBox(code);
    return { g, r: bx + bb[2] * K + 8 };
  }
};
// piktogramy spotřebičů v rámečku přístroje (instalační značky ČSN)
const LOAD_PICT = {
  lamp: ['KTOBZNVR', g => noLeads('KTOBZNVR')(g)],     // světlo / kontrolka: kružnice s křížem (bez přívodů)
  socket: ['PROFEL0046UDHA'],                          // zásuvka s ochranným kontaktem
  heat: ['PROFEL00C8FB8A'],                            // tepelný spotřebič
  hp: ['PROFEL00CESUOA'],                              // el. zařízení s el. motorem a el. topením
  vfd: ['PROFEL00D23H8A'],                             // měnič
  inv: ['PROFEL00D539VA'],                             // měnič DC/AC: značka „Usměrňovač“ z výkresu beze změny
  boiler: ['PROFEL00CTR61A'],                          // boiler (ohřívač vody)
  kotel: ['PROFEL00C8FB8A'],                           // 1f kotel: tepelný spotřebič
  fan: ['PROFEL00CU7UAA'],                             // ventilátor (DC, instalační značka)
  trafo: ['TR1FSI'], psu: ['US1FOZ'], coil: ['CVOBZN']
};
// motory: bloky výkresu „Značky komplet“ a přiřazení vodičů k jejich horním přípojům (indexy do CSN[…].t)
const MOTOR_BLK = { ac3: ['MOST3F', { L1: 0, L2: 1, L3: 2, PE: 3 }], ac1: ['MOST1F', { L: 0, N: 1, PE: 4 }], dc: ['MOSS', { 'L+': 0, 'L−': 1 }] };
// spotřebiče kreslené celým blokem výkresu: [blok, horní přípoje, dolní přípoje]
function blkOf(st) {
  if (st.sym === 'motor') return st.dc ? MOTOR_BLK.dc : st.one ? MOTOR_BLK.ac1 : MOTOR_BLK.ac3;
  if (st.sym === 'fan' && !st.dc) return st.one ? ['VEST1F', { L: 0, N: 1, PE: 2 }] : ['VEST3F', { L1: 0, L2: 1, L3: 2, PE: 3 }];
  if (st.sym === 'kotel' && !st.one) return ['KOTL3F', { L1: 0, L2: 1, L3: 2 }];
  if (st.sym === 'trafo' || st.sym === 'psu') return [st.sym === 'trafo' ? 'TR1FSI' : 'US1FOZ', st.one ? { L: 0, N: 1 } : { L1: 0, L2: 1 }];
  if (st.sym === 'coil' && st.dc) return ['CVOBZN', { 'L+': 0 }, { 'L−': 0 }];
  return null;
}
function symLoad(st, y, h, xs, col, alive) {
  const used = col.conds.map((c, i) => alive.has(c.n) && (st.uses || col.conds.map(k => k.n)).includes(c.n) ? [xs[i], c.n] : null).filter(Boolean);
  let g = '';
  if (st.t === 'gen') {
    const a = Math.min(...xs) - 22, b = Math.max(...xs) + 22, top = y + 18;
    col.conds.forEach((c, i) => { if (alive.has(c.n)) g += wire(xs[i], y, top, c.n) + `<circle cx="${xs[i]}" cy="${top}" r="2.6" class="s-symf"/>`; });
    g += `<rect x="${a}" y="${top}" width="${b - a}" height="46" class="s-symf"/><line x1="${a}" y1="${top + 46}" x2="${b}" y2="${top}" class="s-sym"/>` + T(a + 6, top + 16, 'PV', { s: 11, w: 700 }) + `<path d="M${b - 18} ${top + 34}h12M${b - 18} ${top + 38}h12" class="s-sym"/>`;
    g += `<path d="M${b + 8} ${top - 14}l14 12m-6 0h6v-6M${b + 20} ${top - 20}l14 12m-6 0h6v-6" class="s-sym"/>`;
    g += T(a - 10, top + 28, st.bmk, { a: 'end', c: 's-bmk', s: 12 });
    (st.lines || []).forEach((l, i) => { g += T(b + 16, top + 22 + i * 13, l, { s: 11, c: i === 0 ? 's-mono' : 's-txt', w: i === 0 ? 700 : 0 }); });
    return g;
  }
  if (st.t === 'src') {
    const a = Math.min(...xs) - 22, b = Math.max(...xs) + 22;
    g += `<rect x="${a}" y="${y + 4}" width="${b - a}" height="40" class="s-symf"/><line x1="${a}" y1="${y + 44}" x2="${b}" y2="${y + 4}" class="s-sym"/>` + T(a + 8, y + 20, st.sym1 || '', { s: 11, w: 700 }) + T(b - 8, y + 38, st.sym2 || '', { s: 11, w: 700, a: 'end' });
    xs.forEach((x, i) => { g += wire(x, y + 44, y + h, col.conds[i].n); });
    g += T(a - 10, y + 28, st.bmk, { a: 'end', c: 's-bmk', s: 12 });
    (st.lines || []).forEach((l, i) => { g += T(b + 14, y + 16 + i * 13, l, { s: 11, c: i === 0 ? 's-mono' : 's-txt', w: i === 0 ? 700 : 0 }); });
    return g;
  }
  // konce nepoužitých vodičů
  col.conds.forEach((c, i) => { if (alive.has(c.n) && !used.some(u => u[1] === c.n)) { g += `<path d="M${xs[i] - 5} ${y}h10" class="s-sym"/>`; alive.delete(c.n); } });
  let a = Math.min(...used.map(u => u[0])) - 18, b = Math.max(...used.map(u => u[0])) + 18; if (st.minW) { a = Math.min(a, col.cx - st.minW / 2); b = Math.max(b, col.cx + st.minW / 2); } const top = y + 18, cx = (a + b) / 2;
  const lbl = n => /^L\d$/.test(n) && st.one ? 'L' : n.replace('L1', st.motor ? 'U1' : 'L1').replace('L2', st.motor ? 'V1' : 'L2').replace('L3', st.motor ? 'W1' : 'L3');
  const bk = blkOf(st);
  if (bk) {
    // celý blok ČSN z výkresu (motor, ventilátor, kotel, transformátor, zdroj, cívka), vodiče vedené k jeho přípojům
    const [code, map, bmap = {}] = bk, d = CSN[code];
    const key = n => { if (st.one && /^L\d$/.test(n)) return 'L'; if (n === 'PEN') return map.N != null || bmap.N != null ? 'N' : 'PE'; return n; };
    const conn = used.filter(u => map[key(u[1])] != null), bot = used.filter(u => bmap[key(u[1])] != null);
    const first = conn.find(u => map[key(u[1])] === 0) || conn[0] || used[0], bx = first[0] - d.t[0] * K, y0 = top + 8;
    used.filter(u => map[key(u[1])] == null && bmap[key(u[1])] == null).forEach(([x]) => { g += `<path d="M${x - 5} ${y}h10" class="s-sym"/>`; });
    conn.forEach(([x, n]) => { const tx = r2(bx + d.t[map[key(n)]] * K); g += wire(x, y, top, n) + `<circle cx="${x}" cy="${top}" r="2.6" class="s-symf"/>` + T(x + 4, top - 4, lbl(n), { s: 8.5, c: 's-mono' }) + hwire(x, tx, top, n) + wire(tx, top, y0, n); });
    g += csnSvg(code, bx, y0);
    const bb = csnBox(code), yb = r2(y0 - d.yb * K), xo = r2(bx + bb[2] * K + 14);
    // vodiče k dolním přípojům bloku (např. cívka A2) vedené vně značky
    bot.forEach(([x, n]) => { const bxb = r2(bx + d.b[bmap[key(n)]] * K); g += wire(x, y, top, n) + `<circle cx="${x}" cy="${top}" r="2.6" class="s-symf"/>` + T(x + 4, top - 4, lbl(n), { s: 8.5, c: 's-mono' }) + hwire(x, xo, top, n) + wire(xo, top, yb + 14, n) + hwire(xo, bxb, yb + 14, n) + wire(bxb, yb, yb + 14, n); });
    g += T(bx + bb[0] * K - 10, y0 + 30, st.bmk, { a: 'end', c: 's-bmk', s: 12 });
    (st.lines || []).forEach((l, i) => { g += T(Math.max(b, bx + bb[2] * K) + 16, top + 14 + i * 13, l, { s: 11, c: i === 0 ? 's-mono' : 's-txt', w: i === 0 ? 700 : 0 }); });
    return g;
  }
  used.forEach(([x, n]) => { g += wire(x, y, top, n) + `<circle cx="${x}" cy="${top}" r="2.6" class="s-symf"/>` + T(x + 4, top - 4, lbl(n), { s: 8.5, c: 's-mono' }); });
  g += `<rect x="${a}" y="${top}" width="${b - a}" height="56" class="s-symf"/>`;
  const sx = cx, sy = top + 28, pic = LOAD_PICT[st.sym];
  if (pic) g += csnFit(pic[0], sx, sy, Math.min(b - a - 12, 22 * K), 44, pic[1]);
  else g += ({
    box: T(sx, sy + 4, 'spotřebič', { a: 'middle', s: 10.5 }),
    ev: T(sx, sy - 2, 'EV', { a: 'middle', s: 13, w: 700 }) + T(sx, sy + 13, 'wallbox', { a: 'middle', s: 9.5 }),
    dc: T(sx, sy + 4, 'DC zátěž', { a: 'middle', s: 10.5 }),
    plc: T(sx, sy - 1, 'PLC', { a: 'middle', s: 13, w: 700 }) + T(sx, sy + 13, '24 V DC', { a: 'middle', s: 9 }),
    grid: T(sx, sy - 2, 'rozvaděč', { a: 'middle', s: 10.5 }) + T(sx, sy + 12, 'přípojnice', { a: 'middle', s: 9.5 })
  })[st.sym] || '';
  g += T(a - 10, top + 30, st.bmk, { a: 'end', c: 's-bmk', s: 12 });
  (st.lines || []).forEach((l, i) => { g += T(b + 16, top + 14 + i * 13, l, { s: 11, c: i === 0 ? 's-mono' : 's-txt', w: i === 0 ? 700 : 0 }); });
  return g;
}
function condsAc(net, earth) {
  const n = netFor(net, earth), c = [{ n: 'L1' }];
  if (n.ph === 3) c.push({ n: 'L2' }, { n: 'L3' });
  if (n.earth === 'TN-C') { c.push({ n: 'PEN' }); return c; }
  if (n.n) c.push({ n: 'N' });
  if (n.pe) c.push({ n: 'PE' });
  return c;
}

/* ================= výkres: přípojnice a větve spotřebičů ================= */
// 1 jednotka = 0,25 mm; rastr 20 jednotek = 5 mm (rastr značek ČSN), rozteč vodičů 5 mm; list A3 na šířku (420 × 297 mm)
const GRIDU = 20, PAGE_W = 1680, PAGE_H = 1188, D = 20, BUS_Y0 = 80, BUS_DY = 20, DC_DY = 60, DC_PAIR = 20, LEFTW = 118, LBLW = 300;
const snap = v => Math.round(v / GRIDU) * GRIDU;
const SUPW = 180; // rezerva vlevo pro přívod (rozdělení PEN, zemnič, hlídač izolace)
function busBottom(page) { return page === 'AC' ? BUS_Y0 + (condsAc(PRJ.supply).length - 1) * BUS_DY : BUS_Y0 + (dcGroups().length - 1) * DC_DY + DC_PAIR; }
function minY(page) { return Math.ceil((busBottom(page) + 40) / GRIDU) * GRIDU; }
function busMap(page) {
  if (page === 'AC') { const m = {}; condsAc(PRJ.supply).forEach((c, i) => { m[c.n] = BUS_Y0 + i * BUS_DY; }); if (m.PEN != null) { m.PE = m.PEN; } return { AC: m }; }
  const m = {}; dcGroups().forEach((g, k) => { m[g.U] = { 'L+': BUS_Y0 + k * DC_DY, 'L−': BUS_Y0 + DC_PAIR + k * DC_DY }; }); return m;
}
function branchConds(it, ev) {
  if (it.kind === 'dc') return ['L+', 'L−'];
  const net = netFor(it.kind === 'pv' ? it.acNet : it.network);
  const p = ev && /^L\d$/.test(ev.phase || '') ? ev.phase : 'L1';
  const c = net.ph === 3 ? ['L1', 'L2', 'L3'] : [p];
  if (net.pen) { c.push('PEN'); return c; }
  if (net.n) c.push('N'); if (net.pe) c.push('PE');
  return c;
}
const nCond = it => { const n = branchConds(it, EV[it.id]).length; return it.kind === 'pv' ? Math.max(n, 3) : n; };
function fp(it) { const half = (nCond(it) - 1) * D / 2; return { x1: it.x - half - LEFTW, x2: it.x + half + LBLW }; }
function autoPlace(it) {
  const pg = pageOf(it), others = PRJ.items.filter(o => o !== it && pageOf(o) === pg);
  const right = others.reduce((m, o) => Math.max(m, fp(o).x2), pg === 'AC' ? SUPW : 24);
  const half = (nCond(it) - 1) * D / 2;
  it.x = Math.ceil((right + 24 + LEFTW + half) / GRIDU) * GRIDU; it.y = minY(pg) + 2 * GRIDU;
}
function acStagesB(s, r, conds, num) {
  const n = NX(s), { br, rc, cab } = r, ph = conds.filter(c => /^L\d$/.test(c)), one = n.ph === 1, st = [];
  if (!rc.replaces) {
    if (br.kind === 'mcb') st.push({ t: 'mcb', bmk: `-F${num}`, poles: ph, lines: [br.code, `${br.m} ${br.s}`, `${br.ch}${br.In} · ${br.p}P · ${br.icn} kA`], hl: br.manual });
    else st.push({ t: br.sys === 'C' ? 'fsd' : 'fuse', bmk: `-F${num}`, poles: ph, lines: [`${br.code}${br.q > 1 ? ' ×' + br.q : ''}`, br.holder ? (br.holder.generic ? `spodek ${br.size}` : br.holder.code) : '', `gG ${br.In} A · ${br.size}`], hl: br.manual });
  }
  if (rc.kind === 'RCBO') st.push({ t: 'rcbo', bmk: `-F${num}`, poles: [ph[0], 'N'], lines: [rc.code, `${rc.m} · ${rc.ch}${rc.In}`, `30 mA · typ ${rc.t}`], hl: rc.manual });
  else if (rc.kind === 'RCCB') st.push({ t: 'rcd', bmk: `-Q${num}`, poles: [...ph, ...(n.n ? ['N'] : [])], lines: [rc.code, `${rc.m} · ${rc.p}P · ${rc.In} A`, `IΔn 30 mA · typ ${rc.t}`], hl: rc.manual });
  st.push({ t: 'term', bmk: '-X1', lines: ['svorky rozvaděče'] });
  st.push({ t: 'cable', bmk: `-W${num}`, codes: one ? { [ph[0]]: 'BN', N: 'BU', PE: 'GNYE', PEN: 'GNYE' } : CODE, lines: [cab.name, `${fmt(s.length, 0)} m · ΔU ${fmt(cab.du)} %`, `Iz,kor ${fmt(cab.izk, 1)} A${cab.up ? ' · +1' : ''}`], hl: cab.manual });
  return st;
}
function drawBranch(it, bus) {
  const ev = EV[it.id] || {}, conds = branchConds(it, ev), n = conds.length, xs = conds.map((c, i) => it.x - (n - 1) * D / 2 + i * D);
  let g = '', body = '', yEnd = it.y + 70;
  conds.forEach((c, i) => { const by = it.kind === 'dc' ? (bus[it.U] || {})[c] : bus.AC[c]; if (by != null) g += wire(xs[i], by, it.y, c) + dot(xs[i], by); });
  if (it.kind === 'ac' && ev.r) {
    const L = ev.L, motor = L.sym === 'motor', np = ev.n;
    const uses = motor && np.ph === 3 ? [...conds.filter(c => /^L/.test(c)), ...(conds.includes('PEN') ? ['PEN'] : np.pe ? ['PE'] : [])] : conds;
    const stages = [...acStagesB(ev.s, ev.r, conds, it.num), { t: 'load', sym: L.sym, motor, one: np.ph === 1, bmk: bmkOf(it), uses, lines: [it.name, `Ib ${fmt(ev.ib, 1)} A · ${fmt(ev.P, 2)} kW`, `cos φ ${fmt(ev.s.cosphi)}${np.ph === 1 ? ' · fáze ' + (ev.phase || 'L1') : ''}`] }];
    const r = drawCol({ cx: it.x, y0: it.y, d: D, conds: conds.map(c => ({ n: c })), stages }); body = r.g; yEnd = r.y;
  } else if (it.kind === 'dc' && ev.R) {
    const R = ev.R, t = DCT[it.dcType] || DCT.dcGeneric, st = [];
    if (R.br) st.push({ t: 'mcb', bmk: `-F${it.num}`, poles: R.br.p === '2' ? ['L+', 'L−'] : ['L+'], lines: [R.br.code, `${R.br.m} ${R.br.s}`, `${R.br.ch}${R.br.In} · ${R.br.p}P · DC ${R.br.dc} V`], hl: R.manual });
    st.push({ t: 'term', bmk: '-X2', lines: ['svorky DC rozvodu'] });
    if (R.cs) st.push({ t: 'cable', bmk: `-W${it.num}`, codes: { 'L+': 'RD', 'L−': 'BK' }, lines: [R.cabName, `${fmt(it.length, 0)} m · ΔU ${fmt(R.cs.du)} %`, `Iz,kor ${fmt(R.cs.izk, 1)} A`], hl: R.cs.manual });
    st.push({ t: 'load', sym: t.sym === 'dcm' ? 'motor' : t.sym, motor: t.sym === 'dcm', dc: true, minW: 84, bmk: bmkOf(it), lines: [it.name, `I ${fmt(ev.ib, 1)} A · ${it.U} V DC`, `P ${fmt(ev.ib * it.U, 0)} W`] });
    const r = drawCol({ cx: it.x, y0: it.y, d: D, conds: [{ n: 'L+' }, { n: 'L−' }], stages: st }); body = r.g; yEnd = r.y;
  } else if (it.kind === 'pv' && ev.r) {
    const { r: pr, cab, ar, s } = ev, ul = Math.ceil(pr.vocMax / 100) * 100;
    const acSt = ar ? acStagesB(ev.acSide, ar, conds, it.num) : [];
    const c1 = drawCol({ cx: it.x, y0: it.y, d: D, conds: conds.map(c => ({ n: c })), stages: [...acSt, { t: 'load', sym: 'inv', minW: 150, bmk: `-U${it.num}`, uses: conds, lines: [it.name, `střídač ${fmt(s.pac, 1)} kW AC`, `MPPT ${s.mpptMin}–${s.mpptMax} V`] }] });
    const dcSt = [{ t: 'sw', bmk: `-Q${it.num}.1`, poles: ['L+', 'L−'], lines: ['DC odpojovač', `≥ ${ul} V DC · ${Math.ceil(pr.iArr)} A`, 'DC-PV2'] },
      { t: 'spd', bmk: `-F${it.num}.2`, poles: ['L+', 'L−'], lines: ['SPD T2 DC', `Ucpv ≥ ${Math.ceil(pr.vocMax / 50) * 50} V`] }];
    if (pr.fuseNeeded) dcSt.push({ t: 'fuse', bmk: `-F${it.num}.1`, poles: ['L+', 'L−'], lines: [`gPV ${pr.fuse || '?'} A`, '10×38'] });
    dcSt.push({ t: 'cable', bmk: `-W${it.num}.1`, codes: { 'L+': 'RD', 'L−': 'BK', PE: 'GNYE' }, lines: [`H1Z2Z2-K 1×${sz(cab.S)}`, `${s.L} m · ΔU ${fmt(cab.du, 2)} %`, `Iz,kor ${fmt(cab.izk, 1)} A`], hl: !!s.selCab });
    dcSt.push({ t: 'gen', bmk: `-G${it.num}`, lines: [`FV pole ${s.ns} × ${s.np}`, `${fmt(pr.pdc / 1000)} kWp`, `Voc,max ${fmt(pr.vocMax, 0)} V`] });
    const c2 = drawCol({ cx: it.x, y0: c1.y - 18, d: D, conds: [{ n: 'L+' }, { n: 'L−' }, { n: 'PE' }], stages: dcSt });
    body = c1.g + c2.g; yEnd = c2.y;
  } else body = T(it.x, it.y + 30, `${bmkOf(it)} – návrh nelze provést`, { a: 'middle', c: 's-bad', s: 12 });
  const f = fp(it), y1 = it.y - 12, y2 = yEnd + 8;
  const mark = T(f.x1 + 6, y1 + 17, ev.pass ? '✓' : '✕', { c: ev.pass ? 's-ok' : 's-bad', s: 15 });
  return { g: `<g class="br${it.id === SELID ? ' on' : ''}" data-id="${it.id}"><rect class="s-hit" x="${f.x1}" y="${y1}" width="${f.x2 - f.x1}" height="${y2 - y1}"/>${g}${body}${mark}<rect class="s-sel" x="${f.x1}" y="${y1}" width="${f.x2 - f.x1}" height="${y2 - y1}"/></g>`, x2: f.x2, y2 };
}
function pageFrame(W, H, tb) {
  const yT = H - 70, tx = (x, y, t, o = {}) => T(x, y, t, { c: 's-tb', ...o });
  let g = `<defs><pattern id="gp" width="${GRIDU}" height="${GRIDU}" patternUnits="userSpaceOnUse"><circle cx="0" cy="0" r="1" class="s-grid"/><circle cx="${GRIDU}" cy="0" r="1" class="s-grid"/><circle cx="0" cy="${GRIDU}" r="1" class="s-grid"/><circle cx="${GRIDU}" cy="${GRIDU}" r="1" class="s-grid"/></pattern></defs><rect width="${W}" height="${H}" fill="var(--paper)"/>`;
  if (UI.grid) g += `<rect x="12" y="24" width="${W - 24}" height="${yT - 26}" fill="url(#gp)"/>`;
  g += `<rect x="10" y="10" width="${W - 20}" height="${H - 20}" class="s-frame"/><line x1="10" y1="22" x2="${W - 10}" y2="22" class="s-thin"/>`;
  const nc = Math.max(10, Math.round((W - 20) / 168)), cw = (W - 20) / nc;
  for (let i = 0; i < nc; i++) { const x = 10 + i * cw; if (i) g += `<line x1="${x}" y1="10" x2="${x}" y2="22" class="s-thin"/>`; g += tx(x + cw / 2, 20, String(i), { a: 'middle', s: 9 }); }
  const w = W - 20, c = [10, 140, 140 + w * .36, 140 + w * .58, 140 + w * .72, W - 10];
  g += `<rect x="10" y="${yT}" width="${w}" height="60" class="s-frame"/>`;
  c.slice(1, -1).forEach(x => { g += `<line x1="${x}" y1="${yT}" x2="${x}" y2="${H - 10}" class="s-thin"/>`; });
  g += `<line x1="140" y1="${yT + 30}" x2="${W - 10}" y2="${yT + 30}" class="s-thin"/>`;
  g += tx(75, yT + 28, 'KJ', { a: 'middle', s: 22, w: 800 }) + tx(75, yT + 46, 'Konfigurátor', { a: 'middle', s: 9.5 });
  const cell = (i, a, va, b, vb) => tx(c[i] + 6, yT + 11, a, { s: 8 }) + tx(c[i] + 6, yT + 25, va, { s: 12, w: 700 }) + tx(c[i] + 6, yT + 41, b, { s: 8 }) + tx(c[i] + 6, yT + 54, vb, { s: 10.5 });
  g += cell(1, 'Projekt', tb.prj, 'Strana', tb.title) + cell(2, 'Normy', 'ČSN EN 60617 · ČSN EN 61082-1', 'Zpracoval', 'Konfigurátor jištění a kabeláže') + cell(3, 'Datum', new Date().toLocaleDateString('cs-CZ'), 'Stav', tb.state) + cell(4, 'Označení', tb.eq, 'List', tb.page);
  return g;
}
/** Přívodní část podle soustavy uzemnění: rozdělení PEN (TN-C-S), uzemnění HOP / zemnič (TT), hlídač izolace (IT). */
function earthG(sup, m) {
  const yb = Math.max(...Object.values(m)), yE = yb + 46, note = (x, y, t) => T(x, y, t, { s: 9, c: 's-note' });
  const gnd = (x, y0, lab) => wire(x, y0, yE, 'PE') + dot(x, y0) + csnSvg('PROFEL00C44W7A', x, yE, { k: 2.4 }) + note(x + 12, yE + 4, lab);
  let g = '';
  if (sup.earth === 'TN-C-S' && m.N != null && m.PE != null) {
    // PEN z přívodu vstupuje do PE (HOP), propoj PE–N = místo rozdělení PEN
    g += wire(56, m.N, m.PE, 'N') + dot(56, m.N) + dot(56, m.PE) + note(60, m.N - 4, 'PEN → PE + N');
    g += gnd(100, m.PE, 'HOP – uzemnění PEN');
  } else if (sup.earth === 'TN-C' && m.PEN != null) g += gnd(100, m.PEN, 'uzemnění PEN');
  else if (sup.earth === 'TN-S' && m.PE != null) g += note(48, yb + 18, 'PE a N samostatně od zdroje') + gnd(100, m.PE, 'HOP');
  else if (sup.earth === 'TT' && m.PE != null) g += gnd(100, m.PE, `zemnič RA ${sz(PRJ.ra ?? 30)} Ω`) + note(48, yb + 18, 'N není spojen s PE');
  else if (sup.earth === 'IT' && m.PE != null) {
    // hlídač izolace – měřicí relé (vlastní kresba dle popisu IEC 60617, třída měřicích relé)
    const x = 64, yT = yb + 16, w = 32, h = 22, yL = m.L1;
    g += wire(x, yL, yT, 'L1') + dot(x, yL) + `<rect x="${x - w / 2}" y="${yT}" width="${w}" height="${h}" class="s-sym"/>` + T(x, yT + 15, 'R<', { a: 'middle', s: 10, c: 's-mono', w: 700 });
    g += hwire(x + w / 2, 100, yT + h / 2, 'PE') + T(x - w / 2, yT + h + 11, '-P0 IMD', { s: 8.5, c: 's-mono', w: 700 }) + gnd(100, m.PE, 'uzemnění neživých částí');
  }
  return g;
}
let TAB = 'AC';
function drawPage() {
  const svg = $('sch'); if (TAB !== 'AC' && TAB !== 'DC') return;
  const pg = TAB, bus = busMap(pg), items = PRJ.items.filter(x => pageOf(x) === pg);
  let W = PAGE_W, H = PAGE_H, body = '';
  items.forEach(it => { const b = drawBranch(it, bus); body += b.g; W = Math.max(W, b.x2 + 80); H = Math.max(H, b.y2 + 110); });
  W = Math.ceil(W / GRIDU) * GRIDU; H = Math.ceil(H / GRIDU) * GRIDU;
  let busG = '';
  if (pg === 'AC') {
    const sup = supNet();
    condsAc(PRJ.supply).forEach(c => { const y = bus.AC[c.n]; busG += hwire(40, W - 40, y, c.n) + T(34, y + 4, c.n, { a: 'end', s: 10, c: 's-mono', w: 700 }) + T(W - 34, y + 4, c.n, { s: 10, c: 's-mono', w: 700 }); });
    busG += earthG(sup, bus.AC);
    busG += T(40, BUS_Y0 - 22, `Přívod: ${sup.short} · Ik ${sz(PRJ.ik)} kA${sup.earth === 'TT' ? ` · RA ${sz(PRJ.ra ?? 30)} Ω` : sup.pe ? ` · Zs₀ ${sz(PRJ.zs0)} Ω` : ''}`, { s: 11, c: 's-note' });
    if (SUM && SUM.mainIn && SUM.ac.length) busG += T(W - 40, BUS_Y0 - 22, `Hlavní jistič orientačně ${sup.ph === 3 ? '3P' : '1P'} ${SUM.mainIn} A (Imax·β = ${fmt(SUM.Imax, 1)} A)`, { a: 'end', s: 11, c: 's-note' });
  } else {
    dcGroups().forEach(gr => { const b = bus[gr.U], sg = SUM ? SUM.groups.find(x => x.U === gr.U) : null;
      ['L+', 'L−'].forEach(n => { busG += hwire(40, W - 40, b[n], n) + T(34, b[n] + 4, n, { a: 'end', s: 10, c: 's-mono', w: 700 }) + T(W - 34, b[n] + 4, n, { s: 10, c: 's-mono', w: 700 }); });
      busG += T(W - 40, b['L+'] - 6, `DC ${gr.U} V · ΣI ${fmt(sg ? sg.I : 0, 1)} A · zdroj ≥ ${fmt(sg ? sg.src : 0, 1)} A (doporučení, rezerva 25 %)`, { a: 'end', s: 10.5, c: 's-note' }); });
  }
  const bad = items.filter(x => EV[x.id] && !EV[x.id].pass).length;
  const g = pageFrame(W, H, { prj: WS && WS.projects.length > 1 ? `${WS.name} – ${PRJ.name}` : PRJ.name, title: pg === 'AC' ? '=AC  Hlavní rozvod AC' : '=DC  Rozvod DC', state: items.length ? (bad ? `${bad} nevyhovuje` : 'vyhovuje') : 'prázdná', eq: `=${pg}${pcode(PRJ)}`, page: pg === 'AC' ? '1 / 2' : '2 / 2' }) + busG + body;
  svg.setAttribute('viewBox', `0 0 ${W} ${H}`); svg.innerHTML = g; svg.dataset.w = W;
  if (!UI.zoom) { const ew = $('editor').clientWidth - 34; UI.zoom = ew > 100 ? Math.min(Math.max(ew / (W * .5), .3), 3) : 1; }
  $('sheet').style.width = `${Math.round(W * .5 * UI.zoom)}px`;
  $('stZoom').textContent = `Zoom ${Math.round(UI.zoom * 100)} %`;
  $('emptyHint').hidden = items.length > 0;
}
let rafT = 0;
const schedDraw = () => { if (rafT) return; rafT = requestAnimationFrame(() => { rafT = 0; drawPage(); }); };
/* ================= správa výrobků (DB) ================= */
const dbF = { kind: 'mcb', q: '', m: '', p: '' };
function dbList(k) { return k === 'mcb' ? DB.mcb : k === 'rcd' ? DB.rcd : k === 'fuse' ? DB.fuse : k === 'holder' ? DB.fuseHolder : DB.cables; }
function fillDbMfr() { const k = dbF.kind; $('dbMfr').innerHTML = '<option value="">Všichni</option>' + (k === 'cab' ? Object.keys(FAM).concat('PV') : [...new Set(dbList(k).map(x => x.m))]).map(m => `<option>${esc(m)}</option>`).join(''); }
function renderDb() {
  const k = dbF.kind, q = dbF.q.trim().toLowerCase();
  let list = dbList(k).filter(x => (!dbF.m || x.m === dbF.m || (k === 'cab' && x.fam === dbF.m)) && (!dbF.p || x.price) && (!q || [x.code, x.ord, x.s, x.name, x.In, x.ch, x.m, x.size].join(' ').toLowerCase().includes(q)));
  const tot = list.length; list = list.slice(0, 400);
  const pf = { mcb: mcbPrice, rcd: rcdPrice, fuse: fusePrice, holder: holderPrice, cab: cablePrice }[k];
  const pc = x => { const p = pf(x); return `<td class="r num">${czk(p.vat)} <button class="lbtn" data-edit="${esc(x.code || x.name)}" title="Zadat vlastní cenu" style="min-height:18px;padding:0 4px">✎</button></td><td>${tag(p.st)}${p.st !== 'odhad' && p.st !== 'chybí' ? ' ' + srcLink(p) : ''}</td>`; };
  const ds = x => { const l = dsLinks(x)[0]; return l ? `<button class="lbtn" data-ds="${esc(l.u)}" data-schrack="${l.schrack ? 1 : ''}">${IC_DOC}PDF</button>` : ''; };
  const ver = x => x.ver === 'klíč' ? '<span class="tag warn">obj. klíč</span>' : x.ver ? `<span class="tag ok">${esc(x.ver)}</span>` : '';
  const H = { mcb: ['Výrobce', 'Řada', 'Typové č.', 'Obj. č.', 'In', 'Char.', 'Póly', 'Icn', 'DC', 'Ověření', 'Datasheet', 'Cena s DPH', 'Zdroj'], rcd: ['Výrobce', 'Řada', 'Druh', 'Typové č.', 'Obj. č.', 'In', 'Póly', 'Typ', 'Ověření', 'Datasheet', 'Cena s DPH', 'Zdroj'], fuse: ['Výrobce', 'Systém', 'Typové č.', 'Obj. č.', 'In', 'Char.', 'Velikost', 'Ověření', 'Datasheet', 'Cena s DPH', 'Zdroj'], holder: ['Výrobce', 'Řada', 'Typové č.', 'Obj. č.', 'Max. In', 'Póly', 'Pro vložky', 'Ověření', 'Datasheet', 'Cena s DPH', 'Zdroj'], cab: ['Kabel', 'Řada', 'Provedení', 'Průřez', 'Datasheet', 'Cena s DPH / m', 'Zdroj'] }[k];
  $('dbHead').innerHTML = '<tr>' + H.map(h => `<th${/^(In|Icn|Max|Průřez|Cena)/.test(h) ? ' class="r"' : ''}>${h}</th>`).join('') + '</tr>';
  const R = {
    mcb: x => `<td>${esc(x.m)}</td><td>${esc(x.s)}</td><td class="c">${esc(x.code)}</td><td class="c">${esc(x.ord !== x.code ? x.ord : '')}</td><td class="r num">${sz(x.In)} A</td><td>${esc(x.ch)}</td><td>${esc(x.p)}</td><td class="r">${x.icn} kA</td><td>${x.dc ? x.dc + ' V' : ''}</td><td>${ver(x)}</td><td>${ds(x)}</td>`,
    rcd: x => `<td>${esc(x.m)}</td><td>${esc(x.s)}</td><td>${esc(x.kind)}${x.ch ? ' ' + esc(x.ch) : ''}</td><td class="c">${esc(x.code)}</td><td class="c">${esc(x.ord !== x.code ? x.ord : '')}</td><td class="r num">${x.In} A</td><td>${esc(x.p)}</td><td>${esc(x.t)}</td><td>${ver(x)}</td><td>${ds(x)}</td>`,
    fuse: x => `<td>${esc(x.m)}</td><td>${esc(x.s)} (${x.sys === 'C' ? 'válcová' : 'závitová'})</td><td class="c">${esc(x.code)}</td><td class="c">${esc(x.ord !== x.code ? x.ord : '')}</td><td class="r num">${x.In} A</td><td>${esc(x.cls)}</td><td>${esc(x.size)}</td><td>${ver(x)}</td><td>${ds(x)}</td>`,
    holder: x => `<td>${esc(x.m)}</td><td>${esc(x.s)}</td><td class="c">${esc(x.code)}</td><td class="c">${esc(x.ord)}</td><td class="r num">${x.max} A</td><td>${esc(x.p)}</td><td>${esc(x.fuse)}</td><td>${ver(x)}</td><td>${ds(x)}</td>`,
    cab: x => `<td class="c">${esc(x.name)}</td><td>${esc(x.fam)}</td><td>${esc(x.fmt)}</td><td class="r num">${sz(x.S)} mm²</td><td>${ds(x)}</td>`
  }[k];
  $('dbBody').innerHTML = list.map(x => `<tr>${R(x)}${pc(x)}</tr>`).join('');
  $('dbNote').textContent = tot > 400 ? `Zobrazeno 400 z ${tot} položek – upřesněte filtr.` : `${tot} položek.`;
  $('dbCount').textContent = `${DB.mcb.length + DB.rcd.length + DB.fuse.length + DB.fuseHolder.length + DB.cables.length} položek`;
}
$('dbQ').addEventListener('input', e => { dbF.q = e.target.value; renderDb(); });
$('dbKind').addEventListener('change', e => { dbF.kind = e.target.value; dbF.m = ''; fillDbMfr(); renderDb(); });
$('dbMfr').addEventListener('change', e => { dbF.m = e.target.value; renderDb(); });
$('dbPrice').addEventListener('change', e => { dbF.p = e.target.value; renderDb(); });
document.addEventListener('click', e => {
  const b = e.target.closest('[data-edit]'); if (!b) return;
  const code = b.dataset.edit, td = b.parentElement;
  td.innerHTML = `<input class="pe" type="number" step="0.01" min="0" placeholder="Kč s DPH" aria-label="Cena s DPH"> <button class="lbtn">OK</button>`;
  const inp = td.querySelector('input'); inp.focus();
  const done = () => { const v = parseFloat(inp.value); if (v > 0) STORE.prices[code] = { v, cur: 'CZK', vat: true, src: 'Vaše cena', url: '', date: today() }; saveStore(); buildDb(); update(); renderDb(); };
  td.querySelector('button').addEventListener('click', done); inp.addEventListener('keydown', ev => { if (ev.key === 'Enter') done(); if (ev.key === 'Escape') renderDb(); });
});

/* ================= aktualizace online ================= */
async function refreshOez() {
  if (!API) { $('updOezSt').textContent = 'Online aktualizace je dostupná jen v desktopové aplikaci.'; return; }
  const b = $('updOez'); b.disabled = true;
  try {
    const r = await API.refreshOez();
    if (r.mcb.length) { STORE.oez = r; STORE.log.oez = r.date; saveStore(); buildDb(); update(); }
    $('updOezSt').textContent = `Načteno ${r.mcb.length} jističů a ${r.rcd.length} chráničů/RCBO z ${new Date(r.date).toLocaleString('cs-CZ')}.${r.errors.length ? ' Chyby: ' + r.errors.join('; ') : ''}`;
  } catch (e) { $('updOezSt').textContent = 'Chyba: ' + e.message; }
  b.disabled = false;
}
async function liveSchrack(code) { const it = DB.mcb.find(x => x.code === code); if (!it || !API) return null; const r = await API.schrackItem(it); STORE.prices[code] = r.price; return r; }
async function refreshSchrack() {
  if (!API) { $('updSchSt').textContent = 'Online aktualizace je dostupná jen v desktopové aplikaci.'; return; }
  const b = $('updSch'); b.disabled = true; const items = DB.mcb.filter(x => x.m === 'Schrack Technik'); let ok = 0, bad = 0;
  for (const [i, it] of items.entries()) {
    $('updSchSt').textContent = `Načítám ${i + 1} / ${items.length}: ${it.code}…`;
    try { await liveSchrack(it.code); ok++; } catch (e) { bad++; }
    await new Promise(r => setTimeout(r, 400));
  }
  STORE.log.schrack = new Date().toISOString(); saveStore(); buildDb(); update();
  $('updSchSt').textContent = `Aktualizováno ${ok} cen, ${bad} chyb · ${new Date().toLocaleString('cs-CZ')}`; b.disabled = false;
}
document.addEventListener('click', async e => {
  const b = e.target.closest('[data-live]'); if (!b) return;
  if (!API) { status('Aktuální cena z e-shopu je dostupná jen v desktopové aplikaci.'); return; }
  b.disabled = true; b.textContent = 'Načítám…';
  try { await liveSchrack(b.dataset.live); saveStore(); buildDb(); update(); status('Cena Schrack aktualizována'); } catch (err) { b.textContent = 'Chyba: ' + err.message.slice(0, 30); b.disabled = false; }
});
$('updOez').addEventListener('click', refreshOez); $('updSch').addEventListener('click', refreshSchrack);
if (API) API.onProgress(m => { $('updOezSt').textContent = m; });

/* ================= import ceníku CSV ================= */
function parseCsv(t) {
  const first = t.split(/\r?\n/)[0]; const d = (first.match(/;/g) || []).length >= (first.match(/,/g) || []).length ? ';' : ',';
  const rows = []; let row = [], cur = '', q = false;
  for (let i = 0; i < t.length; i++) { const ch = t[i];
    if (q) { if (ch === '"') { if (t[i + 1] === '"') { cur += '"'; i++; } else q = false; } else cur += ch; }
    else if (ch === '"') q = true; else if (ch === d) { row.push(cur); cur = ''; } else if (ch === '\n' || ch === '\r') { if (ch === '\r' && t[i + 1] === '\n') i++; row.push(cur); rows.push(row); row = []; cur = ''; } else cur += ch; }
  if (cur || row.length) { row.push(cur); rows.push(row); }
  return rows.filter(r => r.some(c => c.trim()));
}
const allDev = () => [...DB.mcb, ...DB.rcd, ...DB.fuse, ...DB.fuseHolder];
async function importCsv() {
  let f = null;
  if (API) f = await API.openFile(); else { const i = document.createElement('input'); i.type = 'file'; i.accept = '.csv,.txt'; i.click(); await new Promise(r => i.onchange = r); const fl = i.files[0]; if (fl) f = { name: fl.name, text: await fl.text() }; }
  if (!f) return;
  const rows = parseCsv(f.text); if (rows.length < 2) { $('impSt').textContent = 'Soubor neobsahuje data.'; return; }
  const head = rows[0], codes = new Set(allDev().flatMap(x => [x.code, x.ord, (x.ord || '').replace('OEZ:', '')]).filter(Boolean).map(x => x.toUpperCase()));
  const score = j => rows.slice(1, 200).filter(r => codes.has(String(r[j] || '').trim().toUpperCase())).length;
  const codeCol = head.map((_, j) => j).sort((a, b) => score(b) - score(a))[0];
  const priceCol = head.findIndex(h => /cen|price|kč|czk/i.test(h));
  const opts = sel => head.map((h, j) => `<option value="${j}" ${j === sel ? 'selected' : ''}>${esc(h || 'sloupec ' + (j + 1))}</option>`).join('');
  $('impMap').innerHTML = `<div class="mapgrid"><label>Sloupec s kódem<select id="impCode">${opts(codeCol)}</select></label><label>Sloupec s cenou<select id="impPrice">${opts(priceCol < 0 ? 1 : priceCol)}</select></label><label>Měna<select id="impCur"><option>CZK</option><option>EUR</option></select></label><label>Cena je<select id="impVat"><option value="0">bez DPH</option><option value="1">s DPH</option></select></label></div><button class="btn pri" id="impGo">Importovat ${rows.length - 1} řádků z ${esc(f.name)}</button>`;
  $('impGo').addEventListener('click', () => {
    const cc = +$('impCode').value, pcI = +$('impPrice').value, cur = $('impCur').value, vat = $('impVat').value === '1';
    const byOrd = {}; allDev().forEach(x => { if (x.ord) { byOrd[x.ord.toUpperCase()] = x.code; byOrd[x.ord.replace('OEZ:', '').toUpperCase()] = x.code; } byOrd[x.code.toUpperCase()] = x.code; });
    let n = 0;
    rows.slice(1).forEach(r => { const key = String(r[cc] || '').trim().toUpperCase(), v = parseFloat(String(r[pcI] || '').replace(/\s/g, '').replace(',', '.')); const code = byOrd[key]; if (code && v > 0) { STORE.prices[code] = { v, cur, vat, src: 'Ceník ' + f.name, url: '', date: today(), imp: true }; n++; } });
    saveStore(); buildDb(); update(); $('impSt').textContent = `Spárováno a importováno ${n} cen ze souboru ${f.name}.`; $('impMap').innerHTML = '';
  });
}
$('impOpen').addEventListener('click', importCsv);
$('impClear').addEventListener('click', () => { Object.keys(STORE.prices).forEach(k => { if (STORE.prices[k].imp) delete STORE.prices[k]; }); saveStore(); buildDb(); update(); $('impSt').textContent = 'Importované ceny smazány.'; });

/* ================= ikony pásu karet =================
   Sada ikon jako v aplikaci ElektroCAD (SPEC kap. 4.2): obecné ikony Lucide (lucide-static 1.91.0,
   licence ISC – viz LICENSE-lucide.txt) a vlastní elektrotechnické ikony ElektroCAD; odznak v pravém dolním rohu
   (navigátor, nový, duplikovat…) se skládá zvlášť a kreslí se zvýrazňující barvou tématu. */
const ICONS = {"nav":"<rect x=\"3\" y=\"3\" width=\"9\" height=\"7\"/><path d=\"M7 10v9h7\"/><path d=\"M7 14h7\"/><rect x=\"14\" y=\"12\" width=\"6\" height=\"4\"/><rect x=\"14\" y=\"17\" width=\"6\" height=\"4\"/>",
  "prjprops":"<path d=\"M10.3 20H4a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h3.98a2 2 0 0 1 1.69.9l.66 1.2A2 2 0 0 0 12 6h8a2 2 0 0 1 2 2v3.3\"/><path d=\"m14.305 19.53.923-.382\"/><path d=\"m15.228 16.852-.923-.383\"/><path d=\"m16.852 15.228-.383-.923\"/><path d=\"m16.852 20.772-.383.924\"/><path d=\"m19.148 15.228.383-.923\"/><path d=\"m19.53 21.696-.382-.924\"/><path d=\"m20.772 16.852.924-.383\"/><path d=\"m20.772 19.148.924.383\"/><circle cx=\"18\" cy=\"18\" r=\"3\"/>",
  "wsprops":"<path d=\"M20 10a1 1 0 0 0 1-1V6a1 1 0 0 0-1-1h-2.5a1 1 0 0 1-.8-.4l-.9-1.2A1 1 0 0 0 15 3h-2a1 1 0 0 0-1 1v5a1 1 0 0 0 1 1Z\"/><path d=\"M20 21a1 1 0 0 0 1-1v-3a1 1 0 0 0-1-1h-2.9a1 1 0 0 1-.88-.55l-.42-.85a1 1 0 0 0-.92-.6H13a1 1 0 0 0-1 1v5a1 1 0 0 0 1 1Z\"/><path d=\"M3 5a2 2 0 0 0 2 2h3\"/><path d=\"M3 3v13a2 2 0 0 0 2 2h3\"/>",
  "msgs":"<path d=\"m21.73 18-8-14a2 2 0 0 0-3.48 0l-8 14A2 2 0 0 0 4 21h16a2 2 0 0 0 1.73-3\"/><path d=\"M12 9v4\"/><path d=\"M12 17h.01\"/>",
  "list":"<path d=\"M3 5h.01\"/><path d=\"M3 12h.01\"/><path d=\"M3 19h.01\"/><path d=\"M8 5h13\"/><path d=\"M8 12h13\"/><path d=\"M8 19h13\"/>",
  "bom":"<rect width=\"18\" height=\"18\" x=\"3\" y=\"3\" rx=\"2\" ry=\"2\"/><line x1=\"3\" x2=\"21\" y1=\"9\" y2=\"9\"/><line x1=\"3\" x2=\"21\" y1=\"15\" y2=\"15\"/><line x1=\"9\" x2=\"9\" y1=\"9\" y2=\"21\"/><line x1=\"15\" x2=\"15\" y1=\"9\" y2=\"21\"/>",
  "bomws":"<rect width=\"18\" height=\"18\" x=\"3\" y=\"3\" rx=\"2\" ry=\"2\"/><line x1=\"3\" x2=\"21\" y1=\"9\" y2=\"9\"/><line x1=\"3\" x2=\"21\" y1=\"15\" y2=\"15\"/><line x1=\"9\" x2=\"9\" y1=\"9\" y2=\"21\"/><line x1=\"15\" x2=\"15\" y1=\"9\" y2=\"21\"/>",
  "print":"<path d=\"M6 18H4a2 2 0 0 1-2-2v-5a2 2 0 0 1 2-2h16a2 2 0 0 1 2 2v5a2 2 0 0 1-2 2h-2\"/><path d=\"M6 9V3a1 1 0 0 1 1-1h10a1 1 0 0 1 1 1v6\"/><rect x=\"6\" y=\"14\" width=\"12\" height=\"8\" rx=\"1\"/>",
  "pdf":"<path d=\"M6 22a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h8a2.4 2.4 0 0 1 1.704.706l3.588 3.588A2.4 2.4 0 0 1 20 8v12a2 2 0 0 1-2 2z\"/><path d=\"M14 2v5a1 1 0 0 0 1 1h5\"/><path d=\"M12 18v-6\"/><path d=\"m9 15 3 3 3-3\"/>",
  "csv":"<path d=\"M6 22a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h8a2.4 2.4 0 0 1 1.704.706l3.588 3.588A2.4 2.4 0 0 1 20 8v12a2 2 0 0 1-2 2z\"/><path d=\"M14 2v5a1 1 0 0 0 1 1h5\"/><path d=\"M8 13h2\"/><path d=\"M14 13h2\"/><path d=\"M8 17h2\"/><path d=\"M14 17h2\"/>",
  "drawing":"<line x1=\"22\" x2=\"2\" y1=\"6\" y2=\"6\"/><line x1=\"22\" x2=\"2\" y1=\"18\" y2=\"18\"/><line x1=\"6\" x2=\"6\" y1=\"2\" y2=\"22\"/><line x1=\"18\" x2=\"18\" y1=\"2\" y2=\"22\"/>",
  "props":"<path d=\"M10 5H3\"/><path d=\"M12 19H3\"/><path d=\"M14 3v4\"/><path d=\"M16 17v4\"/><path d=\"M21 12h-9\"/><path d=\"M21 19h-5\"/><path d=\"M21 5h-7\"/><path d=\"M8 10v4\"/><path d=\"M8 12H3\"/>",
  "del":"<path d=\"M10 11v6\"/><path d=\"M14 11v6\"/><path d=\"M19 6v14a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V6\"/><path d=\"M3 6h18\"/><path d=\"M8 6V4a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2\"/>",
  "undo":"<path d=\"M9 14 4 9l5-5\"/><path d=\"M4 9h10.5a5.5 5.5 0 0 1 5.5 5.5 5.5 5.5 0 0 1-5.5 5.5H11\"/>",
  "zin":"<circle cx=\"11\" cy=\"11\" r=\"8\"/><line x1=\"21\" x2=\"16.65\" y1=\"21\" y2=\"16.65\"/><line x1=\"11\" x2=\"11\" y1=\"8\" y2=\"14\"/><line x1=\"8\" x2=\"14\" y1=\"11\" y2=\"11\"/>",
  "zout":"<circle cx=\"11\" cy=\"11\" r=\"8\"/><line x1=\"21\" x2=\"16.65\" y1=\"21\" y2=\"16.65\"/><line x1=\"8\" x2=\"14\" y1=\"11\" y2=\"11\"/>",
  "zfit":"<path d=\"M8 3H5a2 2 0 0 0-2 2v3\"/><path d=\"M21 8V5a2 2 0 0 0-2-2h-3\"/><path d=\"M3 16v3a2 2 0 0 0 2 2h3\"/><path d=\"M16 21h3a2 2 0 0 0 2-2v-3\"/>",
  "dark":"<path d=\"M20.985 12.486a9 9 0 1 1-9.473-9.472c.405-.022.617.46.402.803a6 6 0 0 0 8.268 8.268c.344-.215.825-.004.803.401\"/>",
  "light":"<circle cx=\"12\" cy=\"12\" r=\"4\"/><path d=\"M12 2v2\"/><path d=\"M12 20v2\"/><path d=\"m4.93 4.93 1.41 1.41\"/><path d=\"m17.66 17.66 1.41 1.41\"/><path d=\"M2 12h2\"/><path d=\"M20 12h2\"/><path d=\"m6.34 17.66-1.41 1.41\"/><path d=\"m19.07 4.93-1.41 1.41\"/>",
  "db":"<ellipse cx=\"12\" cy=\"5\" rx=\"9\" ry=\"3\"/><path d=\"M3 5v14a9 3 0 0 0 18 0V5\"/><path d=\"M3 12a9 3 0 0 0 18 0\"/>",
  "upd":"<path d=\"M3 12a9 9 0 0 1 9-9 9.75 9.75 0 0 1 6.74 2.74L21 8\"/><path d=\"M21 3v5h-5\"/><path d=\"M21 12a9 9 0 0 1-9 9 9.75 9.75 0 0 1-6.74-2.74L3 16\"/><path d=\"M8 16H3v5\"/>",
  "import":"<path d=\"M12 15V3\"/><path d=\"M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4\"/><path d=\"m7 10 5 5 5-5\"/>",
  "wsnew":"<path d=\"M20 10a1 1 0 0 0 1-1V6a1 1 0 0 0-1-1h-2.5a1 1 0 0 1-.8-.4l-.9-1.2A1 1 0 0 0 15 3h-2a1 1 0 0 0-1 1v5a1 1 0 0 0 1 1Z\"/><path d=\"M20 21a1 1 0 0 0 1-1v-3a1 1 0 0 0-1-1h-2.9a1 1 0 0 1-.88-.55l-.42-.85a1 1 0 0 0-.92-.6H13a1 1 0 0 0-1 1v5a1 1 0 0 0 1 1Z\"/><path d=\"M3 5a2 2 0 0 0 2 2h3\"/><path d=\"M3 3v13a2 2 0 0 0 2 2h3\"/>",
  "wsopen":"<path d=\"m6 14 1.5-2.9A2 2 0 0 1 9.24 10H20a2 2 0 0 1 1.94 2.5l-1.54 6a2 2 0 0 1-1.95 1.5H4a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h3.9a2 2 0 0 1 1.69.9l.81 1.2a2 2 0 0 0 1.67.9H18a2 2 0 0 1 2 2v2\"/>",
  "wssave":"<path d=\"M15.2 3a2 2 0 0 1 1.4.6l3.8 3.8a2 2 0 0 1 .6 1.4V19a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z\"/><path d=\"M17 21v-7a1 1 0 0 0-1-1H8a1 1 0 0 0-1 1v7\"/><path d=\"M7 3v4a1 1 0 0 0 1 1h7\"/>",
  "prjnew":"<path d=\"M6 22a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h8a2.4 2.4 0 0 1 1.704.706l3.588 3.588A2.4 2.4 0 0 1 20 8v12a2 2 0 0 1-2 2z\"/><path d=\"M14 2v5a1 1 0 0 0 1 1h5\"/><path d=\"M10 9H8\"/><path d=\"M16 13H8\"/><path d=\"M16 17H8\"/>",
  "prjdup":"<path d=\"M6 22a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h8a2.4 2.4 0 0 1 1.704.706l3.588 3.588A2.4 2.4 0 0 1 20 8v12a2 2 0 0 1-2 2z\"/><path d=\"M14 2v5a1 1 0 0 0 1 1h5\"/><path d=\"M10 9H8\"/><path d=\"M16 13H8\"/><path d=\"M16 17H8\"/>",
  "prjdel":"<path d=\"M6 22a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h8a2.4 2.4 0 0 1 1.704.706l3.588 3.588A2.4 2.4 0 0 1 20 8v12a2 2 0 0 1-2 2z\"/><path d=\"M14 2v5a1 1 0 0 0 1 1h5\"/><path d=\"M10 9H8\"/><path d=\"M16 13H8\"/><path d=\"M16 17H8\"/>",
  "prjexp":"<path d=\"M12 3v12\"/><path d=\"m17 8-5-5-5 5\"/><path d=\"M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4\"/>",
  "prjimp":"<path d=\"M14 2v5a1 1 0 0 0 1 1h5\"/><path d=\"M4 11V4a2 2 0 0 1 2-2h8a2.4 2.4 0 0 1 1.706.706l3.588 3.588A2.4 2.4 0 0 1 20 8v12a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2v-1\"/><path d=\"M4 15h8\"/><path d=\"m9 18 3-3-3-3\"/>",
  "up":"<path d=\"m5 12 7-7 7 7\"/><path d=\"M12 19V5\"/>",
  "down":"<path d=\"M12 5v14\"/><path d=\"m19 12-7 7-7-7\"/>",
  "pal":"<rect x=\"3\" y=\"3\" width=\"7\" height=\"7\"/><rect x=\"14\" y=\"3\" width=\"7\" height=\"7\"/><rect x=\"3\" y=\"14\" width=\"7\" height=\"7\"/><path d=\"M17.5 14v7\"/><path d=\"M14 17.5h7\"/>",
  "search":"<path d=\"m21 21-4.34-4.34\"/><circle cx=\"11\" cy=\"11\" r=\"8\"/>",
  "device":"<rect x=\"5\" y=\"8\" width=\"14\" height=\"8\"/><path d=\"M12 2v6\"/><path d=\"M12 16v6\"/>"};
const ICON_BADGE = {"wsprops":"gear","bomws":"duplicate","wsnew":"plus","prjnew":"plus","prjdup":"duplicate","prjdel":"remove"};
const BADGES = {"navigator":"<rect x=\"1\" y=\"1\" width=\"4\" height=\"3\"/><path d=\"M3 4v6h3\"/><path d=\"M3 7h3\"/><rect x=\"6\" y=\"5.5\" width=\"4\" height=\"3\"/><rect x=\"6\" y=\"8.5\" width=\"4\" height=\"3\"/>","plus":"<path d=\"M6 1v10\"/><path d=\"M1 6h10\"/>","refresh":"<path d=\"M10 5a4 4 0 0 0-7.5-1.5\"/><path d=\"M2 1.5v2.5h2.5\"/><path d=\"M2 7a4 4 0 0 0 7.5 1.5\"/><path d=\"M10 10.5V8H7.5\"/>","arrow":"<path d=\"M1 6h9\"/><path d=\"m7 3 3 3-3 3\"/>","gear":"<circle cx=\"6\" cy=\"6\" r=\"2\"/><path d=\"M6 1v2M6 9v2M1 6h2M9 6h2M2.5 2.5 4 4M8 8l1.5 1.5M9.5 2.5 8 4M4 8 2.5 9.5\"/>","remove":"<path d=\"m2 2 8 8\"/><path d=\"m10 2-8 8\"/>","duplicate":"<rect x=\"1\" y=\"1\" width=\"6\" height=\"6\"/><rect x=\"4.5\" y=\"4.5\" width=\"6\" height=\"6\"/>","check":"<path d=\"m1.5 6 3 3 6-7\"/>"};
const icon = (k, cls = '') => {
  const b = ICON_BADGE[k];
  return `<span class="icw ${cls}"><svg viewBox="0 0 24 24" class="ic" aria-hidden="true">${ICONS[k] || ICONS.props}</svg>${b ? `<svg viewBox="0 0 12 12" class="icb" aria-hidden="true">${BADGES[b]}</svg>` : ''}</span>`;
};

/* ================= paleta komponent (levý panel) ================= */
// piktogramy palety: instalační značky ČSN z výkresů uživatele (csn.js), vepsané do ikony 32 × 32
const PIC = (code, only) => csnFit(code, 16, 16, 26, 24, only, 'psym', 9);
const PBOX = t => PIC('PROFEL00C6YGGA', g => g.k !== 't') + `<text x="16" y="19" text-anchor="middle" class="psym-t">${t}</text>`;
const PI = {
  lamp: PIC('KTOBZNVR', g => noLeads('KTOBZNVR')(g)),
  socket: PIC('PROFEL0046UDHA'),
  heat: PIC('PROFEL00C8FB8A'),
  box: PIC('PROFEL00C6YGGA', g => g.k !== 't'),
  hp: PIC('PROFEL00CESUOA'),
  ev: PBOX('EV'),
  motor: PIC('MOST3F'),
  vfd: PIC('PROFEL00D23H8A'),
  dc: PBOX('DC'),
  plc: PBOX('PLC'),
  dcm: PIC('MOSS'),
  fan: PIC('PROFEL00CU7UAA'),
  boiler: PIC('PROFEL00CTR61A'),
  kotel: PIC('KOTL3F'),
  grid: PBOX('RP'),
  trafo: PIC('TR1FSI'),
  psu: PIC('US1FOZ'),
  coil: PIC('CVOBZN'),
  pv: '<rect x="4" y="10" width="20" height="16" class="psym"/><path d="M4 26L24 10" class="psym"/><text x="6" y="18" class="psym-t">PV</text><path d="M23 3l4 4m-2 0h2v-2M27 1l4 4m-2 0h2v-2" class="psym"/>'
};
const palSvg = k => `<svg viewBox="0 0 32 32" aria-hidden="true">${PI[k] || PI.box}</svg>`;
const icOf = it => it.kind === 'ac' ? (LOAD[it.loadType] || LOAD.general).sym : it.kind === 'dc' ? (DCT[it.dcType] || DCT.dcGeneric).sym : 'pv';
function PAL() {
  return [
    ['Spotřebiče AC', Object.entries(LOAD).filter(([, v]) => v.cats.includes(PRJ.category)).map(([k, v]) => ({ key: `ac:${k}`, l: v.label, sub: `${ACDEF[k].net === 3 && NET[PRJ.supply].ph === 3 ? '3f' : '1f'} · ${fmt(ACDEF[k].power, 1)} kW (výchozí)`, ic: v.sym }))],
    ['Spotřebiče DC', Object.entries(DCT).map(([k, v]) => ({ key: `dc:${k}`, l: v.label, sub: `${v.U} V DC · ${v.power} W (výchozí)`, ic: v.sym }))],
    ['Zdroje', [{ key: 'pv:pv', l: 'FV elektrárna', sub: 'string, DC ochrany, střídač, AC vývod', ic: 'pv' }]]
  ];
}
function renderPalette() {
  $('palBody').innerHTML = PAL().map(([g, L]) => `<div class="palg"><h4>${esc(g)}</h4>${L.map(x => `<button class="pali" draggable="true" data-add="${x.key}" title="Klepnutím vložit, tažením umístit">${palSvg(x.ic)}<span>${esc(x.l)}<small>${esc(x.sub)}</small></span></button>`).join('')}</div>`).join('');
}

/* ================= práce se spotřebiči ================= */
let LASTDEL = null;
function addItem(kind, type, at) {
  if (kind === 'ac' && !LOAD[type]) return; if (kind === 'dc' && !DCT[type]) return; if (kind === 'pv' && !PVT[type]) return;
  const it = makeItem(kind, type); PRJ.items.push(it);
  if (at) { it.x = Math.max(snap(at.x), 160); it.y = Math.max(snap(at.y), minY(pageOf(it))); } else autoPlace(it);
  SELID = it.id; recalc();
  if (TAB !== pageOf(it)) showTab(pageOf(it)); else renderAll();
  status(`Vložen ${bmkOf(it)} ${it.name} – dvojklikem nebo Enter otevřete vlastnosti`);
}
function dupItem(id) {
  const src = byId(id); if (!src) return;
  const it = { ...JSON.parse(JSON.stringify(src)), id: 'i' + Date.now().toString(36) + Math.random().toString(36).slice(2, 6), num: ++PRJ.seq };
  PRJ.items.push(it); autoPlace(it); SELID = it.id; recalc(); renderAll(); status(`Duplikováno jako ${bmkOf(it)}`);
}
function removeItem(id) {
  const i = PRJ.items.findIndex(x => x.id === id); if (i < 0) return;
  const [it] = PRJ.items.splice(i, 1); LASTDEL = { it, i };
  if (SELID === id) SELID = null; recalc(); renderAll(); status(`Odstraněn ${bmkOf(it)} ${it.name} (Ctrl+Z vrátí)`);
}
function undoDel() { if (!LASTDEL) return; PRJ.items.splice(LASTDEL.i, 0, LASTDEL.it); SELID = LASTDEL.it.id; LASTDEL = null; recalc(); renderAll(); status('Odstranění vráceno'); }
function select(id, o = {}) {
  SELID = id && byId(id) ? id : null;
  if (SELID && o.page && TAB !== pageOf(byId(SELID))) { showTab(pageOf(byId(SELID))); }
  $('sch').querySelectorAll('.br').forEach(g => g.classList.toggle('on', g.dataset.id === SELID));
  renderRight(); renderBottom(); renderTree();
}

/* ================= pravý dok: vyhodnocení ================= */
function renderRight() {
  const S = SUM; if (!S) return;
  const sup = supNet(), n = PRJ.items.length, body = $('evalBody'), keep = body.dataset.sel === String(SELID) ? body.scrollTop : 0;
  $('verdict').innerHTML = n ? (S.bad.length ? `<span class="tag bad">${S.bad.length} nevyhovuje</span>` : '<span class="tag ok">vyhovuje</span>') : '';
  const phs = sup.ph === 3 ? ['L1', 'L2', 'L3'] : ['L1'], vals = phs.map(p => S.Lph[p]), mx = Math.max(...vals), asym = mx ? (mx - Math.min(...vals)) / mx * 100 : 0;
  let h = `<div class="pgc">Projekt ${esc(pcode(PRJ))} – souhrn</div><div class="pg">` + kv('Spotřebiče', `${S.ac.length} AC · ${S.dc.length} DC · ${S.pvs.length} FV`) + kv('Instalovaný příkon AC', `${fmt(S.Pac, 2)} kW`, `β ${fmt(S.beta)} → ${fmt(S.Pac * S.beta, 2)} kW`) + (S.pvs.length ? kv('FV výkon (AC)', `${fmt(S.Ppv, 1)} kW`) : '') +
    kv('Hlavní jistič', S.mainIn && S.ac.length ? `${sup.ph === 3 ? '3P' : '1P'} ${S.mainIn} A` : '—', 'orientačně, bez selektivity', 1) +
    S.groups.filter(g => g.items.length).map(g => kv(`DC přípojnice ${g.U} V`, `${fmt(g.I, 1)} A`, `zdroj ≥ ${fmt(g.src, 1)} A`)).join('') +
    kv('Cena celkem s DPH', czk(S.tot.vat), S.tot.st === 'ověřeno' ? 'ověřené ceny' : S.tot.st === 'odhad' ? 'obsahuje odhady' : 'některá cena chybí', 1) + '</div>';
  if (S.ac.length) h += `<div class="meters">${phs.map(p => meter(`Fáze ${p} (Ib·β)`, S.Lph[p] * S.beta, S.mainIn || 1, `${fmt(S.Lph[p] * S.beta, 1)} A${S.mainIn ? ' / ' + S.mainIn + ' A' : ''}`)).join('')}</div>${sup.ph === 3 ? `<div class="mfr">Nesymetrie fází ${fmt(asym, 0)} % (z proudů Ib bez β)</div>` : ''}`;
  const it = SELID && byId(SELID), ev = it && EV[it.id];
  h += '<div class="pgc">Vybraný spotřebič</div>';
  if (it && ev) h += `<div class="sel-head">${palSvg(icOf(it)).replace('<svg', '<svg width="20" height="20"')}<span class="bmk">${esc(bmkOf(it))}</span><b>${esc(it.name)}</b><span class="sp"></span>${verdictTag(ev.pass)}<button class="ib" data-act="props" title="Vlastnosti (Enter)">✎</button></div><div class="pg">${ev.kpis}</div><div class="meters">${ev.meters}</div>${ev.mfr ? `<div class="mfr">${ev.mfr}</div>` : ''}${shortMsgs(ev.msgs)}${ev.reco}`;
  else h += `<div class="empty">${n ? 'Klepnutím na spotřebič ve výkresu, ve stromu nebo v seznamu zobrazíte jeho vyhodnocení, navržené přístroje s datasheety a ruční volbu. Dvojklikem otevřete vlastnosti.' : 'Projekt je prázdný – vložte spotřebiče z karty Vložit nebo z Centra vkládání.'}</div>`;
  body.innerHTML = h; body.dataset.sel = String(SELID); body.scrollTop = keep;
}

/* ================= dolní dok ================= */
const BT = [['msg', 'Správa zpráv'], ['list', 'Seznam spotřebičů'], ['bom', 'Kusovník'], ['norm', 'Vodiče dle norem'], ['dcc', 'DC složka'], ['cmp', 'Srovnání výrobců']];
const SEV = { bad: 0, warn: 1, info: 2, ok: 3 };
const needSel = t => `<div class="empty">${esc(t)}</div>`;
function renderBottom() {
  if (!SUM) return;
  const cur = UI.btab, b = $('bbody'), keep = b.dataset.t === cur ? b.scrollTop : 0;
  $('btabs').innerHTML = BT.map(([id, l]) => `<button class="bt" data-bt="${id}" aria-selected="${id === cur}">${esc(l)}${id === 'msg' ? (SUM.err ? `<span class="cnt">${SUM.err}</span>` : SUM.warn ? `<span class="cnt w">${SUM.warn}</span>` : '<span class="cnt o">0</span>') : id === 'list' ? `<span class="cnt o">${PRJ.items.length}</span>` : ''}</button>`).join('') + '<span class="sp"></span><button class="bt bx" data-act="bclose" title="Zavřít panel" aria-label="Zavřít panel">✕</button>';
  const it = SELID && byId(SELID), ev = it && EV[it.id];
  let h = '';
  if (cur === 'msg') {
    const rows = [];
    PRJ.items.forEach(x => ((EV[x.id] || {}).msgs || []).forEach(m => { if (!UI.onlyBad || m.cls === 'bad' || m.cls === 'warn') rows.push([x, m]); }));
    rows.sort((a, c) => SEV[a[1].cls] - SEV[c[1].cls]);
    h = `<div class="btool"><label class="rcheck"><input type="checkbox" id="onlyBad"${UI.onlyBad ? ' checked' : ''}> Jen chyby a upozornění</label><span class="sp"></span><span class="faint">${SUM.err} chyb · ${SUM.warn} upozornění · ${PRJ.items.length} spotřebičů</span></div>
    <table class="msg"><thead><tr><th></th><th>Spotřebič</th><th>Kontrola</th><th>Popis</th><th>Norma</th></tr></thead><tbody>${rows.map(([x, m]) => `<tr><td class="ic"><span class="mi ${m.cls}">${{ ok: '✓', bad: '✕', warn: '!', info: 'i' }[m.cls]}</span></td><td class="who" data-pick="${x.id}">${esc(bmkOf(x))} ${esc(x.name)}</td><td><b>${esc(m.t)}</b></td><td>${esc(m.p)}</td><td class="std">${esc(m.std)}</td></tr>`).join('') || '<tr><td colspan="5" class="empty">Žádné zprávy.</td></tr>'}</tbody></table>`;
  } else if (cur === 'list') {
    h = `<div class="btool"><button class="btn" data-act="pal">Komponenty</button><button class="btn" data-act="drawing">${UI.drawing ? 'Skrýt výkres' : 'Zobrazit výkres'}</button><span class="faint">Klepnutím vyberete, dvojklikem otevřete vlastnosti. Spotřebiče lze vkládat a upravovat i se skrytým výkresem.</span></div>
    <table class="grid"><thead><tr><th>BMK</th><th>Popis</th><th>Druh</th><th>Připojení</th><th>Fáze</th><th class="r">P [kW]</th><th class="r">Ib [A]</th><th>Jištění</th><th>Chránič</th><th>Kabel</th><th class="r">L [m]</th><th class="r">ΔU</th><th>Stav</th><th class="r">Cena s DPH</th><th></th></tr></thead><tbody>${PRJ.items.map(x => {
      const e = EV[x.id] || {}, sh = e.short || {}, pr = e.bom && e.bom.length ? sumPr(...e.bom.map(l => mulPr(l.pr, l.q))) : NOPR;
      return `<tr data-sel="${x.id}" class="${x.id === SELID ? 'on' : ''}"><td class="c">${esc(bmkOf(x))}</td><td>${esc(x.name)}</td><td>${esc(labelOf(x))}</td><td>${esc(x.kind === 'dc' ? `${x.U} V DC` : NET[x.kind === 'pv' ? x.acNet : x.network].short)}</td><td>${x.kind === 'dc' ? 'L+ / L−' : esc(e.phase === 'L1L2L3' ? 'L1–L3' : e.phase || '')}</td><td class="r num">${fmt(e.P, 2)}</td><td class="r num">${fmt(e.ib, 1)}</td><td class="c">${esc(sh.prot)}</td><td class="c">${esc(sh.rcd)}</td><td class="c">${esc(sh.cab)}</td><td class="r num">${fmt(x.kind === 'pv' ? x.acLen : x.length, 0)}</td><td class="r num">${sh.du != null ? fmt(sh.du) + ' %' : '—'}</td><td>${verdictTag(e.pass)}</td><td class="r num">${czk(pr.vat)}</td><td class="num"><button class="ib" data-iact="props" data-iid="${x.id}" title="Vlastnosti">✎</button> <button class="ib" data-iact="dup" data-iid="${x.id}" title="Duplikovat">⧉</button> <button class="ib" data-iact="del" data-iid="${x.id}" title="Odstranit">✕</button></td></tr>`;
    }).join('') || '<tr><td colspan="15" class="empty">Projekt neobsahuje žádné spotřebiče – vložte je z panelu Komponenty vlevo.</td></tr>'}</tbody></table>`;
  } else if (cur === 'bom') {
    const ws = bomScope() === 'ws', A = ws ? wsAgg() : bomAgg(), multi = WS.projects.length > 1;
    const scope = `<div class="seg" role="radiogroup" aria-label="Rozsah kusovníku"><label><input type="radio" name="bomScope" value="prj"${ws ? '' : ' checked'}> Projekt ${esc(pcode(PRJ))}</label><label${multi ? '' : ' class="dis" title="Zakázka obsahuje jediný projekt"'}><input type="radio" name="bomScope" value="ws"${ws ? ' checked' : ''}${multi ? '' : ' disabled'}> Celá zakázka (${WS.projects.length})</label></div>`;
    const pcols = ws ? A.per : [];
    h = `<div class="btool">${scope}<button class="btn pri" data-act="print">Tisk…</button><button class="btn" data-act="pdf">PDF…</button><button class="btn" data-act="export">CSV…</button><span class="sp"></span><span class="faint">${A.rows.length} položek · ${ws ? A.per.reduce((a, x) => a + x.p.items.length, 0) + ' spotřebičů v ' + A.per.length + ' projektech' : PRJ.items.length + ' spotřebičů'} · ceny s DPH ${VAT * 100} %</span></div>` +
    (ws ? `<table class="grid ws"><thead><tr><th>Ozn.</th><th>Projekt</th><th>Instalace</th><th>Napájení</th><th>Spotřebiče</th><th>Hl. jistič</th><th>Stav</th><th class="r">Položek</th><th class="r">Známé ceny s DPH</th></tr></thead><tbody>${wsSummaryRows(A.per).map((r, i) => `<tr data-prj="${i}" class="${i === WS.active ? 'on' : ''}"><td class="c">${esc(r.code)}</td><td>${esc(r.name)}</td><td>${r.cat}</td><td>${esc(r.sup)}</td><td>${r.n}</td><td class="c">${r.main}</td><td>${r.bad ? `<span class="tag bad">${r.state}</span>` : `<span class="tag ok">${r.state}</span>`}</td><td class="r num">${r.items}</td><td class="r num">${czk(r.price)}${r.miss ? ` <span class="faint">(${r.miss} bez ceny)</span>` : ''}</td></tr>`).join('')}</tbody></table>` : '') +
    `<table class="grid"><thead><tr><th class="r">Poz.</th><th class="r">${ws ? 'Celkem' : 'Množství'}</th>${pcols.map(x => `<th class="r" title="${esc(x.p.name)}">${esc(x.code)}</th>`).join('')}<th>Popis</th><th>Výrobce</th><th>Typové číslo</th><th>Obj. číslo</th><th class="r">Cena/j. s DPH</th><th class="r">Celkem s DPH</th><th>Cena</th><th>Označení (BMK)</th></tr></thead><tbody>${A.rows.map(a => `<tr><td class="r">${a.pos}</td><td class="r num">${qty(a)}</td>${ws ? a.qp.map(v => `<td class="r num">${v ? (a.unit === 'm' ? fmt(v, 0) : v) : ''}</td>`).join('') : ''}<td>${esc(a.desc)}${a.ver === 'klíč' ? ' <span class="tag warn">obj. klíč</span>' : a.ver === 'obecné' ? ' <span class="tag">obecná položka</span>' : ''}</td><td>${esc(a.m)}</td><td class="c">${esc(a.code)}</td><td class="c">${esc(a.ord)}</td><td class="r num">${czk(a.pr.vat)}</td><td class="r num">${a.pr.vat != null ? czk(a.pr.vat * a.q) : '—'}</td><td>${tag(a.pr.st)}</td><td class="c" style="white-space:normal">${esc(a.bmks.join(', '))}</td></tr>`).join('') || `<tr><td colspan="${10 + pcols.length}" class="empty">Kusovník je prázdný.</td></tr>`}</tbody></table>
    <div class="sum">${A.missing ? `<span class="faint">${A.missing} položek bez ceny (obecné položky nebo chybějící ceník)</span><span>Známé položky s DPH <b>${czk(A.known)}</b></span>` : `<span>Bez DPH <b>${czk(A.known / (1 + VAT))}</b></span><span>S DPH <b>${czk(A.known)}</b></span>`}</div>`;
  } else if (cur === 'norm') h = ev ? (ev.norm || needSel('Pro FV systém je stringový kabel H1Z2Z2-K dimenzován podle ČSN EN 50618 – viz vyhodnocení vpravo.')) : needSel('Vyberte spotřebič – zobrazí se normativní typy a průřezy vodičů pro jeho vedení.');
  else if (cur === 'dcc') h = ev && ev.kind === 'ac' ? ev.dcHtml : needSel('Vyberte AC spotřebič – zobrazí se očekávaná DC složka reziduálního proudu a požadovaný typ RCD.');
  else if (cur === 'cmp') h = ev && ev.kind === 'ac' ? ev.cmp : needSel('Vyberte AC spotřebič – zobrazí se srovnání výrobců (cena, vypínací schopnost, vyhovění).');
  b.innerHTML = h; b.dataset.t = cur; b.scrollTop = keep;
}
const qty = a => a.unit === 'm' ? `${fmt(a.q, 0)} m` : `${a.q} ks`;

/* ================= kusovník projektu ================= */
function bomAgg() {
  const lines = PRJ.items.flatMap(it => (EV[it.id] || {}).bom || []);
  SUM.groups.forEach((g, k) => { if (g.items.length) lines.push(bl(`-G0.${k + 1}`, `Napájecí zdroj ${g.U} V DC, výstup ≥ ${fmt(g.src, 1)} A (doporučení ΣI + 25 %)`, '—', `zdroj ${g.U} V DC ≥ ${Math.ceil(g.src)} A`, '', 1, 'ks', NOPR, 'obecné')); });
  const m = new Map();
  lines.forEach(l => { const k = `${l.m}|${l.code}|${l.unit}`; if (!m.has(k)) m.set(k, { ...l, q: 0, bmks: [] }); const a = m.get(k); a.q += l.q; if (!a.bmks.includes(l.bmk)) a.bmks.push(l.bmk); });
  return finishRows([...m.values()]);
}
function finishRows(list) {
  const rows = list.sort((a, b) => (a.unit === 'm') - (b.unit === 'm') || (a.ver === 'obecné') - (b.ver === 'obecné') || a.desc.localeCompare(b.desc, 'cs'));
  rows.forEach((r, i) => { r.pos = i + 1; if (r.unit === 'm') { r.q = Math.round(r.q * 10) / 10; if (r.qp) r.qp = r.qp.map(v => Math.round(v * 10) / 10); } });
  const known = rows.reduce((s, r) => s + (r.pr.vat != null ? r.pr.vat * r.q : 0), 0), missing = rows.filter(r => r.pr.vat == null).length;
  return { rows, known, missing, est: rows.some(r => r.pr.st === 'odhad') };
}

/* ================= zakázka = více projektů ================= */
let WS = null;
const nProj = n => n + ' ' + (n === 1 ? 'projekt' : n >= 2 && n <= 4 ? 'projekty' : 'projektů');
const WS_DEF = () => ({ v: 1, name: 'Zakázka1', customer: '', site: '', note: '', active: 0, projects: [] });
const pcode = (p, i = WS.projects.indexOf(p)) => (p.code || '').trim() || `+P${i + 1}`;
function syncWs() { if (WS) { WS.projects[WS.active] = PRJ; STORE.ws = WS; STORE.prj = null; } saveStore(); }
/* vyhodnotí libovolný projekt zakázky (dočasně jej učiní aktivním, globální stav se vrátí) */
function evalPrjOf(p) {
  if (p === PRJ && SUM) return { EV, SUM, A: bomAgg() };
  const sv = [PRJ, EV, SUM]; PRJ = p;
  try { recalcCore(); return { EV, SUM, A: bomAgg() }; } finally { [PRJ, EV, SUM] = sv; }
}
function wsAgg() {
  const per = WS.projects.map((p, i) => ({ p, i, code: pcode(p, i), ...evalPrjOf(p) }));
  const m = new Map();
  per.forEach(({ A, code }, pi) => A.rows.forEach(r => {
    const k = `${r.m}|${r.code}|${r.unit}`;
    if (!m.has(k)) m.set(k, { ...r, q: 0, qp: per.map(() => 0), bmks: [] });
    const a = m.get(k); a.q += r.q; a.qp[pi] += r.q; r.bmks.forEach(b => a.bmks.push(code + b));
  }));
  return { ...finishRows([...m.values()]), per };
}
const bomScope = () => UI.bomScope === 'ws' && WS && WS.projects.length > 1 ? 'ws' : 'prj';
const prjState = S => !S ? '—' : S.bad.length ? `${S.bad.length} nevyhovuje` : (S.ac.length + S.dc.length + S.pvs.length) ? 'vyhovuje' : 'prázdný';
const mainTxt = (p, S) => S && S.mainIn && S.ac.length ? `${NET[p.supply].ph === 3 ? '3P' : '1P'} ${S.mainIn} A` : '—';
function wsSummaryRows(per) {
  return per.map(({ p, code, SUM: S, A }) => ({ code, name: p.name, cat: p.category === 'domestic' ? 'domovní' : 'průmyslová', sup: supNet(p).short, n: `${S.ac.length} AC · ${S.dc.length} DC · ${S.pvs.length} FV`, main: mainTxt(p, S), state: prjState(S), bad: S.bad.length, price: A.known, miss: A.missing, items: A.rows.length }));
}
function wsInit() {
  const st = STORE.ws;
  if (st && Array.isArray(st.projects) && st.projects.length) {
    WS = { ...WS_DEF(), ...st, projects: [] };
    st.projects.forEach(p => { if (p && Array.isArray(p.items)) { loadPrj(p); WS.projects.push(PRJ); } });
  } else if (STORE.prj && Array.isArray(STORE.prj.items)) { loadPrj(STORE.prj); WS = { ...WS_DEF(), name: 'Zakázka – ' + PRJ.name, projects: [PRJ] }; }
  if (!WS || !WS.projects.length) demoWs();
  WS.active = Math.min(Math.max(+WS.active || 0, 0), WS.projects.length - 1);
  PRJ = WS.projects[WS.active];
}
function demoWs() {
  WS = { ...WS_DEF(), name: 'Rodinný dům – ukázka', customer: '', site: '' };
  const mk = (name, code, list, o = {}) => { PRJ = { ...PRJ_DEF(), name, code, ...o }; list.forEach(([k, t, n]) => { const it = makeItem(k, t); it.name = n; PRJ.items.push(it); autoPlace(it); }); WS.projects.push(PRJ); };
  mk('Hlavní rozvaděč RD', '+RH', [['ac', 'light', 'Osvětlení – obytné místnosti'], ['ac', 'socket', 'Zásuvky – kuchyň'], ['ac', 'socket', 'Zásuvky – pokoje'], ['ac', 'heating', 'Sporák / trouba'], ['dc', 'dcLed', 'LED pásky 24 V']]);
  mk('Podružný rozvaděč – garáž', '+RG', [['ac', 'light', 'Osvětlení garáže'], ['ac', 'socket', 'Zásuvky garáž / dílna'], ['ac', 'ev', 'Wallbox EV']]);
  WS.active = 0;
}
function setActive(i, tab = 'AC') {
  if (!WS.projects[i]) return;
  if (i !== WS.active) { syncWs(); WS.active = i; PRJ = WS.projects[i]; SELID = null; LASTDEL = null; UI.zoom = 0; recalc(); renderPalette(); status(`Aktivní projekt: ${pcode(PRJ)} ${PRJ.name}`); }
  UI.open['p:' + PRJ.id] = true;
  showTab(tab); renderAll();
}
function newProject() {
  const keep = { category: PRJ.category, supply: PRJ.supply, earth: PRJ.earth, ra: PRJ.ra, ik: PRJ.ik, zs0: PRJ.zs0, beta: PRJ.beta, mfrMode: PRJ.mfrMode, manufacturer: PRJ.manufacturer, prot: PRJ.prot };
  const n = WS.projects.length + 1;
  const p = { ...PRJ_DEF(), ...keep, name: `Projekt${n}`, code: `+R${n}` };
  syncWs(); WS.projects.push(p); setActive(WS.projects.length - 1); openDlg('__prj');
  status('Nový projekt v zakázce – zadejte název a označení, pak vložte spotřebiče z panelu Komponenty vlevo');
}
function dupProject() {
  const p = JSON.parse(JSON.stringify(PRJ)); p.id = newPid(); p.name = (PRJ.name + ' – kopie').slice(0, 80); p.code = p.code ? p.code + 'K' : '';
  p.items.forEach(it => { it.id = 'i' + Date.now().toString(36) + Math.random().toString(36).slice(2, 7); });
  syncWs(); WS.projects.splice(WS.active + 1, 0, p); setActive(WS.active + 1); status(`Projekt duplikován jako ${p.name}`);
}
function removeProject() {
  if (WS.projects.length < 2) { if (PRJ.items.length && !window.confirm(`Zakázka obsahuje jen tento projekt. Vyprázdnit projekt „${PRJ.name}“?`)) return; PRJ.items = []; PRJ.seq = 0; SELID = null; recalc(); renderAll(); return; }
  if (!window.confirm(`Odstranit projekt „${PRJ.name}“ (${PRJ.items.length} spotřebičů) ze zakázky?`)) return;
  const name = PRJ.name; WS.projects.splice(WS.active, 1); WS.active = Math.max(0, WS.active - 1); PRJ = WS.projects[WS.active]; SELID = null; LASTDEL = null; recalc(); renderPalette(); showTab('AC'); renderAll(); status(`Projekt ${name} odstraněn ze zakázky`);
}
function moveProject(d) {
  const i = WS.active, j = i + d; if (j < 0 || j >= WS.projects.length) return;
  [WS.projects[i], WS.projects[j]] = [WS.projects[j], WS.projects[i]]; WS.active = j; syncWs(); renderTree();
}
function newWs() {
  if (!window.confirm('Založit novou prázdnou zakázku? Neuložené změny aktuální zakázky budou ztraceny (uložte ji nejprve tlačítkem Uložit zakázku).')) return;
  const keep = { category: PRJ.category, supply: PRJ.supply, earth: PRJ.earth, ra: PRJ.ra, ik: PRJ.ik, zs0: PRJ.zs0, beta: PRJ.beta, mfrMode: PRJ.mfrMode, manufacturer: PRJ.manufacturer, prot: PRJ.prot };
  WS = WS_DEF(); PRJ = { ...PRJ_DEF(), ...keep, code: '+R1' }; WS.projects = [PRJ]; WS.active = 0; SELID = null; UI.zoom = 0;
  recalc(); renderPalette(); showTab('AC'); renderAll(); openDlg('__ws'); status('Nová zakázka – zadejte název, projekty přidáte tlačítkem Nový projekt');
}
const wsName = () => (WS.name || 'zakazka').replace(/[\\/:*?"<>|]+/g, '_');
const download = (name, txt, type) => { const a = document.createElement('a'); a.href = URL.createObjectURL(new Blob([txt], { type })); a.download = name; a.click(); setTimeout(() => URL.revokeObjectURL(a.href), 2000); };
async function saveFileAny(name, txt, kind) {
  if (API) return API.saveFile(name, txt, kind);
  download(name, kind === 'json' ? txt : '﻿' + txt, kind === 'json' ? 'application/json' : 'text/csv'); return name;
}
async function saveWs() {
  syncWs();
  const txt = JSON.stringify({ app: 'konfigurator-jisteni', ver: APP_VER, type: 'zakazka', saved: new Date().toISOString(), ws: WS }, null, 1);
  try { const p = await saveFileAny(`${wsName()}.kjz`, txt, 'json'); if (p) status(`Zakázka uložena (${nProj(WS.projects.length)}): ${p}`); } catch (e) { status('Zakázku nelze uložit: ' + e.message); }
}
async function saveProject() {
  const txt = JSON.stringify({ app: 'konfigurator-jisteni', ver: APP_VER, type: 'projekt', saved: new Date().toISOString(), prj: PRJ }, null, 1);
  try { const p = await saveFileAny(`${safeName()}.kjp`, txt, 'json'); if (p) status('Projekt exportován: ' + p); } catch (e) { status('Projekt nelze uložit: ' + e.message); }
}
async function pickJson() {
  if (API) return API.openFile('json');
  const i = document.createElement('input'); i.type = 'file'; i.accept = '.kjz,.kjp,.json'; i.click(); await new Promise(r => { i.onchange = r; });
  const fl = i.files[0]; return fl ? { name: fl.name, text: await fl.text() } : null;
}
/* Otevřít: .kjz nahradí zakázku, .kjp (projekt) se přidá jako další projekt do zakázky */
async function openAny(asImport) {
  const f = await pickJson(); if (!f) return;
  try {
    const o = JSON.parse(f.text);
    if (o.ws && Array.isArray(o.ws.projects) && !asImport) {
      const prev = [WS, PRJ]; STORE.ws = o.ws; WS = null;
      try { wsInit(); } catch (e) { [WS, PRJ] = prev; throw e; }
      SELID = null; UI.zoom = 0; recalc(); renderPalette(); showTab('AC'); renderAll(); status(`Otevřena zakázka ${WS.name} (${nProj(WS.projects.length)})`); return;
    }
    const list = o.ws && Array.isArray(o.ws.projects) ? o.ws.projects : [o.prj || o];
    if (!list.every(p => p && Array.isArray(p.items))) throw new Error('soubor neobsahuje projekt ani zakázku konfigurátoru');
    syncWs(); const cur = PRJ;
    list.forEach(p => { loadPrj(p); if (WS.projects.some(x => x.id === PRJ.id)) PRJ.id = newPid(); WS.projects.push(PRJ); });
    PRJ = cur; setActive(WS.projects.length - 1);
    status(`Do zakázky přidán${list.length > 1 ? 'o ' + nProj(list.length) : ' projekt ' + PRJ.name} (${f.name})`);
  } catch (e) { status('Soubor nelze otevřít: ' + e.message); }
}

const safeName = () => (PRJ.name || 'projekt').replace(/[\\/:*?"<>|]+/g, '_');
const csvNum = v => String(v).replace('.', ',');
async function exportBom() {
  const ws = bomScope() === 'ws', A = ws ? wsAgg() : bomAgg();
  if (!A.rows.length) { status('Kusovník je prázdný'); return; }
  const pc = ws ? A.per.map(x => x.code) : [];
  const head = ['Poz.', 'Množství celkem', 'Jednotka', ...pc, 'Popis', 'Výrobce', 'Typové číslo', 'Objednací číslo', 'Cena/j. s DPH [Kč]', 'Celkem s DPH [Kč]', 'Stav ceny', 'BMK', 'Zdroj ceny'];
  const lines = [head].concat(A.rows.map(a => [a.pos, csvNum(a.q), a.unit, ...(ws ? a.qp.map(v => v ? csvNum(v) : '') : []), a.desc, a.m, a.code, a.ord, a.pr.vat != null ? a.pr.vat.toFixed(2).replace('.', ',') : '', a.pr.vat != null ? (a.pr.vat * a.q).toFixed(2).replace('.', ',') : '', a.pr.st, a.bmks.join(', '), a.pr.src ? a.pr.src.url || a.pr.src.src || '' : '']));
  if (ws) lines.unshift([`Zakázka: ${WS.name}`], ['Projekty: ' + A.per.map(x => `${x.code} = ${x.p.name}`).join('; ')], []);
  const csv = lines.map(l => l.map(v => `"${String(v).replace(/"/g, '""')}"`).join(';')).join('\r\n');
  const name = ws ? `kusovnik-zakazka-${wsName()}.csv` : `kusovnik-${safeName()}.csv`;
  try { const p = await saveFileAny(name, csv, 'csv'); if (p) status('Kusovník uložen: ' + p); } catch (e) { status('Kusovník nelze uložit: ' + e.message); }
}
const PRINT_NOTE = `Ceny jsou veřejné maloobchodní s DPH ${VAT * 100} %; * = cena odhadnuta z podobného výrobku stejného výrobce – ověřte v aktuálním ceníku. „Obecná položka“ = parametry dle výpočtu, výrobce a typ doplňte. Kódy označené v aplikaci jako „obj. klíč“ jsou sestaveny z objednacího klíče výrobce a je nutné je před objednáním ověřit. Hlavní jistič je orientační (Ib·β, bez posouzení selektivity). Výpočty: ČSN 33 2000-4-41, -4-43, -5-52, ČSN 33 2000-7-712, IEC 62548, ČSN EN 50618. Vytvořeno aplikací Konfigurátor jištění a kabeláže.`;
const prCell = a => a.pr.vat != null ? czk(a.pr.vat) + (a.pr.st === 'odhad' ? ' *' : '') : '—';
const totLine = A => A.missing ? `Známé položky celkem s DPH: <b>${czk(A.known)}</b> (${A.missing} položek bez ceny)` : `Celkem bez DPH: <b>${czk(A.known / (1 + VAT))}</b> · s DPH: <b>${czk(A.known)}</b>`;
function buildPrint() {
  const ws = bomScope() === 'ws', d = new Date().toLocaleDateString('cs-CZ');
  if (!ws) {
    const A = bomAgg(), sup = NET[PRJ.supply];
    $('printArea').innerHTML = `<h1>Kusovník – ${esc(PRJ.name)}</h1>
    <div class="meta"><div>Zakázka: <b>${esc(WS.name)}</b></div><div>Datum: <b>${d}</b></div><div>Označení: <b>${esc(pcode(PRJ))}</b></div><div>Instalace: <b>${PRJ.category === 'domestic' ? 'domovní' : 'průmyslová'}</b></div><div>Napájení: <b>${esc(sup.short)}</b></div><div>Spotřebičů: <b>${SUM.ac.length} AC · ${SUM.dc.length} DC · ${SUM.pvs.length} FV</b></div><div>Hlavní jistič (orient.): <b>${mainTxt(PRJ, SUM)}</b></div><div>Stav návrhu: <b>${SUM.bad.length ? SUM.bad.length + ' spotřebičů nevyhovuje' : 'vše vyhovuje'}</b></div></div>
    <table><thead><tr><th class="r">Poz.</th><th class="r">Množství</th><th>Popis</th><th>Výrobce</th><th>Typové číslo</th><th>Obj. číslo</th><th class="r">Cena/j. s DPH</th><th class="r">Celkem s DPH</th><th>BMK</th></tr></thead><tbody>${A.rows.map(a => `<tr><td class="r">${a.pos}</td><td class="r">${qty(a)}</td><td>${esc(a.desc)}</td><td>${esc(a.m)}</td><td class="c">${esc(a.code)}</td><td class="c">${esc(a.ord)}</td><td class="r">${prCell(a)}</td><td class="r">${a.pr.vat != null ? czk(a.pr.vat * a.q) : '—'}</td><td>${esc(a.bmks.join(', '))}</td></tr>`).join('')}</tbody></table>
    <div class="tot">${totLine(A)}</div><p class="pn">${PRINT_NOTE}</p>`;
    return A;
  }
  const A = wsAgg(), S = wsSummaryRows(A.per), cols = A.per.length <= 6;
  $('printArea').innerHTML = `<h1>Souhrnný kusovník zakázky – ${esc(WS.name)}</h1>
  <div class="meta"><div>Datum: <b>${d}</b></div>${WS.customer ? `<div>Zákazník: <b>${esc(WS.customer)}</b></div>` : ''}${WS.site ? `<div>Místo: <b>${esc(WS.site)}</b></div>` : ''}<div>Projektů: <b>${A.per.length}</b></div><div>Položek: <b>${A.rows.length}</b></div><div>Stav návrhu: <b>${S.some(s => s.bad) ? S.reduce((a, s) => a + s.bad, 0) + ' spotřebičů nevyhovuje' : 'vše vyhovuje'}</b></div></div>
  <h2>Projekty zakázky</h2>
  <table class="sm"><thead><tr><th>Ozn.</th><th>Projekt</th><th>Instalace</th><th>Napájení</th><th>Spotřebiče</th><th>Hl. jistič</th><th>Stav</th><th class="r">Známé ceny s DPH</th></tr></thead><tbody>${S.map(s => `<tr><td class="c">${esc(s.code)}</td><td>${esc(s.name)}</td><td>${s.cat}</td><td>${esc(s.sup)}</td><td>${s.n}</td><td class="nw">${s.main}</td><td class="nw">${s.state}</td><td class="r">${czk(s.price)}${s.miss ? ` (${s.miss} bez ceny)` : ''}</td></tr>`).join('')}</tbody></table>
  <h2>Souhrnný kusovník</h2>
  <table><thead><tr><th class="r">Poz.</th><th class="r">Celkem</th>${cols ? A.per.map(x => `<th class="r">${esc(x.code)}</th>`).join('') : ''}<th>Popis</th><th>Výrobce</th><th>Typové číslo</th><th>Obj. číslo</th><th class="r">Cena/j.</th><th class="r">Celkem s DPH</th></tr></thead><tbody>${A.rows.map(a => `<tr><td class="r">${a.pos}</td><td class="r">${qty(a)}</td>${cols ? a.qp.map(v => `<td class="r">${v ? (a.unit === 'm' ? fmt(v, 0) : v) : ''}</td>`).join('') : ''}<td>${esc(a.desc)}</td><td>${esc(a.m)}</td><td class="c">${esc(a.code)}</td><td class="c">${esc(a.ord)}</td><td class="r">${prCell(a)}</td><td class="r">${a.pr.vat != null ? czk(a.pr.vat * a.q) : '—'}</td></tr>`).join('')}</tbody></table>
  <div class="tot">${totLine(A)}</div><p class="pn">Sloupce ${A.per.map(x => `<b>${esc(x.code)}</b> = ${esc(x.p.name)}`).join(', ')} udávají množství v jednotlivých projektech${cols ? '' : ' (při více než 6 projektech jsou rozpisy v exportu CSV)'}. ${PRINT_NOTE}</p>`;
  return A;
}
const bomEmpty = () => bomScope() === 'ws' ? !WS.projects.some(p => p.items.length) : !PRJ.items.length;
async function doPrint() {
  if (!SUM || bomEmpty()) { status('Kusovník je prázdný – není co tisknout'); return; }
  buildPrint();
  if (API && API.print) { const r = await API.print(); status(r === true ? (API.mobile ? 'Otevřen tiskový dialog Androidu' : 'Kusovník odeslán na tiskárnu') : 'Tisk zrušen' + (typeof r === 'string' && r !== 'cancelled' ? ' – ' + r : '')); }
  else window.print();
}
async function doPdf() {
  if (!SUM || bomEmpty()) { status('Kusovník je prázdný'); return; }
  buildPrint();
  const nm = bomScope() === 'ws' ? `kusovnik-zakazka-${wsName()}.pdf` : `kusovnik-${safeName()}.pdf`;
  if (API && API.printPdf) { try { const p = await API.printPdf(nm); if (p) status('Kusovník do PDF: ' + p); } catch (e) { status('PDF nelze uložit: ' + e.message); } }
  else window.print();
}

/* ================= projektové soubory ================= */
function loadPrj(p) {
  const base = PRJ_DEF();
  PRJ = { ...base, ...p, items: [] };
  if (!PRJ.id || typeof PRJ.id !== 'string') PRJ.id = newPid();
  PRJ.code = String(PRJ.code || '').slice(0, 20); PRJ.note = String(PRJ.note || '').slice(0, 200);
  // v1.5 a starší: síť IT byla napájecí soustavou „3f230“ (bez PE)
  if (PRJ.supply === '3f230') { PRJ.supply = '3f230PE'; if (!p.earth) PRJ.earth = 'IT'; }
  if (!NET[PRJ.supply]) PRJ.supply = base.supply;
  if (!EARTH[PRJ.earth]) PRJ.earth = base.earth;
  PRJ.ra = Number.isFinite(+PRJ.ra) && +PRJ.ra >= 0 ? +PRJ.ra : base.ra;
  if (!['domestic', 'industrial'].includes(PRJ.category)) PRJ.category = base.category;
  PRJ.name = String(PRJ.name || base.name).slice(0, 80);
  (Array.isArray(p.items) ? p.items : []).forEach(x => {
    if (!x || !['ac', 'dc', 'pv'].includes(x.kind)) return;
    const type = x.kind === 'ac' ? (LOAD[x.loadType] ? x.loadType : 'general') : x.kind === 'dc' ? (DCT[x.dcType] ? x.dcType : 'dcGeneric') : 'pv';
    const it = { ...itemDefaults(x.kind, type), ...x, type, name: String(x.name || '').slice(0, 80) };
    if (x.kind === 'ac') it.loadType = type; if (x.kind === 'dc') it.dcType = type;
    if (!it.id) it.id = 'i' + Math.random().toString(36).slice(2, 10);
    it.x = +it.x || 0; it.y = +it.y || 0;
    PRJ.items.push(it);
  });
  PRJ.seq = Math.max(+PRJ.seq || 0, ...PRJ.items.map(x => +x.num || 0));
  PRJ.items.forEach(it => { if (!it.num) it.num = ++PRJ.seq; if (!it.name) it.name = labelOf(it); if (!it.x) autoPlace(it); });
}

/* ================= dialog vlastností ================= */
let DLG = null;
function fieldHtml(c, s) {
  if (c.show && !c.show(s)) return '';
  const id = 'd_' + c.k, help = c.hf ? c.hf(s) : c.h, dis = c.dis && c.dis(s) ? ' disabled' : '';
  if (c.t === 'chk') return `<div class="pgr w"><label class="chkr"><input type="checkbox" data-k="${c.k}"${s[c.k] ? ' checked' : ''}><span>${esc(c.l)}${help ? `<small>${esc(help)}</small>` : ''}</span></label></div>`;
  let el;
  if (c.t === 'rad') el = `<div class="rad" role="radiogroup" aria-label="${esc(c.l)}"${c.col ? ' style="flex-direction:column;padding:3px 8px"' : ''}>${c.o(s).map(([v, t]) => `<label><input type="radio" name="${id}" data-k="${c.k}" value="${esc(v)}"${String(v) === String(s[c.k]) ? ' checked' : ''}>${esc(t)}</label>`).join('')}</div>`;
  else if (c.t === 'sel') el = `<select id="${id}" data-k="${c.k}"${dis}>${c.o(s).map(([v, t]) => `<option value="${esc(v)}"${String(v) === String(s[c.k]) ? ' selected' : ''}>${esc(t)}</option>`).join('')}</select>`;
  else if (c.t === 'txt') el = `<input type="text" id="${id}" data-k="${c.k}" maxlength="80" value="${esc(s[c.k])}">`;
  else el = `<input type="number" inputmode="decimal" id="${id}" data-k="${c.k}" value="${esc(s[c.k])}"${['step', 'min', 'max'].map(a => c[a] != null ? ` ${a}="${c[a]}"` : '').join('')}${dis}>`;
  return `<div class="pgr${c.col ? ' w' : ''}${dis ? ' dis' : ''}">${c.t === 'rad' ? `<span class="lab">${esc(c.l)}</span>` : `<label for="${id}">${esc(c.l)}</label>`}${el}${help ? `<small>${esc(help)}</small>` : ''}</div>`;
}
function openDlg(id) {
  const kind = id === '__prj' ? 'prj' : id === '__ws' ? 'ws' : null, src = kind === 'prj' ? PRJ : kind === 'ws' ? WS : byId(id); if (!src) return;
  const draft = JSON.parse(JSON.stringify(kind ? { ...src, items: [], projects: [] } : src));
  DLG = { id, kind: kind || src.kind, draft, tab: 0, cat: 'all' };
  renderDlg(); $('dlg').hidden = false;
  if (!document.documentElement.classList.contains('mobile')) setTimeout(() => { const f = $('dlgBody').querySelector('input:not([type=radio]),select'); if (f) f.focus(); }, 0);
}
// karty dialogu podle ElektroCAD (FunctionDialog): první karta nese název kategorie funkce, další Artikly a Výsledky
const XTABS = ['Artikly', 'Výsledky'];
const TAB0 = { ac: 'Spotřebič AC', dc: 'Spotřebič DC', pv: 'Fotovoltaický systém', prj: 'Projekt', ws: 'Zakázka' };
const isItemDlg = () => DLG && !['prj', 'ws'].includes(DLG.kind);
const dlgSecs = () => FORMS[DLG.kind].map((t, i) => [t, i]).filter(([, i]) => DLG.cat === 'all' || +DLG.cat === i);
const shownSig = () => DLG.tab === 0 ? dlgSecs().map(([t]) => t.f.filter(c => !c.show || c.show(DLG.draft)).map(c => c.k).join()).join('|') : 'x' + DLG.tab;
const KIND_TXT = { ac: 'Spotřebič AC', dc: 'Spotřebič DC', pv: 'Fotovoltaický systém' };
function dlgTitle() { const d = DLG.draft; return DLG.kind === 'prj' ? `Vlastnosti (projekt): ${pcode(PRJ)} ${d.name}` : DLG.kind === 'ws' ? `Vlastnosti (zakázka): ${d.name}` : `Vlastnosti (komponenty): ${KIND_TXT[DLG.kind]}`; }
// záhlaví karty: dvě stejně široká pole s popiskem nad polem (ElektroCAD cr01_05 / cr02_02)
const hField = (l, v) => `<div class="field"><label class="field-label">${esc(l)}</label><input class="input" type="text" readonly value="${esc(v)}"></div>`;
function dlgHead() {
  const d = DLG.draft;
  if (DLG.kind === 'ws') return hField('Projektů', WS.projects.length) + hField('Spotřebičů', WS.projects.reduce((a, p) => a + p.items.length, 0));
  if (DLG.kind === 'prj') return hField('Zakázka', WS.name) + hField('Pořadí v zakázce', `${WS.active + 1} / ${WS.projects.length}`);
  const pg = pageOf(d), full = `=${pg}${pcode(PRJ)}${bmkOf(d)}`;
  return hField('Zobrazené BMK', bmkOf(d)) + hField('Úplné BMK', full) + hField('Popis funkce', labelOf(d)) + hField('Strana', pg === 'AC' ? `=${pg}${pcode(PRJ)}/1  Hlavní rozvod AC` : `=${pg}${pcode(PRJ)}/2  Rozvod DC`);
}
function dlgExtra() {
  let ev; try { ev = evalItem(JSON.parse(JSON.stringify(DLG.draft))); } catch (e) { return `<div class="empty">Výpočet selhal: ${esc(e.message)}</div>`; }
  if (DLG.tab === 1) {
    const L = ev.bom || [];
    return `<table class="grid"><thead><tr><th>BMK</th><th class="r">Množství</th><th>Popis</th><th>Výrobce</th><th>Typové číslo</th><th>Obj. číslo</th><th class="r">Cena/j. s DPH</th></tr></thead><tbody>${L.map(l => `<tr><td class="c">${esc(l.bmk)}</td><td class="r num">${l.unit === 'm' ? fmt(l.q, 0) + ' m' : l.q + ' ks'}</td><td>${esc(l.desc)}</td><td>${esc(l.m)}</td><td class="c">${esc(l.code)}</td><td class="c">${esc(l.ord)}</td><td class="r num">${czk(l.pr.vat)}</td></tr>`).join('') || '<tr><td colspan="7" class="empty">Žádné artikly.</td></tr>'}</tbody></table><p class="pnote">Artikly odpovídají aktuálnímu návrhu (automatická nebo ruční volba přístrojů). Ruční volbu přístroje provedete v panelu Vyhodnocení vpravo.</p>`;
  }
  return `<div class="pg">${ev.kpis || ''}</div>${ev.meters ? `<div class="meters">${ev.meters}</div>` : ''}${shortMsgs(ev.msgs || [])}`;
}
function renderDlg() {
  const F = FORMS[DLG.kind], d = DLG.draft, tabs = [TAB0[DLG.kind]].concat(isItemDlg() ? XTABS : []);
  $('dlgTitle').textContent = dlgTitle();
  $('dlgTabs').innerHTML = tabs.map((t, i) => `<button class="tab${i === DLG.tab ? ' is-active' : ''}" role="tab" data-dtab="${i}" aria-selected="${i === DLG.tab}">${esc(t)}</button>`).join('');
  const props = DLG.tab === 0;
  $('dlgHead').hidden = !props; $('dlgProps').hidden = !props; $('dlgExtra').hidden = props;
  if (props) {
    $('dlgHead').innerHTML = dlgHead();
    $('dlgCat').innerHTML = `<option value="all">Všechny kategorie</option>` + F.map((t, i) => `<option value="${i}"${String(i) === String(DLG.cat) ? ' selected' : ''}>${esc(t.t)}</option>`).join('');
    const all = DLG.cat === 'all';
    $('dlgBody').innerHTML = `<div class="property-table-head" role="row"><span role="columnheader">Vlastnost</span><span role="columnheader">Hodnota</span></div>` +
      dlgSecs().map(([t]) => (all ? `<div class="pgc" role="row">${esc(t.t)}</div>` : '') + t.f.map(c => fieldHtml(c, d)).join('')).join('');
  } else $('dlgExtra').innerHTML = dlgExtra();
  DLG.sig = shownSig(); dlgInfo();
}
function dlgInfo() {
  const d = DLG.draft;
  if (DLG.kind === 'prj') { $('dlgInfo').textContent = `${netFor(d.supply, d.earth).short} · ${d.category === 'domestic' ? 'domovní' : 'průmyslová'} instalace`; return; }
  if (DLG.kind === 'ws') { $('dlgInfo').textContent = nProj(WS.projects.length); return; }
  try { const ev = evalItem(JSON.parse(JSON.stringify(d))), sh = ev.short || {}; $('dlgInfo').textContent = `Ib ${fmt(ev.ib, 1)} A · ${sh.prot} · ${sh.cab}${sh.du != null ? ' · ΔU ' + fmt(sh.du) + ' %' : ''} · ${ev.pass ? 'vyhovuje' : 'nevyhovuje'}`; }
  catch (e) { $('dlgInfo').textContent = ''; }
}
function dlgSet(k, el) {
  const d = DLG.draft, c = FORMS[DLG.kind].flatMap(t => t.f).find(x => x.k === k); if (!c) return false;
  let v;
  if (c.t === 'chk') v = el.checked;
  else if (c.t === 'num') { if (el.value === '' || isNaN(+el.value)) return false; v = +el.value; }
  else v = k === 'grouping' ? +el.value : el.value;
  const prev = d[k]; d[k] = v;
  if (DLG.kind === 'ac') {
    if (k === 'loadType') { const L = LOAD[v]; d.tripChar = L.def; d.maxDrop = L.drop; if (L.motor && d.cosphi > .9) d.cosphi = .85; if (!L.motor && d.cosphi < .9) d.cosphi = .95; if (LOAD[prev] && d.name === LOAD[prev].label) d.name = L.label; }
    if (['network', 'prot', 'loadType', 'tripChar'].includes(k)) { d.selBr = ''; d.selRcd = ''; }
    if (['network', 'cableFamily'].includes(k)) d.selCab = '';
    normItem(d);
  }
  if (DLG.kind === 'dc') {
    if (k === 'U') d.selBr = '';
    if (['mat', 'ins'].includes(k)) d.selCab = '';
    if (k === 'dcType') { const t = DCT[v]; if (DCT[prev] && d.name === DCT[prev].label) d.name = t.label; Object.assign(d, { U: t.U, power: t.power, maxDrop: t.maxDrop, selBr: '', selCab: '' }); }
  }
  if (DLG.kind === 'pv') { if (k === 'acNet') d.phase = 'auto'; if (['L', 'np', 'ns', 'isc', 'imp'].includes(k)) d.selCab = d.selCab; }
  return true;
}
function dlgApply() {
  if (!DLG) return;
  if (DLG.kind === 'prj') { const d = DLG.draft; ['name', 'code', 'note', 'category', 'supply', 'earth', 'ra', 'ik', 'zs0', 'beta', 'prot', 'mfrMode', 'manufacturer'].forEach(k => { PRJ[k] = d[k]; }); PRJ.name = String(PRJ.name || 'Projekt').slice(0, 80); PRJ.code = String(PRJ.code || '').trim().slice(0, 20); renderPalette(); }
  else if (DLG.kind === 'ws') { const d = DLG.draft; ['name', 'customer', 'site', 'note'].forEach(k => { WS[k] = String(d[k] || '').slice(0, 120); }); if (!WS.name) WS.name = 'Zakázka'; }
  else { const it = byId(DLG.id); if (!it) return; const { x, y, id, num } = it; Object.assign(it, DLG.draft, { x, y, id, num }); }
  recalc(); renderAll(); status('Vlastnosti použity – vyhodnocení přepočteno');
}
const closeDlg = () => { $('dlg').hidden = true; DLG = null; };
$('dlgBody').addEventListener('input', e => { const el = e.target.closest('[data-k]'); if (!el || !DLG) return; if (el.type === 'number' || el.type === 'text') { if (dlgSet(el.dataset.k, el)) { dlgInfo(); if (el.dataset.k === 'name') $('dlgTitle').textContent = dlgTitle(); } } });
$('dlgBody').addEventListener('change', e => { const el = e.target.closest('[data-k]'); if (!el || !DLG) return; if (!dlgSet(el.dataset.k, el)) return; if ((el.type === 'number' || el.type === 'text') && shownSig() === DLG.sig) { dlgInfo(); return; } renderDlg(); });
$('dlgTabs').addEventListener('click', e => { const b = e.target.closest('[data-dtab]'); if (!b) return; DLG.tab = +b.dataset.dtab; renderDlg(); });
$('dlgCat').addEventListener('change', e => { if (!DLG) return; DLG.cat = e.target.value; renderDlg(); });
$('dlg').addEventListener('click', e => { const b = e.target.closest('[data-dlg]'); if (!b) return; const a = b.dataset.dlg; if (a === 'apply') dlgApply(); else if (a === 'ok') { dlgApply(); closeDlg(); } else closeDlg(); });

/* ================= okna, strom, záložky ================= */
/* ikony stromu – vlastní kresba v plochém liniovém stylu (nejde o grafiku EPLAN) */
// ikony uzlů navigátoru podle ElektroCAD (navigators/NavIcons.tsx, rastr 16 × 16): projekt, aspekty struktury
// (= funkční přiřazení žlutě, + místo instalace modrou mřížkou) a stránka s červenou značkou typu
const NSVG = b => `<svg class="nav-icon" viewBox="0 0 16 16" fill="none" stroke-width="1" aria-hidden="true">${b}</svg>`;
const IC_WS = NSVG('<path d="M4.5 1.5h10v10" stroke="currentColor"/><rect x="1.5" y="4.5" width="10" height="10" stroke="currentColor"/><path d="M1.5 7.5h10M4.5 7.5v7" stroke="currentColor"/>');
const IC_PROJ = NSVG('<rect x="1.5" y="1.5" width="13" height="13" stroke="currentColor"/><path d="M1.5 5.5h13M5.5 5.5v9" stroke="currentColor"/>');
const IC_STRUCT = NSVG('<rect x="1" y="2" width="14" height="3" fill="#e8b84a"/><rect x="1" y="6.5" width="14" height="3" fill="#e8b84a"/><rect x="1" y="11" width="14" height="3" fill="#e8b84a"/>');
const IC_LOC = NSVG('<rect x="1.5" y="1.5" width="13" height="13" fill="#4f97d8" stroke="#4f97d8"/><path d="M5.8 1.5v13M10.2 1.5v13M1.5 5.8h13M1.5 10.2h13" stroke="#1d3d5c"/>');
const PGB = '<path d="M2.5 1.5h7l4 4v9h-11z" stroke="currentColor"/>';
const IC_PAGE = NSVG(PGB + '<path d="M7 7v6M9.5 7v6M12 7v6" stroke="#e53935"/>');
const IC_PAGE_DC = NSVG(PGB + '<path d="M7.5 7v6M11 7v6" stroke="#e53935"/>');
const IC_PAGE_DB = NSVG(PGB + '<path d="M7 8h5M7 10h5M7 12h5" stroke="#e53935"/>');
const TW_O = '<span class="tw"><i class="nav-chevron is-open"></i></span>', TW_C = '<span class="tw"><i class="nav-chevron"></i></span>', TW_N = '<span class="tw"></span>';
const pageIc = t => t === 'AC' ? IC_PAGE : t === 'DC' ? IC_PAGE_DC : IC_PAGE_DB;
const VIEWS = { AC: '1  Hlavní rozvod AC', DC: '2  Rozvod DC', db: 'Správa výrobků', upd: 'Aktualizace a ceníky' };
const viewLabel = t => t === 'AC' || t === 'DC' ? `=${t}${pcode(PRJ)}/${VIEWS[t]}` : VIEWS[t];
const isOpen = (k, def = true) => UI.open[k] == null ? def : !!UI.open[k];
function renderTree() {
  const q = ($('fltVal').value || '').trim().toLowerCase(), fk = $('fltKind').value;
  const okF = it => (!fk || (fk === 'bad' ? EV[it.id] && !EV[it.id].pass : it.kind === fk)) && (!q || `${bmkOf(it)} ${it.name} ${labelOf(it)}`.toLowerCase().includes(q));
  const pad = l => `style="padding-left:${4 + l * 16}px"`;
  const node = (l, key, open, ic, lab, attrs = '', cls = '', extra = '') => `<div class="tn${cls}" role="treeitem" aria-expanded="${key ? open : ''}" ${pad(l)} ${attrs}>${key ? `<span class="twb" data-tw="${key}">${open ? TW_O : TW_C}</span>` : TW_N}${ic}<span class="tl">${lab}</span>${extra}</div>`;
  const row = (it, l) => { const ev = EV[it.id]; return `<div class="tn ti${it.id === SELID ? ' on' : ''}" role="treeitem" data-pick="${it.id}" ${pad(l)}>${TW_N}${palSvg(icOf(it))}<span class="tl"><span class="c">${esc(bmkOf(it))}</span> ${esc(it.name)}</span><span class="st ${ev && ev.pass ? 'ok' : 'bad'}">${ev ? (ev.pass ? '✓' : '✕') : ''}</span></div>`; };
  let h = node(0, 'ws', isOpen('ws'), IC_WS, `<b>${esc(WS.name)}</b>`, 'data-wsn="1"', '', `<small>${WS.projects.length} proj.</small>`);
  if (isOpen('ws')) WS.projects.forEach((p, pi) => {
    const act = pi === WS.active, kp = 'p:' + p.id, op = isOpen(kp, act);
    const nAc = p.items.filter(x => pageOf(x) === 'AC').length, nDc = p.items.length - nAc;
    h += node(1, kp, op, IC_PROJ, `${esc(pcode(p, pi))}  ${esc(p.name)}`, `data-prj="${pi}"`, act ? ' tpj act' : ' tpj', act && SUM ? `<span class="st ${SUM.bad.length ? 'bad' : 'ok'}">${p.items.length ? (SUM.bad.length ? '✕' : '✓') : ''}</span>` : '');
    if (!op) return;
    [['AC', '=AC', 'Střídavý rozvod', nAc], ['DC', '=DC', 'Stejnosměrný rozvod', nDc]].forEach(([t, code, lab, n]) => {
      const ks = `s:${p.id}:${t}`, os = isOpen(ks), kg = `g:${p.id}:${t}`, og = isOpen(kg, act);
      h += node(2, ks, os, IC_STRUCT, `${code}  ${lab}`);
      if (!os) return;
      const on = act && TAB === t;
      h += node(3, act && n ? kg : '', og, pageIc(t), `${esc(VIEWS[t])} <small>(${n})</small>`, `data-ptab="${pi}:${t}"`, ' tp' + (on ? ' on' : ''));
      if (act && og) PRJ.items.filter(x => pageOf(x) === t && okF(x)).forEach(it => { h += row(it, 4); });
    });
  });
  h += node(0, 'kd', isOpen('kd'), IC_LOC, 'Kmenová data');
  if (isOpen('kd')) h += ['db', 'upd'].map(t => node(1, '', false, pageIc(t), esc(VIEWS[t]), `data-tab="${t}"`, ' tp' + (TAB === t ? ' on' : ''))).join('');
  $('tree').innerHTML = h;
  $('leftTitle').textContent = TAB === 'db' ? 'Filtr – správa výrobků' : TAB === 'upd' ? 'Nastavení' : `Zakázka – ${WS.name}`;
  const ps = $('prjSel'); if (ps) ps.innerHTML = WS.projects.map((p, i) => `<option value="${i}"${i === WS.active ? ' selected' : ''}>${esc(pcode(p, i))}  ${esc(p.name)}</option>`).join('');
}
function renderDocTabs() { $('doctabs').innerHTML = Object.keys(VIEWS).filter(t => t === 'AC' || t === 'DC' || t === TAB).map(t => `<button class="dt" role="tab" data-tab="${t}" aria-selected="${t === TAB}">${pageIc(t)}${esc(viewLabel(t))}</button>`).join(''); }
function status(t) { $('stMsg').textContent = t; }
// nástrojová lišta: souhrn projektu na tlačítku, odznak zpráv, stav přepínačů
function syncRibbon() {
  const sup = supNet();
  $('tbPrj').textContent = `${sup.short.replace(/ AC 50 Hz/, '')} · ${PRJ.category === 'domestic' ? 'domovní' : 'průmyslová'} · ${PRJ.mfrMode === 'fixed' ? PRJ.manufacturer : 'výrobce auto'}`;
  const bd = $('msgBadge'); if (SUM) { bd.textContent = SUM.err || SUM.warn || ''; bd.className = 'cnt' + (SUM.err ? '' : ' w'); bd.hidden = !(SUM.err || SUM.warn); }
  $('optDrawing').checked = UI.drawing;
  document.querySelectorAll('.tbar [data-act=msgs],.tbar [data-act=list],.tbar [data-act=bom]').forEach(b => b.classList.toggle('on', UI.bottom && UI.btab === (b.dataset.act === 'msgs' ? 'msg' : b.dataset.act)));
  document.querySelectorAll('.tbar [data-act=evalpane]').forEach(b => b.classList.toggle('on', narrow() ? $('right').classList.contains('show') : UI.right));
}
const narrow = () => window.innerWidth <= 1100;
function applyLayout() {
  $('left').hidden = !UI.nav; $('right').classList.toggle('off', !UI.right);
  const w = document.querySelector('.editor-wrap'); w.classList.toggle('nodraw', !UI.drawing); w.classList.toggle('nobottom', !UI.bottom && UI.drawing);
  $('bottom').style.height = UI.bottomH + 'px';
}
function openBottom(tab) { toEditor(); if (UI.bottom && UI.btab === tab && UI.drawing) UI.bottom = false; else { UI.bottom = true; UI.btab = tab; } applyLayout(); renderBottom(); syncRibbon(); }
function setDrawing(on) { UI.drawing = on; if (!UI.drawing && UI.btab !== 'bom') UI.btab = 'list'; toEditor(); applyLayout(); syncRibbon(); renderBottom(); if (UI.drawing) { UI.zoom = 0; drawPage(); } }
function renderAll() {
  if (TAB === 'AC' || TAB === 'DC') drawPage();
  renderRight(); renderBottom(); renderTree(); renderDocTabs(); syncRibbon();
  $('stInfo').textContent = SUM ? `${PRJ.items.length} spotřebičů · ${SUM.bad.length} nevyhovuje · ${SUM.err} chyb · ${SUM.warn} upozornění · ${$('dbInfo').textContent}` : '';
}
function update() { recalc(); renderAll(); }
function showTab(t) {
  if (!VIEWS[t]) return;
  TAB = t; const v = t === 'AC' || t === 'DC' ? 'pg' : t;
  document.querySelectorAll('[data-v]').forEach(el => { el.hidden = !el.dataset.v.split(' ').includes(v); });
  if (t === 'db') renderDb();
  if (v === 'pg') drawPage();
  renderTree(); renderDocTabs();
}
const saveUi = () => { STORE.ui = { color: UI.color, grid: UI.grid, drawing: UI.drawing, nav: UI.nav, right: UI.right, bottom: UI.bottom, bottomH: UI.bottomH, btab: UI.btab, onlyBad: UI.onlyBad, open: UI.open, bomScope: UI.bomScope }; saveStore(); };
function toEditor() { if (TAB !== 'AC' && TAB !== 'DC') showTab('AC'); }

/* ================= události ================= */
let lastPick = { id: null, t: 0 };
const isDbl = id => { const now = Date.now(), r = lastPick.id === id && now - lastPick.t < 450; lastPick = r ? { id: null, t: 0 } : { id, t: now }; return r; };
const closeMenus = except => document.querySelectorAll('.tbar .menu').forEach(m => { if (m !== except) { m.hidden = true; m.previousElementSibling.classList.remove('on'); } });
document.addEventListener('click', e => {
  const t = e.target;
  const mb = t.closest('[data-menu]'); if (mb) { const m = $('menu-' + mb.dataset.menu); closeMenus(m); m.hidden = !m.hidden; mb.classList.toggle('on', !m.hidden); return; }
  if (!t.closest('.menu .mi-c')) closeMenus();
  const tw = t.closest('[data-tw]'); if (tw) { const k = tw.dataset.tw, n = tw.closest('.tn'); UI.open[k] = !(n && n.getAttribute('aria-expanded') === 'true'); renderTree(); saveUi(); return; }
  const pj = t.closest('[data-prj]'); if (pj) { const i = +pj.dataset.prj, dbl = isDbl('prj' + i); setActive(i, TAB === 'DC' ? 'DC' : TAB === 'AC' ? 'AC' : 'AC'); if (dbl) openDlg('__prj'); return; }
  const pt = t.closest('[data-ptab]'); if (pt) { const [i, tb] = pt.dataset.ptab.split(':'); setActive(+i, tb); return; }
  const wn = t.closest('[data-wsn]'); if (wn) { if (isDbl('ws')) openDlg('__ws'); return; }
  const ia = t.closest('[data-iact]'); if (ia) { e.stopPropagation(); const id = ia.dataset.iid; if (ia.dataset.iact === 'props') openDlg(id); else if (ia.dataset.iact === 'dup') dupItem(id); else removeItem(id); return; }
  const add = t.closest('[data-add]'); if (add) { const [k, ty] = add.dataset.add.split(':'); addItem(k, ty); return; }
  const pick = t.closest('[data-pick],[data-sel]'); if (pick) { const id = pick.dataset.pick || pick.dataset.sel; if (isDbl(id)) { select(id, { page: true }); openDlg(id); } else select(id, { page: true }); return; }
  const tb = t.closest('[data-tab]'); if (tb) { showTab(tb.dataset.tab); return; }
  const bt = t.closest('[data-bt]'); if (bt) { UI.btab = bt.dataset.bt; renderBottom(); syncRibbon(); saveUi(); return; }
  const b = t.closest('[data-act]'); if (!b) return;
  const a = b.dataset.act;
  if (a === 'nav') { UI.nav = !UI.nav; applyLayout(); }
  else if (a === 'pal') { UI.nav = true; applyLayout(); $('palBody').scrollIntoView({ block: 'nearest' }); }
  else if (a === 'bclose') { UI.bottom = false; applyLayout(); syncRibbon(); }
  else if (a === 'evalpane') { if (narrow()) $('right').classList.toggle('show'); else { UI.right = !UI.right; applyLayout(); } syncRibbon(); }
  else if (a === 'prj') openDlg('__prj');
  else if (a === 'msgs' || a === 'list' || a === 'bom') openBottom(a === 'msgs' ? 'msg' : a);
  else if (a === 'print') doPrint();
  else if (a === 'pdf') doPdf();
  else if (a === 'export') exportBom();
  else if (a === 'drawing') setDrawing(!UI.drawing);
  else if (a === 'props') { if (SELID) openDlg(SELID); else status('Nejprve vyberte spotřebič ve výkresu nebo v seznamu'); }
  else if (a === 'del') { if (SELID) removeItem(SELID); else status('Nejprve vyberte spotřebič'); }
  else if (a === 'zin') { UI.zoom = Math.min((UI.zoom || 1) * 1.25, 4); drawPage(); }
  else if (a === 'zout') { UI.zoom = Math.max((UI.zoom || 1) / 1.25, .2); drawPage(); }
  else if (a === 'zfit') { UI.zoom = 0; drawPage(); }
  else if (a === 'theme-light' || a === 'theme-dark') { STORE.theme = a.slice(6); applyTheme(); }
  else if (a === 'import') { showTab('upd'); importCsv(); }
  else if (a === 'wsnew') newWs();
  else if (a === 'wsopen') openAny(false);
  else if (a === 'wssave') saveWs();
  else if (a === 'wsprops') openDlg('__ws');
  else if (a === 'prjnew') newProject();
  else if (a === 'prjdup') dupProject();
  else if (a === 'prjdel') removeProject();
  else if (a === 'prjexp') saveProject();
  else if (a === 'prjimp') openAny(true);
  else if (a === 'prjup') moveProject(-1);
  else if (a === 'prjdown') moveProject(1);
  else if (a === 'undo') { if (LASTDEL) undoDel(); else status('Není co vrátit'); }
  else if (a === 'bomws') { UI.bomScope = WS.projects.length > 1 ? 'ws' : 'prj'; UI.bottom = false; openBottom('bom'); if (WS.projects.length < 2) status('Zakázka obsahuje jediný projekt – souhrnný kusovník odpovídá kusovníku projektu'); }
  saveUi();
});
document.addEventListener('change', e => {
  const t = e.target;
  if (t.id === 'onlyBad') { UI.onlyBad = t.checked; renderBottom(); saveUi(); return; }
  if (t.name === 'bomScope') { UI.bomScope = t.value; renderBottom(); saveUi(); return; }
  if (t.id === 'prjSel') { setActive(+t.value, TAB === 'DC' ? 'DC' : 'AC'); return; }
  const sel = t.closest('[data-ov]'); if (!sel) return;
  const [id, key] = sel.dataset.ov.split(':'), it = byId(id); if (!it) return;
  it[key] = sel.value; recalc(); renderAll();
  status(sel.value ? 'Ruční volba – výsledky přepočteny pro vybraný přístroj' : 'Obnovena automatická volba');
});
window.addEventListener('resize', () => { if (!narrow()) $('right').classList.remove('show'); syncRibbon(); });
$('fltKind').addEventListener('change', renderTree); $('fltVal').addEventListener('input', renderTree);
$('cmdSearch').addEventListener('input', e => { $('fltVal').value = e.target.value; renderTree(); });
$('cmdSearch').addEventListener('keydown', e => { if (e.key !== 'Enter') return; const q = e.target.value.trim().toLowerCase(); const it = PRJ.items.find(x => `${bmkOf(x)} ${x.name} ${labelOf(x)}`.toLowerCase().includes(q)); if (it) select(it.id, { page: true }); else status('Spotřebič nenalezen'); });
$('optColor').addEventListener('change', e => { UI.color = e.target.checked; drawPage(); saveUi(); });
$('optGrid').addEventListener('change', e => { UI.grid = e.target.checked; drawPage(); saveUi(); });
$('optDrawing').addEventListener('change', e => { if (e.target.checked !== UI.drawing) { setDrawing(e.target.checked); saveUi(); } });
document.addEventListener('keydown', e => {
  if (!$('dlg').hidden) { if (e.key === 'Escape') closeDlg(); else if (e.key === 'Enter' && !['SELECT', 'BUTTON'].includes(e.target.tagName)) { e.preventDefault(); dlgApply(); closeDlg(); } return; }
  const k = e.key.toLowerCase(), inField = ['INPUT', 'SELECT', 'TEXTAREA'].includes(e.target.tagName);
  if (e.ctrlKey && k === 's') { e.preventDefault(); saveWs(); return; }
  if (e.ctrlKey && k === 'o') { e.preventDefault(); openAny(false); return; }
  if (e.ctrlKey && k === 'p') { e.preventDefault(); doPrint(); return; }
  if (inField) return;
  if (e.ctrlKey && k === 'z') { e.preventDefault(); undoDel(); return; }
  if (!SELID) return;
  const it = byId(SELID); if (!it) return;
  if (e.key === 'Delete') removeItem(SELID);
  else if (e.key === 'Enter') openDlg(SELID);
  else if (e.key === 'Escape') select(null);
  else if (e.ctrlKey && k === 'd') { e.preventDefault(); dupItem(SELID); }
  else if (e.key.startsWith('Arrow') && (TAB === 'AC' || TAB === 'DC')) {
    e.preventDefault(); const st = e.shiftKey ? 4 * GRIDU : GRIDU;
    if (e.key === 'ArrowLeft') it.x = Math.max(it.x - st, 160); if (e.key === 'ArrowRight') it.x += st;
    if (e.key === 'ArrowUp') it.y = Math.max(it.y - st, minY(pageOf(it))); if (e.key === 'ArrowDown') it.y += st;
    drawPage(); syncWs();
  }
});

/* ================= výkres: výběr, přetahování, vkládání tažením ================= */
const SVG = $('sch');
const svgPt = e => { const m = SVG.getScreenCTM(); if (!m) return { x: 0, y: 0 }; const p = SVG.createSVGPoint(); p.x = e.clientX; p.y = e.clientY; return p.matrixTransform(m.inverse()); };
let DRAG = null;
/* dotykové ovládání: 1 prst na volné ploše = posun výkresu, 2 prsty = zoom, 1 prst na spotřebiči = přesun */
const PTS = new Map(); let PINCH = null, PAN = null;
const ptDist = () => { const [a, b] = [...PTS.values()]; return Math.hypot(a.x - b.x, a.y - b.y) || 1; };
SVG.addEventListener('pointerdown', e => {
  if (e.pointerType === 'touch') {
    PTS.set(e.pointerId, { x: e.clientX, y: e.clientY });
    if (PTS.size === 2) { DRAG = null; PAN = null; PINCH = { d0: ptDist(), z0: UI.zoom || 1 }; return; }
    if (PTS.size > 2) return;
  }
  if (e.button !== 0) return;
  const g = e.target.closest('[data-id]');
  if (!g) { if (SELID) select(null); if (e.pointerType === 'touch') { PAN = { x: e.clientX, y: e.clientY, sl: ED.scrollLeft, st: ED.scrollTop }; SVG.setPointerCapture(e.pointerId); } return; }
  const id = g.dataset.id, it = byId(id); if (!it) return;
  if (isDbl(id)) { openDlg(id); return; }
  if (SELID !== id) select(id);
  const p = svgPt(e); DRAG = { id, ox: p.x - it.x, oy: p.y - it.y, moved: false };
  SVG.setPointerCapture(e.pointerId); e.preventDefault();
});
SVG.addEventListener('pointermove', e => {
  if (PTS.has(e.pointerId)) PTS.set(e.pointerId, { x: e.clientX, y: e.clientY });
  if (PINCH && PTS.size === 2) { const z = Math.min(Math.max(PINCH.z0 * ptDist() / PINCH.d0, .2), 4); if (Math.abs(z - UI.zoom) > .01) { UI.zoom = z; schedDraw(); } return; }
  if (PAN) { ED.scrollLeft = PAN.sl - (e.clientX - PAN.x); ED.scrollTop = PAN.st - (e.clientY - PAN.y); return; }
  const p = svgPt(e); $('stXY').textContent = `X: ${fmt(p.x / 4)} mm  Y: ${fmt(p.y / 4)} mm`;
  if (!DRAG) return;
  const it = byId(DRAG.id); if (!it) return;
  const nx = Math.max(snap(p.x - DRAG.ox), 160), ny = Math.max(snap(p.y - DRAG.oy), minY(pageOf(it)));
  if (nx === it.x && ny === it.y) return;
  it.x = nx; it.y = ny; DRAG.moved = true; lastPick = { id: null, t: 0 }; SVG.classList.add('drag'); schedDraw();
});
const endDrag = () => { if (!DRAG) return; const d = DRAG; DRAG = null; SVG.classList.remove('drag'); if (d.moved) { const it = byId(d.id); syncWs(); drawPage(); if (it) status(`${bmkOf(it)} přesunut na X ${fmt(it.x / 4, 0)} mm, Y ${fmt(it.y / 4, 0)} mm`); } };
const endPtr = e => { PTS.delete(e.pointerId); if (PTS.size < 2) PINCH = null; PAN = null; endDrag(); };
SVG.addEventListener('pointerup', endPtr); SVG.addEventListener('pointercancel', endPtr);
SVG.addEventListener('pointerleave', () => { if (!DRAG) $('stXY').textContent = 'X: –  Y: –'; });
document.addEventListener('dragstart', e => { const b = e.target.closest && e.target.closest('[data-add]'); if (!b) return; e.dataTransfer.setData('text/plain', 'kj:' + b.dataset.add); e.dataTransfer.effectAllowed = 'copy'; });
const ED = $('editor');
ED.addEventListener('dragover', e => { if ([...e.dataTransfer.types].includes('text/plain')) { e.preventDefault(); e.dataTransfer.dropEffect = 'copy'; $('sheet').classList.add('drop'); } });
ED.addEventListener('dragleave', e => { if (!ED.contains(e.relatedTarget)) $('sheet').classList.remove('drop'); });
ED.addEventListener('drop', e => {
  $('sheet').classList.remove('drop');
  const t = e.dataTransfer.getData('text/plain'); if (!t || !t.startsWith('kj:')) return; e.preventDefault();
  const [kind, type] = t.slice(3).split(':'), samePage = (kind === 'dc') === (TAB === 'DC');
  addItem(kind, type, samePage ? svgPt(e) : null);
});
ED.addEventListener('wheel', e => { if (!e.ctrlKey) return; e.preventDefault(); UI.zoom = Math.min(Math.max((UI.zoom || 1) * (e.deltaY < 0 ? 1.1 : 1 / 1.1), .2), 4); drawPage(); }, { passive: false });
(() => { const sp = $('split'); let y0 = 0, h0 = 0;
  const mv = e => { UI.bottomH = Math.min(Math.max(h0 - (e.clientY - y0), 60), window.innerHeight - 260); $('bottom').style.height = UI.bottomH + 'px'; };
  sp.addEventListener('pointerdown', e => { y0 = e.clientY; h0 = $('bottom').offsetHeight; sp.setPointerCapture(e.pointerId); sp.addEventListener('pointermove', mv); });
  sp.addEventListener('pointerup', () => { sp.removeEventListener('pointermove', mv); saveUi(); });
})();
const root = document.documentElement;
function applyTheme() { root.setAttribute('data-theme', STORE.theme); document.querySelectorAll('[data-act^=theme]').forEach(b => b.classList.toggle('on', b.dataset.act === 'theme-' + STORE.theme)); saveStore(); }
$('eurRate').addEventListener('input', e => { const v = +e.target.value; if (v > 0) { STORE.eurRate = v; saveStore(); update(); } });
$('dsMode').addEventListener('change', e => { STORE.dsMode = e.target.value; saveStore(); });

/* ================= start ================= */
(async () => {
  await loadStore();
  if (STORE.theme !== 'dark' && STORE.theme !== 'light') STORE.theme = 'dark';
  Object.assign(UI, STORE.ui || {}); UI.zoom = 0; if (!BT.some(b => b[0] === UI.btab)) UI.btab = 'msg';
  $('optColor').checked = UI.color; $('optGrid').checked = UI.grid;
  applyTheme(); buildDb(); fillDbMfr();
  $('eurRate').value = STORE.eurRate; $('dsMode').value = STORE.dsMode;
  $('storeInfo').textContent = API && API.mobile ? 'Nastavení, vaše ceny a rozpracovaná zakázka se ukládají do úložiště aplikace v tabletu. Online aktualizace katalogů OEZ a cen Schrack je dostupná ve verzi pro Windows.' : API ? 'Nastavení, vaše ceny, aktualizované katalogy a rozpracovaná zakázka se ukládají do profilu aplikace (%APPDATA%).' : 'Režim náhledu v prohlížeči – online funkce jsou dostupné jen v desktopové aplikaci.';
  if (STORE.log.oez) $('updOezSt').textContent = 'Naposledy aktualizováno ' + new Date(STORE.log.oez).toLocaleString('cs-CZ');
  if (STORE.log.schrack) $('updSchSt').textContent = 'Naposledy aktualizováno ' + new Date(STORE.log.schrack).toLocaleString('cs-CZ');
  wsInit(); if (!UI.open || typeof UI.open !== 'object') UI.open = {};
  document.querySelectorAll('i[data-i]').forEach(el => { el.outerHTML = icon(el.dataset.i); });
  renderPalette(); applyLayout(); recalc(); showTab('AC'); renderAll();
  // testovací rozhraní – jen při spuštění s parametrem ?selftest (automatické testy)
  if (/[?&]selftest\b/.test(location.search)) window.__KT = { NET, EARTH, LOAD, DCT, PROT, netFor, condsAc, rcdReq, evalItem, makeItem, loadPrj, recalc, drawPage, showTab, renderAll,
    get PRJ() { return PRJ; }, get EV() { return EV; }, get SUM() { return SUM; }, setPrj(o) { Object.assign(PRJ, o); }, add(kind, type) { const it = makeItem(kind, type); PRJ.items.push(it); autoPlace(it); return it; } };
  status(WS.projects.length > 1 ? `Zakázka ${WS.name}: ${nProj(WS.projects.length)} – projekt přepnete ve stromu vlevo, souhrnný kusovník: Soubor → Kusovník celé zakázky` : PRJ.items.length ? 'Připraveno – dvojklikem na spotřebič otevřete jeho vlastnosti, tažením jej přesunete' : 'Připraveno');
})();
}

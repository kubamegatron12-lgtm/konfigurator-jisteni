// Výpočetní jádro – čisté funkce bez UI.
// Zdroje tabulek: ČSN 33 2000-5-52 ed. 2 (IEC 60364-5-52) příl. B, ČSN 33 2000-4-41 ed. 3, ČSN 33 2000-4-43,
// ČSN 33 2000-7-712 ed. 2 (IEC 60364-7-712), IEC 62548, ČSN EN 50618 (H1Z2Z2-K), ČSN 33 2130 ed. 3.
'use strict';
const ENG = (() => {
  const SIZES = [1.5, 2.5, 4, 6, 10, 16, 25, 35, 50, 70, 95, 120];
  // Iz [A] Cu – tab. B.52.2 (PVC, 2 zatížené), B.52.4 (PVC, 3 zatížené), B.52.3 a B.52.5 (XLPE/EPR)
  const IZ = {
    PVC: {
      A2: { 2: [14, 18.5, 25, 32, 43, 57, 75, 92, 110, 139, 167, 192], 3: [13, 17.5, 23, 29, 39, 52, 68, 83, 99, 125, 150, 172] },
      B2: { 2: [16.5, 23, 30, 38, 52, 69, 90, 111, 133, 168, 201, 232], 3: [15, 20, 27, 34, 46, 62, 80, 99, 118, 149, 179, 206] },
      C:  { 2: [19.5, 27, 36, 46, 63, 85, 112, 138, 168, 213, 258, 299], 3: [17.5, 24, 32, 41, 57, 76, 96, 119, 144, 184, 223, 259] },
      E:  { 2: [22, 30, 40, 51, 70, 94, 119, 148, 180, 232, 282, 328], 3: [18.5, 25, 34, 43, 60, 80, 101, 126, 153, 196, 238, 276] },
      D1: { 2: [22, 29, 37, 46, 60, 78, 99, 119, 140, 173, 204, 231], 3: [18, 24, 30, 38, 50, 64, 82, 98, 116, 143, 169, 192] }
    },
    XLPE: {
      A2: { 2: [18.5, 25, 33, 42, 57, 76, 99, 121, 145, 183, 220, 253], 3: [16.5, 22, 30, 38, 51, 68, 89, 109, 130, 164, 197, 227] },
      B2: { 2: [22, 30, 40, 51, 69, 91, 119, 146, 175, 221, 265, 305], 3: [19.5, 26, 35, 44, 60, 80, 105, 128, 154, 194, 233, 268] },
      C:  { 2: [24, 33, 45, 58, 80, 107, 138, 171, 209, 269, 328, 382], 3: [22, 30, 40, 52, 71, 96, 119, 147, 179, 229, 278, 322] },
      E:  { 2: [26, 36, 49, 63, 86, 115, 149, 185, 225, 289, 352, 410], 3: [23, 32, 42, 54, 75, 100, 127, 158, 192, 246, 298, 346] },
      D1: { 2: [25, 33, 43, 53, 71, 91, 116, 139, 164, 203, 239, 271], 3: [21, 28, 36, 44, 58, 75, 96, 115, 135, 167, 197, 223] }
    }
  };
  const METHODS = {
    C: 'C – na zdi / pod omítkou bez trubky', B2: 'B2 – v trubce nebo liště na zdi', A2: 'A2 – v trubce v tepelně izolační stěně',
    E: 'E – volně ve vzduchu / perforovaný žlab', D1: 'D1 – v chráničce v zemi'
  };
  const TEMP = {
    PVC: { air: [[10, 1.22], [15, 1.17], [20, 1.12], [25, 1.06], [30, 1], [35, .94], [40, .87], [45, .79], [50, .71], [55, .61], [60, .5]],
           gnd: [[10, 1.1], [15, 1.05], [20, 1], [25, .95], [30, .89], [35, .84], [40, .77], [45, .71], [50, .63]] },
    XLPE: { air: [[10, 1.15], [15, 1.12], [20, 1.08], [25, 1.04], [30, 1], [35, .96], [40, .91], [45, .87], [50, .82], [55, .76], [60, .71], [65, .65], [70, .58]],
            gnd: [[10, 1.07], [15, 1.04], [20, 1], [25, .96], [30, .93], [35, .89], [40, .85], [45, .8], [50, .76], [55, .71], [60, .65]] }
  };
  const GROUP = { bunched: [1, .8, .7, .65, .6, .57, .54, .52, .5], tray: [1, .88, .82, .77, .75, .73, .73, .72, .72], ground: [1, .85, .75, .7, .65, .6, .57, .55, .53] };
  const RHO = { Cu: 0.0225, Al: 0.036 };           // Ω·mm²/m pro výpočet úbytku (1,25 × ρ20, příl. G)
  const AL_FACTOR = 0.78;                           // orientační poměr Iz Al/Cu – ověřte v tab. B.52 pro Al
  const MIN_S = { Cu: 1.5, Al: 16 };                // min. průřez pevného silového vedení (tab. 52.2)
  // H1Z2Z2-K dle ČSN EN 50618 tab. A.3: jeden kabel volně ve vzduchu, okolí 60 °C, vodič 120 °C
  const PV_SIZES = [1.5, 2.5, 4, 6, 10, 16, 25, 35];
  const PV_IZ = [30, 41, 55, 70, 98, 132, 176, 218];
  const GPV = [1, 2, 3, 4, 6, 8, 10, 12, 15, 16, 20, 25, 30, 32];
  const MAG = { B: 5, C: 10, D: 20 }, MAGLO = { B: 3, C: 5, D: 10 };

  const factor = (tbl, t) => { const r = tbl.find(([x]) => x >= t); return r ? r[1] : 0; };
  const kT = (ins, method, t) => factor(TEMP[ins][method === 'D1' ? 'gnd' : 'air'], t);
  const kS = (method, n) => (method === 'E' ? GROUP.tray : method === 'D1' ? GROUP.ground : GROUP.bunched)[Math.min(Math.max(n, 1), 9) - 1];

  // Dimenzování vodiče: vrací všechny průřezy s parametry a index minimálního vyhovujícího.
  // o = {ins, mat, method, loaded, temp, grouping, In, ib, L, U, ph:1|3|'dc', cos, maxDrop, minS, zs0, U0, Ia, Ulim?}
  // Ulim: mez Zs·Ia (TN: U0; IT 2. porucha: U/2 bez N, U0/2 s N – ČSN 33 2000-4-41, 411.6.4)
  function conductor(o) {
    const ins = o.ins || 'PVC', mat = o.mat || 'Cu';
    const kt = kT(ins, o.method, o.temp), ks = kS(o.method, o.grouping);
    const tbl = IZ[ins][o.method][o.loaded];
    const rows = SIZES.map((S, i) => {
      const iz = tbl[i] * (mat === 'Al' ? AL_FACTOR : 1), izk = iz * kt * ks;
      const rho = RHO[mat], cos = o.ph === 'dc' ? 1 : Math.min(Math.max(o.cos || 1, .1), 1);
      const du = (o.ph === 3 ? Math.sqrt(3) : 2) * o.ib * o.L * rho * cos * 100 / (S * o.U);
      const zs = o.zs0 != null ? o.zs0 + 2 * rho * o.L / S : null;
      const disc = zs != null && o.Ia ? zs * o.Ia <= (o.Ulim ?? o.U0) : null;
      const okMin = S >= Math.max(o.minS || 0, MIN_S[mat]);
      const ok = okMin && izk >= o.In && du <= o.maxDrop && disc !== false;
      return { S, iz, izk, du, zs, disc, okMin, ok, ik1: zs ? o.U0 / zs : null };
    });
    let idx = rows.findIndex(r => r.ok);
    if (idx < 0) idx = rows.findIndex(r => r.okMin && r.izk >= o.In && r.du <= o.maxDrop);
    return { rows, idx, kt, ks, ins, mat };
  }
  const pick = (c, up) => { if (c.idx < 0) return null; const i = Math.min(c.idx + (up ? 1 : 0), c.rows.length - 1); return { ...c.rows[i], up: up && i > c.idx, base: c.rows[c.idx] }; };

  // Doporučené typy vodičů dle norem pro daný průřez a provedení.
  function normTypes(fmt, cat) {
    const j = /G/.test(fmt), n = fmt.replace(/[GX]/i, '');
    return [
      { mat: 'Cu', ins: 'PVC', type: `CYKY-${j ? 'J' : 'O'} ${n}×S`, cls: 'třída 1 (plný) do 16 mm², nad třída 2', std: 'ČSN 34 7659-3 / HD 603', use: 'pevné uložení v budovách, pod omítku, do země' },
      { mat: 'Cu', ins: 'XLPE', type: `1-CXKH-R-${j ? 'J' : 'O'} ${n}×S`, cls: 'třída 1 / 2', std: 'ČSN EN 50575, B2ca-s1,d1,a1 (dle provedení)', use: 'únikové cesty, veřejné budovy (bezhalogenový, 90 °C)' },
      { mat: 'Cu', ins: 'PVC', type: `H05VV-F ${n}×S`, cls: 'třída 5 (jemně lanovaný)', std: 'ČSN EN 50525-2-11', use: 'pohyblivé přívody spotřebičů (do 2,5 mm²)' },
      { mat: 'Al', ins: 'PVC', type: `AYKY-${j ? 'J' : 'O'} ${n}×S`, cls: 'třída 2 (lanovaný sektorový)', std: 'ČSN 34 7659-3', use: 'napájecí vedení od 16 mm² (' + (cat === 'domestic' ? 'v bytech nevhodné' : 'průmysl, rozvody') + ')' }
    ];
  }

  // DC složka reziduálního proudu → typ RCD (ČSN EN 61008/61009, IEC 62423, IEC 62955)
  const DC_KIND = {
    none: { label: 'Bez DC složky (odporová zátěž, žárovky)', rcd: 'A', note: 'Typ AC se pro nové instalace nedoporučuje; typ A je minimální volba.' },
    pulse: { label: 'Pulzující DC (1f usměrňovač, spínaný zdroj, LED)', rcd: 'A', note: 'Typ A zachytí pulzující DC a hladkou složku do 6 mA.' },
    mixed: { label: 'Smíšené frekvence (1f frekvenční měnič, TČ, pračka)', rcd: 'F', note: 'Typ F – smíšené frekvence, hladká DC složka do 10 mA.' },
    smooth: { label: 'Hladký DC > 6 mA (3f měnič, 3f usměrňovač, FV střídač bez oddělení)', rcd: 'B', note: 'Typ B (IEC 62423) – hladké DC reziduální proudy; před ním nesmí být typ A/F.' },
    ev: { label: 'Nabíjecí stanice EV (IEC 61851)', rcd: 'A+RDC-DD', note: 'Typ A + detekce DC 6 mA (RDC-DD, IEC 62955) v wallboxu, jinak typ B.' }
  };

  // Fotovoltaický string (IEC 62548, ČSN 33 2000-7-712 ed. 2)
  function pv(p) {
    const b = p.betaVoc / 100, bv = (p.betaVmp ?? p.betaVoc) / 100;
    const vocMax = p.ns * p.voc * (1 + b * (p.tmin - 25));
    const vmpMin = p.ns * p.vmp * (1 + bv * (p.tcell - 25));
    const vmpMax = p.ns * p.vmp * (1 + bv * (p.tmin - 25));
    const iscStr = 1.25 * p.isc, iArr = p.np * iscStr;
    const pdc = p.ns * p.np * p.pmax;
    const fuseNeeded = p.np >= 3 && (p.np - 1) * iscStr > p.irm;
    const fuseMin = 1.5 * p.isc, fuseMax = Math.min(2.4 * p.isc, p.irm || 1e9);
    const fuse = fuseNeeded ? GPV.find(i => i >= fuseMin && i <= fuseMax) || null : null;
    const ta = p.tamb, kta = ta <= 60 ? 1 : Math.sqrt(Math.max(120 - ta, 0) / 60);
    const reqI = fuseNeeded ? (fuse || fuseMax) : (p.np <= 2 ? iscStr : (p.np - 1) * iscStr);
    const cab = PV_SIZES.map((S, i) => {
      const izk = PV_IZ[i] * kta * (p.grouping > 1 ? kS('E', p.grouping) : 1);
      const du = 2 * p.L * p.imp * RHO.Cu * 100 / (S * p.ns * p.vmp);
      return { S, iz: PV_IZ[i], izk, du, ok: S >= p.minS && izk >= reqI && du <= p.maxDrop };
    });
    let ci = cab.findIndex(r => r.ok); if (ci < 0) ci = cab.length - 1;
    // Hlavní DC vedení (rozvaděč stringů → střídač)
    const main = p.np > 1 ? PV_SIZES.map((S, i) => {
      const izk = PV_IZ[i] * kta, du = 2 * p.Lmain * p.np * p.imp * RHO.Cu * 100 / (S * p.ns * p.vmp);
      return { S, iz: PV_IZ[i], izk, du, ok: izk >= iArr && du <= p.maxDrop };
    }) : null;
    let mi = main ? main.findIndex(r => r.ok) : -1; if (main && mi < 0) mi = main.length - 1;
    return { vocMax, vmpMin, vmpMax, iscStr, iArr, pdc, fuseNeeded, fuse, fuseMin, fuseMax, reqI, kta, cab, ci, main, mi };
  }

  return { SIZES, IZ, METHODS, RHO, MIN_S, AL_FACTOR, PV_SIZES, PV_IZ, GPV, MAG, MAGLO, DC_KIND, kT, kS, conductor, pick, normTypes, pv };
})();
if (typeof module !== 'undefined') module.exports = ENG;

// ===== Pojistky gG (IEC 60269-1 / ČSN EN 60269-1) =====
// Smluvní tavný proud I2 = k·In: k = 2,1 (In ≤ 4 A), 1,9 (4 < In < 16 A), 1,6 (In ≥ 16 A).
// Brány tab. 3: [Imin(10 s), Imax(5 s), Imin(0,1 s), Imax(0,1 s)] pro In ≥ 16 A; pod 16 A orientační odhad.
ENG.fuse = (() => {
  const GATE = { 16: [33, 65, 85, 150], 20: [42, 85, 110, 200], 25: [52, 110, 150, 260], 32: [75, 150, 200, 350], 35: [87, 173, 230, 400], 40: [95, 190, 260, 450], 50: [125, 250, 350, 610], 63: [160, 320, 450, 820], 80: [215, 425, 610, 1100], 100: [290, 580, 820, 1450], 125: [355, 715, 1100, 1910] };
  const k2 = In => In <= 4 ? 2.1 : In < 16 ? 1.9 : 1.6;
  const gate = In => GATE[In] ? { g: GATE[In], est: In === 35 } : { g: [2.1 * In, 4.6 * In, 5.5 * In, 10 * In], est: true };
  // Ia pro požadovaný čas odpojení: 5 s = Imax(5 s); 0,4 s = log-log interpolace mezi Imax(5 s) a Imax(0,1 s)
  const Ia = (In, t) => { const { g, est } = gate(In); const v = t >= 5 ? g[1] : g[1] * Math.pow(g[3] / g[1], Math.log(5 / t) / Math.log(50)); return { Ia: v, est: est || t < 5 }; };
  return { GATE, k2, Ia };
})();

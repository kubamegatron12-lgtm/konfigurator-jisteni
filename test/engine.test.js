// Jednotkové testy výpočetního jádra (node --test). Referenční hodnoty z tabulek norem uvedených v engine.js.
const test = require('node:test');
const assert = require('node:assert/strict');
const E = require('../src/engine.js');
const near = (a, b, tol = 1e-6) => assert.ok(Math.abs(a - b) <= tol, `${a} ≠ ${b} (±${tol})`);
const base = { ins: 'PVC', mat: 'Cu', method: 'C', loaded: 2, temp: 30, grouping: 1, In: 16, ib: 10, L: 20, U: 230, ph: 1, cos: 1, maxDrop: 5, minS: 1.5, zs0: null, U0: 230, Ia: null };

test('Iz tab. B.52.2 – PVC, uložení C, 2 zatížené: 1,5 mm² = 19,5 A, 2,5 mm² = 27 A', () => {
  const c = E.conductor(base);
  near(c.rows[0].iz, 19.5); near(c.rows[1].iz, 27);
});
test('Iz tab. B.52.4 – PVC, uložení C, 3 zatížené: 4 mm² = 32 A', () => { near(E.conductor({ ...base, loaded: 3 }).rows[2].iz, 32); });
test('Korekce teploty PVC 40 °C = 0,87 a seskupení 3 obvodů = 0,7', () => { near(E.kT('PVC', 'C', 40), .87); near(E.kS('C', 3), .7); });
test('Iz,kor = Iz·kθ·kS', () => { const c = E.conductor({ ...base, temp: 40, grouping: 3 }); near(c.rows[1].izk, 27 * .87 * .7, 1e-9); });
test('Úbytek 1f: ΔU = 2·I·L·ρ·cosφ / (S·U)', () => { const c = E.conductor(base); near(c.rows[0].du, 2 * 10 * 20 * .0225 * 100 / (1.5 * 230), 1e-9); });
test('Úbytek 3f: ΔU = √3·I·L·ρ·cosφ / (S·U)', () => { const c = E.conductor({ ...base, ph: 3, U: 400, loaded: 3 }); near(c.rows[0].du, Math.sqrt(3) * 10 * 20 * .0225 * 100 / (1.5 * 400), 1e-9); });
test('Volí nejmenší průřez splňující In ≤ Iz,kor a ΔU', () => {
  const c = E.conductor({ ...base, In: 20 }); assert.equal(c.rows[c.idx].S, 2.5);
  const d = E.conductor({ ...base, In: 10, ib: 10, L: 120 }); assert.ok(d.rows[d.idx].du <= 5 && d.rows[d.idx].S > 1.5);
});
test('Minimální průřez (PEN v TN-C ≥ 10 mm²) se uplatní přes minS', () => { const c = E.conductor({ ...base, minS: 10 }); assert.equal(c.rows[c.idx].S, 10); });
test('TN: Zs = Zs0 + 2ρL/S a podmínka Zs·Ia ≤ U0', () => {
  const c = E.conductor({ ...base, zs0: .35, Ia: 5 * 16 });
  near(c.rows[0].zs, .35 + 2 * .0225 * 20 / 1.5, 1e-9);
  assert.equal(c.rows[0].disc, c.rows[0].zs * 80 <= 230);
  near(c.rows[0].ik1, 230 / c.rows[0].zs, 1e-9);
});
test('Dlouhé vedení s C-charakteristikou vynutí větší průřez kvůli odpojení', () => {
  const c = E.conductor({ ...base, zs0: .8, Ia: 10 * 16, L: 60, maxDrop: 10 });
  const r = c.rows[c.idx]; assert.ok(r.disc === true && r.zs * 160 <= 230); assert.ok(c.rows.slice(0, c.idx).some(x => x.disc === false));
});
test('IT 2. porucha: mez Ulim = U/2 je přísnější než U0', () => {
  const o = { ...base, zs0: .3, Ia: 160, L: 40, maxDrop: 10 };
  const tn = E.conductor(o), it = E.conductor({ ...o, U: 400, Ulim: 200 });
  assert.ok(it.rows[it.idx].S >= tn.rows[tn.idx].S);
  it.rows.forEach(r => assert.equal(r.disc, r.zs * 160 <= 200));
});
test('TT: bez Zs0 se podmínka odpojení nepočítá (zajišťuje RCD)', () => { const c = E.conductor({ ...base, zs0: null, Ia: 80 }); assert.ok(c.rows.every(r => r.disc === null)); });
test('Pojistky gG: k2 dle ČSN EN 60269-1 (2,1 / 1,9 / 1,6)', () => { near(E.fuse.k2(4), 2.1); near(E.fuse.k2(10), 1.9); near(E.fuse.k2(16), 1.6); });
test('Pojistky gG: Ia(5 s) = Imax brány 5 s (tab. 3), 0,4 s leží mezi 5 s a 0,1 s', () => {
  near(E.fuse.Ia(16, 5).Ia, 65); const a = E.fuse.Ia(16, .4).Ia; assert.ok(a > 65 && a < 150);
});
test('MCB: okamžitá spoušť B/C/D = 5/10/20·In (horní mez, ČSN EN 60898-1)', () => { assert.deepEqual(E.MAG, { B: 5, C: 10, D: 20 }); assert.deepEqual(E.MAGLO, { B: 3, C: 5, D: 10 }); });
test('FV: Voc,max = Ns·Voc·(1 + β·(tmin − 25)), Isc stringu 1,25·Isc', () => {
  const p = { ns: 12, np: 1, voc: 41.5, vmp: 34.5, imp: 13.05, isc: 13.9, pmax: 450, betaVoc: -.27, tmin: -20, tcell: 70, tamb: 60, irm: 25, L: 30, Lmain: 10, grouping: 1, minS: 4, maxDrop: 1 };
  const r = E.pv(p);
  near(r.vocMax, 12 * 41.5 * (1 + -.0027 * -45), 1e-9); near(r.iscStr, 1.25 * 13.9, 1e-9); assert.equal(r.fuseNeeded, false);
  const r3 = E.pv({ ...p, np: 3 }); assert.equal(r3.fuseNeeded, true); assert.ok(r3.fuse >= 1.5 * 13.9 && r3.fuse <= 25);
});
test('Normativní typy vodičů pro 3G a 5G existují', () => { assert.ok(E.normTypes('3G', 'domestic').length > 0); assert.ok(E.normTypes('5G', 'industrial').length > 0); });

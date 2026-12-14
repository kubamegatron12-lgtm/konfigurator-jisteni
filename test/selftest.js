// Maticový test aplikace v Chromiu: soustavy uzemnění × napájení × kategorie × jištění × všechny spotřebiče.
// Spuštění: node test/selftest.js   (vyžaduje Playwright s Chromiem)
const { chromium } = require('playwright');
const path = require('path');
const URL = 'file://' + path.resolve(__dirname, '../src/index.html') + '?selftest';
(async () => {
  const b = await chromium.launch(); const p = await b.newPage({ viewport: { width: 1500, height: 950 } });
  const errs = []; p.on('pageerror', e => errs.push(e.message)); p.on('console', m => { if (m.type() === 'error') errs.push(m.text()); });
  await p.goto(URL); await p.waitForFunction(() => window.__KT, null, { timeout: 15000 });
  const res = await p.evaluate(() => {
    const K = window.__KT, out = { cases: 0, fails: [], stats: {} };
    const fail = (c, t) => out.fails.push(`${c}: ${t}`);
    for (const earth of Object.keys(K.EARTH)) for (const supply of Object.keys(K.NET)) for (const category of ['domestic', 'industrial']) for (const prot of Object.keys(K.PROT)) {
      const c = `${earth}/${supply}/${category}/${prot}`;
      K.loadPrj({ name: 'T', supply, earth, category, prot, ra: 30, items: [] });
      const types = Object.entries(K.LOAD).filter(([, v]) => v.cats.includes(category)).map(([k]) => ['ac', k]);
      Object.keys(K.DCT).forEach(k => types.push(['dc', k])); types.push(['pv', 'pv']);
      types.forEach(([kind, t]) => K.add(kind, t));
      try { K.recalc(); K.showTab('AC'); K.drawPage(); K.showTab('DC'); K.drawPage(); K.showTab('AC'); K.renderAll(); } catch (e) { fail(c, 'výjimka ' + e.message); continue; }
      out.cases++;
      const svg = document.getElementById('sch').innerHTML;
      if (/NaN|undefined|Infinity/.test(svg)) fail(c, 'NaN/undefined ve výkresu');
      for (const it of K.PRJ.items) {
        const ev = K.EV[it.id], id = `${c}/${it.kind}:${it.loadType || it.dcType || 'pv'}`;
        if (!ev) { fail(id, 'chybí vyhodnocení'); continue; }
        if ((ev.msgs || []).some(m => m.t === 'Chyba výpočtu')) fail(id, 'chyba výpočtu: ' + ev.msgs[0].p);
        if (!Number.isFinite(ev.ib)) fail(id, 'Ib není číslo');
        const st = out.stats[earth] = out.stats[earth] || { pass: 0, fail: 0 }; ev.pass ? st.pass++ : st.fail++;
        if (it.kind !== 'ac' || !ev.r) continue;
        const n = K.netFor(it.network, earth), r = ev.r;
        if (earth === 'TN-C' && r.hasR) fail(id, 'RCD v TN-C');
        if (earth === 'TN-C' && n.pen && r.cab.S < 10 && ev.pass) fail(id, 'PEN < 10 mm² vyhovuje');
        if (earth === 'TN-C' && ev.req.must && ev.pass) fail(id, 'povinný RCD v TN-C vyhovuje');
        if (earth === 'TT' && !r.hasR && ev.pass) fail(id, 'TT bez RCD vyhovuje');
        if (earth === 'TT' && !ev.msgs.some(m => m.t === 'Samočinné odpojení (TT)')) fail(id, 'chybí kontrola RA·IΔn');
        if (earth === 'IT' && !ev.msgs.some(m => m.t === 'Hlídač izolace (IMD)')) fail(id, 'chybí IMD');
        if (earth === 'IT' && r.d === true && r.cab.zs * r.ia.Ia > (n.n ? n.U0 : n.U) / 2 + 1e-9) fail(id, '2. porucha IT – špatná mez');
        if (n.earth.startsWith('TN') && r.d === true && r.cab.zs * r.ia.Ia > n.U0 + 1e-9) fail(id, 'TN – Zs·Ia > U0 a přesto vyhovuje');
        if (r.cab.du > it.maxDrop + 1e-9 && ev.pass) fail(id, 'ΔU nad limit a vyhovuje');
        if (r.In < ev.ib - 1e-9 && ev.pass) fail(id, 'Ib > In a vyhovuje');
      }
      if (earth === 'TN-C-S' && K.NET[supply].n && !svg.includes('PEN → PE + N')) fail(c, 'chybí rozdělení PEN ve výkresu');
      if (earth === 'IT' && !svg.includes('IMD')) fail(c, 'chybí hlídač izolace ve výkresu');
      if (earth === 'TN-C' && K.NET[supply].n && !/>PEN</.test(svg)) fail(c, 'chybí přípojnice PEN');
    }
    // TT: příliš velký odpor zemniče musí vést k nevyhovění
    K.loadPrj({ name: 'TT', supply: '3f400NPE', earth: 'TT', category: 'domestic', prot: 'mcb', ra: 2000, items: [] }); K.add('ac', 'socket'); K.recalc();
    const e1 = K.EV[K.PRJ.items[0].id]; if (e1.pass) out.fails.push('TT RA 2000 Ω vyhovuje (RA·IΔn = 60 V > 50 V)');
    // migrace starého projektu IT (v1.5 „3f230“)
    K.loadPrj({ name: 'old', supply: '3f230', category: 'industrial', items: [] }); if (K.PRJ.earth !== 'IT' || K.PRJ.supply !== '3f230PE') out.fails.push('migrace 3f230 → IT selhala');
    return out;
  });
  console.log(`případů ${res.cases}, statistika`, JSON.stringify(res.stats));
  res.fails.slice(0, 40).forEach(f => console.log('  ✕', f));
  console.log(res.fails.length ? `NEVYHOVUJE: ${res.fails.length} chyb` : 'VŠE VYHOVUJE', errs.length ? 'chyby stránky: ' + errs.slice(0, 5).join(' | ') : '');
  await b.close(); process.exit(res.fails.length || errs.length ? 1 : 0);
})();

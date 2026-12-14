// Test uživatelského rozhraní (kompaktní prostředí v1.6) v Chromiu – klikání jako uživatel.
// Spuštění: node test/ui.test.js
const { chromium } = require('playwright');
const path = require('path');
const URL = 'file://' + path.resolve(__dirname, '../src/index.html') + '?selftest';
const results = []; const ok = (name, cond, info = '') => { results.push([name, !!cond, info]); };
(async () => {
  const b = await chromium.launch();
  const p = await b.newPage({ viewport: { width: 1600, height: 950 } });
  const errs = []; p.on('pageerror', e => errs.push(e.message)); p.on('console', m => { if (m.type() === 'error') errs.push(m.text()); });
  p.on('dialog', d => d.accept());
  await p.goto(URL); await p.waitForFunction(() => window.__KT);
  // čistý projekt
  await p.evaluate(() => { const K = window.__KT; K.loadPrj({ name: 'UI', earth: 'TN-C-S', supply: '3f400NPE', category: 'domestic', prot: 'mcb', items: [] }); K.recalc(); K.showTab('AC'); K.renderAll(); });
  ok('bez pásu karet (ribbon odstraněn)', await p.locator('.ribbon, [data-rt]').count() === 0);
  ok('nástrojová lišta je jedna a nízká', (await p.locator('.tbar').boundingBox()).height <= 48);
  ok('dolní panel je výchozí skrytý', !(await p.locator('#bottom').isVisible()));
  ok('paleta komponent vlevo', await p.locator('#left #palBody .pali').count() >= 15);
  for (const k of ['ac:motor1f', 'ac:motorDol', 'ac:socket', 'ac:boiler']) await p.click(`#palBody [data-add="${k}"]`);
  ok('vložení 4 komponent z palety', await p.locator('#sch .br').count() === 4);
  ok('motor 3f je v domovní kategorii', await p.locator('#palBody [data-add="ac:motorDol"]').count() === 1);
  // výběr a vlastnosti vpravo
  await p.click('#sch .br >> nth=2');
  ok('vyhodnocení vybraného spotřebiče vpravo', (await p.textContent('#evalBody')).includes('Zásuvkový okruh'));
  // zprávy – otevřít / zavřít
  await p.click('#tbMsgs'); ok('Zprávy otevřou dolní panel', await p.locator('#bottom').isVisible());
  await p.click('#tbMsgs'); ok('druhé klepnutí panel zavře', !(await p.locator('#bottom').isVisible()));
  await p.click('.tbar .tb-t[data-act=bom]'); ok('kusovník v dolním panelu', (await p.textContent('#bbody')).includes('Kabel'));
  await p.click('[data-act=bclose]'); ok('zavření křížkem', !(await p.locator('#bottom').isVisible()));
  // menu Soubor
  await p.click('[data-menu=file]'); ok('menu Soubor se otevře', await p.locator('#menu-file').isVisible());
  await p.click('#sch', { position: { x: 30, y: 30 } }); ok('klik mimo menu zavře', !(await p.locator('#menu-file').isVisible()));
  // vlastnosti projektu → soustava TT
  await p.click('.tbar [data-act=prj]'); await p.waitForSelector('#dlg:not([hidden])');
  ok('dialog projektu obsahuje soustavu uzemnění', await p.locator('#d_earth').count() === 1);
  await p.selectOption('#d_earth', 'TT'); await p.waitForTimeout(150);
  ok('pole RA se zobrazí jen pro TT', await p.locator('#d_ra').count() === 1);
  await p.click('[data-dlg=ok]'); await p.waitForTimeout(200);
  ok('lišta ukazuje soustavu TT', (await p.textContent('#tbPrj')).includes('TT'));
  const tt = await p.evaluate(() => { const K = window.__KT; return K.PRJ.items.map(i => ({ t: i.loadType, r: K.EV[i.id].r && K.EV[i.id].r.hasR })); });
  ok('TT: všechny vývody mají RCD', tt.every(x => x.r), JSON.stringify(tt));
  ok('výkres TT obsahuje zemnič', (await p.innerHTML('#sch')).includes('zemnič RA'));
  // TN-C přes dialog: zásuvka nevyhoví (RCD zakázán)
  await p.click('.tbar [data-act=prj]'); await p.selectOption('#d_earth', 'TN-C'); await p.click('[data-dlg=ok]'); await p.waitForTimeout(200);
  const tnc = await p.evaluate(() => { const K = window.__KT; const s = K.PRJ.items.find(i => i.loadType === 'socket'); return { pass: K.EV[s.id].pass, rcd: K.EV[s.id].r.hasR }; });
  ok('TN-C: zásuvkový okruh nevyhoví a nemá RCD', !tnc.pass && !tnc.rcd);
  ok('TN-C: odznak zpráv ukazuje chyby', await p.locator('#msgBadge:not([hidden])').count() === 1);
  // klávesnice: Delete a Ctrl+Z
  await p.click('#sch .br >> nth=0'); await p.keyboard.press('Delete');
  ok('Delete odstraní spotřebič', await p.locator('#sch .br').count() === 3);
  await p.keyboard.press('Control+z'); ok('Ctrl+Z vrátí', await p.locator('#sch .br').count() === 4);
  // dialog spotřebiče – změna výkonu
  await p.dblclick('#sch .br >> nth=1'); await p.waitForSelector('#dlg:not([hidden])');
  await p.fill('#d_power', '15'); await p.click('[data-dlg=ok]'); await p.waitForTimeout(200);
  const ib = await p.evaluate(() => { const K = window.__KT; return K.EV[K.PRJ.items[1].id].ib; });
  ok('změna výkonu motoru přepočte Ib', ib > 25, `Ib=${ib}`);
  // DC stránka a DC komponenty
  await p.click('#palBody [data-add="dc:dcCoil"]'); await p.waitForTimeout(200);
  ok('vložení DC cívky přepne na stránku DC', (await p.locator('#doctabs [aria-selected=true]').textContent()).includes('DC'));
  ok('cívka z bloku CVOBZN ve výkresu', await p.locator('#sch .br').count() === 1);
  // vypnutí výkresu (režim tabulek)
  await p.click('[data-menu=view]'); await p.click('#optDrawing'); await p.waitForTimeout(200);
  ok('bez výkresu se zobrazí tabulka', await p.locator('#bottom').isVisible() && !(await p.locator('#editor').isVisible()));
  await p.click('#optDrawing'); ok('menu Zobrazení zůstane otevřené při přepínání', await p.locator('#menu-view').isVisible());
  // správa výrobků
  await p.click('[data-menu=data]'); await p.click('#menu-data [data-tab=db]'); await p.waitForTimeout(200);
  ok('správa výrobků se otevře', await p.locator('#dbBody tr').count() > 10);
  // úzké okno (tablet): pravý panel jako překryv
  await p.setViewportSize({ width: 1024, height: 700 }); await p.click('#doctabs [data-tab=AC]'); await p.waitForTimeout(200);
  ok('tablet: pravý panel skrytý', !(await p.locator('#right').isVisible()));
  await p.click('.tbar .tb-ev'); ok('tablet: tlačítko Vyhodnocení jej zobrazí', await p.locator('#right').isVisible());
  results.forEach(([n, r, i]) => console.log(`${r ? '  ✓' : '  ✕'} ${n}${i && !r ? ' – ' + i : ''}`));
  const bad = results.filter(r => !r[1]).length;
  console.log(bad ? `NEVYHOVUJE ${bad} z ${results.length}` : `VŠE VYHOVUJE (${results.length} kontrol)`, errs.length ? 'chyby stránky: ' + errs.join(' | ') : '');
  await b.close(); process.exit(bad || errs.length ? 1 : 0);
})();

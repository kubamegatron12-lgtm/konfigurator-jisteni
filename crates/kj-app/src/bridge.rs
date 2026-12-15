//! Most mezi stránkou a Rustem: delegované události (jako `document.addEventListener` ve verzi 1.6)
//! se posílají do Rustu zprávami `dioxus.send({...})`.

pub const JS: &str = r#"
const S = o => dioxus.send(o);
const $ = id => document.getElementById(id);
const closeMenus = except => document.querySelectorAll('.tbar .menu').forEach(m => { if (m !== except) { m.hidden = true; m.previousElementSibling.classList.remove('on'); } });
const CLICK = ['tw', 'prj', 'ptab', 'wsn', 'iact', 'add', 'pick', 'sel', 'tab', 'bt', 'act', 'dtab', 'dlg'];
document.addEventListener('click', e => {
  const t = e.target;
  const mb = t.closest('[data-menu]');
  if (mb) { const m = $('menu-' + mb.dataset.menu); closeMenus(m); m.hidden = !m.hidden; mb.classList.toggle('on', !m.hidden); return; }
  if (!t.closest('.menu .mi-c')) closeMenus();
  const a = t.closest('a[href]');
  if (a) { e.preventDefault(); if (/^https?:/.test(a.href)) S({ t: 'click', k: 'ext', v: a.href }); return; }
  const ds = t.closest('[data-ds]');
  if (ds) { ds.disabled = true; setTimeout(() => { ds.disabled = false; }, 1500); S({ t: 'click', k: 'ds', v: ds.dataset.ds, x: { schrack: ds.dataset.schrack || '' } }); return; }
  const lv = t.closest('[data-live]');
  if (lv) { lv.disabled = true; lv.textContent = 'Načítám…'; S({ t: 'click', k: 'live', v: lv.dataset.live }); return; }
  const ed = t.closest('[data-edit]');
  if (ed) { S({ t: 'click', k: 'edit', v: ed.dataset.edit }); setTimeout(() => { const i = document.querySelector('input.pe'); if (i) i.focus(); }, 60); return; }
  const ok = t.closest('[data-peok]');
  if (ok) { const i = document.querySelector('input.pe'); S({ t: 'price', code: ok.dataset.peok, v: i ? i.value : '' }); return; }
  if (t.closest('label.rcheck,.seg,input[type=radio],input[type=checkbox]') && !t.closest('[data-act]')) return;
  for (const k of CLICK) {
    const el = t.closest('[data-' + k + ']');
    if (!el) continue;
    if (k === 'iact') e.stopPropagation();
    const x = {};
    if (k === 'tw') { const n = el.closest('.tn'); x.exp = n ? n.getAttribute('aria-expanded') : ''; }
    if (k === 'iact') x.iid = el.dataset.iid;
    S({ t: 'click', k, v: el.dataset[k], x });
    return;
  }
});
const val = el => el.type === 'checkbox' ? el.checked : el.value;
document.addEventListener('change', e => {
  const t = e.target;
  if (t.closest('#dlg')) {
    if (t.id === 'dlgCat') { S({ t: 'dlgcat', v: t.value }); return; }
    const el = t.closest('[data-k]'); if (el) S({ t: 'dchange', k: el.dataset.k, v: String(el.value), c: !!el.checked, ty: el.type });
    return;
  }
  if (t.classList.contains('pe')) return;
  if (t.dataset.ov) { S({ t: 'ov', ov: t.dataset.ov, v: t.value }); return; }
  if (t.name === 'bomScope') { S({ t: 'chg', id: 'bomScope', v: t.value }); return; }
  if (t.id) S({ t: 'chg', id: t.id, v: val(t) });
});
document.addEventListener('input', e => {
  const t = e.target;
  if (t.closest('#dlg')) {
    const el = t.closest('[data-k]');
    if (el && (el.type === 'number' || el.type === 'text')) S({ t: 'dinput', k: el.dataset.k, v: String(el.value) });
    return;
  }
  if (t.id && t.tagName === 'INPUT') S({ t: 'inp', id: t.id, v: t.value });
});
document.addEventListener('keydown', e => {
  const t = e.target, tag = t.tagName, k = (e.key || '').toLowerCase(), app = $('app');
  if (t.classList && t.classList.contains('pe')) {
    if (e.key === 'Enter') S({ t: 'price', code: t.dataset.code, v: t.value });
    if (e.key === 'Escape') S({ t: 'price', code: '', v: '' });
    return;
  }
  if (t.id === 'cmdSearch' && e.key === 'Enter') { S({ t: 'search', v: t.value }); return; }
  if (!$('dlg').hidden) {
    if (e.key === 'Escape') S({ t: 'key', key: 'Escape' });
    else if (e.key === 'Enter' && !['SELECT', 'BUTTON'].includes(tag)) { e.preventDefault(); S({ t: 'key', key: 'Enter' }); }
    return;
  }
  const inField = ['INPUT', 'SELECT', 'TEXTAREA'].includes(tag);
  if (e.ctrlKey && ['s', 'o', 'p'].includes(k)) { e.preventDefault(); S({ t: 'key', key: k, ctrl: true }); return; }
  if (inField) return;
  if (e.ctrlKey && k === 'z') { e.preventDefault(); S({ t: 'key', key: 'z', ctrl: true }); return; }
  if (!app || !app.dataset.hassel) return;
  if (['Delete', 'Enter', 'Escape'].includes(e.key)) S({ t: 'key', key: e.key });
  else if (e.ctrlKey && k === 'd') { e.preventDefault(); S({ t: 'key', key: 'd', ctrl: true }); }
  else if (e.key.startsWith('Arrow') && app.dataset.haspg) { e.preventDefault(); S({ t: 'key', key: e.key, shift: e.shiftKey }); }
});
/* výkres: výběr a přetahování */
const svgPt = e => { const svg = $('sch'); const m = svg && svg.getScreenCTM(); if (!m) return { x: 0, y: 0 }; const p = svg.createSVGPoint(); p.x = e.clientX; p.y = e.clientY; return p.matrixTransform(m.inverse()); };
const nf = v => v.toLocaleString('cs-CZ', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
let DRAG = false, pend = null, raf = 0;
document.addEventListener('pointerdown', e => {
  const svg = $('sch');
  if (e.target.id === 'split') {
    const sp = e.target, b = $('bottom'), y0 = e.clientY, h0 = b.offsetHeight; let last = h0;
    sp.setPointerCapture(e.pointerId);
    const mv = ev => { last = Math.min(Math.max(h0 - (ev.clientY - y0), 60), window.innerHeight - 260); b.style.height = last + 'px'; };
    sp.addEventListener('pointermove', mv);
    sp.addEventListener('pointerup', () => { sp.removeEventListener('pointermove', mv); S({ t: 'splitH', h: last }); }, { once: true });
    return;
  }
  if (!svg || !svg.contains(e.target) || e.button !== 0) return;
  const g = e.target.closest('[data-id]'), p = svgPt(e);
  S({ t: 'pdown', id: g ? g.dataset.id : null, x: p.x, y: p.y });
  if (g) { DRAG = true; svg.setPointerCapture(e.pointerId); e.preventDefault(); }
});
document.addEventListener('pointermove', e => {
  const svg = $('sch'); if (!svg) return;
  if (!DRAG && !svg.contains(e.target)) return;
  const p = svgPt(e), xy = $('stXY');
  if (xy) xy.textContent = `X: ${nf(p.x / 4)} mm  Y: ${nf(p.y / 4)} mm`;
  if (!DRAG) return;
  pend = p;
  if (!raf) raf = requestAnimationFrame(() => { raf = 0; if (pend) { S({ t: 'pmove', x: pend.x, y: pend.y }); pend = null; } });
});
const endDrag = () => { if (!DRAG) return; DRAG = false; if (pend) { S({ t: 'pmove', x: pend.x, y: pend.y }); pend = null; } S({ t: 'pup' }); };
document.addEventListener('pointerup', endDrag);
document.addEventListener('pointercancel', endDrag);
document.addEventListener('pointerout', e => { const svg = $('sch'); if (!DRAG && svg && e.target === svg && !svg.contains(e.relatedTarget)) { const xy = $('stXY'); if (xy) xy.textContent = 'X: –  Y: –'; } });
/* paleta: vkládání tažením */
document.addEventListener('dragstart', e => { const b = e.target.closest && e.target.closest('[data-add]'); if (!b) return; e.dataTransfer.setData('text/plain', 'kj:' + b.dataset.add); e.dataTransfer.effectAllowed = 'copy'; });
document.addEventListener('dragover', e => { const ed = e.target.closest && e.target.closest('#editor'); if (!ed) return; if ([...e.dataTransfer.types].includes('text/plain')) { e.preventDefault(); e.dataTransfer.dropEffect = 'copy'; $('sheet').classList.add('drop'); } });
document.addEventListener('dragleave', e => { const ed = $('editor'); if (ed && !ed.contains(e.relatedTarget)) $('sheet').classList.remove('drop'); });
document.addEventListener('drop', e => {
  const ed = e.target.closest && e.target.closest('#editor'); if (!ed) return;
  $('sheet').classList.remove('drop');
  const t = e.dataTransfer.getData('text/plain'); if (!t || !t.startsWith('kj:')) return; e.preventDefault();
  const p = svgPt(e); S({ t: 'drop', add: t.slice(3), x: p.x, y: p.y });
});
document.addEventListener('wheel', e => { if (!e.ctrlKey || !(e.target.closest && e.target.closest('#editor'))) return; e.preventDefault(); S({ t: 'wheel', up: e.deltaY < 0 }); }, { passive: false });
/* rozměry */
const size = () => { const ed = $('editor'); S({ t: 'size', narrow: window.innerWidth <= 1100, ew: ed ? ed.clientWidth : 0 }); };
window.addEventListener('resize', size);
if (window.ResizeObserver) { const ro = new ResizeObserver(() => size()); const tryObs = () => { const ed = $('editor'); if (ed) ro.observe(ed); else setTimeout(tryObs, 50); }; tryObs(); }
size();
S({ t: 'ready' });
"#;

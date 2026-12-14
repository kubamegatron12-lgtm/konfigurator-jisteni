// Parser oficiálních katalogových listů OEZ Minia (PDF) -> položky databáze.
// Používá pdf.js; hledá dvojice „typové označení  OEZ:číslo“ v textu stránky.
const path = require('path');

const SERIES = {
  LTE: { url: 'https://www.oez.cz/zbozi-prilohy/150926_LTE-MI01-2024-CZ.pdf', icn: 6 },
  LTN: { url: 'https://www.oez.cz/zbozi-prilohy/151349_LTN-MI01-2024-CZ.pdf', icn: 10 },
  LTP: { url: 'https://www.oez.cz/zbozi-prilohy/150928_LTP-MI01-2024-CZ.pdf', icn: 6 },
  LFE: { url: 'https://www.oez.cz/zbozi-prilohy/150923_LFE-MI01-2024-CZ.pdf', icn: 6 },
  OLE: { url: 'https://www.oez.cz/zbozi-prilohy/141059_OLE_MI01-2022-CZ.pdf', icn: 6 },
  OLI: { url: 'https://www.oez.cz/zbozi-prilohy/150968_OLI-MI01-2024-CZ.pdf', icn: 10 }
};

let pdfjsP = null;
function pdfjs() {
  if (!pdfjsP) pdfjsP = import('pdfjs-dist/legacy/build/pdf.mjs');
  return pdfjsP;
}

async function pdfText(buf) {
  const lib = await pdfjs();
  const doc = await lib.getDocument({ data: new Uint8Array(buf), useSystemFonts: true, isEvalSupported: false }).promise;
  let out = '';
  for (let i = 1; i <= doc.numPages; i++) {
    const page = await doc.getPage(i);
    const tc = await page.getTextContent();
    out += tc.items.map(it => it.str).join(' ') + '\n';
  }
  await doc.destroy();
  return out.replace(/\s+/g, ' ');
}

function parseText(ser, text) {
  const icn = SERIES[ser].icn, doc = SERIES[ser].url;
  const mcb = [], rcd = [], seen = new Set();
  const re = new RegExp('\\b(' + ser + '-[0-9A-Z,-]+?)\\s+OEZ:\\s?(\\d{5})', 'g');
  let m;
  while ((m = re.exec(text))) {
    const t = m[1], ord = 'OEZ:' + m[2];
    if (seen.has(t)) continue; seen.add(t);
    let x;
    if ((x = t.match(/^LTN-UC-([0-9,]+)([BCZ])-(1|2)$/))) {
      mcb.push({ m: 'OEZ', s: 'LTN-UC', code: t, ord, In: +x[1].replace(',', '.'), ch: x[2], p: x[3], icn: 10, dc: x[3] === '1' ? 220 : 440, ver: 'katalog', doc, price: null });
    } else if ((x = t.match(new RegExp('^' + ser + '-([0-9,]+)([BCDKZ])-(1|1N|3|3N)$')))) {
      mcb.push({ m: 'OEZ', s: ser, code: t, ord, In: +x[1].replace(',', '.'), ch: x[2], p: x[3], icn, ver: 'katalog', doc, price: null });
    } else if ((x = t.match(/^LFE-(\d+)-(2|4)-030(A|AC|F|B)$/))) {
      rcd.push({ m: 'OEZ', s: 'LFE', kind: 'RCCB', code: t, ord, In: +x[1], p: x[2], t: x[3], icn: 6, ver: 'katalog', doc, price: null });
    } else if ((x = t.match(/^(OLE|OLI)-(\d+)([BC])-1N-030(A|AC|F)(-K)?$/))) {
      rcd.push({ m: 'OEZ', s: x[1], kind: 'RCBO', code: t, ord, In: +x[2], ch: x[3], p: '1N', t: x[4], icn, ver: 'katalog', doc, price: null });
    }
  }
  return { mcb, rcd };
}

module.exports = { SERIES, pdfText, parseText };

// electron-builder afterPack: vloží ikonu a informace o verzi do .exe aplikace (čistý JS – resedit, bez Wine/rcedit).
// Ostatní prostředky souboru (včetně kontroly integrity app.asar) zůstávají beze změny.
const fs = require('fs');
const path = require('path');
const PE = require('pe-library');
const ResEdit = require('resedit');

exports.default = async function afterPack(ctx) {
  if (ctx.electronPlatformName !== 'win32') return;
  const info = ctx.packager.appInfo;
  const exe = path.join(ctx.appOutDir, `${info.productFilename}.exe`);
  const exeData = PE.NtExecutable.from(fs.readFileSync(exe), { ignoreCert: true });
  const res = PE.NtExecutableResource.from(exeData);
  const ico = ResEdit.Data.IconFile.from(fs.readFileSync(path.join(__dirname, 'icon.ico')));
  // Electron má hlavní ikonu ve skupině 1
  const groups = ResEdit.Resource.IconGroupEntry.fromEntries(res.entries);
  const gid = groups.length ? groups[0].id : 1, lang = groups.length ? groups[0].lang : 1033;
  ResEdit.Resource.IconGroupEntry.replaceIconsForResource(res.entries, gid, lang, ico.icons.map(i => i.data));
  const vi = ResEdit.Resource.VersionInfo.fromEntries(res.entries)[0] || ResEdit.Resource.VersionInfo.createEmpty();
  const [a, b, c] = info.version.split('.').map(Number);
  vi.setFileVersion(a, b, c, 0, 1033); vi.setProductVersion(a, b, c, 0, 1033);
  vi.setStringValues({ lang: 1033, codepage: 1200 }, {
    FileDescription: info.productName, ProductName: info.productName, CompanyName: 'Konfigurátor',
    FileVersion: info.version, ProductVersion: info.version, OriginalFilename: `${info.productFilename}.exe`,
    InternalName: 'konfigurator-jisteni', LegalCopyright: `© ${new Date().getFullYear()}`
  });
  vi.outputToResourceEntries(res.entries);
  res.outputResource(exeData);
  fs.writeFileSync(exe, Buffer.from(exeData.generate()));
  console.log('  • afterPack: ikona a údaje o verzi vloženy do', path.basename(exe));
};

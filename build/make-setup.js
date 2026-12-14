// Sestaví instalátor dist/Konfigurator-jisteni-<verze>-setup.exe z dist/win-unpacked pomocí NSIS (build/installer.nsi).
// Pozn.: na Linuxu musí makensis běžet s UTF-8 locale (jinak spadne na názvech souborů s diakritikou).
// makensis se hledá v proměnné MAKENSIS, v cache electron-builderu (Linux/macOS/Windows) nebo v PATH.
const fs = require('fs');
const os = require('os');
const path = require('path');
const { execFileSync } = require('child_process');

const root = path.resolve(__dirname, '..');
const pkg = require(path.join(root, 'package.json'));
const src = path.join(root, 'dist', 'win-unpacked');
if (!fs.existsSync(path.join(src, `${pkg.productName}.exe`))) { console.error('Chybí dist/win-unpacked – nejprve spusťte electron-builder --win dir (npm run dist).'); process.exit(1); }

function findNsis() {
  if (process.env.MAKENSIS) return { bin: process.env.MAKENSIS, dir: process.env.NSISDIR };
  const caches = [process.env.ELECTRON_BUILDER_CACHE, path.join(os.homedir(), '.cache', 'electron-builder'), path.join(os.homedir(), 'Library', 'Caches', 'electron-builder'), process.env.LOCALAPPDATA && path.join(process.env.LOCALAPPDATA, 'electron-builder', 'Cache')].filter(Boolean);
  for (const c of caches) {
    const n = path.join(c, 'nsis'); if (!fs.existsSync(n)) continue;
    for (const d of fs.readdirSync(n).filter(x => /^nsis-\d/.test(x)).sort().reverse()) {
      const dir = path.join(n, d), bin = process.platform === 'win32' ? path.join(dir, 'makensis.exe') : path.join(dir, process.platform === 'darwin' ? 'mac' : 'linux', 'makensis');
      if (fs.existsSync(bin)) return { bin, dir };
    }
  }
  return { bin: 'makensis' };
}
const { bin, dir } = findNsis();
const out = path.join(root, 'dist', `Konfigurator-jisteni-${pkg.version}-setup.exe`);
const v4 = (pkg.version.split('.').concat(['0', '0', '0'])).slice(0, 4).join('.');
const args = ['-V2', '-INPUTCHARSET', 'UTF8', `-DVERSION=${pkg.version}`, `-DVERSION4=${v4}`, `-DSRC=${src}`, `-DOUT=${out}`, `-DICON=${path.join(__dirname, 'icon.ico')}`, path.join(__dirname, 'installer.nsi')];
console.log(`  • NSIS: ${bin}`);
execFileSync(bin, args, { stdio: 'inherit', env: { ...process.env, ...(dir ? { NSISDIR: dir } : {}), ...(process.platform !== 'win32' ? { LC_ALL: 'C.UTF-8' } : {}) } });
console.log(`  • instalátor: ${path.relative(root, out)} (${(fs.statSync(out).size / 1048576).toFixed(1)} MB)`);

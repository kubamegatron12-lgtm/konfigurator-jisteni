const { contextBridge, ipcRenderer } = require('electron');
contextBridge.exposeInMainWorld('api', {
  desktop: true,
  loadStore: () => ipcRenderer.invoke('store:load'),
  saveStore: d => ipcRenderer.invoke('store:save', d),
  refreshOez: () => ipcRenderer.invoke('oez:refresh'),
  schrackItem: it => ipcRenderer.invoke('schrack:item', it),
  schrackDatasheets: url => ipcRenderer.invoke('ds:schrack', url),
  openDatasheet: (url, inApp) => ipcRenderer.invoke('ds:open', url, inApp),
  openExternal: url => ipcRenderer.invoke('open:external', url),
  saveFile: (name, content, kind) => ipcRenderer.invoke('file:save', name, content, kind),
  openFile: kind => ipcRenderer.invoke('file:open', kind),
  printPdf: name => ipcRenderer.invoke('print:pdf', name),
  print: () => ipcRenderer.invoke('print:dialog'),
  onProgress: cb => ipcRenderer.on('progress', (_e, msg) => cb(msg))
});

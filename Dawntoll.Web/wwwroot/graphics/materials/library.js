import { inspectSource, readSource } from './source.js';
import { readSaved, savePack } from './storage.js';

const changes = new EventTarget();
const preference = 'dawntoll-materials-enabled';
let enabled = false;
try { enabled = localStorage.getItem(preference) === 'true'; } catch { }
let pack, savedPack, hosted, server, started;

function notify() { changes.dispatchEvent(new Event('change')); }
export function subscribe(callback) {
  const update = () => callback(pack, enabled);
  changes.addEventListener('change', update);
  update();
  return () => changes.removeEventListener('change', update);
}

function selectPack() {
  const next = server?.pack && hosted?.pack ? { ...hosted.pack, ...server.pack } : server?.pack ?? hosted?.pack ?? savedPack;
  if (!next || next === pack) return;
  const names = Object.keys(next);
  if (pack && names.length === Object.keys(pack).length &&
      names.every(name => pack[name] === next[name] || next[name].id && pack[name]?.id === next[name].id)) return;
  pack = next;
  notify();
  if (next !== savedPack) {
    savedPack = next;
    savePack(next).catch(() => {});
  }
}

async function load(source) {
  if (!enabled || !source?.descriptor || source.pack || source.download) return;
  const request = new AbortController();
  source.download = request;
  const timeout = setTimeout(() => request.abort(), 60000);
  try {
    const result = await readSource(source.descriptor, request.signal);
    if (source.download !== request || request.signal.aborted) return;
    source.pack = result;
    selectPack();
  } catch { }
  finally {
    clearTimeout(timeout);
    if (source.download === request) source.download = null;
  }
}

function cancelDownload(source) {
  source?.download?.abort();
  if (source) source.download = null;
}

function discover(address) {
  const probe = new AbortController();
  const source = { address, probe };
  const timeout = setTimeout(() => probe.abort(), 15000);
  inspectSource(address, probe.signal).then(descriptor => {
    if (probe.signal.aborted) return;
    source.descriptor = descriptor;
    notify();
    load(source);
  }).catch(() => {}).finally(() => clearTimeout(timeout));
  return source;
}

function start() {
  if (started) return;
  started = true;
  readSaved().then(saved => {
    if (!pack && saved) { savedPack = saved; selectPack(); }
  }).catch(() => {});
  hosted = discover(new URL('resources/', document.baseURI));
}

export function useResourceServer(address) {
  start();
  if (address === server?.address) return;
  server?.probe.abort();
  cancelDownload(server);
  server = address ? discover(address) : null;
  selectPack();
  notify();
}

class MaterialSwitch extends HTMLElement {
  connectedCallback() {
    start();
    const label = document.createElement('label');
    const input = document.createElement('input');
    input.type = 'checkbox';
    input.setAttribute('role', 'switch');
    input.addEventListener('change', () => {
      enabled = input.checked;
      try { localStorage.setItem(preference, String(enabled)); } catch { }
      notify();
      for (const source of [hosted, server]) {
        if (enabled) load(source);
        else cancelDownload(source);
      }
    });
    label.append(input, 'Текстуры');
    this.replaceChildren(label);
    this.unsubscribe = subscribe((available, active) => {
      this.hidden = !(available || hosted?.descriptor || server?.descriptor);
      input.checked = active;
    });
  }
  disconnectedCallback() { this.unsubscribe?.(); }
}
customElements.define('material-switch', MaterialSwitch);

import { readSource } from './source.js';
import { readSaved, savePack } from './storage.js';

const changes = new EventTarget();
const preference = 'dawntoll-materials-enabled';
let enabled = true;
try { enabled = localStorage.getItem(preference) !== 'false'; } catch { }
let pack, hostedPack, serverPack, savedPack, server, serverRequest, started;

function notify() { changes.dispatchEvent(new Event('change')); }
export function subscribe(callback) {
  const update = () => callback(pack, enabled);
  changes.addEventListener('change', update);
  update();
  return () => changes.removeEventListener('change', update);
}

function selectPack() {
  const next = serverPack && hostedPack ? { ...hostedPack, ...serverPack } : serverPack ?? hostedPack ?? savedPack;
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

async function discover(address, request) {
  const timeout = setTimeout(() => request.abort(), 60000);
  try {
    return await readSource(address, request.signal);
  } catch { return null; }
  finally { clearTimeout(timeout); }
}

function start() {
  if (started) return;
  started = true;
  readSaved().then(saved => {
    if (!pack && saved) { savedPack = saved; selectPack(); }
  }).catch(() => {});
  discover(new URL('resources/', document.baseURI), new AbortController()).then(found => {
    hostedPack = found;
    selectPack();
  });
}

export function useResourceServer(address) {
  start();
  if (address === server) return;
  server = address;
  serverRequest?.abort();
  serverPack = null;
  selectPack();
  if (!address) return;
  const request = serverRequest = new AbortController();
  discover(address, request).then(found => {
    if (request !== serverRequest) return;
    serverPack = found;
    selectPack();
  });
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
    });
    label.append(input, 'Текстуры');
    this.replaceChildren(label);
    this.unsubscribe = subscribe((available, active) => {
      this.hidden = !available;
      input.checked = active;
    });
  }
  disconnectedCallback() { this.unsubscribe?.(); }
}
customElements.define('material-switch', MaterialSwitch);

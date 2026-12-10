export const slots = ['ground', 'cliff', 'wood', 'bark', 'metal', 'rust', 'masonry', 'fabric', 'foliage', 'roof', 'ballast', 'snow', 'skin', 'face', 'walkerface', 'workwear', 'leather'];
const formats = ['webp', 'jpg', 'png'];

async function fetchFile(url, signal) {
  const response = await fetch(url, { signal, credentials: 'omit', referrerPolicy: 'no-referrer' });
  if (response.status === 404 || response.status === 410) return null;
  if (!response.ok) throw Error('Resource request failed');
  return response;
}

async function readMap(base, slot, map, catalog, signal) {
  for (const ext of formats) {
    const path = slot + '/' + map + '.' + ext;
    if (catalog && !catalog.has(path)) continue;
    const response = await fetchFile(new URL(path, base), signal);
    if (!response || response.headers.get('Content-Type')?.includes('text/html')) continue;
    const blob = await response.blob();
    if (!blob.size || blob.size > 32 * 1024 * 1024) continue;
    try {
      const bitmap = await createImageBitmap(blob, { resizeWidth: 1, resizeHeight: 1 });
      bitmap.close();
      return blob;
    } catch { }
  }
  return null;
}

export async function readSource(base, signal) {
  const index = await fetchFile(new URL('catalog.json', base), signal);
  let catalog;
  if (index && !index.headers.get('Content-Type')?.includes('text/html')) {
    const paths = await index.json();
    if (!Array.isArray(paths)) throw Error('Invalid material catalog');
    catalog = new Set(paths);
  }
  const result = {};
  const pending = [...slots, 'sky'].values();
  async function loadSlots() {
    for (const slot of pending) {
      const color = await readMap(base, slot, 'color', catalog, signal);
      if (!color) continue;
      const [normal, roughness] = slot === 'sky' ? [null, null] :
        await Promise.all(['normal', 'roughness'].map(map => readMap(base, slot, map, catalog, signal)));
      const maps = { color, normal, roughness };
      if (globalThis.crypto?.subtle) {
        const ids = await Promise.all(Object.values(maps).map(async blob => {
          if (!blob) return '';
          const hash = await crypto.subtle.digest('SHA-256', await blob.arrayBuffer());
          return Array.from(new Uint8Array(hash), byte => byte.toString(16).padStart(2, '0')).join('');
        }));
        maps.id = ids.join('.');
      }
      result[slot] = maps;
    }
  }
  await Promise.all([loadSlots(), loadSlots(), loadSlots()]);
  return Object.keys(result).length ? result : null;
}

export const slots = ['ground', 'cliff', 'wood', 'bark', 'metal', 'rust', 'masonry', 'fabric', 'foliage', 'roof'];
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
  const pending = slots.values();
  async function loadSlots() {
    for (const slot of pending) {
      const color = await readMap(base, slot, 'color', catalog, signal);
      if (!color) continue;
      const [normal, roughness] = await Promise.all(['normal', 'roughness'].map(map => readMap(base, slot, map, catalog, signal)));
      result[slot] = { color, normal, roughness };
    }
  }
  await Promise.all([loadSlots(), loadSlots(), loadSlots()]);
  return Object.keys(result).length ? result : null;
}

let database;

function openArchive() {
  if (database) return database;
  const name = 'dawntoll:' + new URL('.', document.baseURI).pathname + ':worlds';
  database = new Promise((resolve, reject) => {
    const request = indexedDB.open(name, 1);
    request.onupgradeneeded = () => {
      request.result.createObjectStore('worlds');
      request.result.createObjectStore('catalog', {keyPath: 'key'});
    };
    request.onsuccess = () => {
      const db = request.result;
      db.onversionchange = () => { db.close(); database = null; };
      resolve(db);
    };
    request.onerror = () => { database = null; reject(request.error); };
  });
  return database;
}

async function read(store, select) {
  const db = await openArchive();
  return new Promise((resolve, reject) => {
    const request = select(db.transaction(store).objectStore(store));
    request.onsuccess = () => resolve(request.result ?? null);
    request.onerror = () => reject(request.error);
  });
}

export function listWorlds() { return read('catalog', store => store.getAll()); }
export function readWorld(key) { return read('worlds', store => store.get(key)); }

export async function saveWorld(entry, json, previousSolo) {
  const db = await openArchive();
  await new Promise((resolve, reject) => {
    const tx = db.transaction(['worlds', 'catalog'], 'readwrite');
    const catalog = tx.objectStore('catalog');
    let conflict;
    const request = catalog.get(entry.key);
    request.onsuccess = () => {
      const old = request.result;
      if (entry.solo && old && old.crew !== entry.crew && old.crew !== previousSolo) {
        conflict = new Error('В другой вкладке уже начат новый одиночный рейс.');
        tx.abort();
        return;
      }
      if (old?.crew === entry.crew && (old.lost || old.tick > entry.tick)) return;
      tx.objectStore('worlds').put(json, entry.key);
      catalog.put(entry);
    };
    tx.oncomplete = resolve;
    tx.onabort = () => reject(conflict ?? tx.error ?? new Error('Сохранение прервано.'));
  });
}

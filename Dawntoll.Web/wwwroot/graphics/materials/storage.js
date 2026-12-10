let database;
function open() {
  return database ??= new Promise((resolve, reject) => {
    const request = indexedDB.open('dawntoll-materials', 1);
    request.onupgradeneeded = () => request.result.createObjectStore('packs');
    request.onsuccess = () => resolve(request.result);
    request.onerror = () => reject(request.error);
  });
}

export async function readSaved() {
  const db = await open();
  return new Promise((resolve, reject) => {
    const request = db.transaction('packs').objectStore('packs').get('current');
    request.onsuccess = () => resolve(request.result);
    request.onerror = () => reject(request.error);
  });
}

export async function savePack(pack) {
  const db = await open();
  return new Promise((resolve, reject) => {
    const tx = db.transaction('packs', 'readwrite');
    tx.oncomplete = resolve;
    tx.onabort = () => reject(tx.error);
    tx.objectStore('packs').put(pack, 'current');
  });
}

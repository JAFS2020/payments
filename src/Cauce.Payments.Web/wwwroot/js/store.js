/** Small key-value stores. Everything saved together is saved, or nothing is. */

export function memoryStore() {
  const items = new Map();
  return {
    get: async (key) => items.get(key),
    putAll: async (pairs) => pairs.forEach(([key, value]) => items.set(key, value)),
    remove: async (key) => void items.delete(key),
    clear: async () => items.clear(),
    all: async (prefix) =>
      [...items].filter(([key]) => key.startsWith(prefix)).map(([, value]) => value),
  };
}

/** Survives a reload or a power cut. Falls back to memory when storage is blocked. */
export async function deviceStore(name) {
  try {
    const database = await new Promise((resolve, reject) => {
      const request = indexedDB.open(name, 1);
      request.onupgradeneeded = () => request.result.createObjectStore('items');
      request.onsuccess = () => resolve(request.result);
      request.onerror = () => reject(request.error);
    });
    const run = (mode, work) =>
      new Promise((resolve, reject) => {
        const transaction = database.transaction('items', mode);
        const request = work(transaction.objectStore('items'));
        transaction.oncomplete = () => resolve(request?.result);
        transaction.onerror = transaction.onabort = () => reject(transaction.error);
      });
    return {
      get: (key) => run('readonly', (items) => items.get(key)),
      putAll: (pairs) =>
        run('readwrite', (items) => void pairs.forEach(([key, value]) => items.put(value, key))),
      remove: (key) => run('readwrite', (items) => items.delete(key)),
      clear: () => run('readwrite', (items) => items.clear()),
      all: (prefix) =>
        run('readonly', (items) => items.getAll(IDBKeyRange.bound(prefix, `${prefix}\uffff`))),
    };
  } catch {
    return memoryStore();
  }
}

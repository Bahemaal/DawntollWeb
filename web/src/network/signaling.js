import { ConnectionError } from './connection-error.js';

const MAX_SIZE = 24000;

export async function encodeSignal(description, sessionId) {
  const payload = new TextEncoder().encode(JSON.stringify({ v: 1, sessionId, type: description.type, sdp: description.sdp }));
  const compressed = await new Response(new Blob([payload]).stream().pipeThrough(new CompressionStream('deflate-raw'))).arrayBuffer();
  const token = btoa(String.fromCharCode(...new Uint8Array(compressed))).replaceAll('+', '-').replaceAll('/', '_').replaceAll('=', '');
  return `${description.type === 'offer' ? 'invite' : 'answer'}=${token}`;
}

export async function decodeSignal(input, expectedType) {
  let token = input.trim();
  if (token.length > MAX_SIZE) throw new ConnectionError('SIGNAL_TOO_LARGE', 'Ссылка слишком длинная. Скопируйте её заново из Dawntoll.');
  if (token.includes('#')) {
    try { token = new URL(token).hash.slice(1); }
    catch { throw new ConnectionError('SIGNAL_URL_INVALID', 'Адрес ссылки повреждён. Вставьте полную ссылку из Dawntoll.'); }
  }
  const prefix = token.match(/^(invite|answer)=/);
  if (prefix) token = token.slice(prefix[0].length);
  if (!/^[\w-]+$/.test(token)) throw new ConnectionError('SIGNAL_FORMAT_INVALID', 'Вставьте ссылку приглашения (#invite=) или ответа (#answer=) целиком.');
  let signal;
  try {
    const bytes = Uint8Array.from(atob(token.replaceAll('-', '+').replaceAll('_', '/')), c => c.charCodeAt(0));
    const reader = new Blob([bytes]).stream().pipeThrough(new DecompressionStream('deflate-raw')).getReader();
    let text = '';
    const decoder = new TextDecoder();
    while (true) {
      const { done, value } = await reader.read();
      if (done) break;
      text += decoder.decode(value, { stream: true });
      if (text.length > MAX_SIZE) { await reader.cancel(); throw new Error(); }
    }
    signal = JSON.parse(text);
  } catch {
    throw new ConnectionError('SIGNAL_CORRUPT', 'Данные ссылки повреждены или обрезаны. Попросите отправить ссылку целиком.');
  }
  if (signal?.v !== 1) throw new ConnectionError('SIGNAL_VERSION', 'Версия ссылки не поддерживается. Обновите сайт у обоих участников и создайте новое приглашение.');
  if (!['offer', 'answer'].includes(signal.type) || typeof signal.sdp !== 'string' || !signal.sdp || !/^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(signal.sessionId)) throw new ConnectionError('SIGNAL_DATA_INVALID', 'В ссылке отсутствуют необходимые данные соединения. Создайте её заново.');
  if (prefix && (prefix[1] === 'invite' ? 'offer' : 'answer') !== signal.type) throw new ConnectionError('SIGNAL_LABEL_MISMATCH', 'Метка ссылки не соответствует её содержимому. Не меняйте #invite= и #answer= вручную.');
  if (expectedType && signal.type !== expectedType) {
    throw new ConnectionError('SIGNAL_WRONG_TYPE', expectedType === 'answer' ? 'Это приглашение хоста. Здесь нужен ответ гостя (#answer=).' : 'Это ответ гостя. Здесь нужно приглашение хоста (#invite=).');
  }
  return signal;
}

export function signalLink(token, location = globalThis.location) {
  return `${location.origin}${location.pathname}#${token}`;
}

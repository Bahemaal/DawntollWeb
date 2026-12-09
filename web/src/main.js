import { Session } from './session/session.js';
import { signalLink, decodeSignal } from './network/signaling.js';
import { formatError } from './network/connection-error.js';

const $ = id => document.getElementById(id);
const session = new Session();
let role = 'host';
let phase = 'idle';
let busy = false;
let answerAccepted = false;
let qrModule;
let outputVersion = 0;
let invitationPending = false;
let validationVersion = 0;
let signalValid = false;
const diagnostics = [];

function recordDiagnostic(detail) {
  diagnostics.push(`${new Date().toLocaleTimeString('ru-RU')} ${JSON.stringify(detail)}`);
  if (diagnostics.length > 60) diagnostics.shift();
  $('diagnostics').textContent = diagnostics.join('\n');
}

async function validateInput() {
  const version = ++validationVersion;
  const input = $('signal-input').value.trim();
  signalValid = false;
  $('signal-input').removeAttribute('aria-invalid');
  $('signal-feedback').textContent = input ? 'Проверяем ссылку...' : '';
  controls();
  if (!input) return;
  try {
    await decodeSignal(input, role === 'host' ? 'answer' : 'offer');
    if (version !== validationVersion) return;
    signalValid = true;
    $('signal-feedback').classList.remove('error');
    $('signal-feedback').textContent = role === 'host' ? 'Это ответ гостя. Можно принять.' : 'Это приглашение хоста. Можно создать ответ.';
  } catch (error) {
    if (version !== validationVersion) return;
    $('signal-input').setAttribute('aria-invalid', 'true');
    $('signal-feedback').classList.add('error');
    $('signal-feedback').textContent = formatError(error);
  }
  controls();
}

function notice(text, error = false) {
  $('notice').textContent = text;
  $('notice').classList.toggle('error', error);
}

function controls() {
  $('host-tab').disabled = busy;
  $('guest-tab').disabled = busy;
  $('create').disabled = busy;
  $('apply').disabled = busy || !signalValid || answerAccepted || phase === 'connected';
  $('reset').disabled = busy;
}

async function run(action) {
  if (busy) return;
  busy = true;
  controls();
  notice('Подготавливаем соединение…');
  try { await action(); } catch (error) {
    notice(formatError(error), true);
    recordDiagnostic({ event: 'operation-error', code: error.code || error.name });
    $('reset').hidden = false;
  } finally {
    busy = false;
    controls();
    if (invitationPending) {
      invitationPending = false;
      void importInvitation();
    }
  }
}

async function createAnswer(input) {
  const token = await session.join(input);
  void showOutput(token);
  $('exchange').hidden = true;
  notice('Ответ готов. Отправьте его хосту и оставьте эту вкладку открытой.');
}

function selectRole(nextRole) {
  session.close();
  answerAccepted = false;
  role = nextRole;
  outputVersion++;
  validationVersion++;
  signalValid = false;
  $('signal-feedback').textContent = '';
  $('signal-input').removeAttribute('aria-invalid');
  diagnostics.length = 0;
  $('diagnostics').textContent = 'События соединения появятся здесь. Адреса и содержимое ссылок не записываются.';
  $('host-tab').classList.toggle('selected', role === 'host');
  $('guest-tab').classList.toggle('selected', role === 'guest');
  $('host-tab').setAttribute('aria-pressed', role === 'host');
  $('guest-tab').setAttribute('aria-pressed', role === 'guest');
  $('instructions').textContent = role === 'host' ? 'Создайте приглашение и отправьте его попутчику. Он вернёт вам ссылку с ответом.' : 'Вставьте приглашение хоста. Затем передайте ему вашу ссылку с ответом.';
  $('create').hidden = role !== 'host';
  $('exchange').hidden = role === 'host';
  $('outgoing').hidden = true;
  $('reset').hidden = true;
  $('signal-input').value = '';
  $('signal-output').value = '';
  $('input-label').textContent = role === 'host' ? 'Ответ гостя' : 'Приглашение хоста';
  $('signal-input').placeholder = role === 'host' ? 'Вставьте ответ гостя с #answer=' : 'Вставьте приглашение хоста с #invite=';
  $('apply').textContent = role === 'host' ? 'Подключить гостя' : 'Создать ответ';
  $('messages').replaceChildren($('empty-chat'));
  $('empty-chat').hidden = false;
  notice('');
  controls();
}

async function showOutput(token) {
  const version = ++outputVersion;
  const link = signalLink(token);
  $('signal-output').value = link;
  $('outgoing').hidden = false;
  $('reset').hidden = false;
  $('output-label').textContent = role === 'host' ? 'ВАШЕ ПРИГЛАШЕНИЕ' : 'ВАШ ОТВЕТ ХОСТУ';
  $('copy').textContent = role === 'host' ? 'Скопировать приглашение' : 'Скопировать ответ';
  $('output-hint').textContent = role === 'host' ? 'Передайте гостю ссылку или QR-код.' : 'Хост должен вставить этот ответ у себя.';
  $('qr').hidden = true;
  $('qr-status').textContent = 'Подготавливаем QR…';
  try {
    qrModule ??= import('https://cdn.jsdelivr.net/npm/qrcode@1.5.4/+esm');
    const { default: QRCode } = await qrModule;
    if (version !== outputVersion) return;
    const palette = getComputedStyle(document.documentElement);
    await QRCode.toCanvas($('qr'), link, { width: 256, margin: 3, errorCorrectionLevel: 'L', color: { dark: palette.getPropertyValue('--ink').trim(), light: palette.getPropertyValue('--white').trim() } });
    if (version !== outputVersion) return;
    $('qr').hidden = false;
    $('qr-status').textContent = 'Откройте камерой телефона';
  } catch {
    if (version === outputVersion) $('qr-status').textContent = 'QR недоступен. Скопируйте ссылку.';
    qrModule = undefined;
  }
}

$('host-tab').addEventListener('click', () => selectRole('host'));
$('guest-tab').addEventListener('click', () => selectRole('guest'));
$('reset').addEventListener('click', () => selectRole(role));
$('signal-input').addEventListener('input', () => { void validateInput(); });
$('create').addEventListener('click', () => run(async () => {
  const token = await session.host();
  $('create').hidden = true;
  $('exchange').hidden = false;
  void showOutput(token);
  notice('Приглашение готово. Ждём ответ попутчика.');
}));
$('exchange').addEventListener('submit', event => {
  event.preventDefault();
  void run(async () => {
    if (role === 'host') {
      await session.accept($('signal-input').value);
      answerAccepted = true;
      if (phase !== 'connected') notice('Ответ принят. Устанавливаем прямое соединение…');
    } else {
      await createAnswer($('signal-input').value);
    }
  });
});
$('copy').addEventListener('click', async () => {
  try { await navigator.clipboard.writeText($('signal-output').value); notice('Ссылка скопирована.'); }
  catch { $('signal-output').focus(); $('signal-output').select(); notice('Скопируйте выделенную ссылку вручную.'); }
});

session.addEventListener('state', event => {
  phase = event.detail;
  const labels = { idle: 'Нет связи', gathering: 'Поиск адресов', waiting: 'Ждём ответ', new: 'Ожидание', connecting: 'Соединяемся', connected: 'В эфире · 2/2', disconnected: 'Связь прервана', failed: 'Нет соединения', closed: 'Канал закрыт' };
  $('connection-status').textContent = labels[phase] || 'Ожидание';
  $('connection-status').dataset.state = phase;
  const connected = phase === 'connected';
  $('message').disabled = !connected;
  $('send').disabled = !connected;
  $('message').placeholder = connected ? 'Сообщение попутчику…' : 'Сначала установите связь';
  if (connected) {
    $('exchange').hidden = true;
    $('outgoing').hidden = true;
    notice('Попутчик на связи. Проверьте канал сообщением.');
    $('message').focus();
  }
  if (phase === 'closed') notice('Браузер закрыл соединение. Для нового соединения сбросьте сессию.');
  if (phase === 'disconnected') notice('Связь прервана. Ожидаем восстановления канала.');
  controls();
});
session.addEventListener('diagnostic', event => recordDiagnostic(event.detail));
session.addEventListener('failure', event => {
  const { code, message } = event.detail;
  notice(`${message} [${code}]`, true);
  recordDiagnostic(event.detail);
  $('reset').hidden = false;
});
const emptyChat = $('empty-chat');
session.addEventListener('message', event => {
  emptyChat.hidden = true;
  const { text, local } = event.detail;
  const item = document.createElement('article');
  item.className = local ? 'message local' : 'message';
  const meta = document.createElement('small');
  meta.textContent = `${local ? 'ВЫ' : 'ПОПУТЧИК'} · ${new Date().toLocaleTimeString('ru', { hour: '2-digit', minute: '2-digit' })}`;
  const body = document.createElement('p');
  body.textContent = text;
  item.append(meta, body);
  $('messages').append(item);
  while ($('messages').childElementCount > 201) $('messages').children[1].remove();
  $('messages').scrollTop = $('messages').scrollHeight;
});
$('chat-form').addEventListener('submit', event => {
  event.preventDefault();
  try { session.send($('message').value); $('message').value = ''; }
  catch (error) { notice(formatError(error), true); }
});
window.addEventListener('pagehide', () => session.close());

async function importInvitation() {
  if (busy) { invitationPending = true; return; }
  const hash = location.hash;
  if (!hash) return;
  history.replaceState(null, '', location.pathname + location.search);
  try {
    const signal = await decodeSignal(hash.slice(1));
    if (signal.type === 'answer') {
      $('signal-input').value = hash.slice(1);
      if (role === 'host' && phase === 'waiting') {
        await validateInput();
        notice('Получен ответ гостя. Нажмите «Подключить гостя».');
      } else notice('Это ответ гостя (#answer=). Вставьте его в поле «Ответ гостя» исходной вкладки хоста. Открытие новой вкладки не восстанавливает сессию.', true);
      return;
    }
    selectRole(signal.type === 'offer' ? 'guest' : 'host');
    $('signal-input').value = hash.slice(1);
    if (signal.type === 'offer') await run(() => createAnswer(hash.slice(1)));
  } catch (error) { notice(formatError(error), true); }
}
if (!globalThis.RTCPeerConnection || !globalThis.CompressionStream || !globalThis.isSecureContext) {
  notice('Нужен современный браузер с WebRTC и HTTPS. Локально используйте localhost.', true);
  document.querySelectorAll('button').forEach(button => { button.disabled = true; });
} else { void importInvitation(); }
window.addEventListener('hashchange', () => { void importInvitation(); });

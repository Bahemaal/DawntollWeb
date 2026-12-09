import { PeerTransport } from '../network/peer-transport.js';
import { encodeSignal, decodeSignal } from '../network/signaling.js';
import { createMessage, parseMessage } from './chat-protocol.js';
import { ConnectionError } from '../network/connection-error.js';

export class Session extends EventTarget {
  #createTransport;
  #transport;
  #id;
  #role;
  #accepted = false;
  #ready = false;
  #seen = new Set();
  constructor(createTransport = () => new PeerTransport()) {
    super();
    this.#createTransport = createTransport;
  }
  #emit(type, detail) { this.dispatchEvent(new CustomEvent(type, { detail })); }
  #start(role, id) {
    this.close();
    this.#role = role;
    this.#id = id;
    const transport = this.#createTransport();
    this.#transport = transport;
    for (const type of ['failure', 'diagnostic']) transport.addEventListener(type, event => {
      if (transport === this.#transport) this.#emit(type, event.detail);
    });
    transport.addEventListener('state', event => {
      if (transport !== this.#transport) return;
      if (event.detail === 'connected' && !transport.isOpen) return;
      if (event.detail === 'connected') this.#ready = true;
      if (event.detail !== 'connected') this.#ready = false;
      this.#emit('state', event.detail);
    });
    transport.addEventListener('open', () => {
      if (transport !== this.#transport) return;
      this.#ready = true;
      this.#emit('state', 'connected');
    });
    transport.addEventListener('message', event => {
      if (transport !== this.#transport) return;
      const message = parseMessage(event.detail);
      if (!message || this.#seen.has(message.id)) return;
      this.#remember(message.id);
      this.#emit('message', { ...message, local: false });
    });
    this.#emit('state', 'gathering');
  }
  #remember(id) {
    this.#seen.add(id);
    if (this.#seen.size > 300) this.#seen.delete(this.#seen.values().next().value);
  }
  async host() {
    this.#start('host', crypto.randomUUID());
    const token = await encodeSignal(await this.#transport.offer(), this.#id);
    this.#emit('state', 'waiting');
    return token;
  }
  async join(input) {
    const signal = await decodeSignal(input, 'offer');
    this.#start('guest', signal.sessionId);
    return encodeSignal(await this.#transport.answer({ type: signal.type, sdp: signal.sdp }), this.#id);
  }
  async accept(input) {
    const signal = await decodeSignal(input, 'answer');
    if (this.#role !== 'host' || !this.#transport) throw new ConnectionError('SESSION_NOT_HOST', 'Ответ нужно вставить в исходную вкладку хоста с открытым приглашением.');
    if (this.#accepted) throw new ConnectionError('ANSWER_ALREADY_ACCEPTED', 'Ответ уже принят. Для другого гостя сбросьте сессию и создайте новое приглашение.');
    if (signal.sessionId !== this.#id) throw new ConnectionError('SESSION_MISMATCH', 'Этот ответ относится к другому приглашению. Попросите гостя открыть текущее приглашение и создать новый ответ.');
    await this.#transport.accept({ type: signal.type, sdp: signal.sdp });
    this.#accepted = true;
    if (!this.#ready) this.#emit('state', 'connecting');
  }
  send(text) {
    const message = createMessage(text);
    this.#transport?.send(JSON.stringify(message));
    if (!this.#transport) throw new Error('Создайте соединение.');
    this.#remember(message.id);
    this.#emit('message', { ...message, local: true });
  }
  close() {
    const transport = this.#transport;
    this.#transport = null;
    transport?.close();
    this.#accepted = false;
    this.#ready = false;
    this.#seen.clear();
    this.#emit('state', 'idle');
  }
}

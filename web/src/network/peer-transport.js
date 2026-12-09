import { ConnectionError } from './connection-error.js';

export class PeerTransport extends EventTarget {
  #peer;
  #channel;
  #timer;
  #cancelGather;
  #closed = false;
  #failure;
  #opened = false;
  #stunErrors = new Set();
  constructor(configuration = { iceServers: [{ urls: 'stun:stun.l.google.com:19302' }, { urls: 'stun:stun.cloudflare.com:3478' }] }) {
    super();
    this.#peer = new RTCPeerConnection(configuration);
    this.#peer.addEventListener('connectionstatechange', () => {
      this.#report('connection');
      const state = this.#peer.connectionState;
      if (state === 'failed') {
        this.#fail(this.#opened ? 'CONNECTION_LOST' : this.#peer.iceConnectionState === 'failed' ? 'ICE_FAILED' : 'TRANSPORT_FAILED', this.#opened ? 'Ранее открытое соединение потеряно. Браузер сообщил о сбое транспорта. Нужен новый обмен ссылками.' : this.#peer.iceConnectionState === 'failed' ? 'Проверка сетевых маршрутов ICE завершилась неудачно. Доступный прямой маршрут не найден. Браузер не сообщает, вызвано ли это NAT, фильтрацией или недоступностью участника.' : 'Сетевые адреса согласованы, но защищённый транспорт WebRTC не установился. Создайте новое приглашение.');
        return;
      }
      if (!this.#closed && !this.#failure) this.#state(state);
    });
    for (const type of ['iceconnectionstatechange', 'icegatheringstatechange', 'signalingstatechange']) this.#peer.addEventListener(type, () => this.#report(type));
    this.#peer.addEventListener('icecandidateerror', event => {
      this.#stunErrors.add(event.errorCode);
      this.#report('stun-error');
    });
    this.#peer.addEventListener('datachannel', event => {
      if (this.#channel || event.channel.label !== 'dawntoll.control.v1') { event.channel.close(); return; }
      this.#bind(event.channel);
    });
  }
  #state(state) { this.dispatchEvent(new CustomEvent('state', { detail: state })); }
  #snapshot(event) {
    const candidates = [...(this.#peer.localDescription?.sdp || '').matchAll(/ typ (host|srflx|prflx|relay)\b/g)].map(match => match[1]);
    return { event, connection: this.#peer.connectionState, ice: this.#peer.iceConnectionState, gathering: this.#peer.iceGatheringState, signaling: this.#peer.signalingState, channel: this.#channel?.readyState || 'absent', candidates: [...new Set(candidates)], stunErrors: [...this.#stunErrors] };
  }
  #report(event) { this.dispatchEvent(new CustomEvent('diagnostic', { detail: this.#snapshot(event) })); }
  #fail(code, message) {
    if (this.#closed || this.#failure) return;
    clearTimeout(this.#timer);
    this.#failure = new ConnectionError(code, message);
    this.#state('failed');
    this.dispatchEvent(new CustomEvent('failure', { detail: { code, message, ...this.#snapshot('failure') } }));
  }
  #bind(channel) {
    this.#channel = channel;
    channel.addEventListener('open', () => {
      if (this.#closed || this.#failure) return;
      clearTimeout(this.#timer);
      this.#opened = true;
      this.#report('channel-open');
      this.dispatchEvent(new Event('open'));
    });
    channel.addEventListener('close', () => {
      this.#report('channel-close');
      if (!this.#closed && !this.#failure) this.#fail('CHANNEL_CLOSED', this.#opened ? 'Канал сообщений закрылся после подключения. Участник мог закрыть вкладку или потерять сеть. Для новой связи обменяйтесь ссылками заново.' : 'Канал сообщений закрылся до завершения подключения. Создайте новое приглашение.');
    });
    channel.addEventListener('error', event => {
      this.#fail('CHANNEL_ERROR', `Браузер сообщил об ошибке канала данных${event.error?.sctpCauseCode ? ` (SCTP ${event.error.sctpCauseCode})` : ''}. Создайте новое приглашение.`);
    });
    channel.addEventListener('message', event => {
      if (!this.#closed && !this.#failure) this.dispatchEvent(new CustomEvent('message', { detail: event.data }));
    });
  }
  async #gather(description) {
    await this.#peer.setLocalDescription(description);
    if (this.#peer.iceGatheringState !== 'complete') await new Promise((resolve, reject) => {
      const cleanup = () => {
        clearTimeout(timeout);
        this.#peer.removeEventListener('icegatheringstatechange', check);
        this.#cancelGather = undefined;
      };
      const check = () => { if (this.#peer.iceGatheringState === 'complete') { cleanup(); resolve(); } };
      const timeout = setTimeout(() => {
        cleanup();
        reject(new ConnectionError('ICE_GATHER_TIMEOUT', `Сбор сетевых адресов не завершился за 30 секунд. ${this.#stunErrors.size ? `STUN сообщил коды: ${[...this.#stunErrors].join(', ')}. ` : ''}Проверьте сеть и повторите создание ссылки.`));
      }, 30000);
      this.#cancelGather = () => { cleanup(); reject(new ConnectionError('SESSION_CANCELLED', 'Сессия закрыта во время сбора сетевых адресов.')); };
      this.#peer.addEventListener('icegatheringstatechange', check);
      check();
    });
    if (this.#failure) throw this.#failure;
    if (this.#closed) throw new ConnectionError('SESSION_CANCELLED', 'Сессия закрыта во время сбора сетевых адресов.');
    if (!this.#peer.localDescription?.sdp.includes('a=candidate:')) throw new ConnectionError('ICE_NO_CANDIDATES', 'Браузер не предоставил ни одного сетевого адреса для соединения. Проверьте поддержку WebRTC и ограничения браузера.');
    this.#report('addresses-ready');
    return this.#peer.localDescription;
  }
  async #remote(description) {
    try { await this.#peer.setRemoteDescription(description); }
    catch (error) {
      throw new ConnectionError(error.name === 'InvalidStateError' ? 'SDP_STATE_INVALID' : 'SDP_REJECTED', error.name === 'InvalidStateError' ? 'Состояние сессии уже изменилось. Нужен новый обмен ссылками в исходных вкладках.' : `Браузер отклонил параметры удалённого соединения (${error.name}). Скопируйте ссылку заново или создайте новое приглашение.`, { cause: error });
    }
  }
  async offer() {
    this.#bind(this.#peer.createDataChannel('dawntoll.control.v1', { ordered: true }));
    return this.#gather(await this.#peer.createOffer());
  }
  async answer(description) {
    await this.#remote(description);
    return this.#gather(await this.#peer.createAnswer());
  }
  async accept(description) {
    await this.#remote(description);
    this.#watch();
  }
  #watch() {
    clearTimeout(this.#timer);
    if (this.isOpen || this.#closed || this.#failure) return;
    this.#timer = setTimeout(() => {
      const networkReady = ['connected', 'completed'].includes(this.#peer.iceConnectionState);
      this.#fail(networkReady ? 'CHANNEL_OPEN_TIMEOUT' : 'ICE_CONNECT_TIMEOUT', networkReady ? 'Сетевой маршрут ICE найден, но канал сообщений не открылся за 45 секунд. Нужен новый обмен ссылками.' : 'За 45 секунд после принятия ответа не найден рабочий маршрут ICE. Проверьте, что обе исходные вкладки открыты. Браузер не позволяет точно отличить фильтрацию сети от недоступности участника.');
      this.#peer.close();
    }, 45000);
  }
  send(payload) {
    if (!this.isOpen || this.#failure) throw new ConnectionError('CHANNEL_NOT_OPEN', 'Сообщение не отправлено: канал данных закрыт или ещё не открыт.');
    if (this.#channel.bufferedAmount > 65536) throw new ConnectionError('CHANNEL_BACKPRESSURE', 'Сообщение не отправлено: очередь канала заполнена. Повторите через секунду.');
    this.#channel.send(payload);
  }
  get isOpen() { return this.#channel?.readyState === 'open'; }
  close() {
    this.#closed = true;
    clearTimeout(this.#timer);
    this.#cancelGather?.();
    this.#channel?.close();
    this.#peer.close();
  }
}

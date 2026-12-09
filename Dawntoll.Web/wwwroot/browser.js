export function createPeer(receiver) {
  const peer = new RTCPeerConnection({ iceServers: [{ urls: 'stun:stun.l.google.com:19302' }, { urls: 'stun:stun.cloudflare.com:3478' }] });
  let channel;
  let disposed = false;
  const emit = (kind, data = '') => {
    if (!disposed) receiver.invokeMethodAsync('OnBrowserEvent', kind, typeof data === 'string' ? data : JSON.stringify(data)).catch(() => {});
  };
  const snapshot = () => ({ connection: peer.connectionState, ice: peer.iceConnectionState, gathering: peer.iceGatheringState, signaling: peer.signalingState, channel: channel?.readyState || 'absent', candidates: [...new Set([...(peer.localDescription?.sdp || '').matchAll(/ typ (host|srflx|prflx|relay)\b/g)].map(match => match[1]))] });
  const bind = value => {
    channel = value;
    for (const kind of ['open', 'close', 'error']) channel.addEventListener(kind, () => emit(`channel-${kind}`, snapshot()));
    channel.addEventListener('message', event => { if (typeof event.data === 'string') emit('message', event.data); });
  };
  for (const kind of ['connectionstatechange', 'iceconnectionstatechange', 'icegatheringstatechange', 'signalingstatechange']) peer.addEventListener(kind, () => emit(kind, snapshot()));
  peer.addEventListener('icecandidateerror', event => emit('stun-error', { code: event.errorCode }));
  peer.addEventListener('datachannel', event => {
    if (channel || event.channel.label !== 'dawntoll.control.v1') event.channel.close();
    else bind(event.channel);
  });
  return {
    async offer() {
      bind(peer.createDataChannel('dawntoll.control.v1', { ordered: true }));
      await peer.setLocalDescription(await peer.createOffer());
      return snapshot();
    },
    async answer(description) {
      await peer.setRemoteDescription(description);
      await peer.setLocalDescription(await peer.createAnswer());
      return snapshot();
    },
    async accept(description) { await peer.setRemoteDescription(description); return snapshot(); },
    description() { return { type: peer.localDescription.type, sdp: peer.localDescription.sdp }; },
    send(payload) { channel.send(payload); },
    bufferedAmount() { return channel?.bufferedAmount || 0; },
    dispose() { disposed = true; channel?.close(); peer.close(); }
  };
}

export function watchLocation(receiver) {
  const changed = () => receiver.invokeMethodAsync('OnLocationChanged', location.href).catch(() => {});
  window.addEventListener('hashchange', changed);
  return { dispose() { window.removeEventListener('hashchange', changed); } };
}

export function clearFragment() { history.replaceState(null, '', location.pathname + location.search); }
export function copy(text) { return navigator.clipboard.writeText(text); }
export function select(element) { element.focus(); element.select(); }
export function scrollToEnd(element) { element.scrollTop = element.scrollHeight; }
export function supported() { return Boolean(globalThis.RTCPeerConnection && globalThis.isSecureContext); }

let qrModule;
export async function renderQr(canvas, text) {
  qrModule ??= import('https://cdn.jsdelivr.net/npm/qrcode@1.5.4/+esm').catch(error => { qrModule = undefined; throw error; });
  const { default: qr } = await qrModule;
  const palette = getComputedStyle(document.documentElement);
  await qr.toCanvas(canvas, text, { width: 256, margin: 3, errorCorrectionLevel: 'L', color: { dark: palette.getPropertyValue('--ink').trim(), light: palette.getPropertyValue('--white').trim() } });
}

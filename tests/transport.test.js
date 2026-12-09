import test from 'node:test';
import assert from 'node:assert/strict';
import { PeerTransport } from '../web/src/network/peer-transport.js';

class Channel extends EventTarget {
  label = 'dawntoll.control.v1';
  readyState = 'connecting';
  bufferedAmount = 0;
  close() { this.readyState = 'closed'; this.dispatchEvent(new Event('close')); }
  open() { this.readyState = 'open'; this.dispatchEvent(new Event('open')); }
  send() {}
}

class Peer extends EventTarget {
  static instances = [];
  connectionState = 'new';
  iceConnectionState = 'new';
  iceGatheringState = 'complete';
  signalingState = 'stable';
  channel = new Channel();
  constructor() { super(); Peer.instances.push(this); }
  createDataChannel() { return this.channel; }
  async createOffer() { return { type: 'offer', sdp: 'a=candidate:1 1 udp 1 192.0.2.1 1234 typ host\r\n' }; }
  async createAnswer() { return this.createOffer(); }
  async setLocalDescription(description) { this.localDescription = description; }
  async setRemoteDescription() {}
  close() { this.connectionState = 'closed'; this.dispatchEvent(new Event('connectionstatechange')); }
}

test('opening the data channel cancels the connection deadline even before state notification', async t => {
  globalThis.RTCPeerConnection = Peer;
  t.mock.timers.enable({ apis: ['setTimeout'] });
  const transport = new PeerTransport();
  const failures = [];
  transport.addEventListener('failure', event => failures.push(event.detail));
  await transport.offer();
  await transport.accept({ type: 'answer', sdp: 'answer' });
  const peer = Peer.instances.at(-1);
  peer.channel.open();
  t.mock.timers.tick(45001);
  assert.equal(failures.length, 0);
  assert.equal(transport.isOpen, true);
  transport.close();
});

test('timeout preserves a precise failure instead of overwriting it with closed', async t => {
  globalThis.RTCPeerConnection = Peer;
  t.mock.timers.enable({ apis: ['setTimeout'] });
  const transport = new PeerTransport();
  const failures = [];
  const states = [];
  transport.addEventListener('failure', event => failures.push(event.detail));
  transport.addEventListener('state', event => states.push(event.detail));
  await transport.offer();
  await transport.accept({ type: 'answer', sdp: 'answer' });
  t.mock.timers.tick(45001);
  assert.equal(failures[0].code, 'ICE_CONNECT_TIMEOUT');
  assert.equal(states.at(-1), 'failed');
  assert.ok(!JSON.stringify(failures[0]).includes('192.0.2.1'));
  transport.close();
});

test('network-ready channel timeout differs from an ICE route timeout', async t => {
  globalThis.RTCPeerConnection = Peer;
  t.mock.timers.enable({ apis: ['setTimeout'] });
  const transport = new PeerTransport();
  const failures = [];
  transport.addEventListener('failure', event => failures.push(event.detail));
  await transport.offer();
  Peer.instances.at(-1).iceConnectionState = 'connected';
  await transport.accept({ type: 'answer', sdp: 'answer' });
  t.mock.timers.tick(45001);
  assert.equal(failures[0].code, 'CHANNEL_OPEN_TIMEOUT');
  transport.close();
});

test('local close is silent while remote close is an actionable failure', async t => {
  globalThis.RTCPeerConnection = Peer;
  const transport = new PeerTransport();
  const failures = [];
  transport.addEventListener('failure', event => failures.push(event.detail));
  await transport.offer();
  Peer.instances.at(-1).channel.open();
  Peer.instances.at(-1).channel.close();
  assert.equal(failures[0].code, 'CHANNEL_CLOSED');
  transport.close();
  assert.equal(failures.length, 1);
  const local = new PeerTransport();
  local.addEventListener('failure', event => failures.push(event.detail));
  await local.offer();
  local.close();
  assert.equal(failures.length, 1);
});

test('gathering and rejected SDP have separate error codes', async t => {
  globalThis.RTCPeerConnection = Peer;
  t.mock.timers.enable({ apis: ['setTimeout'] });
  const transport = new PeerTransport();
  const peer = Peer.instances.at(-1);
  peer.iceGatheringState = 'gathering';
  const pending = transport.offer();
  const rejected = assert.rejects(pending, { code: 'ICE_GATHER_TIMEOUT' });
  await Promise.resolve();
  await Promise.resolve();
  t.mock.timers.tick(30001);
  await rejected;
  peer.setRemoteDescription = async () => { throw new DOMException('bad SDP', 'OperationError'); };
  await assert.rejects(transport.accept({ type: 'answer', sdp: 'broken' }), { code: 'SDP_REJECTED' });
  transport.close();
});

import test from 'node:test';
import assert from 'node:assert/strict';
import { Session } from '../web/src/session/session.js';
import { decodeSignal, encodeSignal } from '../web/src/network/signaling.js';
import { createMessage } from '../web/src/session/chat-protocol.js';

class TestTransport extends EventTarget {
  accepted = 0;
  closed = false;
  isOpen = false;
  sent = [];
  async offer() { return { type: 'offer', sdp: 'offer' }; }
  async answer(description) {
    assert.equal(description.type, 'offer');
    return { type: 'answer', sdp: 'answer' };
  }
  async accept() { this.accepted++; }
  send(payload) {
    if (!this.isOpen) throw new Error('closed');
    this.sent.push(payload);
  }
  close() { this.closed = true; }
  emit(type, detail) { this.dispatchEvent(new CustomEvent(type, { detail })); }
}

test('only the answer for the current host invitation can be accepted once', async () => {
  const transport = new TestTransport();
  const host = new Session(() => transport);
  const offer = await decodeSignal(await host.host());
  const answer = id => encodeSignal({ type: 'answer', sdp: 'answer' }, id);
  await assert.rejects(host.accept(await answer(crypto.randomUUID())), { code: 'SESSION_MISMATCH' });
  assert.equal(transport.accepted, 0);
  await host.accept(await answer(offer.sessionId));
  await assert.rejects(host.accept(await answer(offer.sessionId)), { code: 'ANSWER_ALREADY_ACCEPTED' });
  assert.equal(transport.accepted, 1);
  host.close();
});

test('guest response preserves the invitation identity and rejects answers as invitations', async () => {
  const guest = new Session(() => new TestTransport());
  const id = crypto.randomUUID();
  const input = await encodeSignal({ type: 'offer', sdp: 'offer' }, id);
  const response = await guest.join(input);
  assert.deepEqual(await decodeSignal(response), { v: 1, sessionId: id, type: 'answer', sdp: 'answer' });
  await assert.rejects(guest.join(response));
  guest.close();
});

test('closed transports cannot change a replacement session or inject messages', async () => {
  const transports = [];
  const session = new Session(() => { const transport = new TestTransport(); transports.push(transport); return transport; });
  const received = [];
  const states = [];
  session.addEventListener('message', event => received.push(event.detail));
  session.addEventListener('state', event => states.push(event.detail));
  await session.host();
  await session.host();
  assert.equal(transports[0].closed, true);
  const stateCount = states.length;
  transports[0].emit('open');
  transports[0].emit('message', JSON.stringify(createMessage('stale')));
  assert.equal(states.length, stateCount);
  assert.equal(received.length, 0);
  const message = JSON.stringify(createMessage('valid'));
  transports[1].emit('message', message);
  transports[1].emit('message', message);
  transports[1].emit('message', '{}');
  assert.equal(received.length, 1);
  assert.equal(received[0].text, 'valid');
  transports[1].isOpen = true;
  session.send('reply');
  assert.equal(JSON.parse(transports[1].sent[0]).text, 'reply');
  session.close();
  assert.throws(() => session.send('after close'));
});

import test from 'node:test';
import assert from 'node:assert/strict';
import { encodeSignal, decodeSignal, signalLink } from '../web/src/network/signaling.js';
import { createMessage, parseMessage } from '../web/src/session/chat-protocol.js';

test('compressed signaling round trip through a project URL', async () => {
  const id = crypto.randomUUID();
  const description = { type: 'offer', sdp: 'v=0\r\na=ice-ufrag:example\r\n' };
  const token = await encodeSignal(description, id);
  assert.ok(token.startsWith('invite='));
  const url = signalLink(token, { origin: 'https://example.org', pathname: '/DawntollWeb/' });
  assert.deepEqual(await decodeSignal(url), { v: 1, sessionId: id, ...description });
});

test('typed links validate both prefix and payload while accepting legacy tokens', async () => {
  const id = crypto.randomUUID();
  const offer = await encodeSignal({ type: 'offer', sdp: 'offer' }, id);
  const answer = await encodeSignal({ type: 'answer', sdp: 'answer' }, id);
  assert.ok(answer.startsWith('answer='));
  await assert.rejects(decodeSignal(offer, 'answer'), { code: 'SIGNAL_WRONG_TYPE' });
  await assert.rejects(decodeSignal(answer, 'offer'), { code: 'SIGNAL_WRONG_TYPE' });
  await assert.rejects(decodeSignal(offer.replace('invite=', 'answer=')), { code: 'SIGNAL_LABEL_MISMATCH' });
  assert.equal((await decodeSignal(offer.slice('invite='.length), 'offer')).sessionId, id);
  await assert.rejects(decodeSignal('bad url#invite=x'), { code: 'SIGNAL_URL_INVALID' });
});
test('invalid and oversized invitations are rejected', async () => {
  for (const input of ['', 'not a link', 'a'.repeat(24001), 'hello']) await assert.rejects(decodeSignal(input));
  await assert.rejects(decodeSignal(await encodeSignal({ type: 'answer', sdp: 'x'.repeat(30000) }, crypto.randomUUID())));
});
test('chat wire protocol validates text, version and size', () => {
  const message = createMessage(' <img onerror=alert(1)> Привет 🌅 ');
  assert.equal(parseMessage(JSON.stringify(message)).text, '<img onerror=alert(1)> Привет 🌅');
  for (const text of ['', ' ', 'x'.repeat(1001)]) assert.throws(() => createMessage(text));
  for (const input of ['{}', '{', JSON.stringify({ ...message, v: 2 }), JSON.stringify({ ...message, text: [] }), 'x'.repeat(8001)]) assert.equal(parseMessage(input), null);
});

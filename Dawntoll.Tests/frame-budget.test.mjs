import test from 'node:test';
import assert from 'node:assert/strict';
import { frameBudget } from '../Dawntoll.Web/wwwroot/graphics/spatial/frame-budget.js';

function display(height, gl = { getExtension: () => null }) {
  const budget = frameBudget(gl);
  let time = 0;
  function draw(interval, nativeHeight = height) {
    time += interval;
    const result = budget.begin(nativeHeight, time);
    budget.end();
    return result;
  }
  draw(0);
  return (interval, count, nativeHeight) =>
    Array.from({ length: count }, () => draw(interval, nativeHeight));
}

test('sustained slow frames use 480p before 360p without GPU timers', () => {
  for (const height of [540, 720, 1080, 2160]) {
    const run = display(height);
    const sizes = run(65, 160);
    assert.ok(sizes.indexOf(480) >= 0);
    assert.ok(sizes.indexOf(480) < sizes.indexOf(360));
    assert.equal(sizes.at(-1), 360);
    assert.equal(run(1000 / 30, 160).at(-1), 360);
    assert.equal(run(16, 95).at(-1), 360);
    assert.equal(run(16, 1)[0], 480);
    assert.equal(run(16, 1000).at(-1), height);
  }
});

test('one slow frame and a background pause preserve the current resolution', () => {
  const run = display(1080);
  run(16, 15);
  assert.equal(run(180, 1)[0], 1080);
  run(16, 10);
  assert.equal(run(12000, 1)[0], 1080);
  assert.deepEqual(new Set(run(1000 / 30, 96)), new Set([1080]));
});

test('resizing to a short viewport never upscales it', () => {
  const run = display(1080);
  run(70, 160);
  assert.deepEqual(new Set(run(70, 160, 320)), new Set([320]));
  const sizes = run(70, 160, 440);
  assert.deepEqual(new Set(sizes), new Set([440, 360]));
});

test('GPU cost can trigger a drop and disjoint results are ignored', () => {
  let disjoint = true, gpuNs = 60e6;
  const gl = {
    getExtension: () => ({}), getQuery: () => null, createQuery: () => ({}),
    beginQuery() {}, endQuery() {}, deleteQuery() {}, QUERY_RESULT_AVAILABLE: 1,
    getQueryParameter: (_, parameter) => parameter === 1 ? true : gpuNs,
    getParameter: () => disjoint
  };
  const run = display(720, gl);
  assert.equal(run(16, 64).at(-1), 720);
  disjoint = false;
  gpuNs = 20e6;
  // A missed 60 Hz GPU budget may use fine scale steps while still meeting 30 FPS.
  assert.equal(run(16, 160).at(-1), 504);
  gpuNs = 60e6;
  assert.equal(run(16, 160).at(-1), 360);
});

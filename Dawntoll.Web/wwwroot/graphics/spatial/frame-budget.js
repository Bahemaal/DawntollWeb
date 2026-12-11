import { displayCadence } from '../timing/display-cadence.js';

const frameMs = 1000 / 30;

// Keep the fine scale steps at high resolutions, then use absolute pixel heights.
function renderHeights(nativeHeight) {
  const heights = [nativeHeight];
  for (let percent = 95; percent >= 65; percent -= 5) {
    const height = Math.round(nativeHeight * percent / 100);
    if (height <= 480) break;
    heights.push(height);
  }
  for (const height of [480, 360]) {
    if (height < heights.at(-1)) heights.push(height);
  }
  return heights;
}

export function frameBudget(gl) {
  const timer = gl.getExtension('EXT_disjoint_timer_query_webgl2');
  let heights = [], level = 0, lastTime;
  let frames = 0, elapsed = 0, longest = 0, fastWindows = 0;
  let pending = null, recording = false, gpuMs = 0, gpuSamples = 0;

  function resetWindow() {
    frames = elapsed = longest = gpuMs = gpuSamples = 0;
  }

  return {
    begin(nativeHeight, now) {
      if (heights[0] !== nativeHeight) {
        heights = renderHeights(nativeHeight);
        level = fastWindows = 0;
        lastTime = undefined;
      }
      const delta = now - lastTime;
      lastTime = now;
      if (pending && gl.getQueryParameter(pending, gl.QUERY_RESULT_AVAILABLE)) {
        if (!gl.getParameter(timer.GPU_DISJOINT_EXT)) {
          gpuMs += gl.getQueryParameter(pending, gl.QUERY_RESULT) / 1e6;
          gpuSamples++;
        }
        gl.deleteQuery(pending);
        pending = null;
      }

      if (!(delta > 0) || delta > 2000) {
        resetWindow();
        fastWindows = 0;
      } else {
        elapsed += delta;
        longest = Math.max(longest, delta);
        if (++frames === 16) {
          // A single loading hitch should not reduce resolution.
          const cadenceMs = (elapsed - longest) / (frames - 1);
          const renderMs = gpuSamples ? gpuMs / gpuSamples : cadenceMs;
          const displayBudgetMs = displayCadence.frameMs - 2;
          const recoveryMs = gpuSamples && heights[level] > 480
            ? Math.min(frameMs * .75, displayBudgetMs * .85)
            : frameMs * .75;
          if (cadenceMs > frameMs + 1 || renderMs > frameMs + 1) {
            // Skip fine steps for a severe overrun, but visit 480p before 360p.
            const target = Math.max(480, heights[level] * Math.sqrt(frameMs / Math.max(cadenceMs, renderMs)));
            if (level < heights.length - 1) {
              level++;
              while (heights[level] > target && level < heights.length - 1) level++;
            }
            fastWindows = 0;
          } else if (gpuSamples && heights[level + 1] > 480 && renderMs > displayBudgetMs * 1.05) {
            // Chase the display refresh rate only within the high-resolution steps.
            level++;
            fastWindows = 0;
          } else if (level > 0 && renderMs < recoveryMs) {
            if (++fastWindows === 6) {
              level--;
              fastWindows = 0;
            }
          } else {
            fastWindows = 0;
          }
          resetWindow();
        }
      }

      if (timer && frames % 8 === 0 && !pending && !gl.getQuery(timer.TIME_ELAPSED_EXT, gl.CURRENT_QUERY)) {
        pending = gl.createQuery();
        if (pending) {
          gl.beginQuery(timer.TIME_ELAPSED_EXT, pending);
          recording = true;
        }
      }
      return heights[level];
    },
    end() {
      if (!recording) return;
      gl.endQuery(timer.TIME_ELAPSED_EXT);
      recording = false;
    },
    dispose() {
      if (pending) gl.deleteQuery(pending);
    }
  };
}

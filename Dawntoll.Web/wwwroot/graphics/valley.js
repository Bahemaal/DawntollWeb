import { createPipeline } from './pipeline.js';
import { controls } from './controls.js';
import { valleyAudio } from '../audio/valley-audio.js';

export async function createDevice(canvas, screen, toggle, receiver, ...shaders) {
  const sound=valleyAudio(screen);
  try {
    const gpu = await createPipeline(canvas,screen,false,sound,...shaders);
    const input = controls(canvas,screen,toggle,receiver);
    return {...gpu, ambience:sound.ambience, playSounds:sound.playSounds, input:input.input,
      dispose() { sound.dispose(); input.dispose(); gpu.dispose(); }};
  } catch(error) { sound.dispose(); throw error; }
}

export async function createFlyover(canvas, still, receiver, ...shaders) {
  canvas.hidden = false;
  still.hidden = true;
  const gpu = await createPipeline(canvas,null,true,null,...shaders);
  let frame = null, last = -Infinity, visible = false, frozen = false;
  const render = now => {
    frame = requestAnimationFrame(render);
    if (now-last < 1000/24) return;
    last = now;
    receiver.invokeMethod('Fly',now);
  };
  function updatePlayback() {
    if (visible && !document.hidden && !frozen) {
      if (frame === null) frame = requestAnimationFrame(render);
    } else {
      cancelAnimationFrame(frame);
      frame = null;
      last = -Infinity;
    }
  }
  const observer = new IntersectionObserver(entries => {
    visible = entries[entries.length-1].isIntersecting;
    updatePlayback();
  });
  observer.observe(canvas);
  document.addEventListener('visibilitychange',updatePlayback);
  return {...gpu, freeze() {
    frozen = true;
    updatePlayback();
    observer.disconnect();
    document.removeEventListener('visibilitychange',updatePlayback);
    still.width=canvas.width; still.height=canvas.height;
    still.getContext('2d').drawImage(canvas,0,0);
    still.hidden=false; canvas.hidden=true;
    gpu.dispose();
  }};
}

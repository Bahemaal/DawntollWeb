import { subscribe } from './library.js';

function sunPosition(image) {
  const canvas = document.createElement('canvas');
  canvas.width = 256;
  canvas.height = 128;
  const ctx = canvas.getContext('2d', { willReadFrequently: true });
  ctx.drawImage(image, 0, 0, 256, 128);
  const pixels = ctx.getImageData(0, 0, 256, 64).data;
  let best = -1, index = 0;
  for (let i = 0; i < pixels.length; i += 4) {
    const brightness = pixels[i] * .38 + pixels[i + 1] * .53 + pixels[i + 2] * .09;
    if (brightness > best) { best = brightness; index = i / 4; }
  }
  return [(index % 256 + .5) / 256, (.5 - (Math.floor(index / 256) + .5) / 128) * Math.PI];
}

export function environmentDevice(gl, scene, sky, preview) {
  const uniforms = new Map();
  for (const program of [sky, scene]) {
    gl.useProgram(program);
    gl.uniform1i(gl.getUniformLocation(program, 'panorama'), 4);
    uniforms.set(program, gl.getUniformLocation(program, 'skySource'));
  }
  const texture = gl.createTexture();
  gl.activeTexture(gl.TEXTURE4);
  gl.bindTexture(gl.TEXTURE_2D, texture);
  gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, 1, 1, 0, gl.RGBA, gl.UNSIGNED_BYTE, new Uint8Array(4));
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
  let source, sun, enabled, disposed;
  async function load(map) {
    const size = Math.min(gl.getParameter(gl.MAX_TEXTURE_SIZE), preview ? 2048 : 4096);
    const image = await createImageBitmap(map.color, { resizeWidth: size, resizeHeight: size / 2, resizeQuality: 'high' });
    try {
      if (disposed || source !== map) return;
      const direction = sunPosition(image);
      gl.activeTexture(gl.TEXTURE4);
      gl.bindTexture(gl.TEXTURE_2D, texture);
      gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, image);
      gl.generateMipmap(gl.TEXTURE_2D);
      sun = direction;
    } finally { image.close(); }
  }
  const stop = subscribe((pack, on) => {
    enabled = on;
    const map = pack?.sky;
    if (map === source || map?.id && source?.id === map.id) return;
    if (map && !on) return;
    source = map;
    sun = null;
    if (map) load(map).catch(() => { if (source === map) source = null; });
  });
  return {
    bind(program) {
      gl.activeTexture(gl.TEXTURE4);
      gl.bindTexture(gl.TEXTURE_2D, texture);
      gl.uniform3f(uniforms.get(program), sun?.[0] ?? 0, sun?.[1] ?? 0, enabled && sun ? 1 : 0);
    },
    dispose() { disposed = true; stop(); gl.deleteTexture(texture); }
  };
}

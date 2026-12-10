import { subscribe } from './library.js';
import { slots } from './source.js';

export function materialDevice(gl, program, depthProgram, preview) {
  gl.useProgram(depthProgram);
  gl.uniform1i(gl.getUniformLocation(depthProgram, 'colorMaps'), 2);
  const cutout = gl.getUniformLocation(depthProgram, 'useMaterials');
  const needles = gl.getUniformLocation(depthProgram, 'foliageLayer');
  const faces = ['face', 'walkerface'].map(name => gl.getUniformLocation(depthProgram, name + 'Layer'));
  gl.useProgram(program);
  const sampler = name => gl.getUniformLocation(program, name);
  const active = sampler('useMaterials');
  const layers = slots.map(slot => sampler(slot + 'Layer'));
  gl.uniform1i(sampler('colorMaps'), 2);
  gl.uniform1i(sampler('detailMaps'), 3);
  const anisotropy = gl.getExtension('EXT_texture_filter_anisotropic');
  function array(unit, size, count) {
    const texture = gl.createTexture();
    gl.activeTexture(gl.TEXTURE0 + unit);
    gl.bindTexture(gl.TEXTURE_2D_ARRAY, texture);
    gl.texStorage3D(gl.TEXTURE_2D_ARRAY, 1 + Math.log2(size), gl.RGBA8, size, size, count);
    gl.texParameteri(gl.TEXTURE_2D_ARRAY, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
    gl.texParameteri(gl.TEXTURE_2D_ARRAY, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
    if (anisotropy) gl.texParameterf(gl.TEXTURE_2D_ARRAY, anisotropy.TEXTURE_MAX_ANISOTROPY_EXT,
      Math.min(4, gl.getParameter(anisotropy.MAX_TEXTURE_MAX_ANISOTROPY_EXT)));
    return texture;
  }
  function bind(unit, texture) {
    gl.activeTexture(gl.TEXTURE0 + unit);
    gl.bindTexture(gl.TEXTURE_2D_ARRAY, texture);
  }
  function upload(unit, texture, size, layer, pixels) {
    bind(unit, texture);
    gl.texSubImage3D(gl.TEXTURE_2D_ARRAY, 0, 0, 0, layer, size, size, 1, gl.RGBA, gl.UNSIGNED_BYTE, pixels);
  }
  let colors = array(2, 1, 1), details = array(3, 1, 1);
  let ready, requested, enabled, disposed;
  const bitmap = (blob, size) => createImageBitmap(blob, {
    resizeWidth: size, resizeHeight: size, resizeQuality: 'high', colorSpaceConversion: 'none'
  });
  async function load(pack) {
    requested = pack;
    const names = slots.filter(name => pack[name]);
    const compact = preview || gl.canvas.clientWidth < 750 || navigator.deviceMemory <= 4;
    const colorSize = preview ? 512 : compact ? 1024 : 2048;
    const detailSize = compact ? 512 : 1024;
    const canvas = document.createElement('canvas');
    canvas.width = canvas.height = detailSize;
    const ctx = canvas.getContext('2d', { willReadFrequently: true });
    const nextColors = array(2, colorSize, names.length);
    const nextDetails = array(3, detailSize, names.length);
    async function read(blob, fallback) {
      if (blob) {
        const image = await bitmap(blob, detailSize);
        ctx.drawImage(image, 0, 0);
        image.close();
      } else {
        ctx.fillStyle = fallback;
        ctx.fillRect(0, 0, detailSize, detailSize);
      }
      return ctx.getImageData(0, 0, detailSize, detailSize).data;
    }
    try {
      for (const [layer, name] of names.entries()) {
        const maps = pack[name];
        const color = await bitmap(maps.color, colorSize);
        if (disposed || requested !== pack) { color.close(); return; }
        upload(2, nextColors, colorSize, layer, color);
        color.close();
        const normal = await read(maps.normal, 'rgb(128 128 255)');
        const rough = await read(maps.roughness, 'rgb(184 184 184)');
        for (let i = 3; i < normal.length; i += 4) normal[i] = rough[i - 3];
        if (disposed || requested !== pack) return;
        upload(3, nextDetails, detailSize, layer, new Uint8Array(normal.buffer));
      }
      for (const [unit, texture] of [[2, nextColors], [3, nextDetails]]) {
        bind(unit, texture);
        gl.generateMipmap(gl.TEXTURE_2D_ARRAY);
      }
      gl.deleteTexture(colors);
      gl.deleteTexture(details);
      colors = nextColors;
      details = nextDetails;
      gl.useProgram(program);
      slots.forEach((name, i) => gl.uniform1i(layers[i], names.indexOf(name)));
      gl.useProgram(depthProgram);
      gl.uniform1i(needles, names.indexOf('foliage'));
      gl.uniform1i(faces[0], names.indexOf('face'));
      gl.uniform1i(faces[1], names.indexOf('walkerface'));
      ready = pack;
    } finally {
      if (colors !== nextColors) gl.deleteTexture(nextColors);
      if (details !== nextDetails) gl.deleteTexture(nextDetails);
    }
  }
  let lastDepthPack;
  const stop = subscribe((pack, on) => {
    enabled = on;
    if (pack && on && requested !== pack && slots.some(name => pack[name]))
      load(pack).catch(() => { if (requested === pack) requested = null; });
  });
  return {
    bindDepth() {
      const current=enabled ? ready : null;
      gl.uniform1i(cutout,current ? 1 : 0);
      bind(2,colors);
      const changed=current!==lastDepthPack;
      lastDepthPack=current;
      return changed;
    },
    bind() {
      gl.uniform1i(active, !!ready && enabled ? 1 : 0);
      bind(2, colors);
      bind(3, details);
    },
    dispose() {
      disposed = true;
      stop();
      gl.deleteTexture(colors);
      gl.deleteTexture(details);
    }
  };
}

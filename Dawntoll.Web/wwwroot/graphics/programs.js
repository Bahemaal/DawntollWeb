export async function linkPrograms(gl, sources) {
  const parallel=gl.getExtension('KHR_parallel_shader_compile');
  const shaders=new Map(), programs=[];
  try {
    function shader(type,source) {
      if (!shaders.has(source)) {
        const handle=gl.createShader(type);
        gl.shaderSource(handle,source);
        gl.compileShader(handle);
        shaders.set(source,handle);
      }
      return shaders.get(source);
    }
    for (const [vertex,fragment] of sources) {
      const program=gl.createProgram();
      programs.push(program);
      gl.attachShader(program,shader(gl.VERTEX_SHADER,vertex));
      gl.attachShader(program,shader(gl.FRAGMENT_SHADER,fragment));
      gl.linkProgram(program);
    }
    gl.flush();
    if (parallel) {
      while (!gl.isContextLost() && programs.some(p=>!gl.getProgramParameter(p,parallel.COMPLETION_STATUS_KHR)))
        await new Promise(resolve=>setTimeout(resolve,16));
    }
    for (const program of programs) {
      if (gl.getProgramParameter(program,gl.LINK_STATUS)) continue;
      const details=gl.getProgramInfoLog(program) || [...shaders.values()].map(s=>gl.getShaderInfoLog(s)).filter(Boolean).join('\n');
      throw Error(details || 'Не удалось подготовить шейдеры сцены.');
    }
    return programs;
  } catch (error) {
    for (const program of programs) gl.deleteProgram(program);
    throw error;
  } finally {
    for (const shader of shaders.values()) gl.deleteShader(shader);
  }
}

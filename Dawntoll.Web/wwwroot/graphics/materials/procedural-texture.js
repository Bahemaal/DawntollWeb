export function bakeTile(gl,compile,vertex,fragment,programs,sampler,unit,width,height) {
  const program=compile(vertex,fragment);
  const texture=gl.createTexture();
  const framebuffer=gl.createFramebuffer();
  gl.activeTexture(gl.TEXTURE0+unit);
  gl.bindTexture(gl.TEXTURE_2D,texture);
  gl.texStorage2D(gl.TEXTURE_2D,1+Math.log2(Math.max(width,height)),gl.RGBA8,width,height);
  gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_MIN_FILTER,gl.LINEAR_MIPMAP_LINEAR);
  if(width!==height) gl.texParameteri(gl.TEXTURE_2D,gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE);
  const anisotropy=gl.getExtension('EXT_texture_filter_anisotropic');
  if(anisotropy) gl.texParameterf(gl.TEXTURE_2D,anisotropy.TEXTURE_MAX_ANISOTROPY_EXT,
    Math.min(4,gl.getParameter(anisotropy.MAX_TEXTURE_MAX_ANISOTROPY_EXT)));
  gl.bindFramebuffer(gl.FRAMEBUFFER,framebuffer);
  gl.framebufferTexture2D(gl.FRAMEBUFFER,gl.COLOR_ATTACHMENT0,gl.TEXTURE_2D,texture,0);
  gl.viewport(0,0,width,height);
  gl.useProgram(program);
  gl.drawArrays(gl.TRIANGLES,0,3);
  gl.bindFramebuffer(gl.FRAMEBUFFER,null);
  gl.generateMipmap(gl.TEXTURE_2D);
  gl.deleteFramebuffer(framebuffer);
  gl.deleteProgram(program);
  for(const consumer of programs) {
    gl.useProgram(consumer);
    gl.uniform1i(gl.getUniformLocation(consumer,sampler),unit);
  }
  gl.activeTexture(gl.TEXTURE0);
  return texture;
}

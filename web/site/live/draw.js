// Draws what the plugin's screen came up with: triangles with a colour and a piece of a texture. Plain WebGL 2, no library.

const POINT = `#version 300 es
layout(location=0) in vec2 at;
layout(location=1) in vec2 uv;
layout(location=2) in vec4 colour;
uniform vec2 size;
out vec2 on;
out vec4 tint;
void main() { on = uv; tint = colour; gl_Position = vec4(at.x / size.x * 2.0 - 1.0, 1.0 - at.y / size.y * 2.0, 0.0, 1.0); }`;

const PIXEL = `#version 300 es
precision mediump float;
in vec2 on;
in vec4 tint;
uniform sampler2D picture;
out vec4 shown;
void main() { shown = tint * texture(picture, on); shown.rgb *= shown.a; }`;

export class Drawing {
  constructor(canvas) {
    this.canvas = canvas;
    const gl = (this.gl = canvas.getContext('webgl2', { alpha: false, antialias: true, powerPreference: 'low-power' }));
    if (!gl) throw new Error('no webgl 2');
    const program = gl.createProgram();
    for (const [kind, text] of [[gl.VERTEX_SHADER, POINT], [gl.FRAGMENT_SHADER, PIXEL]]) {
      const shader = gl.createShader(kind);
      gl.shaderSource(shader, text);
      gl.compileShader(shader);
      gl.attachShader(program, shader);
    }
    gl.linkProgram(program);
    if (!gl.getProgramParameter(program, gl.LINK_STATUS)) throw new Error(gl.getProgramInfoLog(program));
    gl.useProgram(program);
    this.size = gl.getUniformLocation(program, 'size');
    gl.bindVertexArray(gl.createVertexArray());
    gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer());
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, gl.createBuffer());
    [0, 1, 2].forEach((slot) => gl.enableVertexAttribArray(slot));
    gl.vertexAttribPointer(0, 2, gl.FLOAT, false, 20, 0);
    gl.vertexAttribPointer(1, 2, gl.FLOAT, false, 20, 8);
    gl.vertexAttribPointer(2, 4, gl.UNSIGNED_BYTE, true, 20, 16);
    gl.enable(gl.BLEND);
    gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA);
    this.textures = [];
    this.clear();
  }

  /** The page's own colour, for before the first frame and round a window's corners. */
  clear() {
    const { gl } = this;
    gl.disable(gl.SCISSOR_TEST);
    gl.clearColor(0x14 / 255, 0x12 / 255, 0x1c / 255, 1);
    gl.clear(gl.COLOR_BUFFER_BIT);
    gl.enable(gl.SCISSOR_TEST);
  }

  /** A sheet of letters and icons; the first of them takes the place of all there were, at another size. */
  texture({ sheet, numbers, wide, high }) {
    const gl = this.gl;
    if (sheet === 0) this.textures.splice(0).forEach((old) => gl.deleteTexture(old));
    const texture = gl.createTexture();
    gl.bindTexture(gl.TEXTURE_2D, texture);
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, wide, high, 0, gl.RGBA, gl.UNSIGNED_BYTE, new Uint8Array(numbers));
    for (const [what, how] of [[gl.TEXTURE_MIN_FILTER, gl.LINEAR], [gl.TEXTURE_MAG_FILTER, gl.LINEAR], [gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE], [gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE]])
      gl.texParameteri(gl.TEXTURE_2D, what, how);
    this.textures[sheet] = texture;
  }

  draw({ vertices, indices, commands }) {
    const { gl, canvas } = this;
    const [wide, high] = [canvas.width, canvas.height];
    this.clear();
    gl.viewport(0, 0, wide, high);
    gl.uniform2f(this.size, wide, high);
    gl.bufferData(gl.ARRAY_BUFFER, vertices, gl.STREAM_DRAW);
    gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, indices, gl.STREAM_DRAW);
    const steps = new Float32Array(commands);
    for (let i = 0; i < steps.length; i += 7) {
      const [left, top, right, bottom, sheet, first, count] = steps.subarray(i, i + 7);
      const [x, y] = [Math.max(0, Math.floor(left)), Math.max(0, Math.floor(top))];
      const [w, h] = [Math.min(wide, Math.ceil(right)) - x, Math.min(high, Math.ceil(bottom)) - y];
      if (w <= 0 || h <= 0) continue;
      gl.bindTexture(gl.TEXTURE_2D, this.textures[sheet - 1]);
      gl.scissor(x, high - y - h, w, h);
      gl.drawElements(gl.TRIANGLES, count, gl.UNSIGNED_INT, first * 4);
    }
  }
}

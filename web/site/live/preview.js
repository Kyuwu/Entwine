// The live windows of the plugin on the page: the stage at the top with its buttons, and the windows beside the text. The plugin runs once, in a
// worker; each canvas here is one picture of it, with its own mouse and keys.
import { Drawing } from './draw.js';

const stage = document.querySelector('#stage');
const note = document.querySelector('#stage-note');
const walk = document.querySelector('#walk-note');
const buttons = document.querySelector('#together');

/** The mouse's looks by ImGui's numbers, from -1. */
const LOOKS = ['none', 'default', 'text', 'move', 'ns-resize', 'ew-resize', 'nesw-resize', 'nwse-resize', 'pointer', 'not-allowed'];
const [MOUSE, KEYS, WINDOW, UP] = [1, 2, 4, 8];

let worker;
let letters = null;
let failed = false;
const tell = (what) => worker.postMessage(what);

/** How many pixels one of the plugin's is: as the screen has it, and on a narrow screen a little less, so its windows fit. */
const dense = () => Math.min(window.devicePixelRatio || 1, 2);
const scale = () => dense() * Math.min(1, Math.max(document.documentElement.clientWidth / 500, 0.72));

/** One canvas with windows of the plugin in it. */
class Picture {
  constructor(canvas) {
    this.canvas = canvas;
    this.name = canvas.dataset.live;
    this.drawing = new Drawing(canvas);
    this.frame = null;
    this.flags = 0;
    this.inSight = false;
    new ResizeObserver(() => this.fit()).observe(canvas);
    new IntersectionObserver(([entry]) => {
      this.inSight = entry.isIntersecting;
      this.run();
    }).observe(canvas);
    this.listen();
  }

  /** The canvas's size in pixels, for the plugin to fill. */
  fit() {
    const { canvas } = this;
    const [wide, high] = [canvas.clientWidth, canvas.clientHeight].map((v) => Math.round(v * dense()));
    if (!wide || !high || (canvas.width === wide && canvas.height === high)) return;
    [canvas.width, canvas.height] = [wide, high];
    tell({ do: 'size', name: this.name, wide, high });
  }

  open() {
    this.flags = 0;
    const { canvas } = this;
    [canvas.width, canvas.height] = [canvas.clientWidth, canvas.clientHeight].map((v) => Math.max(1, Math.round(v * dense())));
    tell({ do: 'open', name: this.name, wide: canvas.width, high: canvas.height });
    this.run();
  }

  /** Only what somebody looks at goes on. */
  run() {
    tell({ do: 'run', name: this.name, on: this.inSight && !document.hidden });
  }

  took(frame) {
    if (this.name === 'stage' && buttons.hidden) {
      note.hidden = true;
      buttons.hidden = false;
      press('hands');
    }
    this.frame = frame;
    if (frame.flags === this.flags) return;
    if (frame.flags & ~this.flags & UP) stage.scrollIntoView({ behavior: 'smooth', block: 'center' });
    this.flags = frame.flags;
    this.canvas.style.cursor = LOOKS[this.flags >> 8] ?? 'default';
    this.canvas.dataset.window = this.flags & WINDOW ? 'open' : 'none';
  }

  draw() {
    if (!this.frame) return;
    this.drawing.draw(this.frame);
    this.frame = null;
  }

  listen() {
    const { canvas, name } = this;
    const away = () => tell({ do: 'point', name, x: -1e6, y: -1e6 });
    const point = (e) => {
      const box = canvas.getBoundingClientRect();
      tell({ do: 'point', name, x: ((e.clientX - box.left) / box.width) * canvas.width, y: ((e.clientY - box.top) / box.height) * canvas.height });
    };
    const button = (e, down) => tell({ do: 'button', name, button: [0, 2, 1][e.button] ?? 0, down });
    canvas.addEventListener('pointerdown', (e) => {
      canvas.setPointerCapture(e.pointerId);
      point(e);
      button(e, true);
    });
    canvas.addEventListener('pointermove', point);
    for (const end of ['pointerup', 'pointercancel'])
      canvas.addEventListener(end, (e) => {
        point(e);
        button(e, false);
        // A finger that is gone points at nothing.
        if (e.pointerType !== 'mouse') away();
      });
    canvas.addEventListener('pointerleave', (e) => e.buttons || away());
    canvas.addEventListener('contextmenu', (e) => e.preventDefault());

    // Over a window that scrolls the wheel is the window's; with ctrl, or a pinch, the stage comes nearer; else it scrolls the page.
    canvas.addEventListener(
      'wheel',
      (e) => {
        const lines = e.deltaMode === 1 ? 1 / 3 : 1 / 100;
        if (e.ctrlKey && name === 'stage') tell({ do: 'zoom', by: Math.exp(e.deltaY * lines * 0.25) });
        else if (this.flags & MOUSE && name !== 'menu') tell({ do: 'wheel', name, x: -e.deltaX * lines, y: -e.deltaY * lines });
        else return;
        e.preventDefault();
      },
      { passive: false },
    );

    // Every key goes to the plugin; the page only leaves those alone that it wants, or its keys would scroll the page as well.
    const key = (e, down) => {
      const wants = this.flags & KEYS || (e.key === 'Alt' && name === 'stage');
      tell({ do: 'key', name, key: e.key, down, ctrl: e.ctrlKey || e.metaKey, shift: e.shiftKey, alt: e.altKey });
      if (wants) e.preventDefault();
    };
    canvas.addEventListener('keydown', (e) => key(e, true));
    canvas.addEventListener('keyup', (e) => key(e, false));
  }
}

let pictures = [];

function fail(text) {
  failed = true;
  worker?.terminate();
  buttons.hidden = true;
  note.hidden = false;
  note.textContent = text;
  document.documentElement.dataset.still = '';
}

function heard({ data }) {
  if (data.is === 'frame') {
    pictures.find((picture) => picture.name === data.name).took(data);
  } else if (data.is === 'texture') {
    letters = data;
    pictures.forEach((picture) => {
      picture.drawing.texture(data);
      picture.frame = null;
    });
  } else if (data.is === 'loading') {
    note.textContent = `waking it up... ${data.done} of ${data.all}`;
  } else if (data.is === 'failed') {
    stopped(data.why);
  }
}

/** It stopped with an error: it begins anew, unless it has just done so. */
let began = 0;
function stopped(why) {
  if (failed) return;
  console.error(why);
  if (performance.now() - began < 20000) fail("the live preview doesn't work here, sorry. everything below still does");
  else begin();
}

function begin() {
  worker?.terminate();
  began = performance.now();
  buttons.hidden = true;
  walk.hidden = true;
  note.hidden = false;
  note.textContent = 'waking it up...';
  worker = new Worker(new URL('worker.js', import.meta.url), { type: 'module' });
  worker.onmessage = heard;
  worker.onerror = (e) => stopped(e.message);
  tell({ do: 'scale', pixels: scale() });
  pictures.forEach((picture) => picture.open());
}

function draw() {
  if (failed) return;
  requestAnimationFrame(draw);
  if (letters) pictures.forEach((picture) => picture.draw());
}

// ---- the buttons on the stage ------------------------------------------------------------------------------------------------

/** Shows which of the things to do together is on. */
function press(now) {
  buttons.querySelectorAll('[data-scene]').forEach((each) => each.setAttribute('aria-pressed', String(each.value === now)));
  walk.hidden = now !== 'walk';
}

buttons.addEventListener('click', ({ target }) => {
  const button = target.closest('button');
  if (!button) return;
  const what = button.value;
  tell({ do: 'ask', what });
  if (button.dataset.scene === undefined && what !== 'over') return;
  press(what === 'over' ? 'hands' : what);
});

// ---- off it goes ------------------------------------------------------------------------------------------------------------

try {
  // Nobody listens yet while the pictures are set up: each is opened as the worker begins.
  worker = { postMessage() {}, terminate() {} };
  pictures = [...document.querySelectorAll('canvas[data-live]')].map((canvas) => new Picture(canvas));
  // It is about 13 MB: with data saver on, only for who asks.
  if (navigator.connection?.saveData) {
    note.textContent = 'tap here to start the live preview (13 MB)';
    stage.addEventListener('pointerdown', begin, { once: true });
  } else begin();
  document.addEventListener('visibilitychange', () => pictures.forEach((picture) => picture.run()));
  addEventListener('resize', () => tell({ do: 'scale', pixels: scale() }));
  requestAnimationFrame(draw);
} catch (error) {
  console.error(error);
  fail('the live preview needs webgl 2, and your browser has none or it is switched off. everything below still works');
}

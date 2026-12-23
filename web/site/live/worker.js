// Runs the plugin (Entwine.WebPreview, built for the browser) beside the page, so the page never waits for it.
import { dotnet } from './_framework/dotnet.js';

const STEP = 1000 / 60;

let screen;
let frame = {};
let timer;
/** The pictures on the page by name, and when each was last drawn; only those in sight are. */
const views = new Map();
/** The letters can take more than one sheet; those of one size come in order, within one call. */
let sheet = 0;

function tick() {
  timer = undefined;
  const began = performance.now();
  for (const [name, view] of views) {
    if (!view.on) continue;
    const now = performance.now();
    const passed = now - view.last;
    view.last = now;
    frame = {};
    const flags = screen.Frame(name, passed / 1000);
    const { vertices, indices, commands } = frame;
    postMessage({ is: 'frame', name, flags, vertices, indices, commands }, [vertices, indices, commands]);
  }
  // What is left of this step, and always a moment for what the page has to say.
  if ([...views.values()].some((view) => view.on)) timer = setTimeout(tick, Math.max(1, STEP - (performance.now() - began)));
}

const does = {
  open: ({ name, wide, high }) => {
    sheet = 0;
    screen.Open(name, wide, high);
    views.set(name, { on: false, last: 0 });
  },
  run: ({ name, on }) => {
    const view = views.get(name);
    if (on && !view.on) view.last = performance.now() - STEP;
    view.on = on;
    timer ??= setTimeout(tick, 0);
  },
  size: (m) => screen.Resize(m.name, m.wide, m.high),
  scale: (m) => {
    sheet = 0;
    screen.Scale(m.pixels);
  },
  point: (m) => screen.Point(m.name, m.x, m.y),
  button: (m) => screen.Button(m.name, m.button, m.down),
  wheel: (m) => screen.Wheel(m.name, m.x, m.y),
  zoom: (m) => screen.Zoom(m.by),
  key: (m) => screen.Key(m.name, m.key, m.down, m.ctrl, m.shift, m.alt),
  ask: (m) => screen.Ask(m.what),
  state: () => postMessage({ is: 'state', state: screen.State() }),
};

const waiting = [];
onmessage = ({ data }) => (screen ? does[data.do](data) : waiting.push(data));

const file = async (name) => new Uint8Array(await (await fetch(new URL(name, import.meta.url))).arrayBuffer());

try {
  const [runtime, text, icons] = await Promise.all([
    dotnet.withModuleConfig({ onDownloadResourceProgress: (done, all) => postMessage({ is: 'loading', done, all }) }).create(),
    file('text.otf'),
    file('icons.otf'),
  ]);
  runtime.setModuleImports('stage', {
    take(what, view, wide, high) {
      const numbers = view.slice().buffer;
      if (what === 'texture') postMessage({ is: 'texture', sheet: sheet++, numbers, wide, high }, [numbers]);
      else frame[what] = numbers;
    },
  });
  const { Program } = (await runtime.getAssemblyExports(runtime.getConfig().mainAssemblyName)).Entwine.WebPreview;
  // The page said how big everything is drawn before anything else.
  Program.Start(text, icons, waiting.findLast((m) => m.do === 'scale').pixels);
  screen = Program;
  waiting.splice(0).forEach((data) => does[data.do](data));
} catch (error) {
  postMessage({ is: 'failed', why: String(error?.stack ?? error) });
}

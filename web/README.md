# entwine.kyuwu.com

The site for Entwine. Plain static files: no dependencies, no external requests, and no build step but for the live
preview, whose built files are in here too.

## Deploy

`compose.yml` in the repository root serves this `web` folder as `entwine.kyuwu.com`, behind the Traefik on the
server (`docker compose up -d`, once). The folder is mounted as it is, so an edit to a file here is live right
away. Only a change to `Caddyfile` needs `docker compose restart`.

## Files

| File | What |
|---|---|
| `index.html` | the page: the live preview, and the words under it |
| `help.html` | what to check when it does not work, and whether it is safe (from `docs/SAFETY.md`) |
| `site/site.css` | all styles: the plugin's own colours, system fonts |
| `site/site.js` | the Copy button |
| `site/live/preview.js`, `draw.js`, `worker.js` | the live preview's own page side: its buttons, mouse and keys, its drawing (WebGL 2), and the worker the plugin runs in |
| `site/live/_framework/`, `site/live/*.otf` | built, never edited: the plugin itself for the browser, and its two fonts (see below) |
| `site/window.png`, `site/menu.png` | pictures of two windows from before the page had them live; no page shows them any more |
| `site/og.png` | 1200 x 630 share image, rendered from `docs/og-card.html` (how is written at its top) |
| `site/entwine-logo.svg`, `site/entwine-logo.png` | the logo to download: a copy of `favicon.svg`, and that drawn at 1024 x 1024 on a transparent background |
| `site/entwine-icon.png` | the plugin installer's icon to download, a copy of `Entwine/images/icon.png` |
| `favicon.svg`, `favicon.ico` | the two rings |

## The live preview

The stage at the top of the page and the windows beside the text are the plugin itself, not pictures or copies of it:
`Entwine.WebPreview` builds the plugin's own sources for the browser (WebAssembly), with the picture tool's stand-in for
the game and two made-up skeletons. So a release changes them only once it is built again:

```
Entwine.WebPreview/setup.ps1     # once: Microsoft's WebAssembly tools (2 GB, in ~/.dotnet-wasm) and Dalamud's ImGui source
Entwine.WebPreview/publish.ps1   # each time: builds it and puts it in site/live
```

- After a Dalamud update run `setup.ps1` again: it takes the ImGui that belongs to the Dalamud installed here.
- Each `<canvas data-live="...">` on the page is one picture of it: `stage`, `touch`, `pairs`, `anims` or `menu` (`Program.Open`).
  All but `menu` share one plugin, so a switch in one changes the others. Only those in sight run.
- Adult content is always off on the stage and in the windows that go with it. `menu` is the intimate menu's window alone,
  with nobody in it. No sound or game file is in any of it.
- The Animations tab there has Entwine's own animations (`Entwine/Anims/OwnAnims.cs`), laid on the two by the plugin's
  own layer (`StageAnims.cs`). No mod is in it.
- It walks the two around for show. The page says that the plugin never moves your character; keep that line.
- The `Caddyfile` allows WebAssembly under `/site/live/` only. `X-Content-Type-Options` needs `.wasm` served as
  `application/wasm`, which Caddy does by itself.

## Keeping it true

The page was last checked against the plugin at 1.9.0.0. When a feature changes, change its text here too.

The section "new in 1.9 (testing)" was written from the notes of the testing build 1.9.0.0. When 1.9 is released to everyone: move
its lines into the sections they belong to, change "1.8 is out" and the "what's missing" line, and build the live preview again.

- No inline styles or scripts: the `Caddyfile` forbids them. Every style goes in `site.css`, every script in `site.js`.
- The page is openly 18+. It leads with the two main features, holding hands and parts that go in, in that
  order, as its owner asked (2026-12-08).
- It talks like its owner, not like a product page: lowercase, casual, a bit clueless and funny ("uhhh hi. i made
  an ffxiv plugin"). The owner asked for this on 2026-12-08 because the polished version read as written by AI. So
  no taglines and no neat, parallel lines. A small joke now and then is fine, as long as every line stays true.
  Code, the install address and the legal line in the footer stay exact.
- Keep it short. No decoration that does not help someone understand or install the plugin.

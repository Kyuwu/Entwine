# entwine.kyuwu.com

The site for Entwine. Plain static files: no build step, no dependencies, no external requests.

## Deploy

`compose.yml` in the repository root serves this `web` folder as `entwine.kyuwu.com`, behind the Traefik on the
server (`docker compose up -d`, once). The folder is mounted as it is, so an edit to a file here is live right
away. Only a change to `Caddyfile` needs `docker compose restart`.

## Files

| File | What |
|---|---|
| `index.html` | the page |
| `help.html` | what to check when it does not work, and whether it is safe (from `docs/SAFETY.md`) |
| `site/site.css` | all styles: the plugin's own colours, system fonts |
| `site/site.js` | the Copy button |
| `site/window.png` | the plugin's window with a scene, cut from `preview/overview-scene.png` drawn with `ENTWINE_ZOOM=1.5` (shown at 470 x 737) |
| `site/menu.png` | the intimate mode menu, cut from `preview/intimate-menu-tools-3-synced.png` drawn with `ENTWINE_ZOOM=1.5` (shown at 328 x 403) |
| `site/og.png` | 1200 x 630 share image, rendered from `docs/og-card.html` (how is written at its top) |
| `site/entwine-logo.svg`, `site/entwine-logo.png` | the logo to download: a copy of `favicon.svg`, and that drawn at 1024 x 1024 on a transparent background |
| `site/entwine-icon.png` | the plugin installer's icon to download, a copy of `Entwine/images/icon.png` |
| `favicon.svg`, `favicon.ico` | the two rings |

## Keeping it true

The page was last checked against the plugin at 1.7.0.0. When a feature changes, change its text here too.

- No inline styles or scripts: the `Caddyfile` forbids them. Every style goes in `site.css`, every script in `site.js`.
- The page is openly 18+. It leads with the two main features, holding hands and parts that go in, in that
  order, as its owner asked (2026-12-08).
- It talks like its owner, not like a product page: lowercase, casual, a bit clueless and funny ("uhhh hi. i made
  an ffxiv plugin"). The owner asked for this on 2026-12-08 because the polished version read as written by AI. So
  no taglines and no neat, parallel lines. A small joke now and then is fine, as long as every line stays true.
  Code, the install address and the legal line in the footer stay exact.
- Keep it short. No decoration that does not help someone understand or install the plugin.

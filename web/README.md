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
| `site/site.css` | all styles: the plugin's own colours, system fonts |
| `site/site.js` | the Copy button |
| `site/window.png` | the plugin's window with a scene, cut from `preview/main-scene.png` |
| `site/intimate.png` | the Intimate card, cut from `preview/intimate-mine.png` |
| `site/og.png` | 1200 x 630 share image |
| `favicon.svg`, `favicon.ico` | the two rings |

## Keeping it true

The page was last checked against the plugin at 0.19.2.0. When a feature changes, change its text here too.

- No inline styles or scripts: the `Caddyfile` forbids them. Every style goes in `site.css`, every script in `site.js`.
- The page is openly 18+ and leads with the lewd side, as its owner asked (2026-12-08). "Coming next" must only name what is not out yet: move it up once it ships.
- Keep it short. No decoration that does not help someone understand or install the plugin.

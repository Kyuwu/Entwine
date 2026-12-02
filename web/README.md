# entwine.kyuwu.com

The site for Entwine. Plain static files: no build step, no dependencies, no external requests.

## Deploy

`compose.yml` in the repository root serves this `web` folder as `entwine.kyuwu.com`, behind the Traefik on the
server (`docker compose up -d`, once). The folder is mounted as it is, so an edit to a file here is live right
away. Only a change to `Caddyfile` needs `docker compose restart`.

## Files

| File | What |
|---|---|
| `index.html` | the page, with the drawings as inline SVG: the two rings (the mark) and the pair holding hands |
| `site/site.css` | all styles; the first part is shared with the other Kyuwu sites, Entwine's own pieces come after |
| `site/site.js` | scroll reveal, the hero's tilt, the Copy button |
| `site/og.png` | 1200 x 630 share image |
| `favicon.svg`, `favicon.ico` | the two rings |

## Keeping it true

Every claim on the page was checked against the plugin's code and README at version 0.1.1.0, the release people
can install. When a feature changes, update the matching text in `index.html`. In particular:

- The box "With friends" says that passing setups to pairs through a sync plugin is on the way. Change it once
  0.2.0.0 is released, and again once a sync plugin carries it.
- The address to install from is the one in the main README. If it ever moves, it is in the page twice: the
  box under the buttons and the first of the three steps (which links to that box).
- The inline script in `<head>` is allowed by its hash in `Caddyfile`; change one and the other must follow.

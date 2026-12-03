# Diagrams

`architecture.html` is the source of the "How it works" diagram in the main README. It is a self-contained page (HTML, CSS and inline SVG) with a light and a dark version, chosen by `prefers-color-scheme`.

To update the images after editing the page, run this from the repository root:

```bash
py -3 docs/diagrams/render.py
```

This writes `docs/images/architecture-light.png` and `docs/images/architecture-dark.png`, 1600 px wide (800 CSS px at 2x). The script stops if any card text is too wide for its card, and keeps each PNG under 400 KB.

It needs Python 3 with Playwright and Pillow:

```bash
pip install playwright pillow
python -m playwright install chromium
```

The arrow positions in the page are fixed numbers that match the card positions, so move both together.

Icons: [Lucide](https://lucide.dev), ISC License.

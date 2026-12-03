"""Render architecture.html to the light and dark PNGs used in the README.

Run from the repository root:
    py -3 docs/diagrams/render.py

Needs Python 3 with Playwright and Pillow:
    pip install playwright pillow
    python -m playwright install chromium

Writes docs/images/architecture-light.png and docs/images/architecture-dark.png
(800 CSS px wide at device scale factor 2, so 1600 px wide). Stops if any card text
overflows its card. Recompresses each PNG and keeps it under 400 KB.
"""
from pathlib import Path

from PIL import Image
from playwright.sync_api import sync_playwright

HERE = Path(__file__).resolve().parent
SOURCE = HERE / "architecture.html"
OUT_DIR = HERE.parent / "images"
MAX_BYTES = 400 * 1024

# Any card text wider than its box, as "title: overflow in px"
OVERFLOW_CHECK = """
() => [...document.querySelectorAll('.card')].flatMap(card => {
  const box = card.getBoundingClientRect();
  return [...card.querySelectorAll('.title, .sub')]
    .map(el => ({ text: el.textContent, over: el.getBoundingClientRect().right - (box.right - 14) }))
    .filter(t => t.over > 0)
    .map(t => `${t.text}: ${t.over.toFixed(1)} px`);
})
"""


def compress(path: Path) -> None:
    """Re-save losslessly; if still too big, reduce to a 256-colour palette (like pngquant)."""
    image = Image.open(path).convert("RGB")
    image.save(path, optimize=True)
    if path.stat().st_size > MAX_BYTES:
        image.quantize(colors=256, dither=Image.Dither.FLOYDSTEINBERG).save(path, optimize=True)
    if path.stat().st_size > MAX_BYTES:
        raise SystemExit(f"{path.name} is still over 400 KB")


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    with sync_playwright() as p:
        browser = p.chromium.launch()
        for scheme in ("light", "dark"):
            page = browser.new_page(
                viewport={"width": 800, "height": 700},
                device_scale_factor=2,
                color_scheme=scheme,
            )
            page.goto(SOURCE.as_uri())
            page.evaluate("document.fonts.ready")
            overflow = page.evaluate(OVERFLOW_CHECK)
            if overflow:
                raise SystemExit("Text overflows its card: " + "; ".join(overflow))
            target = OUT_DIR / f"architecture-{scheme}.png"
            page.locator("#diagram").screenshot(path=str(target))
            compress(target)
            width, height = Image.open(target).size
            print(f"{target.relative_to(HERE.parent.parent)}: {width}x{height}, {target.stat().st_size // 1024} KB")
            page.close()
        browser.close()


if __name__ == "__main__":
    main()

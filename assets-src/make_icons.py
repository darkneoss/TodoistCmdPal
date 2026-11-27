"""Render icon.svg's simple geometry with Pillow at 4x, without extra dependencies.

Run: python assets-src/make_icons.py (from any working directory).
The SVG is the source of the rectangle, check path, colors and stroke width.
"""
from pathlib import Path
import re
import xml.etree.ElementTree as ET
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent
ASSETS = ROOT.parent / 'TodoistExtension' / 'Assets'
SIZES = {
    'LockScreenLogo.scale-200.png': (48, 48),
    'SplashScreen.scale-200.png': (1240, 600),
    'Square150x150Logo.scale-200.png': (300, 300),
    'Square44x44Logo.scale-200.png': (88, 88),
    'Square44x44Logo.targetsize-24_altform-unplated.png': (24, 24),
    'StoreLogo.png': (50, 50),
    'Wide310x150Logo.scale-200.png': (620, 300),
}


def render(size):
    svg = ET.parse(ROOT / 'icon.svg').getroot()
    rect, path = list(svg)
    width, height = size
    factor = 4
    canvas = Image.new('RGBA', (width * factor, height * factor))
    draw = ImageDraw.Draw(canvas)
    # Wide and splash canvases retain generous transparent margins.
    side = min(size) * (0.65 if width != height else 1)
    scale = side * factor / 256
    ox, oy = (width - side) * factor / 2, (height - side) * factor / 2

    def point(x, y):
        return (ox + x * scale, oy + y * scale)

    x, y, w, h, radius = (float(rect.attrib[k]) for k in ('x', 'y', 'width', 'height', 'rx'))
    draw.rounded_rectangle((*point(x, y), *point(x + w, y + h)),
                           radius=radius * scale, fill=rect.attrib['fill'])
    coords = list(map(float, re.findall(r'[-\d.]+', path.attrib['d'])))
    points = [point(*coords[i:i + 2]) for i in range(0, len(coords), 2)]
    stroke = float(path.attrib['stroke-width']) * scale
    draw.line(points, fill=path.attrib['stroke'], width=round(stroke), joint='curve')
    for px, py in points:
        r = stroke / 2
        draw.ellipse((px - r, py - r, px + r, py + r), fill=path.attrib['stroke'])
    return canvas.resize(size, Image.Resampling.LANCZOS)


def render_circle(color):
    canvas = Image.new('RGBA', (128, 128))
    ImageDraw.Draw(canvas).ellipse((16, 16, 112, 112), fill=color)
    return canvas.resize((32, 32), Image.Resampling.LANCZOS)


def priority_icons():
    colors = ['#D1453B', '#EB8909', '#246FE0', '#999999']
    for priority, color in enumerate(colors, 1):
        render_circle(color).save(ASSETS / f'priority-p{priority}.png', optimize=True)
    project_colors = ['#B8255F', '#DC4C3E', '#C77100', '#B29104', '#949C31', '#65A33A', '#369307', '#42A393', '#148FAD', '#319DC0', '#6988A4', '#4180FF', '#692EC2', '#CA3FEE', '#A4698C', '#E05095', '#C9766F', '#808080', '#999999', '#8F7A69']
    for color in project_colors:
        render_circle(color).save(ASSETS / f'project-{color[1:]}.png', optimize=True)


if __name__ == '__main__':
    priority_icons()
    for name, size in SIZES.items():
        target = ASSETS / name
        render(size).save(target, optimize=True)
        print(f'{target.name}: {size[0]}x{size[1]}, {target.stat().st_size} bytes')
    gallery = ROOT / 'icon-256.png'
    render((256, 256)).save(gallery, optimize=True)
    assert gallery.stat().st_size <= 100_000
    print(f'{gallery.name}: 256x256, {gallery.stat().st_size} bytes')

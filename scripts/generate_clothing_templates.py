#!/usr/bin/env python3
"""
generate_clothing_templates.py

Generates UV-accurate clothing templates (shirt + pants) for GoScriptBuild
with per-direction panels (FRONT, BACK, LEFT, RIGHT, TOP, BOTTOM) for each
body part. Each body part gets a rectangular region on the template, divided
into a 3x2 grid of direction sub-panels:

    +----------+----------+----------+
    |  FRONT   |   TOP    |   BACK   |
    +----------+----------+----------+
    |   LEFT   |  RIGHT   |  BOTTOM  |
    +----------+----------+----------+

This lets artists paint each side of each body part independently.
The engine limb.gdshader samples the correct sub-panel based on the
fragment's face-normal direction.

NOTE: The pixel rects actually used by the engine shader are defined in
GoScriptBuildModel.cs (_shirtPanels / _pantsPanels) and mirrored in the
web preview (CharacterPreview.tsx). Those rects are the source of truth
for engine panel mapping; this script generates a general labelled layout
for artist reference.
"""

import os
from PIL import Image, ImageDraw, ImageFont

CANVAS = 1024
MARGIN = 24
GAP = 12

# Direction sub-panel layout within a body-part region (3 columns x 2 rows)
DIRS = ["FRONT", "TOP", "BACK", "LEFT", "RIGHT", "BOTTOM"]
DIR_COLORS = {
    "FRONT": (0, 220, 0),
    "BACK":  (220, 0, 0),
    "LEFT":  (0, 0, 220),
    "RIGHT": (220, 220, 0),
    "TOP":   (220, 0, 220),
    "BOTTOM":(0, 220, 220),
}

# Body part regions on the canvas: (x, y, w, h)
# Shirt parts: torso, left arm, right arm
SHIRT_PARTS = {
    "Torso":   (MARGIN, MARGIN, 420, 460),
    "LeftArm": (MARGIN + 420 + GAP, MARGIN, 180, 460),
    "RightArm":(MARGIN + 420 + GAP + 180 + GAP, MARGIN, 220, 460),
}

# Pants parts: left leg, right leg
PANTS_PARTS = {
    "LeftLeg":  (MARGIN, MARGIN, 300, 460),
    "RightLeg": (MARGIN + 300 + GAP, MARGIN, 300, 460),
}


def draw_part_region(draw, x, y, w, h, part_name, font_bold, font_small):
    """Draw one body part region divided into 6 direction sub-panels."""
    cols = 3
    rows = 2
    cw = w / cols
    ch = h / rows

    for i, d in enumerate(DIRS):
        col = i % cols
        row = i // cols
        dx = x + col * cw
        dy = y + row * ch
        color = DIR_COLORS[d]

        # Fill sub-panel
        draw.rectangle([dx, dy, dx + cw, dy + ch], fill=color)

        # Border
        draw.rectangle([dx, dy, dx + cw, dy + ch], outline=(40, 40, 50), width=2)

        # Label
        label = f"{part_name} {d}"
        bbox = draw.textbbox((0, 0), label, font=font_bold)
        lw = bbox[2] - bbox[0]
        lh = bbox[3] - bbox[1]
        lx = dx + cw / 2 - lw / 2
        ly = dy + ch / 2 - lh / 2
        draw.rectangle([lx - 3, ly - 3, lx + lw + 3, ly + lh + 3], fill=(0, 0, 0))
        draw.text((lx, ly), label, font=font_bold, fill=(255, 255, 255))


def render_template(parts, canvas=CANVAS, title="GSB Clothing Template (UV-Accurate Wrap)"):
    img = Image.new("RGB", (canvas, canvas), (15, 18, 26))
    draw = ImageDraw.Draw(img)

    try:
        font_bold = ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf", 16)
        font_small = ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf", 12)
        font_title = ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf", 24)
    except Exception:
        font_bold = ImageFont.load_default()
        font_small = ImageFont.load_default()
        font_title = ImageFont.load_default()

    # Draw each body part region
    for part_name, (x, y, w, h) in parts.items():
        draw_part_region(draw, x, y, w, h, part_name, font_bold, font_small)

    # Title
    draw.text((canvas / 2, 26), title, font=font_title,
              anchor="mm", fill=(255, 255, 255))

    # Legend
    ly = 58
    draw.text((MARGIN, ly), "Face directions (paint each side independently):", font=font_small, fill=(200, 200, 200))
    ly += 16
    for d, c in DIR_COLORS.items():
        draw.rectangle([MARGIN, ly, MARGIN + 16, ly + 16], fill=c)
        draw.text((MARGIN + 22, ly - 1), d, font=font_small, fill=(255, 255, 255))
        ly += 18

    # Panel map for engine integration
    ly = canvas - 120
    draw.text((MARGIN, ly), "Engine panel map (px):", font=font_small, fill=(200, 200, 200))
    ly += 16
    for part_name, (x, y, w, h) in parts.items():
        cw = w / 3
        ch = h / 2
        for i, d in enumerate(DIRS):
            col = i % 3
            row = i // 3
            dx = x + col * cw
            dy = y + row * ch
            draw.text((MARGIN, ly), f"{part_name} {d}: ({int(dx)},{int(dy)})-({int(dx+cw)},{int(dy+ch)})",
                      font=font_small, fill=(160, 160, 170))
            ly += 14

    return img


def main():
    os.makedirs("new-branding/templates", exist_ok=True)

    # Shirt template: torso + arms
    img = render_template(SHIRT_PARTS, CANVAS, "GSB Shirt Template (Per-Direction Wrap)")
    img.save("new-branding/templates/gsb_shirt_template.png")
    print("Saved new-branding/templates/gsb_shirt_template.png")

    # Pants template: legs
    img = render_template(PANTS_PARTS, CANVAS, "GSB Pants Template (Per-Direction Wrap)")
    img.save("new-branding/templates/gsb_pants_template.png")
    print("Saved new-branding/templates/gsb_pants_template.png")

    # Print panel map for engine integration
    print("\n=== Engine panel map (copy into GoScriptBuildModel.cs) ===")
    print("// Shirt panels: part.direction -> (x0, y0, x1, y1)")
    for part_name, (x, y, w, h) in SHIRT_PARTS.items():
        cw = w / 3
        ch = h / 2
        for i, d in enumerate(DIRS):
            col = i % 3
            row = i // 3
            dx = x + col * cw
            dy = y + row * ch
            print(f'["{part_name}.{d}"] = Panel({int(dx)}, {int(dy)}, {int(dx + cw)}, {int(dy + ch)}),')
    print()
    print("// Pants panels: part.direction -> (x0, y0, x1, y1)")
    for part_name, (x, y, w, h) in PANTS_PARTS.items():
        cw = w / 3
        ch = h / 2
        for i, d in enumerate(DIRS):
            col = i % 3
            row = i // 3
            dx = x + col * cw
            dy = y + row * ch
            print(f'["{part_name}.{d}"] = Panel({int(dx)}, {int(dy)}, {int(dx + cw)}, {int(dy + ch)}),')


if __name__ == "__main__":
    main()

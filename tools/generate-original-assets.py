#!/usr/bin/env python3
"""Generate PigPigMe's original geometric default artwork.

MIT License, Copyright (c) 2026 PigPigMe contributors.
Requires Pillow. No input images, downloaded art, system fonts or private data.
The output directory must be empty; this script never replaces local artwork.
"""
from __future__ import annotations
import argparse
import hashlib
import json
import math
from pathlib import Path
from PIL import Image, ImageDraw

SIZE = 256
SCALE = 4
INK = "#593746"
PINK = "#F5B6C7"
EAR = "#E98DAA"
MINT = "#A6E3C6"
TEAL = "#397B6A"

# Editable vector reference, produced from the same original geometric design.
SVG = """<svg xmlns="http://www.w3.org/2000/svg" width="256" height="256" viewBox="0 0 256 256">
<title>PigPigMe original default pig</title>
<desc>Original geometric pink pig with mint scarf. MIT License. Copyright 2026 PigPigMe contributors.</desc>
<g stroke="#593746" stroke-width="3" stroke-linecap="round" stroke-linejoin="round">
<path d="M204 171c37-31 38 23 15 8 0-11 13-12 15-4" fill="none"/>
<ellipse cx="82" cy="218" rx="18" ry="18" fill="#E98DAA"/>
<ellipse cx="175" cy="218" rx="18" ry="18" fill="#E98DAA"/>
<path d="M75 91 65 46 111 65zM158 66 196 44 185 92z" fill="#F5B6C7"/>
<path d="M78 76 73 58 96 69zM172 70 186 57 182 79z" fill="#E98DAA" stroke="none"/>
<ellipse cx="128" cy="145" rx="86" ry="79" fill="#F5B6C7"/>
<ellipse cx="55" cy="173" rx="14" ry="16" fill="#F5B6C7"/>
<ellipse cx="207" cy="173" rx="14" ry="16" fill="#F5B6C7"/>
<ellipse cx="86" cy="127" rx="4" ry="6" fill="#593746" stroke="none"/>
<ellipse cx="168" cy="127" rx="4" ry="6" fill="#593746" stroke="none"/>
<ellipse cx="78" cy="146" rx="10" ry="5" fill="#E98DAA" stroke="none"/>
<ellipse cx="177" cy="146" rx="10" ry="5" fill="#E98DAA" stroke="none"/>
<ellipse cx="128" cy="154" rx="23" ry="17" fill="#FFD5DF"/>
<ellipse cx="119" cy="153" rx="3" ry="4" fill="#A85D77" stroke="none"/>
<ellipse cx="138" cy="153" rx="3" ry="4" fill="#A85D77" stroke="none"/>
<path d="M119 177q9 8 18 0" fill="none"/>
<path d="m179 187 23 15-5 18-14-10z" fill="#A6E3C6" stroke="#397B6A"/>
<rect x="71" y="178" width="114" height="15" rx="7" fill="#A6E3C6" stroke="#397B6A"/>
<circle cx="182" cy="185" r="9" fill="#91D6BF" stroke="#397B6A"/>
</g></svg>
"""

class Drawing:
    def __init__(self):
        self.image = Image.new("RGBA", (SIZE * SCALE, SIZE * SCALE), (0, 0, 0, 0))
        self.draw = ImageDraw.Draw(self.image)
    def coordinates(self, values):
        return tuple(round(v * SCALE) for v in values)
    def ellipse(self, box, fill, outline=INK, width=3):
        self.draw.ellipse(self.coordinates(box), fill=fill, outline=outline, width=round(width * SCALE))
    def polygon(self, points, fill, outline=INK, width=3):
        pts = [self.coordinates(p) for p in points]
        self.draw.polygon(pts, fill=fill)
        if outline:
            self.draw.line(pts + pts[:1], fill=outline, width=round(width * SCALE), joint="curve")
    def line(self, points, color=INK, width=3):
        self.draw.line([self.coordinates(p) for p in points], fill=color, width=round(width * SCALE), joint="curve")
    def arc(self, box, start, end, color=INK, width=3):
        self.draw.arc(self.coordinates(box), start, end, fill=color, width=round(width * SCALE))
    def rectangle(self, box, fill, outline=INK, radius=7, width=3):
        self.draw.rounded_rectangle(self.coordinates(box), radius=radius * SCALE, fill=fill, outline=outline, width=round(width * SCALE))
    def star(self, x, y, radius, fill=MINT):
        points = []
        for i in range(10):
            r = radius if i % 2 == 0 else radius * .48
            angle = -math.pi / 2 + i * math.pi / 5
            points.append((x + math.cos(angle) * r, y + math.sin(angle) * r))
        self.polygon(points, fill, TEAL, 2)
    def heart(self, x, y, radius=9):
        self.ellipse((x-radius, y-radius/2, x, y+radius/2), EAR, None)
        self.ellipse((x, y-radius/2, x+radius, y+radius/2), EAR, None)
        self.polygon([(x-radius+1,y+1),(x,y+radius+4),(x+radius-1,y+1)], EAR, None)
    def finish(self):
        return self.image.resize((SIZE, SIZE), Image.Resampling.LANCZOS)

def pig(state="idle", phase=0.0):
    d = Drawing()
    # A short curly tail, triangular ears, oval body and four rounded short limbs.
    d.arc((201, 153, 237, 189), 190, 90)
    d.arc((218, 167, 236, 181), 0, 290)
    step = math.sin(phase * 2 * math.pi) * 5 if state == "walk" else 0
    d.ellipse((64, 201+step, 100, 236+step), EAR)
    d.ellipse((157, 201-step, 193, 236-step), EAR)
    d.polygon([(75,91),(65,46),(111,65)], PINK)
    d.polygon([(158,66),(196,44),(185,92)], PINK)
    d.polygon([(78,76),(73,58),(96,69)], EAR, None)
    d.polygon([(172,70),(186,57),(182,79)], EAR, None)
    d.ellipse((42,66,214,224), PINK)
    d.ellipse((41,157,69,189), PINK)
    if state == "ac":
        d.ellipse((194,130,220,157), PINK)
        d.ellipse((207,111,220,141), PINK)
        d.star(222, 96, 13)
    else:
        d.ellipse((193,157,221,189), PINK)
    d.ellipse((68,141,88,151), EAR, None)
    d.ellipse((167,141,187,151), EAR, None)
    if state in ("sleep", "happy"):
        d.arc((78,116,96,131), 10, 170, width=3)
        d.arc((157,116,175,131), 10, 170, width=3)
    elif state == "grumpy":
        d.ellipse((83,124,90,135), INK, None)
        d.ellipse((164,124,171,135), INK, None)
        d.line([(77,115),(96,123)], width=4)
        d.line([(158,123),(177,115)], width=4)
    else:
        d.ellipse((82,121,90,133), INK, None)
        d.ellipse((164,121,172,133), INK, None)
        d.ellipse((83,122,85,124), "#FFFFFF", None)
        d.ellipse((165,122,167,124), "#FFFFFF", None)
    d.ellipse((105,137,151,171), "#FFD5DF", width=2)
    d.ellipse((116,149,122,157), "#A85D77", None)
    d.ellipse((135,149,141,157), "#A85D77", None)
    if state == "grumpy":
        d.line([(118,179),(138,179)], width=3)
    else:
        d.arc((115,166,141,182), 10, 170, width=2)
    d.polygon([(179,187),(202,202),(197,220),(183,210)], MINT, TEAL, 2)
    d.rectangle((71,178,185,193), MINT, TEAL, 7, 2)
    d.ellipse((173,176,191,194), "#91D6BF", TEAL, 2)
    if state == "read":
        d.polygon([(61,193),(126,199),(126,240),(61,230)], "#D9F4E8", TEAL, 3)
        d.polygon([(126,199),(190,193),(190,230),(126,240)], "#EDF8F4", TEAL, 3)
        d.line([(126,199),(126,240)], TEAL, 3)
        for y in (204,213,222):
            d.line([(72,y),(114,y+3)], "#91B7A9", 2)
            d.line([(138,y+3),(178,y)], "#91B7A9", 2)
    if state == "sleep":
        for x,y,size in ((43,92,11),(29,68,9),(17,48,6)):
            d.line([(x,y),(x+size,y),(x,y+size),(x+size,y+size)], TEAL, 2)
    if state == "happy":
        d.heart(40, 66 - 7*math.sin(phase*math.pi*2), 8)
        d.heart(218, 57 + 5*math.cos(phase*math.pi*2), 7)
    if state == "tle":
        delta = 5*math.sin(phase*2*math.pi)
        d.polygon([(228,101+delta),(220,116+delta),(236,116+delta)], "#9ED6EA", "#4C8599", 2)
        d.ellipse((220,109+delta,236,123+delta), "#9ED6EA", "#4C8599", 2)
        d.line([(28,134),(18,131)], TEAL, 3)
        d.line([(31,145),(17,148)], TEAL, 3)
    frame = d.finish()
    if state == "spin":
        frame = frame.rotate(-phase*360, resample=Image.Resampling.BICUBIC, center=(128,140))
    if state in ("happy","grumpy","tle","walk"):
        dy = round((math.sin(phase*2*math.pi) if state in ("grumpy","tle") else abs(math.sin(phase*2*math.pi)))*(-3 if state != "grumpy" else 0))
        dx = round(math.sin(phase*2*math.pi)*3) if state in ("grumpy","tle") else 0
        shifted = Image.new("RGBA", frame.size)
        shifted.alpha_composite(frame, (dx,dy))
        frame = shifted
    return frame

def save_animation(frames, path):
    # One shared palette with an explicit transparent index prevents GIF trails.
    sheet = Image.new("RGB", (SIZE * len(frames), SIZE), "#FFFFFF")
    for i, frame in enumerate(frames):
        sheet.paste(frame.convert("RGB"), (i * SIZE, 0))
    palette_image = sheet.quantize(colors=255, method=Image.Quantize.MEDIANCUT)
    palette = [0,0,0] + palette_image.getpalette()[:765]
    indexed = []
    table = bytes(min(255, i + 1) for i in range(256))
    for frame in frames:
        rgb = frame.convert("RGB")
        quantized = rgb.quantize(palette=palette_image, dither=Image.Dither.NONE)
        result = Image.frombytes("P", frame.size, quantized.tobytes().translate(table))
        result.putpalette(palette)
        transparent = frame.getchannel("A").point(lambda a: 255 if a < 128 else 0)
        result.paste(0, mask=transparent)
        result.info["transparency"] = 0
        indexed.append(result)
    indexed[0].save(path, save_all=True, append_images=indexed[1:], duration=90,
                    loop=0, transparency=0, disposal=2, optimize=False)

def generate(output):
    output = output.resolve()
    if output.exists() and any(output.iterdir()):
        raise ValueError("Output must be a new or empty directory; existing files are never replaced")
    target = output / "pig"
    target.mkdir(parents=True)
    for state in ("idle","sleep","read","ac"):
        pig(state).save(target / (state + ".png"))
    for state in ("walk","happy","spin","grumpy","tle"):
        frames = [pig(state, i/12) for i in range(12)]
        save_animation(frames, target / (state + ".gif"))
    pig().save(output / "PigPigMe.ico", format="ICO",
               sizes=[(16,16),(24,24),(32,32),(48,48),(64,64),(128,128),(256,256)])
    (output / "pig.svg").write_text(SVG, encoding="utf-8")
    provenance = []
    for path in sorted(target.iterdir()):
        with Image.open(path) as image:
            if image.size != (SIZE,SIZE):
                raise ValueError("Unexpected image dimensions")
            frames = getattr(image, "n_frames", 1)
            if path.suffix == ".png" and image.convert("RGBA").getchannel("A").getextrema() != (0,255):
                raise ValueError("PNG needs a transparent background and visible content")
            if path.suffix == ".gif" and (frames < 2 or image.info.get("transparency") != 0):
                raise ValueError("GIF needs multiple frames and transparency")
            provenance.append({"file":path.name, "sha256":hashlib.sha256(path.read_bytes()).hexdigest(),
                "format":image.format, "frames":frames, "license":"MIT",
                "source":"tools/generate-original-assets.py",
                "description":"Original geometric pink pig with mint scarf; no input images or fonts."})
    (target / "provenance.json").write_text(json.dumps(provenance, ensure_ascii=False, indent=2)+"\n", encoding="utf-8")
    print(json.dumps({"output":str(output), "images":len(provenance),
                      "animated":sum(item["frames"] > 1 for item in provenance)}, ensure_ascii=False))

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", required=True, type=Path)
    generate(parser.parse_args().output)

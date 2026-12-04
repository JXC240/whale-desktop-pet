"""Build the shared animation atlases for the four wardrobe portraits.

Input PNGs keep the original transparent full-body artwork. The unique
interactive scenes are separate hand-illustrated sprite strips.
"""

import argparse
import math
from pathlib import Path

import cv2
import numpy as np
from PIL import Image, ImageDraw


W, H = 384, 416
XX, YY = np.meshgrid(np.arange(W, dtype=np.float32), np.arange(H, dtype=np.float32))
ROWS = ('idle', 'glide-right', 'glide-left', 'wave', 'think', 'tumble', 'sleep', 'write',
        'drum', 'heart', 'hug', 'pat', 'snack', 'rock', 'paper', 'scissors', 'hunt', 'kiss', 'dance')
NAMES = ('XiqiResearcher', 'XiqiMage', 'XiqiDuelist', 'XiqiFighter')
PALETTES = ('#a76091', '#7f91c8', '#9466cf', '#ac5b71')


def load_portrait(path):
    with Image.open(path) as original:
        portrait = original.convert('RGBA')
    if portrait.size == (W, H):
        return portrait
    portrait = portrait.crop(portrait.getchannel('A').getbbox())
    ratio = min(340 / portrait.width, 382 / portrait.height)
    pose = portrait.resize((round(portrait.width * ratio), round(portrait.height * ratio)),
                           Image.Resampling.LANCZOS)
    shin_y = pose.height - max(4, pose.height // 28)
    heels = pose.getchannel('A').crop((0, shin_y, pose.width, pose.height)).getbbox()
    anchor = (heels[0] + heels[2]) // 2 if heels else pose.width // 2
    left = min(W - pose.width - 4, max(4, 174 - anchor))
    frame = Image.new('RGBA', (W, H))
    frame.alpha_composite(pose, (left, 400 - pose.height))
    return frame


def bell(x, y, width, height):
    return np.exp(-((XX - x) / width) ** 2 - ((YY - y) / height) ** 2)


def glyph(kind, ink, phase):
    mark = Image.new('RGBA', (W, H))
    canvas = ImageDraw.Draw(mark)
    alpha = (155, 205, 250, 200)[phase]
    tint = tuple(bytes.fromhex(ink[1:])) + (alpha,)
    dark = (48, 42, 71, alpha)
    milk = (252, 246, 249, alpha)
    x, y = (288, 72 - phase * 4)
    if kind in {'heart', 'hug', 'kiss'}:
        points = [(x + 1, y + 16), (x - 14, y + 4), (x - 18, y - 4), (x - 16, y - 12),
                  (x - 9, y - 17), (x - 3, y - 16), (x + 1, y - 10), (x + 6, y - 16),
                  (x + 13, y - 16), (x + 19, y - 11), (x + 20, y - 3), (x + 16, y + 4)]
        canvas.polygon(points, fill=tint)
        canvas.ellipse((x - 13, y - 13, x - 6, y - 9), fill=milk)
    elif kind == 'think':
        for offset, radius in enumerate((4, 6, 9)):
            a = x + offset * 12
            b = y - offset * 9
            canvas.ellipse((a - radius, b - radius, a + radius, b + radius), fill=tint)
    elif kind == 'sleep':
        for step, size in enumerate((9, 12, 16)):
            a, b = x + step * 20, y - step * 9
            canvas.line([(a, b), (a + size, b), (a, b + size), (a + size, b + size)],
                        fill=tint, width=3)
    elif kind in {'write', 'paper'}:
        canvas.rounded_rectangle((x - 18, y - 17, x + 18, y + 17), 4, fill=milk, outline=tint, width=3)
        for i in (0, 7, 14):
            canvas.line((x - 9, y + i - 8, x + 9, y + i - 8), fill=dark, width=2)
    elif kind == 'rock':
        canvas.polygon([(x - 17, y + 11), (x - 14, y - 10), (x - 3, y - 15), (x + 12, y - 10),
                        (x + 19, y + 8), (x + 8, y + 16)], fill=tint, outline=dark, width=3)
    elif kind == 'scissors':
        canvas.line((x - 9, y + 6, x + 13, y - 15), fill=tint, width=4)
        canvas.line((x + 9, y + 6, x - 13, y - 15), fill=tint, width=4)
        for side in (-1, 1):
            a = x + 9 * side
            canvas.ellipse((a - 6, y + 4, a + 6, y + 16), outline=dark, width=3)
    elif kind == 'snack':
        canvas.ellipse((x - 17, y - 17, x + 17, y + 17), fill=(209, 154, 107, alpha), outline=dark, width=2)
        for a, b in ((-7, -6), (-4, 8), (8, 2), (4, -9)):
            canvas.ellipse((x + a - 2, y + b - 2, x + a + 2, y + b + 2), fill=dark)
    elif kind == 'hunt':
        canvas.ellipse((x - 16, y - 18, x + 9, y + 7), fill=milk, outline=tint, width=4)
        canvas.line((x + 5, y + 6, x + 17, y + 17), fill=dark, width=5)
    else:
        for angle in (0, 2, 4):
            a, b = x + math.cos(angle) * 12, y + math.sin(angle) * 12
            canvas.ellipse((a - 4, b - 4, a + 4, b + 4), fill=tint)
    return mark


def create_frames(portrait, palette):
    pixels = np.asarray(portrait, dtype=np.float32).copy() / 255
    pixels[:, :, :3] *= pixels[:, :, 3:4]
    x0, top, x1, bottom = portrait.getchannel('A').getbbox()
    center = (x0 + x1) / 2
    rise = np.clip((bottom - YY) / max(1, bottom - top), 0, 1)
    hair = bell(center - 57, top + 100, 67, 86)
    tail = bell(center + 70, top + 122, 62, 59)
    hand = bell(center - 39, top + 130, 55, 52)

    def pose(angle, shift_x, shift_y, sway, gesture=0):
        shifted_x = XX - shift_x - sway * (hair + tail * 1.5) - gesture * hand
        shifted_y = YY - shift_y + sway * (tail - hair * .2) + gesture * hand * .38
        cosine, sine = math.cos(math.radians(angle)), math.sin(math.radians(angle))
        around = bottom - 124
        local_x, local_y = shifted_x - center, shifted_y - around
        sample_x = local_x * cosine + local_y * sine + center
        sample_y = -local_x * sine + local_y * cosine + around
        frame = cv2.remap(pixels, sample_x.astype('f'), sample_y.astype('f'), cv2.INTER_LINEAR)
        a = frame[:, :, 3:4]
        frame[:, :, :3] = np.divide(frame[:, :, :3], a, out=np.zeros_like(frame[:, :, :3]), where=a > .002)
        return Image.fromarray(np.clip(frame * 255 + .5, 0, 255).astype('uint8'))

    def glide(fraction, strength=1):
        sine = math.sin(fraction * math.tau)
        return pose((2.2 + 1.1 * sine) * strength,
                    (1.2 + 1.4 * sine) * rise * strength,
                    (-7 + 3.8 * sine) * strength, (1.6 + 2.5 * sine) * strength)

    cycle = [glide(k / 8) for k in range(8)]
    tips = [glide(0, (k + 1) / 5) for k in range(4)]
    feet = [0, .54, 1, .38]
    rows = []
    for action in ROWS:
        if action.startswith('glide'):
            rows.append(cycle[:4] if action == 'glide-right' else cycle[4:])
            continue
        cells = []
        for k, beat in enumerate(feet):
            if action == 'tumble':
                picture = pose(beat * -29, beat * -17, beat * -18, beat * 3)
            elif action == 'dance':
                picture = pose(beat * 5 - 2, beat * 8 * rise, -10 * beat, beat * 3.7)
            elif action == 'sleep':
                picture = pose(3.5 + beat * 1.9, 0, 3.8 * beat, beat * 2)
            elif action in {'wave', 'drum', 'hug', 'pat', 'kiss'}:
                picture = pose(2.1 * beat, -1 * rise, -2.5 * beat, beat * 2, 5.5 * beat)
            else:
                picture = pose(beat * 1.1, 0, -2.7 * beat * rise, beat * 2)
            if action not in {'idle', 'tumble', 'dance'}:
                picture.alpha_composite(glyph(action, palette, k))
            cells.append(picture)
        rows.append(cells)
    return rows, cycle, tips


def atlas(rows, scale):
    width, height = W // scale, H // scale
    sheet = Image.new('RGBA', (width * 4, height * len(rows)))
    for n, row in enumerate(rows):
        for k, cell in enumerate(row):
            sprite = cell if scale == 1 else cell.resize((width, height), Image.Resampling.LANCZOS)
            sheet.alpha_composite(sprite, (width * k, height * n))
    return sheet


def main():
    parse = argparse.ArgumentParser(description=__doc__)
    parse.add_argument('output', type=Path)
    parse.add_argument('portraits', type=Path, nargs=4)
    args = parse.parse_args()
    new_glide, new_bridge = [], []
    for name, colour, file in zip(NAMES, PALETTES, args.portraits):
        main_rows, cycle, start = create_frames(load_portrait(file), colour)
        atlas(main_rows, 2).save(args.output / (name + '.png'))
        atlas(main_rows, 1).save(args.output / (name + 'CommonHD.png'))
        new_glide.extend((cycle[:4], cycle[4:]))
        new_bridge.append(start)
    atlas(new_glide, 1).save(args.output / 'NewGlideHD.png')
    atlas(new_bridge, 2).save(args.output / 'NewBridges.png')


if __name__ == '__main__':
    main()

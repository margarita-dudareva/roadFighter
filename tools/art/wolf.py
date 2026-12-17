"""Волк на тракторе: кадры езды (катятся протекторы колёс) и кадр «получил удар» (звёзды и вспышка).

Кадры строятся из готового рисунка дизайнера wolf.png, поэтому совпадают с ним по стилю и по видимой
области: игра обрезает прозрачные поля, и все кадры должны обрезаться одинаково (иначе волк «прыгает»).
Координаты ниже заданы для рисунка шириной 512 и пересчитываются под размер исходника.
"""
import numpy as np

from pixelart import Canvas, rgba

# Колёса (x0, x1, y0, y1): передние меньше, задние больше.
WHEELS = [(124, 184, 196, 326), (326, 388, 196, 326), (106, 176, 388, 594), (340, 406, 388, 594)]
EDGE = 12  # края колеса не трогаем — там скругление шины
STARS = [(186, 468, 40), (330, 476, 40), (258, 404, 46)]


def _scale(source: np.ndarray) -> float:
    return source.shape[1] / 512


def _tire(px: np.ndarray) -> np.ndarray:
    rgb = px[..., :3].astype(int)
    return (px[..., 3] > 200) & (rgb.max(axis=-1) < 130) & (rgb.max(axis=-1) - rgb.min(axis=-1) < 28)


def roll_frame(source: np.ndarray, step: int) -> np.ndarray:
    """Сдвинуть рисунок протектора внутри каждого колеса на step (в пикселях рисунка шириной 512) вниз."""
    k = _scale(source)
    shift = int(round(step * k))
    edge = int(round(EDGE * k))
    out = source.copy()
    for (x0, x1, y0, y1) in WHEELS:
        x0, x1, y0, y1 = (int(round(v * k)) for v in (x0, x1, y0, y1))
        for x in range(x0, x1):
            column = source[y0 + edge:y1 - edge, x]
            idx = np.nonzero(_tire(column))[0]
            if len(idx) < 8:
                continue
            out[y0 + edge + idx, x] = np.roll(column[idx], shift, axis=0)
    return out


def hit_frame(source: np.ndarray) -> np.ndarray:
    """Волк врезался: красная вспышка и звёзды над головой."""
    k = _scale(source)
    out = source.copy()
    visible = out[..., 3] > 0
    rgb = out[..., :3].astype(float)
    rgb[visible] = rgb[visible] * np.array([0.8, 0.5, 0.45]) + np.array([60, 0, 0])
    out[..., :3] = rgb.astype(np.uint8)

    stars = Canvas(out.shape[1], out.shape[0])
    for (cx, cy, r) in STARS:
        cx, cy, r = cx * k, cy * k, r * k
        points = []
        for i in range(10):
            angle = -np.pi / 2 + i * np.pi / 5
            radius = r if i % 2 == 0 else r * 0.45
            points.append((cx + radius * np.cos(angle), cy + radius * np.sin(angle)))
        stars.poly(points, rgba("#ffe14d"))
        stars.ellipse(cx - r * 0.2, cy - r * 0.25, r * 0.18, r * 0.18, rgba("#fff8c8"))
    # контур звёзд толщиной ~2 пикселя рисунка шириной 512
    for _ in range(max(1, int(round(2 * k)))):
        stars.outline(rgba("#5a3a00"))
    star_pixels = stars.px[..., 3] > 0
    out[star_pixels] = stars.px[star_pixels]
    return out

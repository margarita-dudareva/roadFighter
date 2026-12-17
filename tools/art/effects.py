"""Эффекты (V11): короткие серии кадров одного размера. Игра проигрывает их по порядку и убирает."""
import math
import random

from pixelart import Canvas, rgba

GOLD = rgba("#ffd23f")
GOLD_DARK = rgba("#b8860b")
WHITE = rgba("#ffffff")


def _fade(color, alpha):
    return color[0], color[1], color[2], alpha


def skid(frames: int = 4) -> list[Canvas]:
    """Следы шин после заноса, 42×40 (в игре 21×20): две тёмные дуги, постепенно бледнеют."""
    result = []
    for f in range(frames):
        c = Canvas(42, 40)
        alpha = [210, 160, 110, 60][f]
        mark = rgba("#1b1b1b", alpha)
        for wheel_x in (8, 33):
            for y in range(0, 40):
                x = wheel_x + 4 * math.sin(y / 40 * math.pi)  # дуга: машину вело в сторону
                c.rect(x - 2, y, x + 2, y + 1, mark)
        result.append(c)
    return result


def smoke(frames: int = 5) -> list[Canvas]:
    """Облачко дыма из-под колёс, 24×24: растёт и тает."""
    result = []
    for f in range(frames):
        c = Canvas(24, 24)
        t = f / (frames - 1)
        alpha = int(200 * (1 - t) + 40)
        r = 4 + 7 * t
        body = rgba("#c9c9c9", alpha)
        shadow = rgba("#8d8d8d", alpha)
        for (dx, dy, k) in [(0, 0, 1.0), (-3.5, 2, 0.7), (3.5, 2.5, 0.65), (0, -3, 0.6)]:
            c.ellipse(12 + dx * (0.5 + t), 13 + dy * (0.5 + t), r * k, r * k, shadow)
        for (dx, dy, k) in [(0, -1, 0.85), (-3, 1, 0.55), (3, 1.5, 0.5)]:
            c.ellipse(12 + dx * (0.5 + t), 12 + dy * (0.5 + t), r * k, r * k, body)
        result.append(c)
    return result


def sparks(frames: int = 4) -> list[Canvas]:
    """Искры от удара, 28×28: вспышка в центре и разлетающиеся отрезки."""
    rng = random.Random(7)
    rays = [(i * 2 * math.pi / 10 + rng.uniform(-0.25, 0.25), rng.uniform(0.6, 1.0)) for i in range(10)]
    result = []
    for f in range(frames):
        c = Canvas(28, 28)
        t = (f + 1) / frames
        if f < 2:
            c.ellipse(14, 14, 5 - 2 * f, 5 - 2 * f, WHITE)
            c.ellipse(14, 14, 3 - f, 3 - f, rgba("#fff7b0"))
        for (angle, speed) in rays:
            r1 = 3 + 10 * t * speed
            r0 = max(1.0, r1 - 4)
            color = rgba("#ffe066") if f < 2 else rgba("#ff9b2e", 220 - 50 * f)
            c.line(int(14 + r0 * math.cos(angle)), int(14 + r0 * math.sin(angle)),
                   int(14 + r1 * math.cos(angle)), int(14 + r1 * math.sin(angle)), color)
        result.append(c)
    return result


def coin_pickup(frames: int = 5) -> list[Canvas]:
    """Подбор монеты, 24×24: золотое кольцо расходится, вверх взлетают блёстки."""
    result = []
    for f in range(frames):
        c = Canvas(24, 24)
        t = f / (frames - 1)
        alpha = int(255 * (1 - t * 0.7))
        r = 3 + 8 * t
        ring = c.mask_ellipse(12, 12, r, r) & ~c.mask_ellipse(12, 12, max(0.5, r - 1.6), max(0.5, r - 1.6))
        c.fill_mask(ring, _fade(GOLD, alpha))
        for (dx, rise) in [(-5, 1.0), (0, 1.4), (5, 0.8)]:
            y = 12 - 9 * t * rise - 2
            x = 12 + dx * (0.6 + t * 0.4)
            c.rect(x - 0.5, y - 1.5, x + 0.5, y + 1.5, _fade(WHITE, alpha))
            c.rect(x - 1.5, y - 0.5, x + 1.5, y + 0.5, _fade(WHITE, alpha))
        result.append(c)
    return result


def finish(frames: int = 6) -> list[Canvas]:
    """Финиш, 96×48 (в игре 48×24): разлетается и падает конфетти."""
    rng = random.Random(11)
    colors = ["#ff4d6d", "#ffd23f", "#3ec1d3", "#8ac926", "#ffffff", "#9b5de5"]
    pieces = [(rng.uniform(36, 60), rng.uniform(40, 46), rng.uniform(-48, 48), rng.uniform(-100, -55),
               rgba(rng.choice(colors)), rng.random() < 0.5) for _ in range(46)]
    result = []
    for f in range(frames):
        c = Canvas(96, 48)
        t = f / (frames - 1)
        for (x0, y0, vx, vy, color, wide) in pieces:
            x = x0 + vx * t
            y = y0 + vy * t + 65 * t * t             # вылетели вверх и падают обратно
            w, h = (3, 2) if (wide ^ (f % 2 == 1)) else (2, 3)    # кусочки «кувыркаются»
            c.rect(x, y, x + w, y + h, color)
        result.append(c)
    return result


def bolide_caught(frames: int = 5) -> list[Canvas]:
    """Болид пойман, 32×32: бирюзово-золотая звезда и расходящиеся лучи."""
    result = []
    for f in range(frames):
        c = Canvas(32, 32)
        t = f / (frames - 1)
        alpha = int(255 * (1 - t * 0.6))
        r = 6 + 9 * t
        ring = c.mask_ellipse(16, 16, r, r) & ~c.mask_ellipse(16, 16, r - 1.6, r - 1.6)
        c.fill_mask(ring, rgba("#3ee0d0", alpha))
        for i in range(8):
            angle = i * math.pi / 4 + t * 0.6
            c.line(int(16 + (r - 4) * math.cos(angle)), int(16 + (r - 4) * math.sin(angle)),
                   int(16 + (r + 2) * math.cos(angle)), int(16 + (r + 2) * math.sin(angle)), _fade(GOLD, alpha))
        star_r = 6 * (1 - t * 0.5)
        points = []
        for i in range(10):
            angle = -math.pi / 2 + i * math.pi / 5
            radius = star_r if i % 2 == 0 else star_r * 0.45
            points.append((16 + radius * math.cos(angle), 16 + radius * math.sin(angle)))
        c.poly(points, _fade(GOLD, alpha))
        result.append(c)
    return result

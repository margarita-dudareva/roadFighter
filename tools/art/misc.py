"""Значки улучшений для магазина и табличка «Осторожно, обвал» для Горной дороги."""
import math

from pixelart import Canvas, rgba, shade

OUTLINE = rgba("#151018")
WHITE = rgba("#f4f0f8")


def _badge(color_hex: str) -> Canvas:
    c = Canvas(24, 24)
    base = rgba(color_hex)
    c.ellipse(12, 12, 11.5, 11.5, OUTLINE)
    c.ellipse(12, 12, 10.5, 10.5, base)
    c.fill_mask(c.mask_ellipse(12, 12, 10.5, 10.5) & c.mask_rect(0, 13, 24, 24), shade(base, 0.8))
    c.fill_mask(c.mask_ellipse(12, 11, 9, 9) & c.mask_rect(0, 0, 24, 5), shade(base, 1.25))
    return c


def upgrade_speed() -> Canvas:
    """Максимальная скорость: спидометр со стрелкой у красной зоны."""
    c = _badge("#d9472b")
    c.fill_mask(c.mask_ellipse(12, 14, 8, 8) & c.mask_rect(0, 0, 24, 15), WHITE)
    c.fill_mask(c.mask_ellipse(12, 14, 8, 8) & c.mask_rect(15, 0, 24, 15) & ~c.mask_ellipse(12, 14, 5.5, 5.5),
                rgba("#e0312a"))
    for i in range(5):
        a = math.pi + i * math.pi / 4
        c.put(int(12 + 6.5 * math.cos(a)), int(14 + 6.5 * math.sin(a)), OUTLINE)
    c.line(12, 14, 17, 9, OUTLINE)
    c.ellipse(12, 14, 1.5, 1.5, OUTLINE)
    return c


def upgrade_acceleration() -> Canvas:
    """Разгон: двойная стрелка вверх."""
    c = _badge("#2f8fd6")
    for y in (5, 11):
        c.poly([(12, y), (19, y + 6), (16, y + 6), (12, y + 3), (8, y + 6), (5, y + 6)], WHITE)
    c.rect(10, 17, 14, 20, WHITE)
    return c


def upgrade_handling() -> Canvas:
    """Управляемость: руль."""
    c = _badge("#3aa35b")
    ring = c.mask_ellipse(12, 12, 7.5, 7.5) & ~c.mask_ellipse(12, 12, 5.5, 5.5)
    c.fill_mask(ring, WHITE)
    c.rect(6, 11, 18, 13, WHITE)
    c.rect(11, 12, 13, 19, WHITE)
    c.ellipse(12, 12, 2, 2, OUTLINE)
    return c


def rockfall_sign() -> Canvas:
    """Дорожный знак «Осыпь»: треугольник с камнями на столбике, 28×40 (в игре 14×20)."""
    c = Canvas(28, 40)
    c.rect(13, 22, 15, 40, rgba("#8a8f98"))
    c.rect(13, 22, 14, 40, rgba("#b9bec6"))
    c.poly([(14, 1), (27, 24), (1, 24)], rgba("#d23b2a"))
    c.poly([(14, 6), (23, 21), (5, 21)], WHITE)
    rock = rgba("#4a4038")
    c.poly([(9, 20), (12, 14), (15, 15), (16, 20)], rock)        # крупный камень
    c.ellipse(18.5, 18, 1.6, 1.4, rock)
    c.ellipse(16, 11.5, 1.3, 1.1, rock)
    c.ellipse(19, 14, 1, 0.9, rock)
    c.outline(OUTLINE)
    return c

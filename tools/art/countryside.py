"""Сельская местность: заглохший трактор на дороге (препятствие погони)."""
from pixelart import Canvas, rgba, shade

OUTLINE = rgba("#1c1a14")


def tractor(paint_hex: str) -> Canvas:
    """Трактор сверху, носом вверх, 44×70 (в игре 22×35): узкий капот, маленькие передние и большие задние колёса."""
    c = Canvas(44, 70)
    paint = rgba(paint_hex)
    tire = rgba("#1f1f24")
    tread = rgba("#36363e")
    rim = rgba("#e8c23a")

    def wheel(x0, y0, x1, y1):
        c.round_rect(x0, y0, x1, y1, 2.5, tire)
        for y in range(int(y0) + 2, int(y1) - 1, 3):
            c.rect(x0, y, x1, y + 1, tread)
        mid = (x0 + x1) / 2
        c.rect(mid - 1, (y0 + y1) / 2 - 3, mid + 1, (y0 + y1) / 2 + 3, rim)

    # передние колёса — маленькие, у капота
    wheel(6, 8, 13, 22)
    wheel(31, 8, 38, 22)
    # задние колёса — большие, по бокам кабины
    wheel(0, 38, 11, 66)
    wheel(33, 38, 44, 66)
    # капот с решёткой радиатора
    c.round_rect(14, 2, 30, 36, 3, paint)
    c.rect(15, 2, 29, 5, shade(paint, 0.6))
    for x in range(16, 29, 3):
        c.rect(x, 3, x + 1, 5, shade(paint, 0.35))
    c.rect(19, 6, 25, 34, shade(paint, 1.25))         # гребень капота светлее
    # выхлопная труба
    c.ellipse(27, 30, 2, 2, rgba("#2a2a2a"))
    c.ellipse(27, 30, 1, 1, rgba("#6b6b6b"))
    # кабина: крыша, стёкла по краям
    c.round_rect(11, 36, 33, 64, 3, shade(paint, 0.85))
    c.round_rect(13, 39, 31, 61, 2, rgba("#9fd3e8"))
    c.round_rect(15, 41, 29, 59, 2, shade(paint, 1.1))   # крыша
    c.rect(17, 43, 27, 44, shade(paint, 1.5))            # блик крыши
    # прицепное устройство сзади
    c.rect(19, 64, 25, 69, rgba("#4a4a4a"))
    c.outline(OUTLINE)
    return c

"""Лес: лужа мёда, сайгак, багги и «кубик» для потока машин."""
from pixelart import Canvas, rgba, shade

OUTLINE = rgba("#2a1a10")


def honey_puddle(variant: int) -> Canvas:
    """Лужа мёда 64×52 (в игре 32×26 — размер грязи)."""
    c = Canvas(64, 52)
    honey = rgba("#e8a317")
    dark = rgba("#b8730c")
    light = rgba("#ffd35a")
    shapes = {
        1: [(32, 27, 27, 19), (14, 20, 11, 9), (50, 33, 12, 10), (36, 12, 12, 8)],
        2: [(30, 28, 25, 18), (49, 20, 12, 10), (16, 36, 12, 9), (40, 41, 10, 7)],
        3: [(33, 26, 28, 17), (20, 35, 13, 10), (48, 17, 11, 9), (12, 18, 8, 6)],
    }[variant]
    body = c.mask_ellipse(*shapes[0])
    for s in shapes[1:]:
        body |= c.mask_ellipse(*s)
    c.fill_mask(body, honey)
    # тень по нижнему краю и блики сверху — объём густой жидкости
    lower = c.mask_rect(0, 0, 64, 52) & ~c.mask_ellipse(shapes[0][0] - 2, shapes[0][1] - 4, shapes[0][2], shapes[0][3])
    c.shade_mask(body & lower, 0.82)
    c.inner_edge(body, dark)
    c.ellipse(shapes[0][0] - 8, shapes[0][1] - 6, 9, 3, light)
    c.ellipse(shapes[0][0] + 6, shapes[0][1] - 9, 3, 1.5, rgba("#fff3c4"))
    c.ellipse(shapes[1][0] - 1, shapes[1][1] - 2, 3, 1.5, light)
    # капли вокруг
    for (x, y, r) in {1: [(4, 40, 2.5), (60, 12, 2), (58, 47, 2)], 2: [(4, 14, 2.5), (60, 46, 2), (6, 47, 2)],
                      3: [(58, 44, 2.5), (5, 46, 2), (60, 6, 2)]}[variant]:
        c.ellipse(x, y, r, r * 0.8, honey)
        c.put(int(x - 1), int(y - 1), light)
    c.outline(OUTLINE)
    return c


def saiga() -> Canvas:
    """Сайгак бежит вправо, 56×44 (в игре 28×22). Горбатый нос, янтарные рожки, светлое брюхо."""
    c = Canvas(56, 44)
    fur = rgba("#c99a5b")
    fur_dark = rgba("#9a6f3c")
    belly = rgba("#efe2c4")
    hoof = rgba("#3a2a1c")
    horn = rgba("#e6c77a")

    def leg(points, color=fur_dark):
        c.poly(points, color)

    # дальние ноги (темнее)
    leg([(13, 23), (18, 23), (4, 33), (2, 30)])           # задняя назад
    leg([(35, 23), (40, 23), (55, 30), (54, 33)])         # передняя вперёд
    # туловище
    c.ellipse(25, 20, 17, 9, fur)
    c.fill_mask(c.mask_ellipse(25, 24, 14, 5) & c.mask_rect(0, 24, 56, 44), belly)
    # шея и голова
    c.poly([(36, 16), (42, 9), (47, 10), (44, 20), (38, 23)], fur)
    c.ellipse(46, 12, 6, 5, fur)
    # «хоботок» — горбатый нос сайгака
    c.ellipse(51, 15, 4, 4, fur_dark)
    c.ellipse(53, 17, 2.5, 2.5, fur_dark)
    c.put(54, 17, rgba("#2b1b10"))
    # рожки
    c.poly([(41, 9), (45, 8), (42, 0), (39, 0)], horn)
    c.line(41, 1, 42, 7, shade(horn, 0.7))
    # ухо и глаз
    c.poly([(42, 9), (45, 8), (40, 4)], fur_dark)
    c.ellipse(47, 11, 1.2, 1.2, rgba("#120c08"))
    c.put(47, 10, rgba("#ffffff"))
    # ближние ноги (светлее)
    leg([(16, 25), (21, 25), (12, 40), (8, 39)], fur)
    leg([(33, 25), (38, 25), (52, 34), (50, 38)], fur)
    for (x, y) in [(3, 31), (10, 39), (54, 32), (51, 36)]:
        c.rect(x - 1, y - 1, x + 2, y + 2, hoof)
    # хвостик
    c.ellipse(8, 16, 3, 2, fur_dark)
    # спина темнее — объём
    c.shade_mask(c.mask_ellipse(25, 13, 16, 4) & c.mask_ellipse(25, 20, 17, 9), 0.88)
    c.outline(OUTLINE)
    return c


def buggy() -> Canvas:
    """Багги сверху, носом вверх, 38×60 (в игре 19×30). Открытая рама, каркас, большие колёса."""
    c = Canvas(38, 60)
    body = rgba("#e2572b")
    body_dark = shade(body, 0.7)
    frame = rgba("#3c3f46")
    tire = rgba("#1d1d22")
    seat = rgba("#2f2f36")
    # колёса (большие, торчат за раму)
    for (x, y) in [(5, 14), (33, 14), (5, 46), (33, 46)]:
        c.round_rect(x - 5, y - 8, x + 5, y + 8, 2, tire)
        for k in range(-6, 7, 3):
            c.rect(x - 5, y + k, x + 5, y + k + 1, rgba("#34343b"))
    # корпус
    c.poly([(12, 4), (26, 4), (31, 16), (31, 50), (26, 57), (12, 57), (7, 50), (7, 16)], body)
    c.poly([(13, 4), (25, 4), (28, 12), (10, 12)], shade(body, 1.25))   # капот светлее
    c.rect(7, 48, 31, 57, body_dark)                                      # корма
    # каркас безопасности (дуги)
    for y in (22, 38):
        c.rect(8, y, 30, y + 2, frame)
    c.rect(8, 22, 10, 40, frame)
    c.rect(28, 22, 30, 40, frame)
    # сиденья
    c.round_rect(11, 26, 18, 36, 2, seat)
    c.round_rect(20, 26, 27, 36, 2, seat)
    # фары и номер
    c.rect(11, 5, 14, 7, rgba("#fff6b0"))
    c.rect(24, 5, 27, 7, rgba("#fff6b0"))
    c.rect(16, 53, 22, 55, rgba("#e8e8e8"))
    c.outline(OUTLINE)
    return c


def cube_car() -> Canvas:
    """«Кубик» — маленькая квадратная машинка сверху, носом вверх, 36×44 (в игре 18×22)."""
    c = Canvas(36, 44)
    paint = rgba("#4fa3d9")
    tire = rgba("#1d1d22")
    glass = rgba("#2a4a66")
    for (x, y) in [(4, 10), (32, 10), (4, 34), (32, 34)]:
        c.round_rect(x - 4, y - 5, x + 4, y + 5, 1.5, tire)
    c.round_rect(3, 2, 33, 42, 5, paint)
    c.shade_mask(c.mask_rect(0, 34, 36, 44), 0.8)       # корма темнее
    c.shade_mask(c.mask_rect(0, 0, 8, 44), 0.9)          # левый борт в тени
    c.round_rect(7, 8, 29, 14, 2, glass)                 # лобовое
    c.round_rect(7, 32, 29, 36, 1.5, glass)              # заднее
    c.round_rect(8, 15, 28, 31, 2, shade(paint, 1.3))    # крыша
    c.rect(10, 17, 26, 18, shade(paint, 1.6))            # блик на крыше
    c.rect(6, 3, 10, 5, rgba("#fff6b0"))
    c.rect(26, 3, 30, 5, rgba("#fff6b0"))
    c.rect(6, 40, 10, 42, rgba("#e0473a"))
    c.rect(26, 40, 30, 42, rgba("#e0473a"))
    c.outline(OUTLINE)
    return c

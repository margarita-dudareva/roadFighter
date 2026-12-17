"""Иконки 9 достижений: круглые медали 32×32 (файлы 256×256), золотой обод, фиолетовое поле — цвета экрана ачивок."""
from pixelart import Canvas, rgba, shade

OUTLINE = rgba("#1a0f22")
GOLD = rgba("#f2b544")
GOLD_LIGHT = rgba("#ffe08a")
GOLD_DARK = rgba("#a8701e")
FIELD = rgba("#4a2c5e")
WHITE = rgba("#f4f0f8")

# Цифры 3×5 для секундомеров
DIGITS = {
    "0": ["###", "#.#", "#.#", "#.#", "###"],
    "1": [".#.", "##.", ".#.", ".#.", "###"],
    "3": ["###", "..#", ".##", "..#", "###"],
    "6": ["###", "#..", "###", "#.#", "###"],
    "9": ["###", "#.#", "###", "..#", "###"],
}


def medal() -> Canvas:
    c = Canvas(32, 32)
    c.ellipse(16, 16, 15.5, 15.5, GOLD_DARK)
    c.ellipse(16, 15.5, 15, 15, GOLD)
    c.fill_mask(c.mask_ellipse(16, 15, 14, 14) & c.mask_rect(0, 0, 32, 9), GOLD_LIGHT)
    c.ellipse(16, 16, 12.5, 12.5, FIELD)
    c.fill_mask(c.mask_ellipse(16, 16, 12.5, 12.5) & c.mask_rect(0, 18, 32, 32), shade(FIELD, 0.8))
    return c


def text(c: Canvas, value: str, x: int, y: int, color) -> None:
    for i, ch in enumerate(value):
        for row, line in enumerate(DIGITS[ch]):
            for col, cell in enumerate(line):
                if cell == "#":
                    c.put(x + i * 4 + col, y + row, color)


def check(c: Canvas, x: int, y: int) -> None:
    """Зелёная галочка в кружке (правый нижний угол)."""
    c.ellipse(x, y, 4.5, 4.5, OUTLINE)
    c.ellipse(x, y, 3.8, 3.8, rgba("#4caf50"))
    for (px, py) in [(x - 2, y), (x - 1, y + 1), (x, y + 2), (x + 1, y + 1), (x + 2, y), (x + 3, y - 1)]:
        c.put(px, py - 1, WHITE)


def no_traffic_hits() -> Canvas:
    c = medal()
    car = rgba("#e04848")
    c.round_rect(11, 7, 21, 25, 2.5, OUTLINE)
    c.round_rect(12, 8, 20, 24, 2, car)
    c.rect(13, 11, 19, 13, rgba("#2a3550"))          # лобовое
    c.rect(13, 20, 19, 21, rgba("#2a3550"))          # заднее
    c.rect(13, 14, 19, 19, shade(car, 1.25))          # крыша
    check(c, 22, 22)
    return c


def no_skids() -> Canvas:
    c = medal()
    track = rgba("#8d8496")
    for x in (11, 19):
        c.rect(x, 6, x + 3, 27, rgba("#151018"))
        for y in range(7, 26, 3):
            c.rect(x, y, x + 3, y + 1, track)
    check(c, 23, 22)
    return c


def clean_driving(seconds: int) -> Canvas:
    c = medal()
    c.rect(14, 4, 19, 6, OUTLINE)                     # кнопка секундомера
    c.rect(15, 4, 18, 5, GOLD_LIGHT)
    c.ellipse(16.5, 17, 9, 9, OUTLINE)
    c.ellipse(16.5, 17, 8, 8, WHITE)
    c.fill_mask(c.mask_ellipse(16.5, 17, 8, 8) & c.mask_rect(0, 21, 32, 32), rgba("#d8cfe2"))
    label = str(seconds)
    text(c, label, 17 - (len(label) * 4 - 1) // 2, 15, rgba("#3a2348"))
    c.put(16, 10, rgba("#3a2348"))                    # риски сверху
    c.put(17, 10, rgba("#3a2348"))
    return c


def all_race_coins() -> Canvas:
    c = medal()
    coin = rgba("#ffd23f")
    edge = rgba("#b8860b")
    for (x, y) in [(10, 23), (16, 23), (22, 23), (13, 19), (19, 19), (16, 15), (16, 11)]:
        c.ellipse(x, y, 4, 2.6, OUTLINE)
        c.ellipse(x, y, 3.3, 2, edge)
        c.ellipse(x, y - 0.6, 3.3, 1.6, coin)
        c.put(int(x) - 2, int(y) - 1, WHITE)
    c.put(24, 8, WHITE)
    c.put(23, 9, WHITE)
    c.put(25, 9, WHITE)
    c.put(24, 10, WHITE)
    return c


def all_tracks_finished() -> Canvas:
    c = medal()
    paper = rgba("#efe1b8")
    c.poly([(7, 10), (13, 8), (19, 10), (25, 8), (25, 23), (19, 25), (13, 23), (7, 25)], OUTLINE)
    c.poly([(8, 11), (13, 9), (19, 11), (24, 9), (24, 22), (19, 24), (13, 22), (8, 24)], paper)
    c.poly([(13, 9), (19, 11), (19, 24), (13, 22)], shade(paper, 0.85))      # складка карты
    for (x, y) in [(10, 21), (12, 19), (14, 17), (16, 16), (18, 15), (20, 13)]:
        c.put(x, y, rgba("#d23b2a"))                                          # маршрут
    c.rect(21, 7, 22, 15, OUTLINE)                                            # флажок
    for i in range(4):
        for j in range(3):
            c.put(22 + i, 7 + j, OUTLINE if (i + j) % 2 else WHITE)
    return c


def all_bolides() -> Canvas:
    c = medal()
    c.poly([(9, 7), (23, 7), (22, 15), (19, 18), (13, 18), (10, 15)], OUTLINE)
    c.poly([(10, 8), (22, 8), (21, 14), (18, 17), (14, 17), (11, 14)], GOLD)
    c.rect(12, 9, 14, 15, GOLD_LIGHT)
    c.ellipse(8.5, 11, 2.5, 3, OUTLINE)                                       # ручки
    c.ellipse(23.5, 11, 2.5, 3, OUTLINE)
    c.ellipse(8.5, 11, 1.2, 1.6, FIELD)
    c.ellipse(23.5, 11, 1.2, 1.6, FIELD)
    c.rect(15, 18, 17, 22, GOLD_DARK)
    c.rect(11, 22, 21, 25, OUTLINE)
    c.rect(12, 22, 20, 24, GOLD)
    return c


ICONS = {
    "no_traffic_hits": no_traffic_hits,
    "no_skids": no_skids,
    "clean_driving_10": lambda: clean_driving(10),
    "clean_driving_30": lambda: clean_driving(30),
    "clean_driving_60": lambda: clean_driving(60),
    "clean_driving_90": lambda: clean_driving(90),
    "all_race_coins": all_race_coins,
    "all_tracks_finished": all_tracks_finished,
    "all_bolides": all_bolides,
}

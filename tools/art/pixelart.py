"""Мини-библиотека пиксель-арта для спрайтов RoadFighter.

Рисуем на маленькой сетке (один элемент — один «пиксель» рисунка), затем увеличиваем без сглаживания
(nearest neighbour) до размеров остальной графики проекта. Зависимости: только numpy и стандартная
библиотека (PNG пишем и читаем сами через zlib).
"""
from __future__ import annotations

import struct
import zlib
from pathlib import Path

import numpy as np

Color = tuple[int, int, int, int]


def rgba(hex_color: str, alpha: int = 255) -> Color:
    """'#RRGGBB' → (r, g, b, a)."""
    h = hex_color.lstrip("#")
    return int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16), alpha


def mix(a: Color, b: Color, t: float) -> Color:
    """Смесь двух цветов: t=0 — a, t=1 — b."""
    return tuple(int(round(a[i] + (b[i] - a[i]) * t)) for i in range(4))  # type: ignore[return-value]


def shade(color: Color, k: float) -> Color:
    """k < 1 — темнее, k > 1 — светлее (к белому)."""
    if k <= 1:
        return (int(color[0] * k), int(color[1] * k), int(color[2] * k), color[3])
    t = k - 1
    return mix(color, (255, 255, 255, color[3]), min(1.0, t))


class Canvas:
    def __init__(self, width: int, height: int):
        self.w = width
        self.h = height
        self.px = np.zeros((height, width, 4), dtype=np.uint8)
        ys, xs = np.mgrid[0:height, 0:width]
        # центры пикселей — для заливки фигур
        self._x = xs + 0.5
        self._y = ys + 0.5

    # --- базовые операции -------------------------------------------------------------------------

    def put(self, x: int, y: int, color: Color) -> None:
        if 0 <= x < self.w and 0 <= y < self.h:
            self.px[y, x] = color

    def fill_mask(self, mask: np.ndarray, color: Color) -> None:
        self.px[mask] = color

    def mask_rect(self, x0: float, y0: float, x1: float, y1: float) -> np.ndarray:
        """Прямоугольник [x0, x1) × [y0, y1) в координатах сетки."""
        return (self._x >= x0) & (self._x < x1) & (self._y >= y0) & (self._y < y1)

    def mask_ellipse(self, cx: float, cy: float, rx: float, ry: float) -> np.ndarray:
        return ((self._x - cx) / rx) ** 2 + ((self._y - cy) / ry) ** 2 <= 1.0

    def mask_round_rect(self, x0: float, y0: float, x1: float, y1: float, r: float) -> np.ndarray:
        inner = self.mask_rect(x0 + r, y0, x1 - r, y1) | self.mask_rect(x0, y0 + r, x1, y1 - r)
        corners = (
            self.mask_ellipse(x0 + r, y0 + r, r, r)
            | self.mask_ellipse(x1 - r, y0 + r, r, r)
            | self.mask_ellipse(x0 + r, y1 - r, r, r)
            | self.mask_ellipse(x1 - r, y1 - r, r, r)
        )
        return inner | (corners & self.mask_rect(x0, y0, x1, y1))

    def mask_poly(self, points: list[tuple[float, float]]) -> np.ndarray:
        """Многоугольник по правилу чёт-нечет (лучом вправо от центра пикселя)."""
        inside = np.zeros((self.h, self.w), dtype=bool)
        n = len(points)
        for i in range(n):
            x1, y1 = points[i]
            x2, y2 = points[(i + 1) % n]
            if y1 == y2:
                continue
            crosses = (self._y >= min(y1, y2)) & (self._y < max(y1, y2))
            x_at = x1 + (self._y - y1) * (x2 - x1) / (y2 - y1)
            inside ^= crosses & (self._x < x_at)
        return inside

    def rect(self, x0, y0, x1, y1, color: Color) -> None:
        self.fill_mask(self.mask_rect(x0, y0, x1, y1), color)

    def ellipse(self, cx, cy, rx, ry, color: Color) -> None:
        self.fill_mask(self.mask_ellipse(cx, cy, rx, ry), color)

    def round_rect(self, x0, y0, x1, y1, r, color: Color) -> None:
        self.fill_mask(self.mask_round_rect(x0, y0, x1, y1, r), color)

    def poly(self, points, color: Color) -> None:
        self.fill_mask(self.mask_poly(points), color)

    def line(self, x0: int, y0: int, x1: int, y1: int, color: Color) -> None:
        """Отрезок Брезенхэма."""
        dx, dy = abs(x1 - x0), -abs(y1 - y0)
        sx, sy = (1 if x0 < x1 else -1), (1 if y0 < y1 else -1)
        err = dx + dy
        while True:
            self.put(x0, y0, color)
            if x0 == x1 and y0 == y1:
                return
            e2 = 2 * err
            if e2 >= dy:
                err += dy
                x0 += sx
            if e2 <= dx:
                err += dx
                y0 += sy

    # --- оформление -------------------------------------------------------------------------------

    @property
    def opaque(self) -> np.ndarray:
        return self.px[:, :, 3] > 0

    def shade_mask(self, mask: np.ndarray, k: float) -> None:
        """Затемнить (k<1) или осветлить (k>1) уже нарисованные пиксели внутри маски."""
        sel = mask & self.opaque
        if k <= 1:
            self.px[sel, :3] = (self.px[sel, :3] * k).astype(np.uint8)
        else:
            t = min(1.0, k - 1)
            self.px[sel, :3] = (self.px[sel, :3] + (255 - self.px[sel, :3].astype(float)) * t).astype(np.uint8)

    def outline(self, color: Color, diagonal: bool = False) -> None:
        """Контур в 1 пиксель снаружи всей непрозрачной части (как у остальной графики проекта)."""
        o = self.opaque
        near = np.zeros_like(o)
        near[1:, :] |= o[:-1, :]
        near[:-1, :] |= o[1:, :]
        near[:, 1:] |= o[:, :-1]
        near[:, :-1] |= o[:, 1:]
        if diagonal:
            near[1:, 1:] |= o[:-1, :-1]
            near[:-1, :-1] |= o[1:, 1:]
            near[1:, :-1] |= o[:-1, 1:]
            near[:-1, 1:] |= o[1:, :-1]
        self.px[near & ~o] = color

    def inner_edge(self, mask: np.ndarray, color: Color) -> None:
        """Обвести край маски изнутри (пиксели маски, у которых сосед вне маски)."""
        edge = np.zeros_like(mask)
        edge[1:, :] |= ~mask[:-1, :]
        edge[:-1, :] |= ~mask[1:, :]
        edge[:, 1:] |= ~mask[:, :-1]
        edge[:, :-1] |= ~mask[:, 1:]
        edge[0, :] = edge[-1, :] = True
        edge[:, 0] = edge[:, -1] = True
        self.px[edge & mask] = color

    def paste(self, other: "Canvas", dx: int, dy: int) -> None:
        """Наложить другой холст (альфа 0/255) со сдвигом."""
        for y in range(other.h):
            ty = y + dy
            if not 0 <= ty < self.h:
                continue
            for x in range(other.w):
                tx = x + dx
                if 0 <= tx < self.w and other.px[y, x, 3] > 0:
                    self.px[ty, tx] = other.px[y, x]

    def flipped_x(self) -> "Canvas":
        c = Canvas(self.w, self.h)
        c.px = self.px[:, ::-1].copy()
        return c

    def scaled(self, k: int) -> np.ndarray:
        return self.px.repeat(k, axis=0).repeat(k, axis=1)

    def save(self, path: Path | str, scale: int, pad: int = 0) -> None:
        """Сохранить с увеличением scale (и прозрачными полями pad пикселей сетки)."""
        data = self.px
        if pad:
            data = np.pad(data, ((pad, pad), (pad, pad), (0, 0)))
        big = data.repeat(scale, axis=0).repeat(scale, axis=1)
        write_png(path, big)


# --- PNG ------------------------------------------------------------------------------------------

def write_png(path: Path | str, pixels: np.ndarray) -> None:
    """RGBA, 8 бит, без чередования."""
    height, width = pixels.shape[:2]
    raw = b"".join(b"\x00" + pixels[y].tobytes() for y in range(height))

    def chunk(kind: bytes, payload: bytes) -> bytes:
        return struct.pack(">I", len(payload)) + kind + payload + struct.pack(">I", zlib.crc32(kind + payload) & 0xFFFFFFFF)

    png = b"\x89PNG\r\n\x1a\n"
    png += chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0))
    png += chunk(b"IDAT", zlib.compress(raw, 9))
    png += chunk(b"IEND", b"")
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(png)


def read_png(path: Path | str) -> np.ndarray:
    """Чтение PNG RGBA/RGB 8 бит без чередования → массив (h, w, 4)."""
    data = Path(path).read_bytes()
    assert data[:8] == b"\x89PNG\r\n\x1a\n", "не PNG"
    pos, idat, width = 8, b"", 0
    height = color_type = 0
    while pos < len(data):
        length = struct.unpack(">I", data[pos:pos + 4])[0]
        kind = data[pos + 4:pos + 8]
        body = data[pos + 8:pos + 8 + length]
        if kind == b"IHDR":
            width, height, depth, color_type, _, _, interlace = struct.unpack(">IIBBBBB", body)
            assert depth == 8 and interlace == 0 and color_type in (2, 6), "нужен PNG RGB/RGBA 8 бит"
        elif kind == b"IDAT":
            idat += body
        pos += 12 + length
    channels = 4 if color_type == 6 else 3
    raw = zlib.decompress(idat)
    stride = width * channels
    out = np.zeros((height, stride), dtype=np.uint8)
    prev = np.zeros(stride, dtype=np.int32)
    for y in range(height):
        f = raw[y * (stride + 1)]
        line = np.frombuffer(raw, dtype=np.uint8, count=stride, offset=y * (stride + 1) + 1).astype(np.int32)
        cur = np.zeros(stride, dtype=np.int32)
        if f == 0:
            cur = line
        elif f == 2:
            cur = (line + prev) & 0xFF
        else:
            # Sub, Average, Paeth зависят от соседа слева — построчно в цикле
            for i in range(stride):
                a = cur[i - channels] if i >= channels else 0
                b = prev[i]
                c = prev[i - channels] if i >= channels else 0
                if f == 1:
                    p = a
                elif f == 3:
                    p = (a + b) >> 1
                else:
                    pa, pb, pc = abs(b - c), abs(a - c), abs(a + b - 2 * c)
                    p = a if pa <= pb and pa <= pc else (b if pb <= pc else c)
                cur[i] = (line[i] + p) & 0xFF
        out[y] = cur
        prev = cur
    img = out.reshape(height, width, channels)
    if channels == 3:
        img = np.concatenate([img, np.full((height, width, 1), 255, dtype=np.uint8)], axis=2)
    return img

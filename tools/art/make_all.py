"""Рисует все программные спрайты RoadFighter и кладёт их в assets/categories.

Запуск из корня репозитория:  python3 tools/art/make_all.py
Нужен только numpy. Повторный запуск перезаписывает файлы теми же картинками (рисунки детерминированы).
Что рисуется и куда — см. docs/assets-needed.md.
"""
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

import numpy as np  # noqa: E402

import achievements  # noqa: E402
import countryside  # noqa: E402
import effects  # noqa: E402
import forest  # noqa: E402
import misc  # noqa: E402
import wolf  # noqa: E402
from pixelart import Canvas, read_png, write_png  # noqa: E402

ROOT = Path(__file__).resolve().parents[2]
ASSETS = ROOT / "assets" / "categories"
ROAD = ASSETS / "road"


def save(canvas: Canvas, path: Path, scale: int) -> None:
    canvas.save(path, scale)
    print(f"  {path.relative_to(ROOT)}  {canvas.w * scale}×{canvas.h * scale}")


def downscale(px: np.ndarray, factor: int) -> np.ndarray:
    """Уменьшение в factor раз усреднением блоков (с учётом альфы, чтобы края не темнели)."""
    h, w = px.shape[0] // factor * factor, px.shape[1] // factor * factor
    blocks = px[:h, :w].astype(np.float64).reshape(h // factor, factor, w // factor, factor, 4)
    alpha = blocks[..., 3:4]
    alpha_sum = alpha.sum(axis=(1, 3))
    rgb = (blocks[..., :3] * alpha).sum(axis=(1, 3)) / np.maximum(alpha_sum, 1e-9)
    out = np.concatenate([rgb, alpha_sum / factor ** 2], axis=-1)
    return np.clip(np.round(out), 0, 255).astype(np.uint8)


def save_frames(frames: list[Canvas], folder: Path, name: str, scale: int) -> None:
    for i, frame in enumerate(frames, start=1):
        save(frame, folder / f"{name}_{i:02d}.png", scale)


def main() -> None:
    print("Лес")
    for variant in (1, 2, 3):
        save(forest.honey_puddle(variant), ROAD / "forest/objects/obstacles" / f"honey_puddle_{variant:02d}.png", 9)
    save(forest.saiga(), ROAD / "forest/objects/obstacles/saiga_run_01.png", 10)
    save(forest.buggy(), ROAD / "forest/cars/buggy.png", 16)
    save(forest.cube_car(), ROAD / "forest/cars/cube.png", 16)

    print("Сельская местность")
    save(countryside.tractor("#3f9b3a"), ROAD / "countryside/cars/tractor_01.png", 12)
    # волк на экране ~21×52, исходник 1024×1536 — кадры делаем в 4 раза меньше (256×384), чтобы не раздувать репозиторий
    source = downscale(read_png(ROAD / "countryside/cars/wolf.png"), 4)
    for i, step in enumerate((0, 6, 12, 18), start=1):
        path = ROAD / "countryside/cars" / f"wolf_{i:02d}.png"
        write_png(path, wolf.roll_frame(source, step))
        print(f"  {path.relative_to(ROOT)}  {source.shape[1]}×{source.shape[0]}")
    path = ROAD / "countryside/cars/wolf_hit.png"
    write_png(path, wolf.hit_frame(source))
    print(f"  {path.relative_to(ROOT)}  {source.shape[1]}×{source.shape[0]}")

    print("Горная дорога")
    save(misc.rockfall_sign(), ROAD / "mountain/objects/rockfall_sign.png", 12)

    print("Эффекты")
    folder = ASSETS / "effects"
    save_frames(effects.skid(), folder, "skid", 16)
    save_frames(effects.smoke(), folder, "smoke", 16)
    save_frames(effects.sparks(), folder, "sparks", 16)
    save_frames(effects.coin_pickup(), folder, "coin_pickup", 16)
    save_frames(effects.finish(), folder, "finish", 8)
    save_frames(effects.bolide_caught(), folder, "bolide_caught", 16)

    print("Достижения")
    for name, draw in achievements.ICONS.items():
        save(draw(), ASSETS / "achievements" / f"{name}.png", 8)

    print("Улучшения")
    for name, draw in [("max_speed", misc.upgrade_speed), ("acceleration", misc.upgrade_acceleration),
                       ("handling", misc.upgrade_handling)]:
        save(draw(), ASSETS / "upgrades" / f"{name}.png", 8)

    _report_sizes()


def _report_sizes() -> None:
    """Видимая область спрайтов в игровых пикселях (сетка нарисована в 2× от игрового размера)."""
    print("\nРазмеры в игре (для TrackLayout):")
    for name, canvas in [("honey_puddle_01", forest.honey_puddle(1)), ("saiga_run_01", forest.saiga()),
                         ("buggy", forest.buggy()), ("cube", forest.cube_car()),
                         ("tractor_01", countryside.tractor("#3f9b3a")), ("rockfall_sign", misc.rockfall_sign())]:
        ys, xs = np.nonzero(canvas.px[..., 3] > 0)
        w, h = xs.max() - xs.min() + 1, ys.max() - ys.min() + 1
        print(f"  {name}: {w}×{h} на сетке → {w / 2:g}×{h / 2:g} в игре")


if __name__ == "__main__":
    main()

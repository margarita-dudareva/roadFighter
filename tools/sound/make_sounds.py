"""Синтезирует звуковые эффекты RoadFighter в 8-битном стиле и кладёт их в assets/categories/sounds.

Запуск из корня репозитория:  python3 tools/sound/make_sounds.py
Нужен только numpy (WAV пишет стандартный модуль wave). Звуки детерминированы: шум — с фиксированным seed.
Формат: WAV, моно, 16 бит, 22 050 Гц — так их читает клиент (client/Client/Audio/SoundSystem.cs).
"""
import wave
from pathlib import Path

import numpy as np

RATE = 22050
ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "assets" / "categories" / "sounds"
rng = np.random.default_rng(2026)


def t(seconds: float) -> np.ndarray:
    return np.arange(int(RATE * seconds)) / RATE


def square(freq, time, duty=0.5):
    phase = np.cumsum(np.broadcast_to(freq, time.shape)) / RATE
    return np.where(phase % 1 < duty, 1.0, -1.0)


def triangle(freq, time):
    phase = np.cumsum(np.broadcast_to(freq, time.shape)) / RATE
    return 4 * np.abs(phase % 1 - 0.5) - 1


def sine(freq, time):
    phase = np.cumsum(np.broadcast_to(freq, time.shape)) / RATE
    return np.sin(2 * np.pi * phase)


def noise(time):
    return rng.uniform(-1, 1, time.shape)


def lowpass(signal, cutoff):
    """Однополюсный фильтр нижних частот."""
    a = np.exp(-2 * np.pi * cutoff / RATE)
    out = np.empty_like(signal)
    acc = 0.0
    for i, x in enumerate(signal):
        acc = (1 - a) * x + a * acc
        out[i] = acc
    return out


def envelope(time, attack=0.005, decay=None):
    """Быстрая атака и экспоненциальное затухание (decay — за сколько секунд звук стихает в ~20 раз)."""
    env = np.clip(time / attack, 0, 1)
    if decay:
        env *= np.exp(-3 * time / decay)
    return env


def fade_out(signal, seconds=0.02):
    n = min(len(signal), int(RATE * seconds))
    signal[-n:] *= np.linspace(1, 0, n)
    return signal


def note(freq, seconds, wave_fn=square, volume=1.0, decay=None):
    time = t(seconds)
    return fade_out(wave_fn(freq, time) * envelope(time, decay=decay or seconds) * volume)


def concat(*parts):
    return np.concatenate(parts)


def save(name: str, signal: np.ndarray, peak=0.8) -> None:
    signal = signal / max(1e-9, np.max(np.abs(signal))) * peak
    data = (signal * 32767).astype("<i2").tobytes()
    OUT.mkdir(parents=True, exist_ok=True)
    with wave.open(str(OUT / f"{name}.wav"), "wb") as file:
        file.setnchannels(1)
        file.setsampwidth(2)
        file.setframerate(RATE)
        file.writeframes(data)
    print(f"  {name}.wav  {len(signal) / RATE:.2f} с")


# --- звуки ---------------------------------------------------------------------------------------------

def engine():
    """Мотор: бесшовная петля 0,5 с. Основной тон 60 Гц — ровно 30 периодов, поэтому петля без щелчка.
    Клиент меняет высоту (pitch) от скорости машины."""
    loop, crossfade = int(RATE * 0.5), int(RATE * 0.03)
    time = t(1.0 + 0.03)
    base = 60
    signal = (0.6 * square(base, time, duty=0.3) + 0.35 * square(base * 2, time, duty=0.5)
              + 0.2 * sine(base * 3, time))
    rumble = lowpass(noise(time), 400) * 0.6
    # пульсация цилиндров: период тоже укладывается в петлю целое число раз
    pulse = 0.75 + 0.25 * np.sin(2 * np.pi * base / 2 * time)
    full = lowpass(signal * pulse + rumble, 1800)
    # берём вторую половину (фильтр уже «разогрет») и сводим начало с продолжением конца — стык без щелчка
    segment = full[loop:2 * loop].copy()
    ramp = np.linspace(0, 1, crossfade)
    segment[:crossfade] = full[loop:loop + crossfade] * ramp + full[2 * loop:2 * loop + crossfade] * (1 - ramp)
    return segment


def countdown():
    return note(660, 0.16, volume=0.8)


def start():
    return note(1320, 0.45, volume=0.9, decay=0.6)


def crash():
    """Удар о машину: шумовой «хруст» + низкий удар."""
    time = t(0.55)
    crunch = lowpass(noise(time), 2500) * envelope(time, decay=0.25)
    thump = sine(90 * np.exp(-time * 3), time) * envelope(time, decay=0.3) * 1.2
    rattle = lowpass(noise(time), 6000) * envelope(time, decay=0.08) * 0.5
    return fade_out(crunch + thump + rattle)


def bump():
    """Наезд на препятствие без закрутки (сено, прохожий): глухой короткий удар."""
    time = t(0.22)
    thud = sine(120 * np.exp(-time * 6), time) * envelope(time, decay=0.15)
    return fade_out(thud + lowpass(noise(time), 900) * envelope(time, decay=0.06) * 0.6)


def skid():
    """Визг шин: шум в полосе 1,5–3 кГц с дрожанием, затухает."""
    time = t(0.6)
    raw = noise(time)
    band = lowpass(raw, 3200) - lowpass(raw, 1400)
    squeal = sine(1900 + 120 * np.sin(2 * np.pi * 9 * time), time) * 0.35
    wobble = 0.7 + 0.3 * np.sin(2 * np.pi * 23 * time)
    return fade_out((band * 2.2 + squeal) * wobble * envelope(time, attack=0.02, decay=0.5), 0.08)


def coin():
    """Монета: две быстрые ноты вверх (си → ми)."""
    return concat(note(988, 0.06, volume=0.7), note(1319, 0.28, volume=0.7, decay=0.25))


def bolide():
    """Болид пойман: арпеджио до-ми-соль-до вверх."""
    notes = [523, 659, 784, 1047, 1319]
    return concat(*[note(f, 0.07, volume=0.7) for f in notes[:-1]], note(notes[-1], 0.35, volume=0.7, decay=0.35))


def finish():
    """Финиш: короткие фанфары."""
    melody = [(523, 0.1), (523, 0.1), (523, 0.1), (659, 0.25), (784, 0.12), (659, 0.1), (784, 0.6)]
    parts = []
    for freq, length in melody:
        time = t(length)
        voice = 0.6 * square(freq, time, duty=0.25) + 0.4 * triangle(freq / 2, time)
        parts.append(fade_out(voice * envelope(time, decay=max(length, 0.3)), 0.015))
    return concat(*parts)


def lose():
    """Волк догнал: грустные ноты вниз."""
    melody = [(392, 0.22), (370, 0.22), (349, 0.22), (330, 0.7)]
    parts = []
    for freq, length in melody:
        time = t(length)
        vibrato = freq * (1 + 0.012 * np.sin(2 * np.pi * 6 * time))
        parts.append(fade_out(triangle(vibrato, time) * envelope(time, decay=length * 1.5), 0.02))
    return concat(*parts)


def ram_warning():
    """Волк целится: тревожная двухтональная сирена."""
    parts = []
    for _ in range(3):
        parts += [note(880, 0.1, volume=0.6, decay=0.5), note(622, 0.1, volume=0.6, decay=0.5)]
    return concat(*parts)


def wolf_hit():
    """Волк врезался в стог: глухой удар и «бойнг» с падающим тоном."""
    time = t(0.45)
    thud = sine(70 * np.exp(-time * 4), time) * envelope(time, decay=0.2)
    boing = sine(620 * np.exp(-time * 3) + 30 * np.sin(2 * np.pi * 18 * time), time) * envelope(time, decay=0.4) * 0.6
    straw = lowpass(noise(time), 3000) * envelope(time, decay=0.1) * 0.4
    return fade_out(thud + boing + straw)


def gear():
    """Переключение передачи: короткий щелчок."""
    time = t(0.06)
    return fade_out(lowpass(noise(time), 4000) * envelope(time, attack=0.001, decay=0.03) + square(220, time) * 0.2
                    * envelope(time, attack=0.001, decay=0.03))


SOUNDS = {
    "engine": (engine, 0.7),
    "countdown": (countdown, 0.6),
    "start": (start, 0.7),
    "crash": (crash, 0.8),
    "bump": (bump, 0.7),
    "skid": (skid, 0.55),
    "coin": (coin, 0.6),
    "bolide": (bolide, 0.65),
    "finish": (finish, 0.7),
    "lose": (lose, 0.7),
    "ram_warning": (ram_warning, 0.6),
    "wolf_hit": (wolf_hit, 0.75),
    "gear": (gear, 0.5),
}

if __name__ == "__main__":
    print("Звуки → assets/categories/sounds")
    for name, (make, peak) in SOUNDS.items():
        save(name, make(), peak)

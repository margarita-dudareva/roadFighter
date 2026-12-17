"""Синтезирует музыку для каждой локации RoadFighter (8-битный стиль) и кладёт её в assets/categories/music.

Запуск из корня репозитория:  python3 tools/sound/make_music.py
Нужен только numpy. Каждая мелодия — бесшовная петля из 16 тактов: клиент играет её по кругу, пока идёт заезд
(client/Client/Audio/SoundSystem.cs). Формат как у звуков: WAV, моно, 16 бит, 22 050 Гц.

Как собрана мелодия: у локации своя тональность, темп, гармония (4 аккорда по 2 такта) и рисунок ударных.
Мотив мелодии на 2 такта придумывается из seed и повторяется на каждом аккорде (секвенция, как в старых
приставочных играх); во второй половине петли — другой мотив. Под мелодией — бас, арпеджио и ударные.
"""
import wave
from dataclasses import dataclass, field
from pathlib import Path

import numpy as np

from make_sounds import RATE, lowpass, sine, square, t, triangle

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "assets" / "categories" / "music"

MAJOR = [0, 2, 4, 5, 7, 9, 11]
MINOR = [0, 2, 3, 5, 7, 8, 10]
HARMONIC_MINOR = [0, 2, 3, 5, 7, 8, 11]
DORIAN = [0, 2, 3, 5, 7, 9, 10]

STEPS_PER_BAR = 16  # шестнадцатые
BARS = 16
BARS_PER_CHORD = 2


@dataclass
class Theme:
    root: int                      # MIDI-нота тоники (60 — до первой октавы)
    scale: list[int]
    progression: list[int]         # ступени аккордов, по 2 такта на аккорд
    bpm: int
    seed: int
    lead: str = "square"           # тембр мелодии: square, pulse (узкий меандр), triangle, bell
    note_lengths: list[int] = field(default_factory=lambda: [2, 2, 2, 4])  # длины нот мотива в шестнадцатых
    bass: str = "eighths"          # eighths, root_fifth, oompah, long
    arp: bool = True
    kick: str = "x.......x.x....."
    snare: str = "....x.......x..."
    hat: str = "x.x.x.x.x.x.x.x."


THEMES = {
    # пригород: бодро, мажор, I–vi–IV–V
    "suburbs": Theme(root=60, scale=MAJOR, progression=[0, 5, 3, 4], bpm=140, seed=11),
    # лес: спокойнее, минор, мягкий треугольник вместо меандра
    "forest": Theme(root=57, scale=MINOR, progression=[0, 5, 2, 6], bpm=118, seed=23, lead="triangle",
                    note_lengths=[2, 4, 4, 6], kick="x.....x...x.....", snare="........x.......",
                    hat="..x...x...x...x."),
    # мост: напористо, минор, бас восьмыми
    "bridge": Theme(root=52, scale=MINOR, progression=[0, 0, 5, 6], bpm=152, seed=37, lead="pulse",
                    note_lengths=[1, 2, 2, 2, 4], kick="x.x...x.x.x...x."),
    # пляж: светло и вприпрыжку, бас «тоника–квинта»
    "beach": Theme(root=65, scale=MAJOR, progression=[0, 3, 4, 3], bpm=128, seed=41, bass="root_fifth",
                   kick="x..x..x.x..x..x.", snare="....x.......x...", hat="xxxxxxxxxxxxxxxx"),
    # горы: медленно, «колокольчик», редкие ударные
    "mountain": Theme(root=62, scale=DORIAN, progression=[0, 3, 5, 4], bpm=104, seed=53, lead="bell",
                      note_lengths=[4, 4, 6, 8], bass="long", kick="x.......x.......",
                      snare="............x...", hat="x...x...x...x..."),
    # сельская местность — погоня от волка: быстро, гармонический минор, «полька» в басу
    "countryside": Theme(root=55, scale=HARMONIC_MINOR, progression=[0, 3, 4, 0], bpm=168, seed=67, lead="pulse",
                         note_lengths=[1, 1, 2, 2], bass="oompah", arp=False, kick="x...x...x...x...",
                         snare="..x...x...x...x.", hat="................"),
}


def midi_freq(midi: float) -> float:
    return 440.0 * 2 ** ((midi - 69) / 12)


def degree_midi(theme: Theme, degree: int, octave_shift: int = 0) -> int:
    """Ступень лада (может быть < 0 или ≥ 7) → MIDI-нота."""
    octave, index = divmod(degree, 7)
    return theme.root + 12 * (octave + octave_shift) + theme.scale[index]


def tone(freq: float, seconds: float, timbre: str, volume: float) -> np.ndarray:
    time = t(seconds)
    if timbre == "square":
        wave_ = square(freq, time, duty=0.5) * 0.7
    elif timbre == "pulse":
        wave_ = square(freq, time, duty=0.25) * 0.75
    elif timbre == "thin":
        wave_ = square(freq, time, duty=0.125) * 0.8
    elif timbre == "bell":
        wave_ = sine(freq, time) + 0.35 * sine(freq * 2.01, time) * np.exp(-time * 6)
    else:
        wave_ = triangle(freq, time)
    # мягкая атака, плавное затухание и короткое «отпускание» без щелчка
    env = np.clip(time / 0.006, 0, 1) * np.exp(-1.2 * time / max(seconds, 0.05))
    release = min(len(time), int(RATE * 0.012))
    if release:
        env[-release:] *= np.linspace(1, 0, release)
    if seconds > 0.3 and timbre != "bell":
        wave_ *= 1 + 0.004 * np.sin(2 * np.pi * 5.5 * time)  # лёгкое вибрато на длинных нотах
    return wave_ * env * volume


def drum_samples(rng: np.random.Generator) -> dict[str, np.ndarray]:
    kick_time = t(0.14)
    kick = sine(150 * np.exp(-kick_time * 25) + 45, kick_time) * np.exp(-kick_time * 22)
    snare_time = t(0.16)
    snare_noise = rng.uniform(-1, 1, snare_time.shape)
    snare = (lowpass(snare_noise, 5000) * 0.8 + sine(185, snare_time) * 0.4) * np.exp(-snare_time * 22)
    hat_time = t(0.035)
    hat_noise = rng.uniform(-1, 1, hat_time.shape)
    hat = (hat_noise - lowpass(hat_noise, 6000)) * np.exp(-hat_time * 90)
    return {"kick": kick, "snare": snare * 0.9, "hat": hat * 0.6}


def make_motif(theme: Theme, rng: np.random.Generator) -> list[tuple[int, int, int]]:
    """Мотив на 2 такта: (начало, длина в шестнадцатых, ступень относительно основного тона аккорда)."""
    total = STEPS_PER_BAR * BARS_PER_CHORD
    notes, position = [], 0
    degree = int(rng.choice([0, 2, 4]))
    while position < total:
        length = int(rng.choice(theme.note_lengths))
        length = min(length, total - position)
        last = position + length >= total
        if position > 0 and not last and rng.random() < 0.12:
            position += length  # пауза
            continue
        if last:
            degree = min([0, 2, 4, 7], key=lambda d: abs(d - degree))  # в конце — на звук аккорда
        elif position % 4 == 0:
            degree = min([-3, 0, 2, 4, 7, 9], key=lambda d: abs(d - degree))  # сильная доля — звук аккорда
        notes.append((position, length, degree))
        degree = int(np.clip(degree + rng.choice([-2, -1, -1, 1, 1, 2, 0]), -3, 9))
        position += length
    return notes


def compose(theme: Theme) -> np.ndarray:
    rng = np.random.default_rng(theme.seed)
    step = 60 / theme.bpm / 4
    total_steps = BARS * STEPS_PER_BAR
    length = int(round(total_steps * step * RATE))
    tail = int(RATE * 1.0)
    mix = np.zeros(length + tail)

    def place(signal: np.ndarray, at_step: float) -> None:
        start = int(round(at_step * step * RATE))
        end = min(start + len(signal), len(mix))
        mix[start:end] += signal[:end - start]

    motifs = [make_motif(theme, rng), make_motif(theme, rng)]
    chord_steps = STEPS_PER_BAR * BARS_PER_CHORD
    chords_per_pass = len(theme.progression)

    for chord_index in range(BARS // BARS_PER_CHORD):
        chord = theme.progression[chord_index % chords_per_pass]
        base_step = chord_index * chord_steps
        motif = motifs[chord_index // chords_per_pass]
        # мелодия держится в одной октаве: высокие аккорды ведём от ступени на октаву ниже
        lead_root = chord - 7 if chord > 3 else chord

        for start, steps, offset in motif:
            freq = midi_freq(degree_midi(theme, lead_root + offset, octave_shift=1 if theme.root < 60 else 0))
            place(tone(freq, steps * step, theme.lead, 0.32), base_step + start)

        chord_tones = [degree_midi(theme, chord + d) for d in (0, 2, 4)]
        bass_octave = -2 if theme.root >= 58 else -1  # бас не ниже ~65 Гц: глубже ноутбучные динамики не играют
        bass_root = degree_midi(theme, chord, octave_shift=bass_octave)
        bass_fifth = degree_midi(theme, chord + 4, octave_shift=bass_octave)
        for s in range(0, chord_steps, 2):
            beat = s // 4
            if theme.bass == "eighths":
                note = bass_root + (12 if s % 8 == 6 else 0)
                place(tone(midi_freq(note), step * 1.8, "triangle", 0.42), base_step + s)
            elif theme.bass == "root_fifth" and s % 4 == 0:
                note = bass_root if beat % 2 == 0 else bass_fifth
                place(tone(midi_freq(note), step * 3.5, "triangle", 0.45), base_step + s)
            elif theme.bass == "oompah":
                if s % 4 == 0:
                    note = bass_root if beat % 2 == 0 else bass_fifth
                    place(tone(midi_freq(note), step * 1.8, "triangle", 0.45), base_step + s)
                else:
                    for midi in chord_tones:
                        place(tone(midi_freq(midi - 12), step * 1.2, "pulse", 0.07), base_step + s)
            elif theme.bass == "long" and s % 16 == 0:
                place(tone(midi_freq(bass_root), step * 15, "triangle", 0.45), base_step + s)

        if theme.arp:
            for s in range(chord_steps):
                midi = chord_tones[s % 3] + (12 if (s // 3) % 2 else 0)
                place(tone(midi_freq(midi), step * 0.9, "thin", 0.06), base_step + s)

    drums = drum_samples(rng)
    for bar in range(BARS):
        for s in range(STEPS_PER_BAR):
            at = bar * STEPS_PER_BAR + s
            if theme.kick[s] == "x":
                place(drums["kick"] * 0.55, at)
            if theme.snare[s] == "x":
                place(drums["snare"] * 0.32, at)
            if theme.hat[s] == "x":
                place(drums["hat"] * (0.16 if s % 4 == 0 else 0.1), at)

    # петля без шва: всё, что прозвучало после конца, добавляем в начало
    loop = mix[:length].copy()
    loop[:tail] += mix[length:length + tail]
    # смягчаем резкие верха меандров; фильтр гоняем по двум петлям подряд и берём вторую — стык остаётся гладким
    return lowpass(np.concatenate([loop, loop]), 6500)[length:]


def save(name: str, signal: np.ndarray, peak: float = 0.8) -> None:
    signal = signal / max(1e-9, np.max(np.abs(signal))) * peak
    OUT.mkdir(parents=True, exist_ok=True)
    with wave.open(str(OUT / f"{name}.wav"), "wb") as file:
        file.setnchannels(1)
        file.setsampwidth(2)
        file.setframerate(RATE)
        file.writeframes((signal * 32767).astype("<i2").tobytes())
    print(f"  {name}.wav  {len(signal) / RATE:.1f} с")


if __name__ == "__main__":
    print("Музыка → assets/categories/music")
    for name, theme in THEMES.items():
        save(name, compose(theme))

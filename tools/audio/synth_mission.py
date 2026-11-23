#!/usr/bin/env python3
"""Синтез звуків місії FireDemo (дах, спуск під шахедами, фінал).

Генерує OGG у Assets/_Project/Audio/Mission/: сирена відбою тривоги, перемотка плівки, тік таймера,
стінгер поразки, нявкання кота. Детерміновано (свій seed). Потрібні numpy і ffmpeg (libvorbis).

Запуск з кореня репозиторію:  python3 tools/audio/synth_mission.py
"""
import os
import subprocess
import tempfile
import wave

import numpy as np

SR = 44100
ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "_Project", "Audio", "Mission")
rng = np.random.default_rng(20261123)


def n_of(dur):
    return int(round(dur * SR))


def tt(n):
    return np.arange(n) / SR


def norm(x, peak=1.0):
    m = np.max(np.abs(x))
    return x * (peak / m) if m > 0 else x


def fftfilt(x, lo=20.0, hi=20000.0, order=4):
    """Смуговий фільтр у частотній області."""
    spec = np.fft.rfft(x)
    f = np.fft.rfftfreq(len(x), 1.0 / SR)
    f[0] = 1e-3
    mask = 1.0 / np.sqrt(1.0 + (lo / f) ** (2 * order))
    mask *= 1.0 / np.sqrt(1.0 + (f / hi) ** (2 * order))
    mask[0] = 0.0
    return np.fft.irfft(spec * mask, len(x))


def fade(x, fin=0.005, fout=0.05):
    x = x.copy()
    i, o = n_of(fin), n_of(fout)
    if i:
        x[:i] *= np.linspace(0, 1, i)
    if o:
        x[-o:] *= np.linspace(1, 0, o)
    return x


def osc(freq):
    """Синус зі змінною частотою (масив Гц)."""
    return np.sin(2 * np.pi * np.cumsum(freq) / SR)


def write(name, x, peak=0.9):
    x = norm(np.nan_to_num(x), peak)
    os.makedirs(ROOT, exist_ok=True)
    path = os.path.join(ROOT, name + ".ogg")
    pcm = (np.clip(x, -1, 1) * 32767).astype("<i2")
    with tempfile.NamedTemporaryFile(suffix=".wav", delete=False) as tmp:
        wav_path = tmp.name
    with wave.open(wav_path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())
    subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-i", wav_path, "-c:a", "libvorbis", "-q:a", "5", path],
                   check=True)
    os.remove(wav_path)
    print(f"  Mission/{name}.ogg  {len(x) / SR:.2f}s")


def all_clear_siren():
    """Відбій тривоги: рівний тон сирени (без завивання), м'який підйом і спад, луна міста."""
    dur = 9.0
    n = n_of(dur)
    t = tt(n)
    # Розгін ротора до рівного тону і спад наприкінці.
    rise = np.clip(t / 2.2, 0, 1) ** 0.6
    fall = np.clip((dur - t) / 2.5, 0, 1)
    freq = 160 + 420 * rise * (0.75 + 0.25 * fall)
    x = osc(freq) + 0.45 * osc(freq * 2.01) + 0.2 * osc(freq * 3.02)
    x *= np.minimum(rise, fall) ** 0.8
    # Луна: дві затримки — далекі гучномовці.
    out = x.copy()
    for delay, gain in ((0.23, 0.35), (0.51, 0.2)):
        d = n_of(delay)
        out[d:] += gain * x[:-d]
    return fade(fftfilt(out, 120, 4500), 0.05, 0.4)


def tape_rewind():
    """Перемотка плівки: шурхіт стрічки з висотою, що росте, «пищання» голосів назад, клацання в кінці."""
    dur = 3.0
    n = n_of(dur)
    t = tt(n)
    speed = np.clip(t / 0.6, 0, 1) * (1 + 0.6 * t / dur)
    hiss = fftfilt(rng.standard_normal(n), 1500, 9000) * (0.4 + 0.3 * speed)
    # Прискорені «голоси навспак» — чирикання з випадковими стрибками висоти.
    seg = n_of(0.07)
    chirp_freq = np.repeat(rng.uniform(600, 2200, n // seg + 1), seg)[:n] * (0.7 + 0.5 * speed)
    chirps = osc(chirp_freq) * (0.5 + 0.5 * np.sin(2 * np.pi * 13 * t)) * 0.35
    # Гул двигуна стрічки.
    motor = osc(np.full(n, 90.0) * (1 + speed)) * 0.25
    x = (hiss + chirps + motor) * np.clip(t / 0.15, 0, 1)
    click = np.zeros(n)
    c = n_of(dur - 0.12)
    click[c:c + n_of(0.01)] = rng.standard_normal(n_of(0.01))
    x[c:] *= 0.15
    return fade(x + 2.5 * click, 0.01, 0.03)


def timer_tick():
    """Тік таймера: короткий дерев'яний клац."""
    n = n_of(0.09)
    t = tt(n)
    x = np.sin(2 * np.pi * 1850 * t) * np.exp(-t * 70) + 0.5 * np.sin(2 * np.pi * 3700 * t) * np.exp(-t * 110)
    x += fftfilt(rng.standard_normal(n), 2000, 8000) * np.exp(-t * 200) * 0.4
    return fade(x, 0.001, 0.01)


def game_over_stinger():
    """Поразка: низький удар і спадний мультяшний «ва-ва-ва-ваа» (тромбон)."""
    dur = 3.2
    n = n_of(dur)
    t = tt(n)
    out = np.zeros(n)
    notes = [(0.0, 311.1), (0.45, 293.7), (0.9, 277.2), (1.35, 261.6)]
    for i, (start, f) in enumerate(notes):
        length = 0.42 if i < 3 else 1.8
        m = n_of(length)
        tl = tt(m)
        vib = 1 + (0.02 * np.sin(2 * np.pi * 6 * tl) if i == 3 else 0)
        bend = 1 - (0.06 * np.clip(tl / length, 0, 1) if i == 3 else 0)
        freq = f * vib * bend
        tone = osc(freq) + 0.6 * osc(freq * 2) + 0.35 * osc(freq * 3) + 0.2 * osc(freq * 4)
        envl = np.clip(tl / 0.04, 0, 1) * np.clip((length - tl) / 0.12, 0, 1)
        s = n_of(start)
        out[s:s + m] += (tone * envl)[: n - s]
    boom_n = n_of(0.8)
    tb = tt(boom_n)
    boom = osc(60 * np.exp(-tb * 3) + 30) * np.exp(-tb * 5)
    out[:boom_n] += boom * 1.5
    return fade(fftfilt(out, 40, 5000), 0.003, 0.2)


def cat_meow(i):
    """Жалібне нявкання пораненого кота: форманта «і-а-у» на свиплі висоті."""
    dur = 0.7 + 0.15 * i
    n = n_of(dur)
    t = tt(n)
    k = t / dur
    f0 = (520 + 60 * i) * (1 + 0.35 * np.sin(np.pi * k) - 0.25 * k)
    src = sum((0.8 ** h) * osc(f0 * (h + 1)) for h in range(8))
    # Форманти: ковзають від «і» до «у».
    out = np.zeros(n)
    for f_start, f_end, gain in ((2600, 900, 1.0), (3400, 2200, 0.5)):
        ff = f_start + (f_end - f_start) * k ** 0.8
        bw = 300
        # Резонанс як амплітудна модуляція близькістю гармонік до форманти (дешево).
        weight = np.zeros(n)
        for h in range(8):
            weight += (0.8 ** h) * np.exp(-((f0 * (h + 1) - ff) / bw) ** 2) * osc(f0 * (h + 1))
        out += gain * weight
    x = 0.3 * src + out
    envl = np.clip(t / 0.06, 0, 1) * np.clip((dur - t) / 0.2, 0, 1)
    return fade(x * envl, 0.005, 0.05)


if __name__ == "__main__":
    write("all_clear_siren", all_clear_siren(), 0.8)
    write("tape_rewind", tape_rewind(), 0.85)
    write("timer_tick", timer_tick(), 0.7)
    write("game_over_stinger", game_over_stinger(), 0.9)
    for i in range(3):
        write(f"cat_meow_{i + 1}", cat_meow(i), 0.7)

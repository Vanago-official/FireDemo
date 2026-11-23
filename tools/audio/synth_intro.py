#!/usr/bin/env python3
"""Синтез звуків вступу FireDemo: гомін натовпу (петля) і свист балістичної ракети.

Генерує OGG у Assets/_Project/Audio/Intro/. Детерміновано (фіксований seed). Потрібні numpy і ffmpeg (libvorbis).
Запуск з кореня репозиторію:  python3 tools/audio/synth_intro.py
"""
import os
import subprocess
import tempfile
import wave

import numpy as np

SR = 44100
ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "_Project", "Audio", "Intro")
rng = np.random.default_rng(20261123)


def n_of(dur):
    return int(round(dur * SR))


def tt(n):
    return np.arange(n) / SR


def norm(x, peak=1.0):
    m = np.max(np.abs(x))
    return x * (peak / m) if m > 0 else x


def spectral(x, gain_fn):
    """Фільтр у частотній області: gain_fn(f) -> множник амплітуди (періодичний — придатний для петель)."""
    spec = np.fft.rfft(x)
    f = np.fft.rfftfreq(len(x), 1.0 / SR)
    return np.fft.irfft(spec * gain_fn(f), len(x))


def band(f, lo, hi, order=4):
    f = np.maximum(f, 1e-3)
    return 1.0 / np.sqrt(1.0 + (lo / f) ** (2 * order)) / np.sqrt(1.0 + (f / hi) ** (2 * order))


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
    subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-i", wav_path, "-c:a", "libvorbis", "-q:a", "5", path], check=True)
    os.remove(wav_path)
    print(f"  Intro/{name}.ogg  {len(x) / SR:.2f}s")


# Голосні: (F1, F2, F3), Гц — «розмова» без слів.
VOWELS = [(730, 1090, 2440), (270, 2290, 3010), (300, 870, 2240), (530, 1840, 2480), (570, 840, 2410), (440, 1020, 2240),
          (660, 1720, 2410)]


def syllable(dur, f0, vowel, female):
    """Склад: імпульсний «голос» (гармоніки f0 з тремтінням), пропущений крізь форманти голосної, з м'якою атакою."""
    n = n_of(dur)
    t = tt(n)
    contour = f0 * (1.0 + 0.08 * np.sin(2 * np.pi * rng.uniform(1.5, 3.5) * t + rng.uniform(0, 6)) + rng.uniform(-0.05, 0.05))
    phase = 2 * np.pi * np.cumsum(contour) / SR
    buzz = sum(np.sin(phase * k) / k for k in range(1, 28))
    buzz += 0.15 * rng.standard_normal(n)
    scale = 1.15 if female else 1.0
    f1, f2, f3 = (v * scale for v in vowel)

    def formants(f):
        g = np.exp(-((f - f1) / 90.0) ** 2) + 0.7 * np.exp(-((f - f2) / 130.0) ** 2) + 0.35 * np.exp(-((f - f3) / 180.0) ** 2)
        return g * band(f, 90, 4500)

    voice = spectral(buzz, formants)
    envelope = np.minimum(1.0, t / 0.03) * np.minimum(1.0, (dur - t) / 0.06)
    return voice * np.clip(envelope, 0, 1)


def crowd_murmur_loop(dur=10.0, speakers=26):
    """Гомін натовпу на вулиці: багато «розмов» складами з паузами, далекий шум міста, безшовна петля."""
    n = n_of(dur)
    tail = n_of(1.0)
    out = np.zeros(n + tail)
    for s in range(speakers):
        female = s % 2 == 0
        f0 = rng.uniform(170, 260) if female else rng.uniform(95, 150)
        gain = rng.uniform(0.25, 1.0) ** 1.5
        t = rng.uniform(0, 1.0)
        while t < dur:
            # Фраза: кілька складів поспіль, потім пауза.
            for _ in range(rng.integers(2, 7)):
                d = rng.uniform(0.11, 0.24)
                seg = syllable(d, f0 * rng.uniform(0.9, 1.15), VOWELS[rng.integers(len(VOWELS))], female)
                i = n_of(t)
                out[i:i + len(seg)] += seg[: max(0, len(out) - i)] * gain
                t += d + rng.uniform(0.0, 0.05)
            t += rng.uniform(0.3, 1.6)
    # Хвіст за межею петлі — на початок (безшовно).
    out[:tail] += out[n:]
    out = out[:n]
    # Далеко й у натовпі: м'якше, з легким «повітрям» вулиці.
    out = spectral(out, lambda f: band(f, 120, 3200) * (np.maximum(f, 50) / 500.0) ** -0.25)
    air = spectral(rng.standard_normal(n), lambda f: band(f, 60, 1500) * (np.maximum(f, 20) / 200.0) ** -0.5)
    return norm(out) + 0.12 * norm(air)


def missile_whistle(dur=2.4):
    """Свист падіння ракети: тон, що сповзає вниз (ефект наближення), з шипінням повітря; гучність наростає до удару."""
    n = n_of(dur)
    t = tt(n)
    k = t / dur
    freq = 2300.0 - 1450.0 * k ** 1.4
    freq *= 1.0 + 0.012 * np.sin(2 * np.pi * 7.0 * t)
    phase = 2 * np.pi * np.cumsum(freq) / SR
    tone = np.sin(phase) + 0.25 * np.sin(2 * phase) + 0.08 * np.sin(3 * phase)
    # Шипіння повітря — смуга навколо тону, що також сповзає (модуляція шуму тоном).
    hiss = spectral(rng.standard_normal(n), lambda f: band(f, 600, 7000)) * (0.6 + 0.4 * np.sin(phase * 0.5))
    rumble = spectral(rng.standard_normal(n), lambda f: band(f, 40, 300)) * k ** 2
    loud = (0.08 + 0.92 * k ** 2.2)
    x = (tone * 0.8 + norm(hiss) * 0.35 + norm(rumble) * 0.5) * loud
    x[: n_of(0.05)] *= np.linspace(0, 1, n_of(0.05))
    # Кінець різкий (далі — вибух), лише клацання прибрати.
    x[-n_of(0.01):] *= np.linspace(1, 0, n_of(0.01))
    return x


if __name__ == "__main__":
    write("crowd_murmur_loop", crowd_murmur_loop(), 0.8)
    write("missile_whistle", missile_whistle(), 0.95)

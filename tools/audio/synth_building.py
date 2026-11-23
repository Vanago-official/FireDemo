#!/usr/bin/env python3
"""Синтез звуків механік поверхів (воркстрім Building): важіль Ansul, спринклери, обвал стелі,
укладання дошки, аптечка, скрип балки, «удар відскочив».

OGG — у Assets/_Project/Audio/Building/. Детерміновано (свій seed). Потрібні numpy і ffmpeg (libvorbis).
Запуск з кореня репозиторію:  python3 tools/audio/synth_building.py
"""
import os
import subprocess
import tempfile
import wave

import numpy as np

SR = 44100
ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "_Project", "Audio", "Building")
rng = np.random.default_rng(20261123)


def n_of(dur):
    return max(1, int(dur * SR))


def tt(n):
    return np.arange(n) / SR


def fftfilt(x, lo=20.0, hi=20000.0):
    spec = np.fft.rfft(x)
    f = np.fft.rfftfreq(len(x), 1 / SR)
    mask = 1.0 / (1 + (lo / np.maximum(f, 1e-3)) ** 8) / (1 + (f / hi) ** 8)
    return np.fft.irfft(spec * mask, len(x))


def bandnoise(n, lo, hi):
    return fftfilt(rng.standard_normal(n), lo, hi)


def env(n, attack, decay, curve=1.0):
    t = tt(n)
    a = np.clip(t / max(attack, 1e-4), 0, 1)
    d = np.exp(-np.maximum(t - attack, 0) / max(decay, 1e-4) * curve)
    return a * d


def norm(x, peak=0.9):
    m = np.max(np.abs(x))
    return x if m < 1e-9 else x / m * peak


def fade(x, fin=0.003, fout=0.03):
    n = len(x)
    a, b = n_of(fin), n_of(fout)
    x = x.copy()
    x[:a] *= np.linspace(0, 1, a)
    x[-b:] *= np.linspace(1, 0, b)
    return x


def place(dst, src, at):
    i = int(at * SR)
    if i >= len(dst):
        return
    m = min(len(src), len(dst) - i)
    dst[i:i + m] += src[:m]


def thump(dur, f0, f1, noise_amt=0.3):
    n = n_of(dur)
    t = tt(n)
    f = f0 * (f1 / f0) ** (t / dur)
    body = np.sin(2 * np.pi * np.cumsum(f) / SR)
    return (body + bandnoise(n, 60, 900) * noise_amt) * env(n, 0.002, dur * 0.3)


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
    print(f"  Building/{name}.ogg  {len(x) / SR:.2f}s")


# ---------------------------------------------------------------- звуки

def lever_pull():
    # Металевий скрегіт важеля + важкий клац у кінці.
    x = np.zeros(n_of(0.7))
    n = n_of(0.35)
    scrape = bandnoise(n, 900, 4000) * env(n, 0.05, 0.25) * 0.5
    place(x, scrape, 0.0)
    clack = bandnoise(n_of(0.12), 300, 6000) * env(n_of(0.12), 0.001, 0.03)
    place(x, clack, 0.33)
    place(x, thump(0.25, 180, 80, 0.2) * 0.8, 0.33)
    # Короткий дзвін металу.
    m = n_of(0.3)
    ring = np.sin(2 * np.pi * 1250 * tt(m)) * env(m, 0.001, 0.08) * 0.25
    place(x, ring, 0.34)
    return fade(x)


def sprinkler_loop():
    # Безшовна петля шипіння води (шум з періодичним спектром).
    n = n_of(3.0)
    x = bandnoise(n, 1500, 9000) * 0.7 + bandnoise(n, 300, 1500) * 0.3
    lfo = 1 + 0.12 * np.sin(2 * np.pi * 3 * tt(n) / 3.0)
    return x * lfo


def ceiling_collapse():
    # Тріск, гуркіт і кілька ударів уламків.
    dur = 2.6
    x = np.zeros(n_of(dur))
    crack = bandnoise(n_of(0.25), 1500, 9000) * env(n_of(0.25), 0.001, 0.06)
    place(x, crack, 0.0)
    rumble_n = n_of(2.2)
    rumble = bandnoise(rumble_n, 30, 300) * env(rumble_n, 0.15, 0.9)
    place(x, rumble * 0.9, 0.1)
    for i in range(9):
        at = 0.25 + rng.uniform(0, 1.6)
        place(x, thump(rng.uniform(0.15, 0.35), rng.uniform(140, 260), 50, 0.5) * rng.uniform(0.4, 1.0), at)
        cn = n_of(0.1)
        place(x, bandnoise(cn, 800, 5000) * env(cn, 0.001, 0.03) * rng.uniform(0.2, 0.5), at)
    return fade(x, fout=0.2)


def plank_place():
    # Дерев'яний «тук» дошки, що лягла на місце.
    x = np.zeros(n_of(0.5))
    place(x, thump(0.3, 220, 110, 0.35), 0.0)
    cn = n_of(0.08)
    place(x, bandnoise(cn, 1200, 5000) * env(cn, 0.001, 0.02) * 0.6, 0.0)
    place(x, thump(0.2, 260, 140, 0.3) * 0.5, 0.12)
    return fade(x)


def medkit_use():
    # Застібка-блискавка + приємний дзвіночок.
    x = np.zeros(n_of(0.9))
    zn = n_of(0.35)
    zip_ = bandnoise(zn, 2000, 8000) * (0.6 + 0.4 * np.sign(np.sin(2 * np.pi * 45 * tt(zn)))) * env(zn, 0.02, 0.3)
    place(x, zip_ * 0.5, 0.0)
    for k, f in enumerate([880, 1320]):
        m = n_of(0.45)
        tone = (np.sin(2 * np.pi * f * tt(m)) + 0.3 * np.sin(2 * np.pi * 2 * f * tt(m))) * env(m, 0.003, 0.18)
        place(x, tone * 0.35, 0.38 + k * 0.1)
    return fade(x)


def beam_creak():
    # Скрип дерева: модульований тон з шумом.
    n = n_of(0.9)
    t = tt(n)
    f = 140 + 40 * np.sin(2 * np.pi * 1.3 * t) + 12 * rng.standard_normal(n).cumsum() / np.sqrt(n)
    saw = 2 * ((np.cumsum(f) / SR) % 1.0) - 1
    x = fftfilt(saw, 200, 2500) * env(n, 0.1, 0.5)
    return fade(x)


def hit_blocked():
    # Глухий «бум» по балці: удар не пройшов.
    x = np.zeros(n_of(0.45))
    place(x, thump(0.35, 120, 70, 0.6), 0.0)
    m = n_of(0.3)
    place(x, np.sin(2 * np.pi * 330 * tt(m)) * env(m, 0.001, 0.05) * 0.2, 0.0)
    return fade(x)


if __name__ == "__main__":
    write("lever_pull", lever_pull())
    write("sprinkler_loop", sprinkler_loop(), 0.7)
    write("ceiling_collapse", ceiling_collapse())
    write("plank_place", plank_place())
    write("medkit_use", medkit_use())
    write("beam_creak", beam_creak())
    write("hit_blocked", hit_blocked())

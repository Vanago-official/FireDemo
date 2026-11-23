#!/usr/bin/env python3
"""Синтез мультяшних звуків FireDemo.

Генерує OGG-кліпи в Assets/_Project/Audio/<Група>/. Детерміновано (фіксований seed),
тож повторний запуск дає ті самі файли. Потрібні numpy і ffmpeg (libvorbis).

Петлі (`*_loop`) безшовні: шум фільтрується через FFT по всій довжині (спектр
періодичний), а модуляції мають ціле число періодів на довжину кліпу.

Запуск з кореня репозиторію:  python3 tools/audio/synth_sounds.py
Лише деякі кліпи (решта рахується, але не перезаписується):  python3 tools/audio/synth_sounds.py explosion ear_ring

Звуки вибуху й уламків (explosion, ear_ring, drone_dive, rubble_impact, glass_tinkle) синтезуються зі своїм
seed (`seeded`), тож не зсувають випадкові числа інших кліпів.
"""
import os
import subprocess
import sys
import tempfile
import wave

import re

import numpy as np

SR = 44100
ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "_Project", "Audio")
rng = np.random.default_rng(20261122)
ONLY = set(sys.argv[1:])


class seeded:
    """Тимчасово свій генератор випадкових чисел (не зсуває спільний)."""

    def __init__(self, seed):
        self.seed = seed

    def __enter__(self):
        global rng
        self.saved = rng
        rng = np.random.default_rng(self.seed)

    def __exit__(self, *exc):
        global rng
        rng = self.saved


# ---------------------------------------------------------------- базові блоки

def n_of(dur):
    return int(round(dur * SR))


def tt(n):
    return np.arange(n) / SR


def noise(n):
    return rng.standard_normal(n)


def fftfilt(x, lo=20.0, hi=20000.0, tilt=0.0, order=4):
    """Смуговий фільтр у частотній області (періодичний — придатний для петель).
    tilt > 0 — нахил спектра (1 = рожевий шум)."""
    spec = np.fft.rfft(x)
    f = np.fft.rfftfreq(len(x), 1.0 / SR)
    f[0] = 1e-3
    mask = np.ones_like(f)
    # Краї як у фільтра Баттерворта порядку order.
    mask *= 1.0 / np.sqrt(1.0 + (lo / f) ** (2 * order))
    mask *= 1.0 / np.sqrt(1.0 + (f / hi) ** (2 * order))
    if tilt:
        mask *= (np.maximum(f, 20.0) / 1000.0) ** (-tilt / 2.0)
    mask[0] = 0.0
    return np.fft.irfft(spec * mask, len(x))


def bandnoise(n, lo, hi, tilt=0.0):
    return norm(fftfilt(noise(n), lo, hi, tilt))


def lp1(x, cutoff):
    """Однополюсний ФНЧ; cutoff — число або масив (Гц) для зміни в часі."""
    cut = np.broadcast_to(np.asarray(cutoff, dtype=float), x.shape)
    a = 1.0 - np.exp(-2.0 * np.pi * cut / SR)
    y = np.empty_like(x)
    acc = 0.0
    for i in range(len(x)):
        acc += a[i] * (x[i] - acc)
        y[i] = acc
    return y


def hp1(x, cutoff):
    return x - lp1(x, cutoff)


def env(n, attack, decay, curve=1.0):
    """Атака лінійна, спад експоненційний (decay — час до -60 дБ)."""
    t = tt(n)
    a = np.clip(t / max(attack, 1e-4), 0.0, 1.0)
    d = np.exp(-6.9 * np.maximum(t - attack, 0.0) / max(decay, 1e-4)) ** curve
    return a * d


def fade(x, fin=0.003, fout=0.02):
    x = x.copy()
    i, o = n_of(fin), n_of(fout)
    if i:
        x[:i] *= np.linspace(0, 1, i)
    if o:
        x[-o:] *= np.linspace(1, 0, o)
    return x


def sweep(n, f0, f1, shape=1.0):
    """Синус зі зміною частоти f0 -> f1."""
    k = np.linspace(0, 1, n) ** shape
    freq = f0 + (f1 - f0) * k
    return np.sin(2 * np.pi * np.cumsum(freq) / SR)


def tone(n, freq, harmonics=(1.0,)):
    t = tt(n)
    return sum(a * np.sin(2 * np.pi * freq * (i + 1) * t) for i, a in enumerate(harmonics))


def norm(x, peak=1.0):
    m = np.max(np.abs(x))
    return x * (peak / m) if m > 0 else x


def place(dst, src, at):
    """Додати src у dst з позиції at (обрізається по краю)."""
    at = int(at)
    if at >= len(dst):
        return
    end = min(len(dst), at + len(src))
    dst[at:end] += src[: end - at]


def place_wrap(dst, src, at):
    """Додати src у dst по колу — для петель."""
    idx = (np.arange(len(src)) + int(at)) % len(dst)
    np.add.at(dst, idx, src)


def periodic_lfo(n, cycles, depth, phase=0.0):
    t = np.arange(n) / n
    return 1.0 + depth * np.sin(2 * np.pi * cycles * t + phase)


def slow_random_periodic(n, cycles_max=6, depth=0.4):
    """Плавна випадкова огинаюча з цілим числом періодів."""
    t = np.arange(n) / n
    y = np.zeros(n)
    for c in range(1, cycles_max + 1):
        y += rng.uniform(0.3, 1.0) / c * np.sin(2 * np.pi * c * t + rng.uniform(0, 2 * np.pi))
    y /= np.max(np.abs(y))
    return 1.0 + depth * y


# ---------------------------------------------------------------- запис

def write(group, name, x, peak=0.9):
    if ONLY and re.sub(r"_\d+$", "", name) not in ONLY:
        return
    x = norm(np.nan_to_num(x), peak)
    folder = os.path.join(ROOT, group)
    os.makedirs(folder, exist_ok=True)
    path = os.path.join(folder, name + ".ogg")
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
    print(f"  {group}/{name}.ogg  {len(x) / SR:.2f}s")


def variants(group, name, count, fn, peak=0.9):
    for i in range(count):
        write(group, f"{name}_{i + 1}", fn(i), peak)


# ---------------------------------------------------------------- шматочки

def crackle_pop(length=None):
    n = n_of(length or rng.uniform(0.004, 0.02))
    return bandnoise(n, rng.uniform(1500, 3500), 9000) * env(n, 0.0005, n / SR) * rng.uniform(0.3, 1.0)


def thump(dur, f0, f1, noise_amt=0.3, noise_hi=600):
    n = n_of(dur)
    body = sweep(n, f0, f1, 0.5) * env(n, 0.002, dur)
    nz = bandnoise(n, 40, noise_hi) * env(n, 0.001, dur * 0.4)
    return body + noise_amt * nz


def whoosh(dur, lo, hi, peak_at=0.5):
    n = n_of(dur)
    x = noise(n)
    k = np.linspace(0, 1, n)
    bell = np.exp(-((k - peak_at) ** 2) / 0.04)
    y = lp1(x, lo + (hi - lo) * bell)
    y = hp1(y, 150)
    return y * bell


def ping(dur, freq):
    n = n_of(dur)
    return np.sin(2 * np.pi * freq * tt(n)) * env(n, 0.0005, dur)


# ---------------------------------------------------------------- вогонь

def fire_loop(dur=4.0, crackles=70, brightness=1.0):
    n = n_of(dur)
    rumble = bandnoise(n, 50, 380, tilt=1.0) * slow_random_periodic(n, 5, 0.35)
    roar = bandnoise(n, 300, 1800 * brightness, tilt=0.8) * 0.55 * slow_random_periodic(n, 9, 0.5)
    x = rumble + roar
    pops = np.zeros(n)
    for _ in range(crackles):
        place_wrap(pops, crackle_pop(), rng.integers(0, n))
    return x + 1.6 * pops * norm(np.abs(x)).max()


def fire_ignite(i):
    dur = 1.0 + 0.2 * i
    n = n_of(dur)
    k = np.linspace(0, 1, n)
    cut = 200 + 3500 * np.exp(-((k - 0.25) ** 2) / 0.03)
    x = lp1(noise(n), cut) * env(n, 0.08, dur * 0.9)
    x = norm(x)
    y = np.zeros(n)
    place(y, norm(thump(0.4, 90, 50, 0.2)) * 0.6, 0)
    for _ in range(10):
        place(y, crackle_pop() * 0.5, rng.integers(n // 5, n))
    return x + y


def fire_sizzle(i):
    dur = 0.6 + 0.15 * i
    n = n_of(dur)
    x = bandnoise(n, 2500, 11000) * env(n, 0.015, dur)
    flutter = 1.0 + 0.5 * lp1(noise(n), 30) / 0.3
    x *= np.clip(flutter, 0.2, 2.0)
    return x


def fire_crumble(i):
    dur = 1.2
    n = n_of(dur)
    y = np.zeros(n)
    place(y, norm(thump(0.35, 110, 60, 0.6, 900)) * 0.8, 0)
    for _ in range(40):
        at = int(abs(rng.normal(0, 0.25)) * SR)
        c = bandnoise(n_of(0.03), 300, 3000) * env(n_of(0.03), 0.001, 0.03) * rng.uniform(0.1, 0.5)
        place(y, c, at)
    return y


# ---------------------------------------------------------------- удари / руйнування

def glass_break(i):
    dur = 1.1
    n = n_of(dur)
    y = np.zeros(n)
    place(y, bandnoise(n_of(0.15), 2000, 12000) * env(n_of(0.15), 0.001, 0.15), 0)
    place(y, norm(thump(0.12, 300, 150, 0.5, 3000)) * 0.5, 0)
    for _ in range(26):
        at = int(abs(rng.normal(0, 0.18)) * SR)
        f = rng.uniform(2200, 7000)
        p = ping(rng.uniform(0.08, 0.25), f)
        place(p, 0.4 * ping(0.08, f * 2.7), 0)
        place(y, p * rng.uniform(0.1, 0.45), at)
    return y


def wood_break(i):
    dur = 0.9
    n = n_of(dur)
    y = np.zeros(n)
    crack = bandnoise(n_of(0.06), 500, 4000) * env(n_of(0.06), 0.0005, 0.06)
    place(y, crack, 0)
    place(y, norm(thump(0.4, 140 + 20 * i, 70, 0.5, 1200)) * 0.8, 0)
    for _ in range(16):
        at = int(abs(rng.normal(0.05, 0.12)) * SR)
        s = bandnoise(n_of(0.025), 700, 3500) * env(n_of(0.025), 0.0005, 0.025) * rng.uniform(0.15, 0.5)
        place(y, s, at)
    return y


def axe_hit(i):
    dur = 0.35
    n = n_of(dur)
    y = norm(thump(dur, 170 + 25 * i, 90, 0.6, 1500))
    place(y, bandnoise(n_of(0.03), 800, 5000) * env(n_of(0.03), 0.0003, 0.03) * 0.7, 0)
    return y


def swing(i, base=1.0):
    return whoosh(0.32 * base + 0.04 * i, 250, 2600 + 400 * i, 0.55)


def punch_hit(i):
    dur = 0.3
    y = norm(thump(dur, 160 + 30 * i, 55, 0.8, 1200))
    place(y, bandnoise(n_of(0.02), 1000, 6000) * env(n_of(0.02), 0.0003, 0.02) * 0.6, 0)
    return y


def body_thud(i):
    return thump(0.35, 85 + 10 * i, 45, 0.7, 500)


def prop_impact(i):
    return thump(0.22, 180 + 60 * i, 110, 0.9, 1800)


def prop_impact_metal(i):
    dur = 0.7
    n = n_of(dur)
    base = rng.uniform(380, 620)
    y = np.zeros(n)
    for ratio, amp in ((1.0, 1.0), (2.76, 0.6), (5.4, 0.4), (8.9, 0.25)):
        y += amp * np.sin(2 * np.pi * base * ratio * tt(n)) * env(n, 0.0005, dur / ratio ** 0.5)
    place(y, norm(thump(0.1, 200, 120, 0.8, 2500)) * 0.7, 0)
    return y


def footstep(i):
    dur = 0.14
    n = n_of(dur)
    y = lp1(noise(n), 900 + 150 * i) * env(n, 0.003, dur)
    y = norm(y) + 0.5 * norm(sweep(n, 110 + 10 * i, 60) * env(n, 0.002, 0.08))
    place(y, bandnoise(n_of(0.01), 2000, 7000) * env(n_of(0.01), 0.0003, 0.01) * 0.25, 0)
    return y


def footstep_wet(i):
    dur = 0.28
    n = n_of(dur)
    y = bandnoise(n, 500, 4500) * env(n, 0.005, dur * 0.8)
    for _ in range(3):
        bn = n_of(0.05)
        f0 = rng.uniform(500, 900)
        place(y, sweep(bn, f0, f0 * 2.2) * env(bn, 0.002, 0.05) * 0.4, rng.integers(0, n // 2))
    return y


def door_creak(i):
    dur = 0.9 + 0.2 * i
    n = n_of(dur)
    y = np.zeros(n)
    t = 0.0
    k = 0
    # Stick-slip: серія імпульсів з плаваючим періодом.
    while t < dur - 0.01:
        progress = t / dur
        period = 1.0 / (90 + 90 * np.sin(np.pi * progress) + rng.normal(0, 8))
        imp = bandnoise(n_of(0.006), 400, 3500) * env(n_of(0.006), 0.0002, 0.006)
        place(y, imp * (0.6 + 0.4 * np.sin(np.pi * progress)), int(t * SR))
        t += max(period, 0.002)
        k += 1
    return lp1(y, 3000)


def door_slam(i):
    dur = 0.6
    y = norm(thump(dur, 100 + 15 * i, 50, 0.8, 1000))
    n = len(y)
    rattle = bandnoise(n, 800, 3000) * env(n, 0.01, 0.3) * (0.5 + 0.5 * np.sign(np.sin(2 * np.pi * 28 * tt(n))))
    return y + 0.25 * rattle


def switch_click(i):
    dur = 0.08
    n = n_of(dur)
    y = np.zeros(n)
    c = bandnoise(n_of(0.008), 1500, 9000) * env(n_of(0.008), 0.0002, 0.008)
    place(y, c, 0)
    place(y, c * 0.6, n_of(0.025 + 0.01 * i))
    return y


def item_pickup(i):
    dur = 0.18
    n = n_of(dur)
    y = lp1(noise(n), 2500) * env(n, 0.01, dur)
    return norm(y) + 0.4 * norm(sweep(n, 300 + 80 * i, 500 + 80 * i) * env(n, 0.003, 0.08))


# ---------------------------------------------------------------- вода / гасіння

def water_spray_loop(dur=3.0):
    n = n_of(dur)
    hiss = bandnoise(n, 900, 9000, tilt=0.3) * slow_random_periodic(n, 12, 0.15)
    body = bandnoise(n, 250, 1200) * 0.35 * slow_random_periodic(n, 7, 0.3)
    return hiss + body


def powder_spray_loop(dur=3.0):
    n = n_of(dur)
    hiss = bandnoise(n, 300, 13000, tilt=0.1) * slow_random_periodic(n, 20, 0.2)
    pff = bandnoise(n, 80, 400) * 0.4
    return hiss + pff


def hose_loop(dur=4.0):
    n = n_of(dur)
    rush = bandnoise(n, 200, 6000, tilt=0.6) * slow_random_periodic(n, 11, 0.25)
    rumble = bandnoise(n, 40, 220) * 0.5 * slow_random_periodic(n, 5, 0.3)
    gurgle = np.zeros(n)
    for _ in range(40):
        bn = n_of(rng.uniform(0.02, 0.05))
        f0 = rng.uniform(300, 900)
        place_wrap(gurgle, sweep(bn, f0, f0 * 1.8) * env(bn, 0.002, bn / SR) * rng.uniform(0.05, 0.15),
                   rng.integers(0, n))
    return rush + rumble + gurgle


def geyser_loop(dur=4.0):
    n = n_of(dur)
    return (bandnoise(n, 90, 3500, tilt=1.0) * slow_random_periodic(n, 8, 0.45)
            + 0.5 * bandnoise(n, 30, 140) * slow_random_periodic(n, 4, 0.3))


def canister_burst(i):
    dur = 1.4
    n = n_of(dur)
    blast = bandnoise(n, 150, 12000, tilt=0.3) * env(n, 0.002, dur)
    y = norm(blast)
    place(y, norm(thump(0.4, 120, 45, 0.3)) * 0.9, 0)
    return y


def bucket_splash(i):
    dur = 0.9
    n = n_of(dur)
    y = bandnoise(n, 350, 4500) * env(n, 0.01, dur * 0.7)
    for _ in range(14):
        bn = n_of(rng.uniform(0.03, 0.07))
        f0 = rng.uniform(400, 1100)
        place(y, sweep(bn, f0, f0 * 2.0) * env(bn, 0.002, bn / SR) * rng.uniform(0.2, 0.5),
              int(abs(rng.normal(0.05, 0.15)) * SR))
    place(y, norm(thump(0.2, 120, 60, 0.4)) * 0.5, 0)
    return y


def sand_splash(i):
    dur = 0.8
    n = n_of(dur)
    y = np.zeros(n)
    for _ in range(500):
        at = int(abs(rng.normal(0.08, 0.18)) * SR)
        g = n_of(0.003)
        place(y, noise(g) * env(g, 0.0002, 0.003) * rng.uniform(0.1, 1.0), at)
    return lp1(hp1(y, 600), 6000) + 0.3 * bandnoise(n, 200, 1500) * env(n, 0.02, dur * 0.6)


def water_drip(i):
    dur = 0.12
    n = n_of(dur)
    f0 = 500 + 120 * i
    y = sweep(n, f0, f0 * 2.6, 0.6) * env(n, 0.001, dur)
    place(y, bandnoise(n_of(0.02), 800, 5000) * env(n_of(0.02), 0.0005, 0.02) * 0.3, 0)
    return y


def slip(i):
    dur = 0.55
    n = n_of(dur)
    y = sweep(n, 1300 + 100 * i, 420, 0.7)
    vib = 1.0 + 0.05 * np.sin(2 * np.pi * 9 * tt(n))
    y = np.sin(2 * np.pi * np.cumsum((1300 - 880 * np.linspace(0, 1, n) ** 0.7) * vib) / SR)
    return y * env(n, 0.02, dur) * 0.8 + 0.3 * bandnoise(n, 1000, 5000) * env(n, 0.005, 0.25)


# ---------------------------------------------------------------- струм

def zap(i):
    dur = 0.55 + 0.1 * i
    n = n_of(dur)
    t = tt(n)
    buzz = np.sign(np.sin(2 * np.pi * 100 * t)) * 0.4 + np.sign(np.sin(2 * np.pi * 150 * t + 1.0)) * 0.25
    buzz = lp1(buzz, 4000)
    gate = (lp1(noise(n), 60) > -0.02).astype(float)
    y = buzz * (0.5 + 0.5 * gate) * env(n, 0.003, dur)
    for _ in range(25):
        c = bandnoise(n_of(0.01), 2000, 12000) * env(n_of(0.01), 0.0002, 0.01) * rng.uniform(0.3, 1.0)
        place(y, c, rng.integers(0, int(n * 0.8)))
    return y


def electric_hum_loop(dur=2.0):
    n = n_of(dur)
    t = tt(n)
    hum = tone(n, 50, (0.6, 1.0, 0.5, 0.35, 0.2, 0.15))
    buzz = np.sign(np.sin(2 * np.pi * 100 * t)) * 0.15
    y = hum + lp1(buzz, 2500)
    ticks = np.zeros(n)
    for _ in range(12):
        place_wrap(ticks, crackle_pop(0.004) * 0.6, rng.integers(0, n))
    return y * slow_random_periodic(n, 3, 0.1) + ticks


# ---------------------------------------------------------------- здоров'я

def knockdown(i):
    dur = 0.6
    n = n_of(dur)
    y = np.zeros(n)
    bonk = sweep(n_of(0.25), 950 + 100 * i, 300, 0.5) * env(n_of(0.25), 0.002, 0.25)
    place(y, bonk * 0.7, 0)
    place(y, norm(body_thud(i)) * 0.9, n_of(0.05))
    return y


def heartbeat_loop(dur=1.0):
    n = n_of(dur)
    y = np.zeros(n)
    beat = norm(thump(0.18, 65, 40, 0.15, 200))
    place(y, beat, 0)
    place(y, beat * 0.7, n_of(0.28))
    return lp1(y, 300)


# ---------------------------------------------------------------- сценарій

def drone_buzz_loop(dur=2.0):
    n = n_of(dur)
    t = tt(n)
    f = 118.0  # 236 періодів за 2 с
    vib = 2.0 * np.sin(2 * np.pi * 3.0 * t)  # 6 періодів — інтеграл нуль
    phase = 2 * np.pi * np.cumsum(f + vib) / SR
    saw = sum(((-1) ** (k + 1)) / k * np.sin(k * phase) for k in range(1, 18))
    y = lp1(saw, 2600)
    y = fftfilt(y, 60, 6000)  # повертає періодичність після ФНЧ
    return y + 0.25 * bandnoise(n, 400, 5000) * periodic_lfo(n, 30, 0.3)


def explosion(i):
    """Вибух: клац фронту, тріск, м'ясисте «тіло» 60–500 Гц, провал суб-басу, рев вогняної кулі («вуумф»),
    гуркіт, відлуння від будинків, дощ скла й уламків. Низи стиснуті окремо (паралельна компресія) — щільно в грудях."""
    dur = 7.5
    n = n_of(dur)
    t = tt(n)

    # Клац фронту ударної хвилі: кілька мілісекунд, усі частоти.
    snap_n = n_of(0.012)
    snap = hp1(noise(snap_n), 800) * env(snap_n, 0.0001, 0.012, 2.0)
    # Тріск фронту: широкосмуговий, дуже різка атака.
    crack_n = n_of(0.35)
    crack = bandnoise(crack_n, 150, 14000, tilt=0.3) * env(crack_n, 0.0003, 0.35, 1.5)
    # Удар: короткий низький «бум», двома шарами (перший — вище й коротше, «кулак»).
    punch = norm(thump(0.9, 160, 38, 0.7, 900))
    knock = norm(thump(0.25, 260, 70, 0.5, 1500))
    # Тіло: щільний шум 60–500 Гц із перегрузом — саме воно робить вибух «смачним».
    body_n = n_of(1.6)
    body = bandnoise(body_n, 60, 500, tilt=0.5) * env(body_n, 0.004, 1.6, 1.2)
    body = norm(np.tanh(3.0 * body))
    # Суб-бас, що провалюється (його відчуваєш грудьми).
    sub_n = n_of(3.6)
    sub = sweep(sub_n, 110, 22, 0.45) * env(sub_n, 0.002, 3.6)
    sub += 0.4 * sweep(sub_n, 220, 44, 0.45) * env(sub_n, 0.002, 1.6)
    sub = np.tanh(1.6 * norm(sub))
    # Вогняна куля: «вуумф» — рев, що наростає за 60 мс, тремтить і повільно темніє.
    fb_n = n_of(3.0)
    fb_t = tt(fb_n)
    fireball = lp1(noise(fb_n), 2600 * np.exp(-fb_t * 1.4) + 180) * env(fb_n, 0.06, 3.0, 1.1)
    fireball *= periodic_lfo(fb_n, 22, 0.25) * slow_random_periodic(fb_n, 8, 0.3)
    fireball = norm(hp1(fireball, 60))
    # Гуркіт: шум, що темніє, зі «вдихами».
    rumble = lp1(noise(n), 1400 * np.exp(-t * 1.1) + 70) * env(n, 0.02, 6.5) * slow_random_periodic(n, 9, 0.35)
    rumble = norm(hp1(rumble, 25))

    # Низи окремо: тіло + удар + суб, стиснуті разом.
    low = np.zeros(n)
    place(low, 1.0 * punch, 0)
    place(low, 0.7 * knock, 0)
    place(low, 0.9 * body, 0)
    place(low, 1.3 * sub, 0)
    low = np.tanh(2.2 * low / np.max(np.abs(low)))

    y = np.zeros(n)
    place(y, 0.8 * snap, 0)
    place(y, 0.85 * crack, 0)
    y += 1.15 * low
    place(y, 0.55 * fireball, n_of(0.03))
    y += 0.7 * rumble

    # Відлуння від будинків вулиці: дедалі тихіше й глухіше.
    hit = np.zeros(n_of(1.0))
    place(hit, crack, 0)
    place(hit, 0.8 * punch[: len(hit)], 0)
    place(hit, 0.5 * body[: len(hit)], 0)
    for delay, gain, cut in ((0.17, 0.55, 3500), (0.39, 0.42, 2000), (0.71, 0.3, 1200), (1.15, 0.2, 700), (1.7, 0.12, 450)):
        place(y, gain * lp1(hit, cut), n_of(delay))

    # Дощ скла: високі дзеньки, густо одразу, потім рідше.
    for _ in range(70):
        at = n_of(0.25 + abs(rng.normal(0, 0.9)))
        f = rng.uniform(2500, 7500)
        p = ping(rng.uniform(0.07, 0.2), f)
        place(p, 0.35 * ping(0.06, f * 2.6), 0)
        place(y, p * rng.uniform(0.04, 0.16) * np.exp(-at / SR * 0.5), at)
    # Уламки б'ються об асфальт: глухі стуки з хрускотом.
    for _ in range(45):
        at = n_of(rng.uniform(1.2, 5.5))
        d = norm(thump(0.12, rng.uniform(90, 200), 50, 0.8, 2500)) * rng.uniform(0.05, 0.22)
        place(y, d, at)
    for _ in range(140):
        at = n_of(rng.uniform(0.3, 6.0))
        d = bandnoise(n_of(0.02), 700, 6000) * env(n_of(0.02), 0.0005, 0.02)
        place(y, d * rng.uniform(0.03, 0.15) * np.exp(-at / SR * 0.35), at)

    # Насичення: гучно й щільно, без цифрового кліпу.
    y = np.tanh(2.6 * y / np.max(np.abs(y)))
    return fade(y, 0.0, 0.3)


def siren(dur, low, high, period, bright=1.0):
    """Сирена-петля: тон «гуде» між low і high з періодом period (ціле число періодів на довжину — безшовно).
    Середня частота × довжина — ціле число коливань, тож фаза в кінці збігається з початком."""
    n = n_of(dur)
    k = np.arange(n) / n
    cycles = round(dur / period)
    sweep_k = 0.5 - 0.5 * np.cos(2 * np.pi * cycles * k)
    freq = low + (high - low) * sweep_k
    # Підганяємо, щоб інтеграл частоти був цілим (безшовна фаза).
    total = np.sum(freq) / SR
    freq *= round(total) / total
    phase = 2 * np.pi * np.cumsum(freq) / SR
    # Гучномовець: квадратний-ish тон з обрізаними гармоніками й легким дисторшном.
    y = np.sin(phase) + 0.45 * np.sin(2 * phase) + 0.3 * np.sin(3 * phase) * bright + 0.12 * np.sin(5 * phase) * bright
    y = np.tanh(1.8 * y)
    return y


def ear_ring(i):
    """Писк у вухах після вибуху: високий тон з биттям, наростає і повільно згасає."""
    dur = 4.0
    n = n_of(dur)
    t = tt(n)
    y = np.sin(2 * np.pi * 3600 * t) + 0.8 * np.sin(2 * np.pi * 3613 * t) + 0.12 * np.sin(2 * np.pi * 7200 * t)
    a = np.clip(t / 0.25, 0, 1) * np.exp(-np.maximum(t - 0.8, 0) * 1.3)
    return fade(y * a, 0.01, 0.4)


def drone_dive(i):
    """Свист пікірування: висхідний свист і шум повітря, наростає до влучання (пік — за 0.15 с до кінця)."""
    dur = 2.2
    n = n_of(dur)
    t = tt(n)
    k = t / dur
    whistle = sweep(n, 650, 2300, 2.2) + 0.3 * sweep(n, 1300, 4600, 2.2)
    air = lp1(hp1(noise(n), 300), 900 + 5000 * k ** 2) * 0.6
    swell = (0.03 + 0.97 * k ** 3.5) * np.clip((dur - 0.12 - t) / 0.03, 0, 1)
    return fade((norm(whistle) * 0.7 + norm(air)) * swell, 0.01, 0.01)


def rubble_impact(i):
    """Шматок бетону падає на асфальт: важкий удар і хрускіт крихт."""
    dur = 0.9
    n = n_of(dur)
    y = np.zeros(n)
    place(y, norm(thump(0.5, 120 - 15 * i, 42, 0.9, 1800)), 0)
    for _ in range(22):
        at = n_of(abs(rng.normal(0.04, 0.12)))
        d = bandnoise(n_of(0.03), 600, 5000) * env(n_of(0.03), 0.0005, 0.03)
        place(y, d * rng.uniform(0.1, 0.35), at)
    return np.tanh(1.5 * y)


def glass_tinkle(i):
    """Уламок скла дзенькає об підлогу."""
    dur = 0.35
    n = n_of(dur)
    y = np.zeros(n)
    for _ in range(2 + i % 2):
        f = rng.uniform(3000, 7000)
        at = n_of(rng.uniform(0, 0.05))
        place(y, ping(rng.uniform(0.1, 0.25), f) * rng.uniform(0.5, 1.0), at)
        place(y, 0.3 * ping(0.06, f * 2.4), at)
    return y


# ---------------------------------------------------------------- UI / фон

def soft_square(n, freq):
    t = tt(n)
    return np.sin(2 * np.pi * freq * t) + 0.3 * np.sin(2 * np.pi * 3 * freq * t) + 0.12 * np.sin(2 * np.pi * 5 * freq * t)


def ui_click(i):
    n = n_of(0.05)
    return soft_square(n, 1250) * env(n, 0.001, 0.05)


def ui_hover(i):
    n = n_of(0.035)
    return np.sin(2 * np.pi * 2100 * tt(n)) * env(n, 0.001, 0.035) * 0.6


def jingle(notes, step=0.11, tail=0.45):
    dur = step * len(notes) + tail
    n = n_of(dur)
    y = np.zeros(n)
    for k, midi in enumerate(notes):
        f = 440.0 * 2 ** ((midi - 69) / 12)
        ln = n_of(step + tail if k == len(notes) - 1 else step * 1.6)
        place(y, soft_square(ln, f) * env(ln, 0.004, ln / SR), n_of(step * k))
    return y


def ambient_city_loop(dur=8.0):
    n = n_of(dur)
    traffic = bandnoise(n, 30, 450, tilt=1.2) * slow_random_periodic(n, 6, 0.35)
    wind = bandnoise(n, 180, 1400, tilt=0.5) * 0.45 * slow_random_periodic(n, 4, 0.6)
    return traffic + wind


# ---------------------------------------------------------------- все разом

def main():
    print("[Audio] synth ->", os.path.normpath(ROOT))
    write("Fire", "fire_loop", fire_loop(), 0.8)
    variants("Fire", "fire_ignite", 2, fire_ignite)
    variants("Fire", "fire_sizzle", 3, fire_sizzle, 0.7)
    variants("Fire", "fire_crumble", 2, fire_crumble)
    write("Fire", "player_burning_loop", fire_loop(3.0, 90, 1.6), 0.8)

    variants("Impact", "glass_break", 3, glass_break)
    variants("Impact", "wood_break", 3, wood_break)
    variants("Impact", "axe_hit", 3, axe_hit)
    variants("Impact", "axe_swing", 2, lambda i: swing(i, 1.2))
    variants("Impact", "punch_swing", 2, lambda i: swing(i, 0.8))
    variants("Impact", "punch_hit", 3, punch_hit)
    variants("Impact", "body_thud", 3, body_thud)
    variants("Impact", "prop_impact", 4, prop_impact)
    variants("Impact", "prop_impact_metal", 3, prop_impact_metal, 0.7)

    variants("Player", "footstep", 4, footstep, 0.6)
    variants("Player", "footstep_wet", 3, footstep_wet, 0.6)
    variants("Player", "item_pickup", 2, item_pickup, 0.6)
    variants("Player", "knockdown", 2, knockdown)
    write("Player", "heartbeat_loop", heartbeat_loop(), 0.9)

    variants("World", "door_creak", 2, door_creak, 0.6)
    variants("World", "door_slam", 2, door_slam)
    variants("World", "switch_click", 2, switch_click, 0.7)

    write("Water", "water_spray_loop", water_spray_loop(), 0.7)
    write("Water", "powder_spray_loop", powder_spray_loop(), 0.7)
    write("Water", "hose_loop", hose_loop(), 0.75)
    write("Water", "geyser_loop", geyser_loop(), 0.8)
    variants("Water", "canister_burst", 2, canister_burst)
    variants("Water", "bucket_splash", 2, bucket_splash)
    variants("Water", "sand_splash", 2, sand_splash)
    variants("Water", "water_drip", 4, water_drip, 0.5)
    variants("Water", "slip", 2, slip, 0.6)

    variants("Electric", "zap", 3, zap)
    write("Electric", "electric_hum_loop", electric_hum_loop(), 0.6)

    write("Scenario", "drone_buzz_loop", drone_buzz_loop(), 0.8)
    with seeded(71):
        write("Scenario", "explosion", explosion(0), 0.98)
    with seeded(72):
        write("Scenario", "drone_dive", drone_dive(0), 0.9)
    with seeded(73):
        write("Scenario", "ear_ring", ear_ring(0), 0.6)
    with seeded(75):
        write("Scenario", "siren_wail_loop", siren(8.0, 620, 1350, 4.0), 0.8)
        write("Scenario", "siren_yelp_loop", siren(3.0, 700, 1500, 0.3, 0.8), 0.8)
    with seeded(74):
        variants("Impact", "rubble_impact", 3, rubble_impact)
    with seeded(19):
        variants("Impact", "glass_tinkle", 4, glass_tinkle, 0.6)

    variants("UI", "ui_click", 1, ui_click, 0.5)
    variants("UI", "ui_hover", 1, ui_hover, 0.35)
    write("UI", "round_start", jingle([60, 64, 67, 72]), 0.6)
    write("UI", "round_end", jingle([72, 67, 64, 60], 0.14, 0.6), 0.6)
    write("Ambient", "ambient_city_loop", ambient_city_loop(), 0.7)


if __name__ == "__main__":
    sys.exit(main())

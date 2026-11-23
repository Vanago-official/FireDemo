#!/usr/bin/env python3
"""Голоси реплік FireDemo через офлайн Piper TTS (див. tools/piper/README.md).

Генерує OGG у Assets/_Project/Audio/Voice/: натовп («О-о-о Боже! Ракета!», крики), відмови й удари NPC,
репліки оператора по рації (з фільтром рації: смуга 300–3000 Гц, перевантаження, шипіння, клацання тангенти).
Варіанти однієї репліки — файли <name>_<N>.ogg (так AudioBuilder збирає їх в один SoundId).
Детерміновано (фіксований seed). Потрібні numpy і ffmpeg (libvorbis).

Запуск з кореня репозиторію:  python3 tools/audio/voices.py
Лише деякі (за префіксом імені):  python3 tools/audio/voices.py voice_radio
"""
import os
import subprocess
import sys
import tempfile
import wave

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
PIPER_DIR = os.path.join(HERE, "..", "piper")
PIPER = os.path.join(PIPER_DIR, "piper", "piper")
MODEL = os.path.join(PIPER_DIR, "voices", "uk_UA-ukrainian_tts-medium.onnx")
OUT = os.path.join(HERE, "..", "..", "Assets", "_Project", "Audio", "Voice")
SR = 44100
ONLY = sys.argv[1:]
rng = np.random.default_rng(20261123)

# Мовці моделі ukrainian_tts.
LADA, MYKYTA, TETIANA = 0, 1, 2


# ---------- Piper ----------

def tts(text, speaker, length=1.0, noise=0.667, noise_w=0.8):
    """Озвучити текст → моно float32 на SR."""
    with tempfile.TemporaryDirectory() as tmp:
        raw = os.path.join(tmp, "raw.wav")
        res = os.path.join(tmp, "res.wav")
        subprocess.run([PIPER, "-m", MODEL, "-s", str(speaker), "--length_scale", str(length),
                        "--noise_scale", str(noise), "--noise_w", str(noise_w), "-f", raw],
                       input=text.encode("utf-8"), check=True, capture_output=True)
        subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-i", raw, "-ac", "1", "-ar", str(SR),
                        "-sample_fmt", "s16", res], check=True)
        with wave.open(res) as w:
            data = np.frombuffer(w.readframes(w.getnframes()), dtype=np.int16).astype(np.float32) / 32768.0
    return trim(data)


def trim(x, threshold=0.01, pad=0.03):
    """Обрізати тишу на краях."""
    idx = np.where(np.abs(x) > threshold)[0]
    if len(idx) == 0:
        return x
    p = int(pad * SR)
    return x[max(0, idx[0] - p): min(len(x), idx[-1] + p)]


# ---------- Обробка ----------

def fftfilt(x, lo=20.0, hi=20000.0, order=4):
    n = len(x)
    spec = np.fft.rfft(x)
    f = np.fft.rfftfreq(n, 1.0 / SR)
    gain = np.ones_like(f)
    if lo > 0:
        gain *= 1.0 / np.sqrt(1.0 + (lo / np.maximum(f, 1e-3)) ** (2 * order))
    if hi < SR / 2:
        gain *= 1.0 / np.sqrt(1.0 + (f / hi) ** (2 * order))
    return np.fft.irfft(spec * gain, n).astype(np.float32)


def resample_pitch(x, factor):
    """Зсув висоти простим ресемплом (швидше/вище при factor > 1)."""
    n = int(len(x) / factor)
    src = np.linspace(0, len(x) - 1, n)
    return np.interp(src, np.arange(len(x)), x).astype(np.float32)


def norm(x, peak=0.9):
    m = np.max(np.abs(x)) if len(x) else 0
    return x * (peak / m) if m > 1e-6 else x


def fade(x, fin=0.005, fout=0.03):
    x = x.copy()
    a, b = int(fin * SR), int(fout * SR)
    if a > 0:
        x[:a] *= np.linspace(0, 1, a)
    if b > 0:
        x[-b:] *= np.linspace(1, 0, b)
    return x


def mix(parts):
    """parts: список (сигнал, зсув с, гучність)."""
    length = max(int(off * SR) + len(sig) for sig, off, _ in parts)
    out = np.zeros(length, np.float32)
    for sig, off, vol in parts:
        s = int(off * SR)
        out[s:s + len(sig)] += sig * vol
    return out


def radio(x):
    """Рація: смуга 300–3000 Гц, перевантаження, шипіння, клацання тангенти на початку й наприкінці."""
    pre = int(0.12 * SR)
    post = int(0.18 * SR)
    body = np.concatenate([np.zeros(pre, np.float32), norm(x, 0.8), np.zeros(post, np.float32)])
    body = fftfilt(body, 300.0, 3000.0, order=3)
    body = np.tanh(norm(body, 1.0) * 3.2) / np.tanh(3.2)
    hiss = fftfilt(rng.standard_normal(len(body)).astype(np.float32), 1500.0, 6000.0) * 0.05
    # Шипіння трохи «дихає».
    t = np.arange(len(body)) / SR
    hiss *= 0.8 + 0.2 * np.sin(2 * np.pi * 3.1 * t)
    out = body * 0.85 + hiss
    for at in (0, len(out) - int(0.02 * SR)):
        click = rng.standard_normal(int(0.012 * SR)).astype(np.float32) * np.linspace(1, 0, int(0.012 * SR)) * 0.9
        out[at:at + len(click)] += click
    # Короткий «squelch»-хвіст наприкінці.
    tail = fftfilt(rng.standard_normal(int(0.15 * SR)).astype(np.float32), 800, 5000) * np.linspace(0.25, 0, int(0.15 * SR))
    out = np.concatenate([out, tail.astype(np.float32)])
    return fade(out, 0.002, 0.02)


def synth_scream(dur, f0, seed):
    """Синтетичний крик «А-а-а»: пилка з вібрато, форманти голосної «а», підйом і спад висоти."""
    r = np.random.default_rng(seed)
    n = int(dur * SR)
    t = np.arange(n) / SR
    contour = f0 * (1 + 0.25 * np.sin(np.pi * np.clip(t / dur, 0, 1)) ** 0.6 - 0.15 * (t / dur) ** 2)
    vib = 1 + 0.03 * np.sin(2 * np.pi * (5.5 + r.uniform(-1, 1)) * t)
    jitter = 1 + 0.01 * np.cumsum(r.standard_normal(n)) / np.sqrt(n)
    phase = np.cumsum(contour * vib * jitter) / SR
    saw = (2 * (phase % 1.0) - 1).astype(np.float32)
    # Форманти «а»: ~800, 1200, 2600 Гц.
    v = (fftfilt(saw, 650, 950, 2) * 1.0 + fftfilt(saw, 1050, 1400, 2) * 0.6 + fftfilt(saw, 2300, 2900, 2) * 0.25)
    breath = fftfilt(r.standard_normal(n).astype(np.float32), 1500, 6000) * 0.08
    env = np.minimum(1, t / 0.08) * np.minimum(1, (dur - t) / 0.35)
    return (norm(v + breath, 0.9) * env).astype(np.float32)


# ---------- Запис ----------

def write(name, x, peak=0.9):
    if ONLY and not any(name.startswith(p) for p in ONLY):
        return
    os.makedirs(OUT, exist_ok=True)
    x = fade(norm(x, peak))
    with tempfile.TemporaryDirectory() as tmp:
        wav = os.path.join(tmp, "o.wav")
        with wave.open(wav, "wb") as w:
            w.setnchannels(1)
            w.setsampwidth(2)
            w.setframerate(SR)
            w.writeframes((np.clip(x, -1, 1) * 32767).astype(np.int16).tobytes())
        path = os.path.join(OUT, name + ".ogg")
        subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-i", wav, "-c:a", "libvorbis", "-q:a", "5", path], check=True)
    print(f"  {name}.ogg  {len(x) / SR:.2f}s")


def variants(name, items):
    for i, x in enumerate(items):
        write(f"{name}_{i}", x)


# ---------- Репліки ----------

def crowd_omg():
    line = "О-о-о Боже! Ракета!"
    a = tts(line, MYKYTA, length=0.95, noise=0.8)
    b = tts(line, LADA, length=0.9, noise=0.8)
    c = tts(line, TETIANA, length=1.0, noise=0.8)
    # 0 — один голос (чоловік), 1 — жінка, 2 — кілька голосів упереміш (натовп).
    crowd = mix([
        (a, 0.0, 1.0), (resample_pitch(b, 1.08), 0.12, 0.8), (resample_pitch(c, 0.94), 0.22, 0.7),
        (resample_pitch(a, 0.86), 0.31, 0.55), (resample_pitch(b, 1.18), 0.4, 0.45),
    ])
    variants("voice_crowd_omg", [a, b, crowd])


def crowd_scream():
    items = []
    for i, (f0, spk, dur) in enumerate([(420, LADA, 1.6), (250, MYKYTA, 1.4), (480, TETIANA, 1.8), (300, MYKYTA, 1.5)]):
        spoken = tts("А-а-а-а-а-а!", spk, length=1.6, noise=0.9)
        scream = synth_scream(dur, f0, 100 + i)
        items.append(mix([(scream, 0.0, 0.8), (resample_pitch(spoken, 1.12), 0.05, 0.6)]))
    # Мікс кількох — «натовп кричить».
    items.append(mix([(items[0], 0.0, 0.7), (items[1], 0.15, 0.7), (items[2], 0.3, 0.6), (items[3], 0.1, 0.6)]))
    variants("voice_crowd_scream", items)


def npc_lines(name, lines, length=1.0):
    items = []
    speakers = [MYKYTA, LADA, TETIANA]
    for i, text in enumerate(lines):
        items.append(tts(text, speakers[i % 3], length=length, noise=0.75))
    variants(name, items)


RADIO = {
    "voice_radio_intro": "Сталася біда: шахед влучив у житловий будинок! Усередині люди — треба врятувати всіх!",
    "voice_radio_floor2": "Другий поверх: дроти обірвані, підлога під струмом. Вимкніть щиток у провулку.",
    "voice_radio_power_cut": "Струм вимкнено. Можна заходити.",
    "voice_radio_cat_found": "Кіт поранений! Несіть його до швидкої!",
    "voice_radio_shaheds": "Увага! Летять ракети! Негайно спускайтеся!",
    "voice_radio_hurry": "Шахед на підльоті! Швидше вниз!",
    "voice_radio_all_clear": "Відбій повітряної тривоги. Кіт у безпеці. Гарна робота, бригадо.",
    "voice_radio_game_over": "Бригадо, відповідайте! Бригадо!",
}


def radio_lines():
    for name, text in RADIO.items():
        # Оператор — Микита, трохи швидше (напружена рація).
        write(name, radio(tts(text, MYKYTA, length=0.92, noise=0.6)))


def main():
    if not (os.path.exists(PIPER) and os.path.exists(MODEL)):
        sys.exit("Piper or voice model missing — see tools/piper/README.md")
    print("Voice ->", os.path.abspath(OUT))
    crowd_omg()
    crowd_scream()
    npc_lines("voice_npc_refuse", ["Я нікуди не піду!", "Не чіпайте мене!", "Відчепіться, я в шоці!",
                                   "Це мій дім, я лишаюся!", "Ідіть геть!"])
    npc_lines("voice_npc_hurt", ["Ай!", "Ой!", "Відпусти!"], length=0.9)
    npc_lines("voice_npc_fight", ["На тобі!", "Я тебе зараз!", "Геть!"], length=0.85)
    radio_lines()


if __name__ == "__main__":
    main()

#!/usr/bin/env python3
"""Процедурна музика FireDemo (стерео, безшовні петлі) → Assets/_Project/Audio/Music/*.ogg.

Треки:
  menu_ambient — темний спокійний пад головного меню (~72 с);
  action       — енергійний трек гри: барабани, бас, «гітарний» риф, арпеджіо (128 bpm, 32 такти);
  tension      — напружений спуск під шахедами: пульс, цокання таймера, остинато, наростання (140 bpm);
  victory      — коротка фанфара + теплий мажорний хвіст (петля).

Петлі безшовні: кожен трек рендериться рівно на довжину петлі, а все, що «вилазить» за кінець (хвости нот,
луна, реверберація), загортається на початок; фільтри й реверб — циклічні (FFT по всій довжині).
Детерміновано (фіксований seed). Потрібні numpy і ffmpeg (libvorbis).

Запуск з кореня репозиторію:  python3 tools/audio/music.py [назва ...]
"""
import os
import subprocess
import sys
import tempfile
import wave

import numpy as np

SR = 44100
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "_Project", "Audio", "Music")
ONLY = set(sys.argv[1:])


# ---------- Базові хелпери ----------

def midi(n):
    return 440.0 * 2 ** ((n - 69) / 12.0)


NOTE = {"C": 0, "C#": 1, "Db": 1, "D": 2, "D#": 3, "Eb": 3, "E": 4, "F": 5, "F#": 6, "Gb": 6, "G": 7,
        "G#": 8, "Ab": 8, "A": 9, "A#": 10, "Bb": 10, "B": 11}


def n(name):
    """«E2» → MIDI-номер."""
    pitch = name[:-1]
    octave = int(name[-1])
    return 12 * (octave + 1) + NOTE[pitch]


class Track:
    """Стерео-буфер петлі; place загортає хвости на початок."""

    def __init__(self, seconds):
        self.len = int(round(seconds * SR))
        self.buf = np.zeros((2, self.len), np.float32)

    def place(self, sig, at, gain=1.0, pan=0.0):
        """sig — моно; pan −1..1."""
        start = int(round(at * SR)) % self.len
        l = np.cos((pan + 1) * np.pi / 4) * gain
        r = np.sin((pan + 1) * np.pi / 4) * gain
        idx = (start + np.arange(len(sig))) % self.len
        np.add.at(self.buf[0], idx, sig * l)
        np.add.at(self.buf[1], idx, sig * r)

    def add_bus(self, other, gain=1.0):
        self.buf += other.buf * gain


def cfilt(x, lo=0.0, hi=SR / 2, order=2):
    """Циклічний (FFT) смуговий фільтр — безшовний для петель."""
    spec = np.fft.rfft(x)
    f = np.fft.rfftfreq(len(x), 1.0 / SR)
    g = np.ones_like(f)
    if lo > 0:
        g *= 1.0 / np.sqrt(1.0 + (lo / np.maximum(f, 1e-3)) ** (2 * order))
    if hi < SR / 2:
        g *= 1.0 / np.sqrt(1.0 + (f / hi) ** (2 * order))
    return np.fft.irfft(spec * g, len(x)).astype(np.float32)


def creverb(stereo, seconds=2.5, wet=0.3, seed=1, lo=200.0, hi=6000.0):
    """Циклічна реверберація: згортка з експоненційним шумовим відгуком через FFT."""
    rng = np.random.default_rng(seed)
    length = stereo.shape[1]
    ir_len = min(int(seconds * SR), length)
    out = stereo.copy()
    for ch in range(2):
        ir = np.zeros(length, np.float32)
        t = np.arange(ir_len) / SR
        ir[:ir_len] = rng.standard_normal(ir_len) * np.exp(-t * 6.9 / seconds)
        ir = cfilt(ir, lo, hi)
        ir /= np.sqrt(np.sum(ir ** 2)) + 1e-9
        wet_sig = np.fft.irfft(np.fft.rfft(stereo[ch]) * np.fft.rfft(ir), length).astype(np.float32)
        out[ch] = stereo[ch] * (1 - wet * 0.5) + wet_sig * wet
    return out


def env_adsr(length, a=0.01, d=0.1, s=0.7, r=0.2):
    """ADSR на length секунд (r — після length)."""
    total = int((length + r) * SR)
    t = np.arange(total) / SR
    e = np.where(t < a, t / max(a, 1e-4),
                 np.where(t < a + d, 1 - (1 - s) * (t - a) / max(d, 1e-4), s))
    rel = t >= length
    e = np.where(rel, s * np.maximum(0, 1 - (t - length) / max(r, 1e-4)), e)
    return e.astype(np.float32)


def saw(freq, dur, detune=0.0, seed=0):
    t = np.arange(int(dur * SR)) / SR
    ph0 = np.random.default_rng(abs(int(seed))).random()
    return (2 * ((freq * (1 + detune) * t + ph0) % 1.0) - 1).astype(np.float32)


def square(freq, dur, duty=0.5):
    t = np.arange(int(dur * SR)) / SR
    return np.where((freq * t) % 1.0 < duty, 1.0, -1.0).astype(np.float32)


def sine(freq, dur, phase=0.0):
    t = np.arange(int(dur * SR)) / SR
    return np.sin(2 * np.pi * freq * t + phase).astype(np.float32)


def lp_fft(x, cutoff, order=2):
    """ФНЧ коротного сигналу через FFT з запасом нулів (не загортається)."""
    pad = np.concatenate([x, np.zeros(len(x) // 2 + 1024, np.float32)])
    return cfilt(pad, 0, cutoff, order)[:len(x)]


# ---------- Інструменти ----------

def pad_note(freqs, dur, cutoff=1200.0, seed=0, attack=1.5, release=2.0):
    """М'який пад: кілька розстроєних пилок на ноту, ФНЧ."""
    total = dur + release
    sig = np.zeros(int(total * SR), np.float32)
    for k, f in enumerate(freqs):
        for d in (-0.006, 0.0, 0.007):
            s = saw(f, total, d, seed + k * 7 + int(d * 1000))
            sig[:len(s)] += s
    sig = lp_fft(sig / (len(freqs) * 3), cutoff)
    e = env_adsr(dur, attack, 0.5, 0.85, release)
    return sig[:len(e)] * e[:len(sig)]


def bell(freq, dur=3.0):
    t = np.arange(int(dur * SR)) / SR
    partials = [(1, 1.0), (2.76, 0.4), (5.4, 0.2), (8.93, 0.08)]
    s = sum(a * np.sin(2 * np.pi * freq * p * t) * np.exp(-t * (1.5 + p * 0.6)) for p, a in partials)
    return (s * np.minimum(1, t / 0.003)).astype(np.float32)


def kick(dur=0.45):
    t = np.arange(int(dur * SR)) / SR
    f = 45 + 110 * np.exp(-t * 28)
    ph = 2 * np.pi * np.cumsum(f) / SR
    body = np.sin(ph) * np.exp(-t * 7)
    click = np.random.default_rng(1).standard_normal(len(t)) * np.exp(-t * 300) * 0.3
    return np.tanh((body + click) * 1.6).astype(np.float32)


def snare(dur=0.3, seed=2):
    rng = np.random.default_rng(seed)
    t = np.arange(int(dur * SR)) / SR
    noise = lp_fft(rng.standard_normal(len(t)).astype(np.float32), 7000) * np.exp(-t * 16)
    tone = np.sin(2 * np.pi * 190 * t) * np.exp(-t * 25) * 0.6
    return (noise * 0.9 + tone).astype(np.float32)


def hat(dur=0.06, seed=3, open_=False):
    rng = np.random.default_rng(seed)
    d = 0.25 if open_ else dur
    t = np.arange(int(d * SR)) / SR
    x = rng.standard_normal(len(t)).astype(np.float32)
    x = x - lp_fft(x, 6500, 2)
    return (x * np.exp(-t * (9 if open_ else 60))).astype(np.float32)


def crash(dur=2.0, seed=4):
    rng = np.random.default_rng(seed)
    t = np.arange(int(dur * SR)) / SR
    x = rng.standard_normal(len(t)).astype(np.float32)
    x = x - lp_fft(x, 3500, 2)
    return (x * np.exp(-t * 2.2)).astype(np.float32)


def tom(freq, dur=0.35):
    t = np.arange(int(dur * SR)) / SR
    f = freq * (1 + 0.5 * np.exp(-t * 20))
    return (np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t * 9)).astype(np.float32)


def bass_note(freq, dur, cutoff=900.0):
    s = saw(freq, dur + 0.05) * 0.6 + square(freq * 0.5, dur + 0.05) * 0.4
    s = lp_fft(s, cutoff, 2)
    e = env_adsr(dur, 0.005, 0.12, 0.6, 0.05)
    m = min(len(s), len(e))
    return (np.tanh(s[:m] * e[:m] * 1.8)).astype(np.float32)


def power_chord(root, dur, drive=4.0, seed=0):
    """«Гітара»: квінта + октава, розстроєні пилки, перевантаження, кабінетний ФНЧ."""
    freqs = [root, root * 1.4983, root * 2]
    s = sum(saw(f, dur + 0.1, d, seed + i) for i, f in enumerate(freqs) for d in (-0.004, 0.004))
    s = np.tanh(s / 3 * drive)
    s = lp_fft(s.astype(np.float32), 3200, 2) - lp_fft(s.astype(np.float32), 90, 1) * 0.6
    e = env_adsr(dur, 0.004, 0.08, 0.75, 0.1)
    m = min(len(s), len(e))
    return (s[:m] * e[:m]).astype(np.float32)


def pluck(freq, dur=0.35, bright=4000.0):
    s = square(freq, dur, 0.3) * 0.5 + saw(freq * 2, dur) * 0.3
    t = np.arange(len(s)) / SR
    s = lp_fft(s.astype(np.float32), bright, 2) * np.exp(-t * 7) * np.minimum(1, t / 0.003)
    return s.astype(np.float32)


def brass(freq, dur):
    """Мідна «фанфара»: пилки з розкриттям фільтра."""
    s = (saw(freq, dur + 0.3, -0.003) + saw(freq, dur + 0.3, 0.004) + saw(freq * 2, dur + 0.3) * 0.3) / 2.3
    t = np.arange(len(s)) / SR
    # Фільтр «відкривається»: суміш тьмяної й яскравої версії.
    dark = lp_fft(s, 900)
    brightv = lp_fft(s, 4500)
    w = np.minimum(1, t / 0.12)
    s = dark * (1 - w) + brightv * w
    e = env_adsr(dur, 0.04, 0.2, 0.8, 0.3)
    m = min(len(s), len(e))
    return (s[:m] * e[:m]).astype(np.float32)


# ---------- Мастеринг і запис ----------

def master(stereo, peak=0.89, drive=1.2):
    x = np.tanh(stereo * drive) / np.tanh(drive)
    m = np.max(np.abs(x))
    return x * (peak / m) if m > 1e-6 else x


def write(name, stereo):
    if ONLY and name not in ONLY:
        return
    os.makedirs(OUT, exist_ok=True)
    x = np.clip(stereo, -1, 1)
    inter = (x.T * 32767).astype(np.int16)
    with tempfile.TemporaryDirectory() as tmp:
        wav = os.path.join(tmp, "o.wav")
        with wave.open(wav, "wb") as w:
            w.setnchannels(2)
            w.setsampwidth(2)
            w.setframerate(SR)
            w.writeframes(inter.tobytes())
        path = os.path.join(OUT, name + ".ogg")
        subprocess.run(["ffmpeg", "-y", "-loglevel", "error", "-i", wav, "-c:a", "libvorbis", "-q:a", "4", path], check=True)
    print(f"  {name}.ogg  {stereo.shape[1] / SR:.1f}s")


# ---------- Треки ----------

def menu_ambient():
    """Темний пад: Am – F – Dm – Em, по 9 с на акорд, двічі (72 с). Суб-дрон, рідкі дзвіночки з луною."""
    chords = [["A2", "E3", "A3", "C4"], ["F2", "C3", "A3", "C4"], ["D2", "A2", "F3", "A3"], ["E2", "B2", "G3", "B3"]]
    chord_len = 9.0
    total = chord_len * len(chords) * 2
    tr = Track(total)
    for rep in range(2):
        for i, ch in enumerate(chords):
            at = (rep * len(chords) + i) * chord_len
            freqs = [midi(n(x)) for x in ch]
            p = pad_note(freqs, chord_len + 0.5, cutoff=900 + 300 * (i % 2), seed=i * 13 + rep, attack=2.5, release=3.5)
            tr.place(p, at, 0.22, pan=-0.25)
            tr.place(pad_note(freqs[1:], chord_len + 0.5, cutoff=1400, seed=i * 17 + 5, attack=3.0, release=3.5), at + 0.3, 0.14, pan=0.3)
            # Суб-бас — корінь акорду октавою нижче.
            tr.place(sine(freqs[0] / 2, chord_len + 1.0) * env_adsr(chord_len, 2.0, 0.5, 0.9, 1.0)[:int((chord_len + 1.0) * SR)], at, 0.25)
    # Дзвіночки (пентатоніка ля-мінор), детерміновано.
    rng = np.random.default_rng(7)
    scale = [n(x) for x in ["A4", "C5", "D5", "E5", "G5", "A5"]]
    t = 2.0
    while t < total - 1:
        f = midi(scale[rng.integers(len(scale))])
        b = bell(f, 4.0)
        pan = rng.uniform(-0.7, 0.7)
        tr.place(b, t, 0.07, pan)
        tr.place(b, t + 0.375, 0.035, -pan)  # луна
        tr.place(b, t + 0.75, 0.018, pan)
        t += rng.uniform(2.5, 6.0)
    # Повільне «дихання» гучності (ціле число періодів на петлю).
    tt = np.arange(tr.len) / SR
    tr.buf *= (0.85 + 0.15 * np.sin(2 * np.pi * 4 * tt / total)).astype(np.float32)
    # Вітер / шум міста дуже тихо.
    wind = cfilt(np.random.default_rng(9).standard_normal(tr.len).astype(np.float32), 150, 700) * 0.04
    tr.buf += wind
    out = creverb(tr.buf, 4.0, 0.5, seed=11, hi=4000)
    write("menu_ambient", master(out, 0.8, 1.0))


def action():
    """128 bpm, ми-мінор, 32 такти (60 с). Куплет (риф) → приспів (акорди + арпеджіо) ×2."""
    bpm = 128.0
    beat = 60.0 / bpm
    bar = beat * 4
    bars = 32
    total = bar * bars
    drums, bass, gtr, lead = Track(total), Track(total), Track(total), Track(total)
    k, sn = kick(), snare()
    hats = [hat(seed=s) for s in range(4)]
    ohat = hat(open_=True, seed=9)
    cr = crash()
    # Прогресії: куплет — Em риф; приспів — C G D Em.
    verse_roots = ["E2"] * 4
    chorus_roots = ["C2", "G2", "D2", "E2"]
    riff = [0, 0, 12, 0, 10, 0, 7, 5]  # 8 восьмих: шістнадцяткові акценти рифа (півтони від кореня)
    rng = np.random.default_rng(3)
    for b in range(bars):
        at = b * bar
        section = (b // 8) % 2  # 0 — куплет, 1 — приспів
        root = verse_roots[b % 4] if section == 0 else chorus_roots[b % 4]
        rf = midi(n(root))
        # Барабани.
        for q in range(4):
            drums.place(k, at + q * beat, 0.95)
            if section == 1 and q % 2 == 1:
                drums.place(k, at + q * beat + beat * 0.5, 0.6)
        drums.place(sn, at + beat, 0.7)
        drums.place(sn, at + 3 * beat, 0.7)
        for e in range(16 if section == 1 else 8):
            step = bar / (16 if section == 1 else 8)
            drums.place(hats[e % 4], at + e * step, 0.22 + (0.1 if e % 2 == 0 else 0), pan=0.3)
        if b % 8 == 7:
            # Брейк: томи наприкінці фрази.
            for i, f in enumerate([220, 180, 140, 110]):
                drums.place(tom(f), at + 2 * beat + i * beat * 0.5, 0.6, pan=-0.4 + i * 0.25)
        if b % 8 == 0:
            drums.place(cr, at, 0.45, pan=-0.3)
        if b % 2 == 1:
            drums.place(ohat, at + 3.5 * beat, 0.18, pan=0.3)
        # Бас — восьмі, на приспіві з квінтою.
        for e in range(8):
            note = rf * (1.4983 if (section == 1 and e in (3, 7)) else 1.0)
            bass.place(bass_note(note, beat * 0.45), at + e * beat * 0.5, 0.55)
        # Гітара.
        if section == 0:
            for e, semi in enumerate(riff):
                pc = power_chord(rf * 2 ** (semi / 12), beat * 0.42, seed=e)
                gtr.place(pc, at + e * beat * 0.5, 0.26, pan=-0.45)
                gtr.place(pc, at + e * beat * 0.5 + 0.012, 0.22, pan=0.45)
        else:
            pc = power_chord(rf * 2, bar * 0.48, seed=b)
            gtr.place(pc, at, 0.3, pan=-0.5)
            gtr.place(pc, at + 0.015, 0.26, pan=0.5)
            pc2 = power_chord(rf * 2, bar * 0.45, seed=b + 50)
            gtr.place(pc2, at + bar * 0.5, 0.28, pan=-0.5)
            gtr.place(pc2, at + bar * 0.5 + 0.015, 0.24, pan=0.5)
            # Арпеджіо: мінор/мажор залежно від кореня (C, G, D — мажор, E — мінор).
            third = 3 if root.startswith("E") else 4
            arp = [0, 7, 12, 12 + third, 19, 12 + third, 12, 7]
            for e in range(16):
                f = midi(n(root) + 24 + arp[e % 8])
                lead.place(pluck(f, 0.3, 5000), at + e * bar / 16, 0.13, pan=0.2 * np.sin(e))
        # Невелика мелодія на кожному 4-му такті куплету.
        if section == 0 and b % 4 == 3:
            for i, semi in enumerate([7, 10, 12, 15]):
                lead.place(brass(midi(n("E4") + semi), beat * 0.9), at + i * beat, 0.12, pan=-0.1)
    drums.buf = creverb(drums.buf, 0.8, 0.15, seed=21)
    gtr.buf = creverb(gtr.buf, 1.2, 0.18, seed=22)
    lead.buf = creverb(lead.buf, 2.0, 0.35, seed=23)
    mixb = Track(total)
    mixb.add_bus(drums, 1.0)
    mixb.add_bus(bass, 0.9)
    mixb.add_bus(gtr, 0.85)
    mixb.add_bus(lead, 0.9)
    write("action", master(mixb.buf, 0.9, 1.4))


def tension():
    """140 bpm, ре-мінор, 16 тактів (~27 с): пульс-бас шістнадцятими, цокання таймера, остинато, наростаючий шум."""
    bpm = 140.0
    beat = 60.0 / bpm
    bar = beat * 4
    bars = 16
    total = bar * bars
    tr = Track(total)
    k = kick(0.35)
    tick = hat(0.03, seed=40)
    tock = (sine(1800, 0.03) * np.exp(-np.arange(int(0.03 * SR)) / SR * 120)).astype(np.float32)
    roots = ["D2", "D2", "Bb1", "A1"]
    for b in range(bars):
        at = b * bar
        rf = midi(n(roots[(b // 2) % 4]))
        for q in range(4):
            tr.place(k, at + q * beat, 0.8)
        for s in range(16):
            tr.place(bass_note(rf, beat * 0.2, cutoff=600 + 40 * b), at + s * beat / 4, 0.32)
        # Таймер: тік-так на кожну долю.
        for q in range(4):
            tr.place(tock if q % 2 == 0 else tick, at + q * beat, 0.25, pan=0.5 if q % 2 else -0.5)
        # Остинато восьмими (мала секунда — тривожно).
        ost = [0, 1, 0, 3, 0, 1, 7, 6]
        for e in range(8):
            tr.place(pluck(rf * 4 * 2 ** (ost[e] / 12), 0.22, 3000), at + e * beat / 2, 0.11, pan=-0.3)
        # Довгий струнний пад, що наростає (фільтр відкривається по тактах).
        if b % 4 == 0:
            p = pad_note([rf * 2, rf * 2 * 1.189, rf * 3], bar * 4, cutoff=600 + 120 * b, seed=b, attack=1.0, release=1.0)
            tr.place(p, at, 0.16, pan=0.2)
        if b % 4 == 3:
            tr.place(snare(0.25, seed=b), at + 3 * beat, 0.5)
            tr.place(snare(0.25, seed=b + 1), at + 3.5 * beat, 0.6)
    # Сирена-тривога дуже тихо на тлі (ціле число циклів).
    tt = np.arange(tr.len) / SR
    cycles = 8
    sir_f = 520 + 180 * np.sin(2 * np.pi * cycles * tt / total)
    siren = np.sin(2 * np.pi * np.cumsum(sir_f) / SR).astype(np.float32)
    # Фаза сирени має замкнутися — підганяємо частоту до цілого числа періодів.
    ph = np.cumsum(sir_f) / SR
    siren = np.sin(2 * np.pi * ph * (np.round(ph[-1]) / ph[-1])).astype(np.float32)
    tr.buf += np.stack([siren, siren]) * 0.025
    out = creverb(tr.buf, 1.5, 0.25, seed=31)
    write("tension", master(out, 0.9, 1.5))


def victory():
    """До-мажор: фанфара (2 такти), далі теплі акорди C–F–G–C з арпеджіо (петля ~20 с, 100 bpm)."""
    bpm = 100.0
    beat = 60.0 / bpm
    bar = beat * 4
    bars = 8
    total = bar * bars
    tr = Track(total)
    fan = [("C4", 0, 0.5), ("E4", 0.5, 0.5), ("G4", 1.0, 0.5), ("C5", 1.5, 2.0), ("G4", 3.5, 0.5),
           ("C5", 4.0, 1.0), ("E5", 5.0, 1.0), ("G5", 6.0, 2.0)]
    for name, b0, d in fan:
        tr.place(brass(midi(n(name)), d * beat), b0 * beat, 0.25, pan=-0.2)
        tr.place(brass(midi(n(name)) * 0.5, d * beat), b0 * beat + 0.01, 0.15, pan=0.2)
    chords = [["C3", "E3", "G3"], ["F3", "A3", "C4"], ["G3", "B3", "D4"], ["C3", "E3", "G3"]]
    k, sn = kick(), snare()
    for b in range(2, bars):
        at = b * bar
        ch = chords[(b - 2) % 4]
        freqs = [midi(n(x)) for x in ch]
        tr.place(pad_note(freqs, bar, cutoff=1800, seed=b, attack=0.3, release=1.0), at, 0.18)
        tr.place(bass_note(freqs[0] / 2, bar * 0.9, cutoff=700), at, 0.4)
        for e in range(8):
            tr.place(pluck(freqs[e % 3] * 2 * (2 if e >= 4 else 1), 0.4, 5000), at + e * beat / 2, 0.1, pan=0.3 * np.sin(e))
        for q in range(4):
            tr.place(k, at + q * beat, 0.5)
            tr.place(hat(seed=q), at + q * beat + beat / 2, 0.15, pan=0.3)
        tr.place(sn, at + beat, 0.35)
        tr.place(sn, at + 3 * beat, 0.35)
    tr.place(crash(), 0.0, 0.4)
    tr.place(crash(seed=5), 2 * bar, 0.3)
    for i in range(3):
        tr.place(tom(160 - i * 30), bar * 1.5 + i * beat * 0.5, 0.5)
    out = creverb(tr.buf, 2.2, 0.3, seed=41)
    write("victory", master(out, 0.88, 1.2))


def main():
    print("Music ->", os.path.abspath(OUT))
    menu_ambient()
    action()
    tension()
    victory()


if __name__ == "__main__":
    main()

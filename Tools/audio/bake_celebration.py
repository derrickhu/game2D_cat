"""Edit the four local Vidu WAVs. The millisecond offsets match the reward and workshop timelines."""

from functools import lru_cache
from pathlib import Path
import wave
import numpy as np
from scipy.io import wavfile
from scipy.signal import butter, sosfilt, resample_poly, fftconvolve
from bake import C, D, E, G, B, ROOM, RATE, layer, pop, halo, chime, run, air, samples

ROOT = Path(__file__).resolve().parent
PROJECT = ROOT.parents[1]
RAW = PROJECT.parent / "game_assets" / PROJECT.name / "assets/raw/vidu-celebrate"
OUT = PROJECT / "Assets/DressSort/Resources/Audio"
NAMES = {
    "confetti_pop",
    "level_finale",
    "gift_pop",
    "atelier_sew",
    "craft",
    "atelier_reveal",
}


@lru_cache(None)
def source(name):
    with wave.open(str(RAW / (name + ".wav"))) as w:
        assert (w.getframerate(), w.getnchannels(), w.getsampwidth()) == (48000, 1, 2)
        return np.frombuffer(w.readframes(w.getnframes()), "<i2") / 32768.0


def cut(name, start, end, at, gain, speed=1.0, low=160, high=7800, attack=2, fade=20):
    x = resample_poly(source(name)[start * 48 : end * 48], 441, round(480 * speed))
    x = sosfilt(butter(2, (low, high), "bandpass", fs=RATE, output="sos"), x)
    a = min(len(x) // 3, samples(attack))
    b = min(len(x) // 2, samples(fade))
    x[:a] *= np.linspace(0, 1, a)
    x[-b:] *= np.linspace(1, 0, b)
    return layer(at, x, gain)


def confetti():
    # Separate the two bursts slightly. Cut out the unrelated Vidu intro.
    parts = [
        pop(0, 359, 0.82, 48, -1.07, 9),
        pop(90, 443, 0.63, 51, -0.69, 8),
        cut("popper", 1816, 1950, 0, 0.96, 0.81, 290, 6820),
        cut("streamers", 2275, 2410, 89, 0.77, 0.87, 220, 6210),
        cut("popper", 3189, 3405, 129, 0.37, 0.72, 950, 7850),
        air(24, 387, 0.28),
        air(125, 411, 0.16),
    ]
    rng = np.random.default_rng(203)
    for i in range(79):
        t = 136 + int(rng.uniform() ** 1.25 * 760)
        vol = 0.28 * (1 - t / 1030) ** 1.1
        parts.append(
            cut("popper", 3193, 3232, t, vol, rng.uniform(0.52, 1.4), 1500, 8500, 5, 9)
        )
    parts += [
        chime(191, 4 * G, 0.21, 72),
        chime(256, 4 * E, 0.15, 76),
        chime(396, 4 * C, 0.13, 77),
        chime(551, 2 * G, 0.07, 88),
        chime(645, 4 * C, 0.10, 86),
    ]
    return parts


def score(selected):
    # Pickup, downbeat as the lid opens at 560 ms, second chord around one second.
    if not selected or "confetti_pop" in selected:
        yield "confetti_pop", 1034, confetti(), 1.35

    if not selected or "level_finale" in selected:
        yield (
            "level_finale",
            2010,
            [
                cut("victory", 729, 2590, 0, 0.94, 1, 150, 4750, 8, 125),
                chime(0, C * 2, 0.135, 61),
                halo(34, C, 0.12, 135),
                chime(565, 2 * G, 0.23, 118),
                halo(547, C, 0.21, 210),
                chime(968, 2 * C, 0.21, 157),
                chime(972, 4 * C, 0.13, 135),
                halo(995, G, 0.23, 259),
                *run([C * 2, E * 2, G * 2, C * 4, E * 4], 78, 0.19, 162, 1205),
                chime(1000, C * 2, 0.22, 210),
                chime(1008, G * 2, 0.15, 204),
                halo(1200, E * 2, 0.14, 223),
                halo(1380, C * 2, 0.14, 182),
                air(1090, 465, 0.095),
            ],
            1.23,
        )
    if not selected or "gift_pop" in selected:
        yield (
            "gift_pop",
            348,
            [
                pop(0, 2 * C, 0.94, 61, 0.55, 25),
                chime(37, 2 * G, 0.42, 83),
                chime(103, C * 4, 0.29, 66),
                halo(62, 2 * C, 0.12, 115),
            ],
            1.05,
        )
    if not selected or "atelier_sew" in selected:
        # Ingredients orbit and gather for 480 ms. Leave a gap before the flash.
        stitches = []
        for i, (ms, f) in enumerate(
            zip(
                [0, 73, 139, 201, 257, 310, 360, 406],
                [G / 2, C, E, G, C * 2, E * 2, G * 2, C * 4],
            )
        ):
            g = [0.70, 0.48, 0.54, 0.49, 0.63, 0.52, 0.51, 0.38][i]
            stitches += [chime(ms, f, g, 50), pop(ms, f, 0.62 * g, 29, 0.28, 10)]
        yield (
            "atelier_sew",
            472,
            [
                *stitches,
                air(0, 430, 0.18),
                halo(120, G, 0.18, 145),
                cut("dress", 51, 305, 143, 0.19, 0.995, 2050, 8550, 80, 40),
            ],
            0.95,
        )
    if not selected or "craft" in selected:
        yield (
            "craft",
            120,
            [
                pop(0, C * 2, 0.46, 28, 0.18, 8),
                chime(0, G * 2, 0.58, 35),
                chime(21, C * 4, 0.39, 34),
            ],
            0.8,
        )
    if not selected or "atelier_reveal" in selected:
        yield (
            "atelier_reveal",
            1780,
            [
                cut("dress", 99, 2120, 0, 0.92, 1.0, 219, 7960, 4, 117),
                pop(0, G, 0.24, 54, 0.27, 16),
                chime(0, C * 2, 0.47, 145),
                halo(93, E, 0.21, 195),
                halo(180, G, 0.19, 202),
                chime(429, G * 2, 0.18, 116),
                *run([D * 2, 2 * G, 2 * B, 4 * D, 4 * G], 90, 0.205, 127, 712),
                halo(868, B, 0.15, 164),
                chime(901, G * 2, 0.115, 149),
                air(715, 438, 0.09),
                halo(761, G, 0.14, 168),
                chime(1204, G * 4, 0.075, 110),
            ],
            1.05,
        )


def render(dest=OUT, selected=()):
    rendered = set()
    for name, duration, parts, drive in score(selected):
        rendered.add(name)
        y = np.zeros(samples(duration))
        for start, x in parts:
            seg = y[start : start + len(x)]
            seg += x[: len(seg)]
        y += 0.11 * fftconvolve(y, ROOM)[: len(y)]
        y = sosfilt(butter(2, (130, 8520), "bandpass", fs=RATE, output="sos"), y)
        n = samples(min(154, duration * 0.19))
        y[-n:] *= 0.5 + 0.5 * np.cos(np.linspace(0, np.pi, n))
        for g in np.arange(drive, 4, 0.1):
            x = np.tanh(g * y / max(abs(y)))
            x *= 0.724 / max(abs(x))
            if x.std() > 0.128:
                break
        wavfile.write(dest / (name + ".wav"), RATE, np.int16(x * 32767))

    return rendered


if __name__ == "__main__":
    render()

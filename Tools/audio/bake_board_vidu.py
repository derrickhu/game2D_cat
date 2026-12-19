"""Edit Vidu one-shots for level movement and column celebrations. All times in ms."""

from pathlib import Path
from functools import lru_cache
import wave

import numpy as np
from scipy.io import wavfile
from scipy.signal import butter, resample_poly, sosfilt

FS = 44100
PROJECT = Path(__file__).resolve().parents[2]
RAW = PROJECT.parent / "game_assets" / PROJECT.name / "assets/raw/vidu-sfx-1088"
OUT = PROJECT / "Assets/DressSort/Resources/Audio"


@lru_cache(None)
def read(name):
    with wave.open(str(RAW / (name + ".wav"))) as w:
        assert (w.getframerate(), w.getnchannels(), w.getsampwidth()) == (48000, 1, 2)
        return np.frombuffer(w.readframes(w.getnframes()), "<i2") / 32768.0


def piece(name, span, at=0, gain=1.0, speed=1.0, low=180, high=7500, fade=12):
    a, b = span
    x = read(name)[int(a * 48) : int(b * 48)]
    x = resample_poly(x, 441, round(480 * speed))
    x = sosfilt(butter(2, (low, high), btype="bandpass", fs=FS, output="sos"), x)
    x[:50] *= np.linspace(0, 1, 50)
    k = round(fade * 44.1)
    x[-k:] *= np.linspace(1, 0, k)
    return round(at * 44.1), x * (gain / max(abs(x)))


def edit(stem, duration, parts, decay, drive=1.12):
    y = np.zeros(round(duration * 44.1))
    for t, x in parts:
        v = y[t : t + len(x)]
        v += x[: len(v)]
    n = round(decay * 44.1)
    y[-n:] *= np.linspace(1, 0, n)
    i = np.argmax(abs(y) > 0.015)
    y = np.r_[y[i:], np.zeros(i)]
    y[:38] *= np.linspace(0, 1, 38)
    y = np.tanh(drive * y / max(abs(y)))
    y *= 0.724 / max(abs(y))
    wavfile.write(OUT / ("board_" + stem + ".wav"), FS, np.int16(y * 32767))


def moves():
    # Each movement is a single elastic release. Vary the material instead of playing a scale.
    for i, (start, rate) in enumerate(
        [(98, 1.69), (237, 1.76), (377, 1.82), (238, 1.66)]
    ):
        edit(
            "move" + str(i + 1),
            174,
            [
                piece(
                    "move-puff",
                    (start, start + 126),
                    0,
                    [0.42, 0.69, 0.63, 0.56][i],
                    rate,
                    364,
                    5500,
                    23,
                ),
                piece(
                    "move-drop",
                    [(2621, 2716), (2715, 2960)][i % 2],
                    5,
                    0.78,
                    [1.06, 1.01, 0.95, 1.09][i],
                    345,
                    4300,
                    25,
                ),
                piece(
                    "move-drop",
                    (2715, 2990),
                    31 + i * 4,
                    0.18,
                    0.99 + 0.023 * i,
                    440,
                    4400,
                    25,
                ),
                piece("move-drop", (462, 717), 3, 0.053, 0.71, 1500, 5350, 25),
            ],
            40,
            0.97,
        )


def clears():
    edit(
        "finish1",
        1090,
        [
            piece("clear-harp", (280, 1620), 0, 0.95, 1, 240, 6300, 55),
            piece("clear-stars", (1264, 2300), 242, 0.55, 1, 210, 6300, 90),
            piece("clear-harp", (565, 1620), 343, 0.25, 1, 270, 8150, 60),
        ],
        140,
        1.52,
    )
    for i, (pitch, delay) in enumerate([(1.26, 57), (1.5, 76), (2.0, 143)]):
        edit(
            "finish" + str(i + 2),
            [832, 897, 1211][i],
            [
                piece("clear-stars", (1269, 2280), 0, 0.56, 1, 270, 5800, 100),
                piece("clear-harp", (571, 1660), delay, 0.62, pitch, 350, 7100, 80),
                piece("clear-harp", (571, 1660), delay + 97, 0.35, 1, 250, 7400, 70),
                piece(
                    "clear-harp",
                    (381, 1670),
                    0,
                    [0.11, 0.33, 0.91][i],
                    1,
                    200,
                    5700,
                    60,
                ),
                piece(
                    "clear-stars",
                    (1269, 2280),
                    delay + 137,
                    [0.11, 0.15, 0.28][i],
                    2,
                    380,
                    7200,
                    70,
                ),
            ],
            128,
            1.42,
        )


if __name__ == "__main__":
    moves()
    clears()

"""Render short mono fabric, wooden click and celesta cues at build time."""
from pathlib import Path
import wave
import numpy as np

OUT = Path(__file__).resolve().parents[2] / "Assets/DressSort/Resources/Audio"
RATE = 32000


def time(seconds):
    return np.arange(round(RATE * seconds)) / RATE


def pluck(t, hz, decay, bend=0):
    phase = 2*np.pi*hz*(t + bend*.012*(1-np.exp(-t/.012)))
    body = np.sin(phase) + .19*np.sin(phase*2.008) + .08*np.sin(phase*3.97)
    return body * (1 - np.exp(-t/.0014)) * np.exp(-t/decay)


def write(name, samples):
    samples[-320:] *= np.linspace(1, 0, 320)
    with wave.open(str(OUT / ('wardrobe_' + name + '.wav')), 'wb') as f:
        f.setparams((1, 2, RATE, 0, 'NONE', ''))
        f.writeframes((samples.clip(-1, 1)*32767).astype('<i2').tobytes())


t = time(.095)
write('clip', .52*pluck(t, 690, .016, .45) + .18*pluck(t, 1590, .012))
t = time(.124)
write('catch', .54*pluck(t, 353, .026, .5) + .11*pluck(t, 707, .019))
for idx, root in enumerate([523.25, 587.33, 659.25, 783.99]):
    t = time(.34)
    signal = .43*pluck(t, root, .066) + .09*pluck(t, 2*root, .045)
    signal += .39*pluck(np.maximum(t-.075, 0), 1.5*root, .063)
    write('fold' + str(idx+1), signal)

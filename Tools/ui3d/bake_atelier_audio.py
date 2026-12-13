"""Offline mono foley and tuned soft mallets. No network or runtime DSP."""
from math import exp, sin, pi, log10, sqrt
from pathlib import Path
from random import Random
import wave
from array import array

OUT = Path(__file__).resolve().parents[2] / 'Assets/DressSort/Resources/Audio'
RATE = 44100


def note(t, f, tail, bend=.04):
    if t <= 0:
        return 0
    phase = 2*pi*f*(t + bend*.012*(1-exp(-t/.012)))
    return (1-exp(-t/.0018))*exp(-t/tail)*(
        sin(phase) + .23*sin(2.006*phase)*exp(-t/.05) + .07*sin(3.98*phase))


def render(name, duration, notes, brushes):
    # Two smoothed noise bands, the upper cutoff opens as silk passes the mic.
    rng = Random(name)
    lo = hi = 0
    samples = []
    for i in range(round(duration*RATE)):
        t = i/RATE
        noise = rng.uniform(-1, 1)
        lo += .095*(noise-lo)
        hi += (.29+.1*sin(2*pi*t/duration))*(noise-hi)
        air = sum(level*exp(-((t-start)/width)**2) for start,width,level in brushes)
        value = (hi-lo)*air*(1-exp(-t/.002))
        for start,f,tail,level,bend in notes:
            value += level*note(t-start, f, tail, bend)
        samples.append(value*min(1,(duration-t)/.018))
    peak = max(map(abs,samples))
    rms = sqrt(sum(v*v for v in samples)/len(samples))
    gain = min(.74/peak, .153/rms)
    pcm = array('h', (round(32767*gain*v) for v in samples))
    with wave.open(str(OUT/('atelier_'+name+'.wav')),'wb') as f:
        f.setparams((1,2,RATE,0,'NONE',''))
        f.writeframes(pcm.tobytes())
    start = next(i for i,v in enumerate(pcm) if abs(v)>327)
    print(f'{name}: {duration:.3f}s onset={start*1000/RATE:.1f}ms peak={20*log10(gain*peak):.1f} rms={20*log10(gain*rms):.1f}dB')


if __name__ == '__main__':
    render('brush', .133, [(0,392,.022,.22,-.35)], [(.035,.029,.58),(.073,.024,.27)])
    render('rail', .32, [(i*.041, f,.023,.36-i*.032,.13)
           for i,f in enumerate((392,523,587,659,784))], [(.087,.067,.46),(.19,.05,.22)])
    render('silk', .238, [(0,523,.037,.28,.18),(.051,784,.054,.21,-.02)],
           [(.043,.035,.57),(.119,.04,.25)])
    render('pin', .174, [(0,880,.032,.37,.15),(.026,1318.5,.038,.16,0)],
           [(.012,.008,.26)])
    render('feather', .296, [(0,659,.052,.3,-.09),(.048,988,.063,.22,0),(.094,1318,.05,.11,0)],
           [(.037,.036,.27),(.14,.056,.34)])
    render('sew', .55, [(t,f,.018,.38,.35) for t,f in
           [(0,329),(.083,494),(.171,392),(.239,523),(.299,440),(.354,587),(.402,659)]],
           [(.069,.052,.34),(.19,.044,.42),(.35,.065,.34)])
    render('reveal', .62, [(0,392,.086,.32,.07),(0,784,.107,.33,.02),
           (.063,988,.122,.34,0),(.134,1174.66,.138,.24,0),(.21,1568,.101,.13,0)],
           [(.026,.019,.34),(.145,.087,.19)])

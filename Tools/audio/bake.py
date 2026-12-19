"""Offline score for the wardrobe's one-shots. Run with Python 3 + NumPy + SciPy.
Pass individual filename stems or none for the local score. Keep both car horns as recorded.
"""
from pathlib import Path
import sys
import numpy as np
from scipy.io import wavfile
from scipy.signal import butter, sosfilt, fftconvolve

ROOT = Path(__file__).resolve().parent
OUT = ROOT.parents[1] / 'Assets/DressSort/Resources/Audio'
RATE = 44100
# Concert pitch. The board and van favour C major, the fitting room F major.
C, D, E, F, G, A, B = (440 * 2**(n/12) for n in (3, 5, 7, 8, 10, 12, 14))
TAU = 2*np.pi


def samples(ms):
    return round(ms*.001*RATE)


def layer(ms, x, volume):
    return samples(ms), x * (volume / np.max(np.abs(x)))


def pop(at, f, volume=1, decay=35, bend=.48, glide=17):
    """Soft rounded pitch scoop. Bend ends on a note, even for very short taps."""
    t = np.arange(samples(decay*5))/RATE
    tau = glide/1000
    p = TAU*f*(t-bend*tau*(1-np.exp(-t/tau)))
    x = (np.sin(p + .35*np.exp(-t*90)*np.sin(2*p+.3))
         + .27*np.sin(2*p+.45)*np.exp(-t*51)
         + .13*np.sin(3*p+1.4)*np.exp(-t*75)
         + .11*np.sin(p*4.018)*np.exp(-t*175))
    x *= (1-np.exp(-t*490))*np.exp(-((t*1000/decay)**1.35))
    return layer(at, x, volume)


def chime(at, f, volume=1, decay=83):
    """Double the tiny music box tine with a quiet chorus, no low impact."""
    t = np.arange(samples(decay*5))/RATE
    d = t*1000/decay
    p = TAU*f*t
    x = (np.sin(p+.12*np.sin(p*2.004)*np.exp(-5*d)) * np.exp(-d)
         + .31*np.sin(p*1.004+.32)*np.exp(-d*.87)
         + .22*np.sin(2.001*p)*np.exp(-d*1.9)
         + .15*np.sin(3.006*p+.64)*np.exp(-d*2.9)
         + .095*np.sin(5.37*p+.45)*np.exp(-d*5)
         + .105*np.sin(4.01*p)*np.exp(-d*3.2))
    x *= (1-np.exp(-t*520))
    return layer(at, x, volume)


def halo(at, f, volume, decay=150):
    """Slowly blooming octave shimmer behind a main note."""
    t = np.arange(samples(decay*5))/RATE
    p = TAU*f*t
    x = (np.sin(p*.996) + np.sin(p*1.004) + .3*np.sin(p*2.006+1.1)
         + .18*np.sin(p*3.002+.4))
    x *= (1-np.exp(-t*44))*np.exp(-t*1000/decay)
    return layer(at, x, volume)


def air(at, length, volume):
    # Filtered breath under a glissando. Fixed seed keeps every build identical.
    t = np.linspace(0, 1, samples(length))
    x = np.random.default_rng(len(t)).normal(size=len(t))
    x = sosfilt(butter(2, (2200, 7700), 'bandpass', fs=RATE, output='sos'), x)
    return layer(at, x*np.sin(np.pi*t)**1.5, volume)


def run(notes, step, volume=.65, decay=65, start=0):
    return [chime(start+i*step, f, volume*(1-.048*i), decay)
            for i, f in enumerate(notes)]


def spark(at, f, vol=1):
    return [chime(at, f, vol, 62), chime(at+34, f*1.5, vol*.47, 49),
            halo(at+6, f*2, vol*.14, 65)]


def missed_attempts():
    # The Vidu take ends on C5. Isolate that pluck, then score three downward answers.
    rate, raw = wavfile.read(ROOT / 'textures' / 'vidu_pizzicato.wav')
    assert rate == 48000 and raw.ndim == 1
    base = sosfilt(butter(2, (250, 5800), 'bandpass', fs=rate, output='sos'),
                   raw[168*48:930*48].astype(float))
    def string(at, note, vol, decay=170, fall=0):
        t = np.arange(samples(decay*4)) / RATE
        # Integrate the speed change so the final note slides down without clicks.
        speed = note/C * (1 - fall * np.clip(t/.38, 0, 1)**1.4)
        x = np.interp(np.cumsum(speed) * rate/RATE, np.arange(len(base)), base, right=0)
        return layer(at, x * (1-np.exp(-t*410)) * np.exp(-t*1000/decay), vol)

    def phrase(notes, times):
        parts = []
        for i, (n, at) in enumerate(zip(notes, times)):
            last = i == len(notes)-1
            parts.extend([string(at, n, .92, 380 if last else 154, .094 if last else 0),
                          pop(at, n, .51, 86 if last else 58, -.19, 18),
                          chime(at+6, n*2, .19, 113 if last else 72)])
        parts.append(halo(times[-1]+36, notes[-1]*1.5, .13, 168))
        return parts

    yield 'stuck', 1290, [*phrase([G,E,D,A/2], [0,152,325,582]),
                           pop(869, E, .22, 46, -.48, 21)]
    yield 'alarm', 1280, [chime(0,A*2,.71,63), chime(96,A*2,.54,72),
                          *phrase([F,D,A/2], [216,371,572])]
    yield 'pack_stuck', 1270, [*phrase([E,E,C,G/2], [0,111,300,531]),
                               pop(732, C, .34, 50, -.36, 25), pop(849,G/2,.20,42,-.25,16)]


def score():
    # The clip comes 130 ms after pickup. Catch is a soft echo about 85 ms later.
    yield 'atelier_brush', 159, [
        pop(0,G,1,45,.43,16), chime(4,G*2,.27,54), air(0,119,.10),
        halo(4,G*3,.12,63)]
    yield 'wardrobe_clip', 138, [
        pop(0,C*2,.48,35,.25,7), chime(0,C*2,1,72),
        chime(10,C*4,.25,58), halo(8,C*2,.27,76), chime(27,C*3,.24,51)]
    yield 'wardrobe_catch', 234, [
        pop(0,E*2,.24,32,.21,8), chime(2,E*2,.55,56),
        halo(3,C*2,.47,86), chime(33,C*4,.18,47), halo(1,G*2,.34,84)]
    yield 'atelier_rail', 407, [pop(0, G, .64, 50), *run([G,C*2,E*2,G*2],64,.52),
                               halo(130, C*2, .18), air(10,247,.13)]
    for i, f in enumerate([C, D, E, G]):
        yield 'wardrobe_fold'+str(i+1), 391, [
            pop(0, f*2, .56, 42, .21, 11), chime(0, f*2, 1, 124),
            chime(59, f*3, .32, 89), halo(9, f, .53), chime(108, f*4, .15, 77)]
        yield 'column_clear'+('' if not i else '_'+str(i+1)), 347, [
            pop(0, f*1.5, .86, 41), chime(35, f*2, .96, 86),
            halo(38, f, .27), *spark(109, f*3, .44)]
    yield 'gift_land', 194, [pop(0,G,.75,53,.39,13),pop(57,C*2,.38,39,.37,12)]
    yield 'atelier_pin', 196, [chime(0,A*2,.77,57),pop(0,A,.45,31,.36,11),
                              chime(42,C*4,.39,52)]

    # Small taps stay short. Negative cues answer with softer descending pairs.
    yield 'ui_tap', 115, [pop(0,C*2,1,25,.35,8), chime(3,G*2,.35,29),
                          chime(0,C*4,.21,18),air(0,29,.095)]
    yield 'ui_deny', 218, [pop(0,A,.91,38,-.12,19),pop(74,E,.58,52,-.14,20),
                           chime(77,E*2,.13,48)]
    yield 'popup', 248, [pop(0,G,.86,42),pop(50,C*2,.66,45),chime(54,C*2,.41,61)]
    yield 'cloth_lift', 159, [pop(0,A,1,51,.5,17),chime(12,A*2,.27,35)]
    yield 'cloth_place', 183, [pop(0,C*2,.86,37,.3,8),chime(3,C*2,.78,61),
                               halo(12,G*2,.20,49)]
    yield 'dress_drop', 104, [pop(0,G,1,32,.3,11),chime(3,G*2,.25,28)]
    yield 'dress_land', 227, [pop(0,C*2,1,46,.42,12),chime(11,C*2,.60,61),
                              chime(52,E*2,.29,60),halo(13,G*2,.15,70)]
    yield 'dress_whoosh', 222, [pop(0,G,.49,67,.35,29),air(0,187,.33),
                                halo(11,G*2,.16,72),chime(42,C*2,.19,55),chime(75,E*2,.15,53)]
    yield 'undo', 289, [pop(0,E*2,.75,58,-.1),chime(63,C*2,.66),pop(127,G,.71,45,-.13)]
    yield 'swap', 265, [pop(0,E,1,49),pop(84,G,.88,47),chime(89,G*2,.35,44),air(22,114,.1)]
    yield 'shuffle', 365, [*run([C*2,G,E*2,A,G*2],47,.64,48),pop(0,C*2,.68,64),
                           halo(129,C*2,.17,80),air(13,230,.11)]
    yield 'lock_open', 316, [pop(0,A,.87,42),*spark(76,C*2,.72),halo(73,E*2,.23,72)]
    yield 'cover_slide', 255, [pop(0,E,.54,49,.35,17),chime(65,G,.59,60),
                               chime(100,G*2,.24,59),air(12,170,.25)]
    yield 'alarm_off', 273, [pop(0,G,.84,39),chime(73,C*2,.69,71)]
    yield 'steps_warn', 233, [pop(0,A,.83,39,.13),chime(3,A*2,.24,55),
                              pop(91,A,.62,34,.09),chime(95,A*2,.19,58)]
    yield 'hard_level', 521, [*run([D,A,D*2],103,.72,96),
                              pop(0,D,.51,44),halo(206,A,.26,110)]
    yield from missed_attempts()
    # The van deals as a cascade of tiny bubbles. Leave room for the two horns.
    yield 'deal_in', 318, [pop(0,G,.74,46),*run([G,C*2,E*2],66,.60,58),air(0,180,.12)]
    yield 'pack_gate', 230, [pop(0,G,1,45),chime(71,C*2,.55,62),chime(78,G*2,.29,49)]
    yield 'pack_hop', 102, [pop(0,C*2,1,27,.43,8),chime(1,C*2,.41,31),chime(1,C*4,.19,21)]
    yield 'pack', 233, [pop(0,E,.91,48),chime(8,E*2,.29,44),pop(102,C*2,.65,40),chime(114,C*2,.59,51)]
    yield 'pack_seat', 242, [pop(0,G,.92,52,.31,10),chime(5,G*2,.28,60),
                             chime(48,C*2,.62,70),halo(50,E*2,.21,80)]
    yield 'pack_reward', 483, [pop(0,G,.74,47),*run([C*2,E*2,G*2,C*4],65,.75,87),
                               halo(118,C*2,.28,97),halo(186,G*2,.18,110)]
    yield 'win', 708, [*run([C,E,G,C*2],83,.76,96),chime(238,E*2,.52,126),
                       halo(249,G,.33,161),*spark(335,C*4,.27)]
    yield 'claim', 314, [pop(0,C*2,.86,45), *spark(65,E*2,.65),halo(71,G*2,.23,89)]
    yield 'heart', 379, [pop(0,A,.79,59),chime(12,A*2,.28,47),
                         *spark(91,C*2,.72),halo(103,F*2,.2,91)]
    yield 'kitten_skip', 401, [pop(0,C*2,.91,60,.52,23),pop(127,F*2,.72,65,.52,26),
                               chime(141,F*2,.37,66),halo(141,A*2,.15,83)]

    yield 'atelier_silk', 366, [pop(0,A,.46,61,.31,18),chime(0,A*2,.22,79),chime(0,A,.42,79),
                                chime(69,C*2,.58,95),chime(114,F*2,.36,79),
                                halo(67,A*2,.16,78),air(0,247,.25),chime(167,C*4,.11,57)]
    yield 'fitting_dye', 239, [pop(0,F*2,.83,46,.54,18),pop(56,A*2,.54,37,.46,17),
                               chime(69,A*2,.29,54)]
    yield 'atelier_feather', 423, [pop(0,C*2,.49,61,.27,23),*run([C*2,F*2,A*2,C*4],52,.53,79),
                                   halo(103,F*2,.18,74),air(19,246,.27)]
    yield 'fitting_off', 212, [chime(0,C*2,.66,41),pop(61,A,.62,52,-.12,16)]
    yield 'equip', 319, [pop(0,F,.74,56),*spark(64,C*2,.68),halo(71,A,.17,79)]
    yield 'save_look', 525, [*run([A,C*2,F*2],83,.78,114),chime(161,A*2,.31,96),
                             halo(164,F,.28,108),*spark(268,C*4,.23)]


def room():
    # A quiet, diffuse mono tail keeps consecutive taps from sounding clipped.
    t = np.arange(samples(280))/RATE
    rng = np.random.default_rng(1704)
    x = rng.normal(size=len(t))*np.exp(-t*22)*(1-np.exp(-t*107))
    x = sosfilt(butter(2, (760,5100),'bandpass', fs=RATE,output='sos'),x)
    return np.pad(x/np.linalg.norm(x), (samples(13),0))


ROOM = room()


def master(duration, parts):
    out = np.zeros(samples(duration))
    for start, x in parts:
        segment = out[start:start+len(x)]
        segment += x[:len(segment)]
    out = sosfilt(butter(2,(245,8150),'bandpass',fs=RATE,output='sos'),out)
    out += (.105 if duration<230 else .174)*fftconvolve(out, ROOM)[:len(out)]
    n = samples(min(duration*.25, 54))
    out[-n:] *= .5+.5*np.cos(np.linspace(0,np.pi,n))
    dry = out / np.max(abs(out))
    for drive in np.arange(.48, 2.9, .12):
        out = np.tanh(drive*dry)
        out *= .733/np.max(abs(out))
        if out.std() >= .135:
            break
    return out


def render(dest, selected):
    # Only the six celebration cues depend on the Vidu originals.
    from bake_celebration import NAMES, render as render_celebration

    seen = set()
    if not selected or NAMES.intersection(selected):
        seen.update(render_celebration(dest, selected))
    for name, duration, parts in score():
        if selected and name not in selected:
            continue
        assert name not in seen, name
        seen.add(name)
        x = master(duration, parts)
        # Import PCM directly. The target engine adds ~50 ms to MP3 source files.
        # Unity still encodes the clips using the platform's normal build codec.
        if not .50 < max(abs(x)) < .91:
            raise ValueError('Invalid master level: '+name)
        wavfile.write(dest/(name+'.wav'), RATE, np.int16(x*32767))
    if set(selected) - seen:
        raise ValueError('Unknown cue(s): '+repr(set(selected)-seen))
    print('Rendered',len(seen),'mono cues')


if __name__ == '__main__':
    render(OUT, sys.argv[1:])

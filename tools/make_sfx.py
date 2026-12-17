#!/usr/bin/env python3
"""Synthesises the fight's sound effects into Assets/Resources/Audio.

Generated rather than sourced: an impact is a short envelope over a handful
of resonances, which a recipe describes better than a file does. A blow that
reads as too soft is a number here, not a hunt for another sample. Nothing is
downloaded, so nothing carries a licence.

The first version of this file was too crude to pass and it is worth writing
down why, because the three faults are the three things that make synthesised
combat sound fake:

  1. Metal was four sine waves. Struck steel has dozens of modes, the high
     ones die first, and neighbouring modes beat against each other -- that
     beating IS the ring. Four clean partials is a wind chime.
  2. Swings were low-passed noise, which is a hiss that fades. A real swing
     is NARROW band and its centre frequency rises and falls as the blade
     passes the ear. The filter type was wrong, not the amount.
  3. Every blow was identical. Repetition is what the ear identifies as
     synthetic faster than any spectral flaw, so each impact now ships as
     several variants and FighterAudio detunes whichever it picks.

A fourth fault turned up once the set was in the game, and it is the reason
for the weapon table further down:

  4. Every fighter swung the same sword. Nine characters carrying a scythe, a
     katana, a broadsword and a staff all made one noise, and a shared noise
     is a generic noise -- the ear stops crediting it to the thing on screen.
     Swings are now built per weapon, and the warlock does not swing steel at
     all.

Every sound is 16-bit mono at 44.1 kHz. Run from the repository root:

    python3 tools/make_sfx.py
"""

import math
import os
import random
import struct
import wave

RATE = 44100
OUT = os.path.join("Assets", "Resources", "Audio")


def frames(seconds):
    return int(RATE * seconds)


def noise(n, rng):
    return [rng.uniform(-1.0, 1.0) for _ in range(n)]


# --------------------------------------------------------------- envelopes

def decay(n, tau, attack=0.003, curve=1.0):
    """Percussive envelope: near-instant rise, exponential fall.

    The rise is not decoration. A sample that begins at full amplitude starts
    with a step, and a step is a click -- the one artefact a phone speaker
    reproduces perfectly.
    """
    rise = max(1, frames(attack))
    out = []
    for i in range(n):
        a = min(1.0, i / rise)
        out.append(a * math.exp(-((i / (RATE * tau)) ** curve)))
    return out


def bell(n, centre=0.42, width=0.30):
    """A pass-by: quiet, loud, quiet. What a swing's loudness actually does."""
    out = []
    for i in range(n):
        t = i / max(1, n - 1)
        out.append(math.exp(-((t - centre) ** 2) / (2 * width * width)))
    return out


# ----------------------------------------------------------------- filters

def svf_bandpass(xs, fc_curve, q=6.0):
    """State-variable band-pass whose centre frequency moves per sample.

    A sweeping band-pass is the whole trick behind a swing: the ear hears a
    narrow resonance rise and fall and reads it as something travelling past.
    A low-pass cannot do this, which is why the first attempt sounded like
    wind rather than a blade.
    """
    low = band = 0.0
    damp = 1.0 / q
    out = []
    for i, x in enumerate(xs):
        fc = max(60.0, min(fc_curve[i], RATE * 0.22))
        f = 2.0 * math.sin(math.pi * fc / RATE)
        high = x - low - damp * band
        band += f * high
        low += f * band
        out.append(band)
    return out


def onepole_low(xs, cutoff):
    dt = 1.0 / RATE
    rc = 1.0 / (2 * math.pi * cutoff)
    a = dt / (rc + dt)
    y = 0.0
    out = []
    for x in xs:
        y += a * (x - y)
        out.append(y)
    return out


def onepole_high(xs, cutoff):
    dt = 1.0 / RATE
    rc = 1.0 / (2 * math.pi * cutoff)
    a = rc / (rc + dt)
    y = prev = 0.0
    out = []
    for x in xs:
        y = a * (y + x - prev)
        prev = x
        out.append(y)
    return out


# ------------------------------------------------------------------ voices

def modal(n, root, ratios, tau, rng, detune=0.004, bright=1.0):
    """Struck metal, as a bank of decaying resonances.

    `ratios` are inharmonic on purpose -- a harmonic series is a musical note
    and a note reads as a UI chime, not as a blade. Each mode is drawn twice a
    few cents apart so the pair beats slowly; that shimmer is what a single
    sine cannot fake. Higher modes are given shorter lives, which is how real
    metal loses its brightness before it loses its body.
    """
    out = [0.0] * n
    for k, ratio in enumerate(ratios):
        f = root * ratio
        if f > RATE * 0.45:
            continue
        life = tau / (1.0 + 0.85 * k)
        amp = (bright ** k) / (1.0 + 1.15 * k)
        env = decay(n, life, attack=0.0008)
        for sign in (-1.0, 1.0):
            fk = f * (1.0 + sign * detune * rng.uniform(0.4, 1.6))
            phase = rng.uniform(0, 2 * math.pi)
            step = 2 * math.pi * fk / RATE
            for i in range(n):
                out[i] += amp * 0.5 * env[i] * math.sin(phase + step * i)
    return out


def body(n, f_start, f_end, tau, curve=1.0):
    """The thump. A pitch that drops is the difference between a hit and a
    beep: struck flesh and struck ground both fall in pitch as they settle."""
    out, phase = [], 0.0
    env = decay(n, tau, attack=0.0015, curve=curve)
    for i in range(n):
        t = i / max(1, n - 1)
        f = f_start * ((f_end / f_start) ** t)
        phase += 2 * math.pi * f / RATE
        out.append(env[i] * math.sin(phase))
    return out


def transient(n, rng, length=0.004, cutoff=1200.0):
    """The first four milliseconds: broadband, over almost before it starts.

    Every real impact has one and it carries most of the "hardness". Blurring
    it into the body -- which is what a slow attack does -- is what made the
    first set sound padded.
    """
    m = min(n, frames(length))
    burst = onepole_high(noise(m, rng), cutoff)
    env = decay(m, length * 0.35, attack=0.0002)
    out = [b * e for b, e in zip(burst, env)]
    return out + [0.0] * (n - m)


# ------------------------------------------------------------------- space

def reverb(xs, mix=0.18, room=0.72):
    """A small hard room, as four combs into two allpasses.

    Not atmosphere. A completely dry impact sounds like it happened inside
    the speaker; a short tail is what puts it in a place, and two fighters
    trading blows in the same place is most of what "a fight" sounds like.
    """
    combs = [(1116, 0.0), (1188, 0.0), (1277, 0.0), (1356, 0.0)]
    n = len(xs)
    wet = [0.0] * n
    for delay, _ in combs:
        buf = [0.0] * delay
        idx = 0
        for i in range(n):
            out = buf[idx]
            buf[idx] = xs[i] + out * room
            idx = (idx + 1) % delay
            wet[i] += out * 0.25
    for delay in (556, 441):
        buf = [0.0] * delay
        idx = 0
        for i in range(n):
            out = buf[idx]
            buf[idx] = wet[i] + out * 0.5
            wet[i] = out - wet[i]
            idx = (idx + 1) % delay
    return [x + w * mix for x, w in zip(xs, wet)]


# -------------------------------------------------------------------- util

def mix(*layers):
    n = max(len(x) for x in layers)
    out = [0.0] * n
    for layer in layers:
        for i, v in enumerate(layer):
            out[i] += v
    return out


def scale(xs, env):
    return [x * e for x, e in zip(xs, env)]


def gain(xs, g):
    return [x * g for x in xs]


def saturate(xs, drive):
    return [math.tanh(x * drive) / math.tanh(drive) for x in xs]


def tail(xs, seconds=0.010):
    """Fade the last few milliseconds to zero, so the file cannot end on a
    non-zero sample and click."""
    m = frames(seconds)
    out = list(xs)
    for i in range(min(m, len(out))):
        out[-1 - i] *= i / m
    return out


def write(name, samples, peak):
    """Peak is chosen per sound rather than normalised flat: this is the mix,
    and baking it here means Unity plays everything at volume 1 and the
    balance cannot drift by someone touching a slider."""
    path = os.path.join(OUT, name + ".wav")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    samples = tail(samples)
    high = max(abs(x) for x in samples) or 1.0
    samples = [x * peak / high for x in samples]
    data = b"".join(
        struct.pack("<h", max(-32767, min(32767, int(s * 32767))))
        for s in samples
    )
    with wave.open(path, "wb") as f:
        f.setnchannels(1)
        f.setsampwidth(2)
        f.setframerate(RATE)
        f.writeframes(data)
    print("  %-18s %5.2fs  peak %.2f" % (name, len(samples) / RATE, peak))


# ------------------------------------------------------------------ sounds

# Free-bar mode ratios, roughly. Wide, inharmonic, nothing like a chord.
BAR = [1.0, 2.76, 5.40, 8.93, 13.34, 18.64, 24.80]
# Denser and lower: a struck shield reads as a plate rather than a rod.
PLATE = [1.0, 1.59, 2.14, 2.30, 2.65, 3.16, 3.50, 4.06, 4.60, 5.43]


def crackle(n, rng, density=140.0, lo=1800.0, hi=7000.0):
    """Sparse impulses through a wandering resonance: arcing, not hissing.

    Noise shaped by an envelope is wind whatever you do to it. What reads as
    electricity is DISCRETE events -- a few dozen ticks a second, each one
    ringing briefly at its own pitch.
    """
    src = [0.0] * n
    per_sample = density / RATE
    for i in range(n):
        if rng.random() < per_sample:
            src[i] = rng.uniform(-1.0, 1.0)
    fc, out = [], []
    f = rng.uniform(lo, hi)
    for _ in range(n):
        f += rng.uniform(-260.0, 260.0)
        f = max(lo, min(hi, f))
        fc.append(f)
    return svf_bandpass(src, fc, q=22.0)


# --------------------------------------------------------------- the swings

def swing_steel(prof, seed, heavy):
    """A blade in air: a narrow resonance sweeping past, with an edge tone.

    Three things separate this from the breath the first version produced.
    It is SHORT -- a fast sword is a sixth of a second, and anything longer
    is a sigh. The band is NARROW and HIGH, because a blade whistles rather
    than rushes. And a quarter of it is a real sine following the same sweep:
    the edge tone is the part the ear reads as metal rather than air, and
    filtered noise alone can never produce it.
    """
    rng = random.Random(seed)
    dur = prof["dur"] * (1.45 if heavy else 1.0)
    n = frames(dur)

    shape = bell(n, centre=0.38, width=0.17)
    lo, hi = prof["lo"], prof["hi"]
    if heavy:
        lo, hi = lo * 0.78, hi * 0.82
    sweep = [lo + (hi - lo) * s for s in shape]

    air = svf_bandpass(noise(n, rng), sweep, q=prof["q"])

    edge, phase = [], 0.0
    for i in range(n):
        phase += 2 * math.pi * sweep[i] / RATE
        edge.append(math.sin(phase))

    out = mix(
        gain(scale(air, shape), 1.0),
        gain(scale(edge, [s * s for s in shape]), 0.26),
        # The sword still ringing after it has passed. Quiet, but it is what
        # makes the swing belong to an object rather than to the air.
        gain(modal(n, prof["ring"], BAR[:4], 0.055, rng, bright=0.65),
             prof["ring_amt"] * (1.2 if heavy else 1.0)),
    )
    return reverb(out, mix=0.09)


def swing_scythe(prof, seed, heavy):
    """Longer and darker: a big curved blade moves slowly and moans."""
    rng = random.Random(seed)
    n = frames(prof["dur"] * (1.4 if heavy else 1.0))
    shape = bell(n, centre=0.44, width=0.22)
    sweep = [prof["lo"] + (prof["hi"] - prof["lo"]) * s for s in shape]

    out = mix(
        gain(scale(svf_bandpass(noise(n, rng), sweep, q=prof["q"]), shape), 1.0),
        # The moan: a low tone under the whoosh, which is what makes a heavy
        # blade sound heavy rather than just quiet.
        gain(scale(body(n, 150, 96, 0.16, curve=0.8), shape), 0.42),
        gain(modal(n, prof["ring"], BAR[:5], 0.085, rng, bright=0.7),
             prof["ring_amt"]),
    )
    return reverb(out, mix=0.16)


def swing_magic(prof, seed, heavy):
    """No steel anywhere. A charge that rises, breaks, and thumps.

    Built from the opposite parts to every other swing: harmonics that climb
    instead of noise that passes, discrete arcs instead of a band of hiss,
    and a sub that arrives at the end rather than the start.
    """
    rng = random.Random(seed)
    n = frames(0.34 if heavy else 0.26)

    rise = []
    phase = [0.0, 0.0, 0.0]
    ratios = (1.0, 1.5, 2.51)
    env = [t / n for t in range(n)]
    for i in range(n):
        t = env[i]
        f = 170.0 * ((5.4 if heavy else 4.6) ** t)
        v = 0.0
        for k, r in enumerate(ratios):
            phase[k] += 2 * math.pi * f * r / RATE
            v += math.sin(phase[k]) / (k + 1.6)
        rise.append(v * (t ** 1.6))

    arcs = gain(scale(crackle(n, rng, density=190.0, lo=2200.0, hi=8600.0),
                      decay(n, 0.085, attack=0.030)), 0.85)
    shimmer = gain(
        scale(svf_bandpass(noise(n, rng),
                           [3000.0 + 5200.0 * (i / n) for i in range(n)], q=4.0),
              [(i / n) ** 2 for i in range(n)]),
        0.30,
    )
    whoomph = gain(body(n, 220, 58, 0.075, curve=0.9), 0.55)

    out = saturate(mix(gain(rise, 0.65), arcs, shimmer, whoomph), 1.7)
    return reverb(out, mix=0.30)


# -------------------------------------------------------------- the impacts

def impact(seed, heavy, flavour="steel"):
    """Contact. Rebalanced away from the drum the first version was.

    The low body used to carry the sound, and a decaying sine at 190Hz with a
    long tail is a kick drum -- which is exactly what it sounded like. It is
    now a fifth of what it was and lands an octave higher, and the weight has
    moved into a saturated midrange crunch and a short metallic clank, which
    is where a struck body and struck armour actually live.
    """
    rng = random.Random(seed)
    dur = 0.34 if heavy else 0.20
    n = frames(dur)

    click = gain(transient(n, rng, 0.0030, 1600.0), 1.0 if heavy else 0.9)

    # A thud, not a boom: short, and high enough that a phone speaker can
    # actually reproduce it instead of turning it into a rattle.
    thud = gain(body(n, 260 if heavy else 300, 90 if heavy else 120,
                     0.042 if heavy else 0.026, curve=0.8),
                0.48 if heavy else 0.38)

    crunch_fc = [1500.0 - 1050.0 * (i / n) for i in range(n)]
    crunch = gain(
        scale(svf_bandpass(noise(n, rng), crunch_fc, q=1.5),
              decay(n, 0.030 if heavy else 0.017)),
        1.05,
    )

    if flavour == "magic":
        extra = mix(
            gain(scale(crackle(n, rng, density=260.0, lo=1600.0, hi=9000.0),
                       decay(n, 0.055)), 0.85),
            gain(modal(n, 240, PLATE[:5], 0.090, rng, bright=0.9), 0.30),
        )
    else:
        extra = gain(
            modal(n, 520 if heavy else 700, BAR[:5],
                  0.055 if heavy else 0.034, rng, bright=0.74),
            0.52 if heavy else 0.44,
        )

    out = saturate(mix(click, thud, crunch, extra), 2.6 if heavy else 1.8)
    return reverb(out, mix=0.19 if heavy else 0.14)


# -------------------------------------------------------------------- steel

def block(seed):
    """Steel stopping steel: hard transient, long inharmonic ring."""
    rng = random.Random(seed)
    n = frames(0.55)
    click = gain(transient(n, rng, 0.0025, 2600.0), 0.95)
    ring = modal(n, rng.uniform(880, 1010), BAR, 0.30, rng, bright=0.80)
    plate = gain(modal(n, rng.uniform(330, 380), PLATE, 0.20, rng,
                       detune=0.006, bright=0.86), 0.55)
    scrape = gain(
        scale(onepole_high(noise(n, rng), 3400), decay(n, 0.014)), 0.40
    )
    out = mix(click, gain(ring, 0.85), plate, scrape)
    return reverb(saturate(out, 1.3), mix=0.26)


def guard_up(seed):
    rng = random.Random(seed)
    n = frames(0.16)
    out = mix(
        gain(transient(n, rng, 0.0015, 3000.0), 0.6),
        gain(modal(n, 1650, BAR[:4], 0.045, rng, bright=0.7), 0.9),
    )
    return reverb(out, mix=0.14)


def guard_break(seed):
    """The bar giving way: a low crack, then the ring falling apart."""
    rng = random.Random(seed)
    n = frames(0.70)
    crack = gain(transient(n, rng, 0.006, 700.0), 1.0)
    drop = gain(body(n, 320, 52, 0.085, curve=0.9), 0.95)
    shatter = gain(modal(n, 520, BAR, 0.115, rng, detune=0.012, bright=0.9), 0.70)
    debris = gain(
        scale(svf_bandpass(noise(n, rng),
                           [4200.0 - 3400.0 * (i / n) for i in range(n)], q=1.6),
              decay(n, 0.150, attack=0.010)),
        0.42,
    )
    out = mix(crack, drop, shatter, debris)
    return reverb(saturate(out, 1.8), mix=0.30)


def death(seed):
    """Going down: the blow, then the body, then the room."""
    rng = random.Random(seed)
    n = frames(0.95)
    hit = gain(transient(n, rng, 0.005, 900.0), 0.85)
    fall = gain(body(n, 165, 38, 0.240, curve=0.75), 1.15)
    dust = gain(
        scale(onepole_low(noise(n, rng), 700), decay(n, 0.190, attack=0.030)),
        0.38,
    )
    clatter = gain(modal(n, 300, PLATE[:6], 0.135, rng, bright=0.82), 0.30)
    out = mix(hit, fall, dust, clatter)
    return reverb(saturate(out, 1.9), mix=0.34)


def step(seed):
    """A boot landing. Quiet, short, and low -- a footstep the player NOTICES
    is a footstep that is too loud, and this one plays several times a second
    for the whole match."""
    rng = random.Random(seed)
    n = frames(0.14)
    return mix(
        gain(transient(n, rng, 0.0020, 700.0), 0.45),
        gain(body(n, 155, 62, 0.022, curve=0.8), 0.70),
        gain(scale(svf_bandpass(noise(n, rng),
                                [900.0 - 620.0 * (i / n) for i in range(n)],
                                q=1.3),
                   decay(n, 0.024)), 0.55),
        # Grit under the sole. Almost inaudible alone; without it the step is
        # a tap on a desk rather than a boot on ground.
        gain(scale(onepole_high(noise(n, rng), 4200), decay(n, 0.010)), 0.22),
    )


def ambience(seed, seconds=8.0):
    """The arena between blows: wind, a low room tone, nothing to listen to.

    Deliberately featureless. Anything with an event in it -- a bird, a
    crowd swell, a creak -- becomes the thing the ear waits for, and a loop
    whose events you can predict is worse than silence. This is texture only.

    Looped seamlessly by crossfading the tail back over the head, so the join
    lands in the middle of noise rather than at a discontinuity.
    """
    rng = random.Random(seed)
    n = frames(seconds)
    fade = frames(0.75)
    total = n + fade

    wind = onepole_low(noise(total, rng), 520.0)
    # Two slow drifts at unrelated rates, so the loudness never settles into
    # a rhythm the ear can follow round the loop.
    shaped = []
    for i, x in enumerate(wind):
        t = i / RATE
        drift = (0.62
                 + 0.24 * math.sin(2 * math.pi * t / 5.3)
                 + 0.14 * math.sin(2 * math.pi * t / 11.7))
        shaped.append(x * drift)

    rumble, phase = [0.0] * total, [0.0, 0.0]
    for k, f in enumerate((41.0, 57.5)):
        for i in range(total):
            phase[k] += 2 * math.pi * f / RATE
            rumble[i] += math.sin(phase[k]) * (0.34 if k == 0 else 0.22)

    air = gain(onepole_high(onepole_low(noise(total, rng), 6000.0), 2400.0), 0.10)

    bed = mix(gain(shaped, 1.0), gain(rumble, 0.45), air)

    out = bed[:n]
    for i in range(fade):
        a = i / fade
        out[i] = out[i] * a + bed[n + i] * (1.0 - a)
    return out


# ------------------------------------------------------------------ weapons

# One row per fighter, keyed exactly as Flutter and FighterSwitcher key them.
#
# The numbers are the weapon, not the character: a short blade is quick, high
# and narrow; a broadsword is slower, lower and rings longer; a scythe moans.
# `ring` is the pitch the blade sings at after it has passed, which is the
# cheapest way to tell a dagger from a greatsword in a sound a sixth of a
# second long.
WEAPONS = {
    "knight":           dict(kind="steel",  lo=1500, hi=5200, dur=0.16, q=13,
                             ring=760,  ring_amt=0.30),
    "warrior":          dict(kind="steel",  lo=1650, hi=5500, dur=0.15, q=14,
                             ring=830,  ring_amt=0.28),
    "medieval_king":    dict(kind="steel",  lo=980,  hi=3700, dur=0.21, q=10,
                             ring=470,  ring_amt=0.36),
    "fantasy_warrior":  dict(kind="steel",  lo=1200, hi=4400, dur=0.18, q=11,
                             ring=610,  ring_amt=0.33),
    "martial_hero":     dict(kind="steel",  lo=2700, hi=8400, dur=0.115, q=19,
                             ring=1520, ring_amt=0.26),
    "adventurer":       dict(kind="steel",  lo=3000, hi=9000, dur=0.105, q=18,
                             ring=1780, ring_amt=0.22),
    "bringer_of_death": dict(kind="scythe", lo=680,  hi=2900, dur=0.27, q=8,
                             ring=360,  ring_amt=0.38),
    "evil_wizard":      dict(kind="magic"),
    # Retired from the picker but its controller is still in the project, so
    # it keeps a row: a fighter that can be switched to must not fall silent.
    "knight_red":       dict(kind="steel",  lo=1520, hi=5250, dur=0.16, q=13,
                             ring=775,  ring_amt=0.30),
}

SWINGS = {"steel": swing_steel, "scythe": swing_scythe, "magic": swing_magic}


def build():
    """Only the two sounds synthesis is actually good at.

    Everything else in Assets/Resources/Audio is now a real recording from
    the CC0 packs listed in that folder's CREDITS.md, and this script must
    not overwrite them. Three rounds were spent trying to synthesise steel
    and it never stopped sounding like a bell -- which is what modal
    synthesis IS, so it was never going to. Filtered noise, on the other
    hand, is genuinely what a boot on dirt and a room tone are made of, so
    these two stayed.
    """
    print("ground")
    for i in range(4):
        write("step_%d" % (i + 1), step(1100 + i), 0.34)
    write("ambience", ambience(1200), 0.30)


if __name__ == "__main__":
    build()

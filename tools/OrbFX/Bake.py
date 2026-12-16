"""Bake six mono one-shots for the Unity bundle. Input packs and license in Sources.md."""
import argparse
from functools import lru_cache
from pathlib import Path
import subprocess
import wave
import zipfile

import numpy as np


parser = argparse.ArgumentParser()
parser.add_argument("sources", type=Path)
parser.add_argument("output", type=Path)
parser.add_argument("--ffmpeg", default="ffmpeg")
args = parser.parse_args()
args.output.mkdir(exist_ok=True, parents=True)
rate = 48000
rng = np.random.default_rng(30282)
recordings = {}
for pack in ("100-CC0-SFX_0.zip", "Owlish Media Sound Effects.zip", "sfx_breaking_and_falling.zip"):
    with zipfile.ZipFile(args.sources / pack) as archive:
        for name in archive.namelist():
            if name.lower().endswith((".wav", ".ogg")):
                recordings[Path(name).stem.split("__")[-1]] = (pack, name)


@lru_cache(None)
def recording(stem):
    pack, name = recordings[stem]
    with zipfile.ZipFile(args.sources / pack) as archive:
        decoded = subprocess.run(
            [args.ffmpeg, "-loglevel", "error", "-i", "pipe:0", "-ac", "1", "-ar", str(rate),
             "-af", "highpass=f=50,lowpass=f=9000", "-f", "f32le", "pipe:1"],
            input=archive.read(name), stdout=subprocess.PIPE, check=True)
    x = np.frombuffer(decoded.stdout, dtype="<f4")
    start = np.flatnonzero(abs(x) > abs(x).max() * .09)[0]
    return x[max(0, start - 250):]


def rms(x):
    return np.sqrt(np.mean(x ** 2))


def band(n, center, width):
    hz = np.fft.rfftfreq(n, 1 / rate)
    curve = np.exp(-.5 * ((hz - center) / width) ** 2) * np.minimum(1, hz / 70)
    filtered = np.fft.irfft(np.fft.rfft(rng.normal(size=n)) * curve, n)
    return filtered / rms(filtered)


def render(capture, take):
    length = 1.32 if capture else 1.61
    t = np.arange(round(rate * length)) / rate
    mix = np.zeros_like(t)

    def layer(stem, start, speed, seconds, gain, reverse=False):
        raw = recording(stem)
        index = np.arange(min(len(raw) - 1, int(rate * seconds * speed)), step=speed)
        y = np.interp(index, np.arange(len(raw)), raw)
        u = np.arange(len(y)) / rate
        y *= np.minimum(1, u / .003) * np.minimum(1, (u[-1] - u) / .045)
        if reverse:
            y = y[::-1]
        offset = round(rate * start)
        mix[offset:offset + len(y)] += y * gain / max(rms(y), abs(y).max() / 7)

    # Put the catch on the button press. The inward pull and debris trail it.
    contact = .008 if capture else .012
    bend = rng.uniform(.95, 1.05)
    if capture:
        layer("plop_02", 0, .64 * bend, .32, .29)
        layer("metal_04", .004, .52 * bend, .52, .15)
        layer("blanket-movement-" + str(1 + take), 0, .71, .27, .15, True)
        layer("glass_0" + str(1 + take), .018, .59, .25, .085, True)
        rise = np.clip(t / .23, 0, 1)
        mix += (.23 * band(len(t), 230, 130) + .05 * band(len(t), 1130, 430)) * (
            np.sin(rise * np.pi * .78) ** 2 * np.exp(-np.maximum(0, t - .23) / .021))
    else:
        layer("bfh1_rock_hit_01", 0, .77 * bend, .39, .31)
        layer("blanket-movement-" + str(4 + take), .02, .62, .53, .17)
        layer("bfh1_glass_breaking_0" + str(take + 1), .063, .55, .56, .095)
        layer("bfh1_rock_falling_0" + str(take + 1), .138, .75, .75, .075)
        mix += .16 * band(len(t), 365, 195) * np.minimum(1, t / .06) * np.exp(-t / .27)

    # Short inharmonic shell resonance with a fast pressure drop, then a diffuse tail.
    u = np.maximum(0, t - contact)
    env = (1 - np.exp(-u / .005)) * np.exp(-u / (.115 if capture else .195))
    impulse = band(len(t), 122, 63) * .52
    for freq, weight in [(78, .81), (113, .52), (193, .29), (468, .11), (781, .055)]:
        phase = freq * bend * (u + .023 * (1 - np.exp(-u / .035)))
        impulse += weight * np.sin(2 * np.pi * phase) * np.exp(-u * freq / 94)
    mix += env * impulse
    response = band(len(t), 480, 260) * np.exp(-t / .206) * np.minimum(1, t / .045)
    response /= np.linalg.norm(response)
    wet = np.fft.irfft(np.fft.rfft(mix, len(t) * 2) * np.fft.rfft(response, len(t) * 2))[:len(t)]
    mix += .17 * rms(mix) * wet / rms(wet)
    mix = np.tanh(.148 * mix / rms(mix)) * .81
    mix *= np.minimum(1, t / .002) * np.minimum(1, (t[-1] - t) / .08)
    name = ("capture" if capture else "release") + str(take)
    with wave.open(str(args.output / (name + ".wav")), "wb") as f:
        f.setparams((1, 2, rate, 0, "NONE", ""))
        f.writeframes(np.round(mix * 32767).astype("<i2").tobytes())
    energy = np.cumsum(mix * mix)
    times = t[np.searchsorted(energy, energy[-1] * np.array([.05, .5, .95]))]
    print(name, "peak/RMS dBFS", np.round(20 * np.log10([abs(mix).max(), rms(mix)]), 1),
          "T05/T50/T95", np.round(times, 3))


for variant in range(3):
    render(True, variant)
    render(False, variant)

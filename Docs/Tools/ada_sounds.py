# Ada's sounds (M15), synthesized: a poodle yip, a labrador woof, a bite chomp, a lick slurp, her calling whistle,
# the big labrador's fall and landing thud, and a soft poof. Usage: python3 ada_sounds.py <Resources/Audio dir>
import sys, wave
import numpy as np
from scipy.signal import butter, lfilter

OUT = sys.argv[1]
SR = 22050
rng = np.random.default_rng(7)

def t_of(seconds): return np.arange(int(SR * seconds)) / SR

def env(n, attack, release_pow=2.0):
    a = max(1, int(SR * attack))
    e = np.ones(n)
    e[:a] = np.linspace(0, 1, a)
    e[a:] = (1 - np.linspace(0, 1, n - a)) ** release_pow
    return e

def band(x, lo, hi, order=2):
    b, a = butter(order, [lo / (SR / 2), hi / (SR / 2)], btype='band')
    return lfilter(b, a, x)

def low(x, hi, order=2):
    b, a = butter(order, hi / (SR / 2), btype='low')
    return lfilter(b, a, x)

def glottal(f0):
    """A buzzy voice source following the pitch curve f0 (an array): harmonics falling off like a sawtooth."""
    ph = 2 * np.pi * np.cumsum(f0) / SR
    return sum(np.sin(k * ph) / k for k in range(1, 18))

def voice(f0, formants, noise=0.15):
    src = glottal(f0) + noise * rng.standard_normal(len(f0))
    return sum(g * band(src, f * 0.8, f * 1.2) for f, g in formants)

def save(name, x, peak=0.85):
    x = x / (np.max(np.abs(x)) + 1e-9) * peak
    x = np.concatenate([x, np.zeros(int(SR * 0.02))])
    with wave.open(f"{OUT}/{name}.wav", 'wb') as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes((x * 32767).astype(np.int16).tobytes())

# a toy poodle's yip: high, short, the pitch jumping up then falling
t = t_of(0.13)
f0 = 620 + 380 * np.sin(np.pi * np.clip(t / 0.05, 0, 1)) * np.exp(-t * 12)
save("yip", voice(f0, [(1100, 1.0), (2300, 0.7), (3600, 0.3)]) * env(len(t), 0.006, 1.6))

# a labrador's woof: lower, rounder, a quick rise and a fall
t = t_of(0.22)
f0 = 210 + 90 * np.sin(np.pi * np.clip(t / 0.08, 0, 1)) * np.exp(-t * 6)
w = voice(f0, [(520, 1.0), (950, 0.8), (2200, 0.25)], noise=0.25) * env(len(t), 0.012, 1.4)
save("woof", low(w, 3200))

# a bite: a snap of teeth (a click and a short low knock)
t = t_of(0.07)
click = band(rng.standard_normal(len(t)), 1800, 5200) * np.exp(-t * 90)
knock = np.sin(2 * np.pi * (240 - 900 * t) * t) * np.exp(-t * 45)
save("chomp", click * 0.8 + knock, peak=0.7)

# a lick: a wet slurp (noise through a sweeping band, wobbling)
t = t_of(0.26)
n = rng.standard_normal(len(t))
parts = []
for i, (lo, hi) in enumerate(np.linspace([500, 900], [1400, 2600], 6)):
    seg = slice(i * len(t) // 6, (i + 1) * len(t) // 6)
    parts.append(band(n, lo, hi)[seg])
s = np.concatenate(parts)[:len(t)]
s = s * (0.6 + 0.4 * np.sin(2 * np.pi * 28 * t[:len(s)])) * env(len(s), 0.02, 1.2)
save("slurp", low(s, 3000), peak=0.6)

# Ada's whistle to call her poodles: two quick rising tweets, "fwee-fweet"
def tweet(seconds, f_from, f_to):
    t = t_of(seconds)
    f = f_from + (f_to - f_from) * (t / seconds) ** 0.7 + 25 * np.sin(2 * np.pi * 11 * t)
    tone = np.sin(2 * np.pi * np.cumsum(f) / SR)
    breath = band(rng.standard_normal(len(t)), 2000, 5000) * 0.06
    return (tone + breath) * env(len(t), 0.02, 1.0)
save("whistle", np.concatenate([tweet(0.12, 1500, 2100), np.zeros(int(SR * 0.04)), tweet(0.2, 1600, 2700)]), peak=0.55)

# the big labrador falling from the sky: a cartoon whistle sliding down
t = t_of(0.6)
f = 1500 * (0.28 ** (t / 0.6)) + 12 * np.sin(2 * np.pi * 7 * t)
fall = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.minimum(1, t / 0.05) * (0.5 + 0.5 * t / 0.6)
save("fall", fall, peak=0.45)

# it lands: a deep thud with a puff of dust
t = t_of(0.35)
boom = np.sin(2 * np.pi * np.cumsum(95 * np.exp(-t * 5) + 40) / SR) * np.exp(-t * 11)
dust = low(rng.standard_normal(len(t)), 900) * np.exp(-t * 14) * 0.6
save("thud", boom + dust, peak=0.9)

# a soft poof (coming back out of the labrador)
t = t_of(0.28)
save("poof", band(rng.standard_normal(len(t)), 250, 1600) * env(len(t), 0.015, 2.2), peak=0.5)
print("ok")

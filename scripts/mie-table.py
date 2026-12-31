# Makes Assets/mie.bytes: how water droplets scatter sunlight, by Mie's own series (as in Bohren and Huffman, 1983). Only needed again after a change to the numbers here.
# 32 rows of 1024 angles, u = sqrt(angle / pi), of 4 half floats, for light of 440, 520, 570 and 630 nm. The mean over all directions is 1 / (4 pi).
# Row i up to 29 is haze whose g, the mean cosine of the angle, is 0.03 i, or the largest there is. Row 31 is the droplets of clouds.
# After those, 32 rows of 4 floats: how much more or less of each wavelength such droplets scatter than of the middle two.
import sys
import numpy as np
WAVES = np.array([.44, .52, .57, .63]); WATER = 1.333
ANGLES = np.pi * (np.arange(1024) / 1023) ** 2
MU = np.cos(ANGLES)
RADII = np.exp(np.linspace(np.log(.01), np.log(25), 700))

def one(x):
    """How much a droplet of this size (circumference in wavelengths) scatters to each angle, times x squared, and in all."""
    last = int(x + 4 * x ** (1 / 3) + 2); mx = WATER * x
    start = int(max(last, mx) + 16); d = np.zeros(start + 1)
    for n in range(start, 0, -1): d[n - 1] = n / mx - 1 / (d[n] + n / mx)
    psi0, psi1, chi0, chi1 = np.cos(x), np.sin(x), -np.sin(x), np.cos(x)
    pi0, pi1 = np.zeros_like(MU), np.ones_like(MU); s1 = np.zeros_like(MU, complex); s2 = s1.copy(); total = 0
    for n in range(1, last + 1):
        psi = (2 * n - 1) * psi1 / x - psi0; chi = (2 * n - 1) * chi1 / x - chi0
        xi, xi1 = psi - 1j * chi, psi1 - 1j * chi1
        a = d[n] / WATER + n / x; b = d[n] * WATER + n / x
        a = (a * psi - psi1) / (a * xi - xi1); b = (b * psi - psi1) / (b * xi - xi1)
        tau = n * MU * pi1 - (n + 1) * pi0; f = (2 * n + 1) / (n * (n + 1))
        s1 += f * (a * pi1 + b * tau); s2 += f * (a * tau + b * pi1)
        total += (2 * n + 1) * (abs(a) ** 2 + abs(b) ** 2)
        pi0, pi1 = pi1, ((2 * n + 1) * MU * pi1 - (n + 1) * pi0) / n
        psi0, psi1, chi0, chi1 = psi1, psi, chi1, chi
    return (abs(s1) ** 2 + abs(s2) ** 2) / 2, 2 * np.pi * total

ways = np.zeros((4, len(RADII), 1024)); all_ = np.zeros((4, len(RADII)))
for w, wave in enumerate(WAVES):
    for r, radius in enumerate(RADII):
        ways[w, r], all_[w, r] = one(2 * np.pi * radius / wave)
        ways[w, r] *= wave ** 2; all_[w, r] *= wave ** 2

def mix(share):
    phase = np.einsum('r,wra->aw', share, ways) / (all_ @ share)
    each = np.trapezoid(phase * np.sin(ANGLES)[:, None], ANGLES, axis=0) * 2 * np.pi
    g = np.trapezoid(phase * (np.sin(ANGLES) * MU)[:, None], ANGLES, axis=0) * 2 * np.pi
    much = all_ @ share
    return phase, each, g, much / (much[1] + much[2]) * 2

def haze(middle): return mix(np.exp(-(np.log(RADII / middle) / np.log(1.6)) ** 2 / 2))
sizes = np.exp(np.linspace(np.log(.012), np.log(6), 90)); found = [haze(s) for s in sizes]
gs = np.array([f[2][1:3].mean() for f in found]); best = np.maximum.accumulate(gs)
rows, tints = [], []
for i in range(30):
    # The smallest that is large enough.
    k = min(int(np.searchsorted(best, .03 * i)), len(sizes) - 1); f = found[k]; rows.append(f[0]); tints.append(f[3])
    if i % 3 == 0: print(f'g {.03 * i:.2f}: radius {sizes[k]:.3f} um, its g {gs[k]:.3f}, all {f[1].round(3)}, colours {f[3].round(2)}')
# Droplets of fair weather clouds: 8 um, by the usual gamma distribution, as wide as measured.
c = mix(RADII ** ((1 - 3 * .1) / .1) * np.exp(-RADII / (8 * .1)))
print('cloud: g', c[2].round(3), 'all', c[1].round(3), 'colours', c[3].round(3))
rows += [c[0], c[0]]; tints += [c[3], c[3]]
open(sys.argv[1], 'wb').write(np.array(rows).astype('<f2').tobytes() + np.array(tints).astype('<f4').tobytes())

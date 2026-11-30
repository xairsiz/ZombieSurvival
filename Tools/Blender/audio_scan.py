# What is in a recording, without listening to it: for gun recordings the shots (onset times, peak, how long each
# rings above -40 dB), for engine recordings a timeline of loudness and of a pitch estimate (the strongest
# periodicity below 300 Hz: an engine's firing rate), so steady idle and steady revs can be found and cut.
# Usage: blender -b --factory-startup --python audio_scan.py -- <shots|engine> <file.wav> [more files]
# Reads PCM WAV (16/24/32-bit) with the standard library; mono mixdown.
import sys, wave, os
import numpy as np

args = sys.argv[sys.argv.index("--") + 1:]
mode, files = args[0], args[1:]


def read(path):
    with wave.open(path, "rb") as w:
        ch, sw, rate, n = w.getnchannels(), w.getsampwidth(), w.getframerate(), w.getnframes()
        raw = w.readframes(n)
    if sw == 3:
        b = np.frombuffer(raw, dtype=np.uint8).reshape(-1, 3)
        x = (b[:, 0].astype(np.int32) | (b[:, 1].astype(np.int32) << 8) | (b[:, 2].astype(np.int32) << 16))
        x = np.where(x >= 1 << 23, x - (1 << 24), x).astype(np.float32) / (1 << 23)
    elif sw == 2:
        x = np.frombuffer(raw, dtype=np.int16).astype(np.float32) / 32768
    elif sw == 4:
        x = np.frombuffer(raw, dtype=np.int32).astype(np.float32) / (1 << 31)
    else:
        x = (np.frombuffer(raw, dtype=np.uint8).astype(np.float32) - 128) / 128
    x = x.reshape(-1, ch).mean(axis=1)
    return x, rate, ch, sw


def db(v):
    return 20 * np.log10(max(v, 1e-9))


for f in files:
    try:
        x, rate, ch, sw = read(f)
    except Exception as e:
        print(f"SCAN {os.path.basename(f)}: cannot read ({e})")
        continue
    peak = float(np.abs(x).max())
    print(f"SCAN {os.path.basename(f)}: {len(x) / rate:.2f} s, {rate} Hz, {ch} ch, {8 * sw}-bit, peak {db(peak):.1f} dBFS")
    if mode == "shots":
        # onsets: the envelope (1 ms hops) jumping above 25% of the file's peak after 150 ms below it
        hop = max(1, rate // 1000)
        env = np.abs(x[: len(x) // hop * hop]).reshape(-1, hop).max(axis=1)
        shots, last = [], -10_000
        for i, v in enumerate(env):
            if v > 0.25 * peak and i - last > 150:
                shots.append(i)
            if v > 0.25 * peak:
                last = i
        for s in shots[:12]:
            seg = env[s: s + 3000]
            ring = np.argmax(seg < peak * 0.01) if np.any(seg < peak * 0.01) else len(seg)   # to -40 dB
            print(f"  shot at {s / 1000:.3f} s, peak {db(seg[:20].max()):.1f} dBFS, rings {ring / 1000:.2f} s")
        print(f"  {len(shots)} shots")
    else:
        # engine: 0.5 s windows: loudness, and the firing-rate estimate from the autocorrelation of the low band
        win = rate // 2
        lp = np.convolve(x, np.ones(rate // 400) / (rate // 400), mode="same")      # crude low-pass (~400 Hz)
        rows = []
        for i in range(0, len(x) - win, win):
            seg = lp[i: i + win] - lp[i: i + win].mean()
            r = np.correlate(seg[: win // 2], seg, mode="valid")[: win // 2] if False else None
            spec = np.abs(np.fft.rfft(seg * np.hanning(len(seg))))
            freqs = np.fft.rfftfreq(len(seg), 1 / rate)
            band = (freqs > 15) & (freqs < 300)
            f0 = float(freqs[band][np.argmax(spec[band])])
            rows.append((i / rate, db(float(np.sqrt(np.mean(x[i: i + win] ** 2)))), f0))
        for t, l, f0 in rows:
            print(f"  {t:6.1f} s  {l:6.1f} dB  {f0:6.1f} Hz  {'#' * int(max(0, l + 60) / 2)}")

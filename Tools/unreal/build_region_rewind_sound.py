"""Author the regional rewind SoundWave (no map or Blueprint saves)."""
import math
import random
import struct
import wave
from pathlib import Path

import unreal as u


def build():
    name = 'S_RegionRewind'
    folder = '/Game/OFFAIR/Region/Audio'
    path = Path(__file__).resolve().parents[2] / 'Saved/RegionLoop' / (name + '.wav')
    path.parent.mkdir(parents=True, exist_ok=True)
    # Radio squelch, accelerating tape pull, then a two-note reconnection.
    rate = 48000
    rng = random.Random(12)
    low_noise = 0.
    samples = bytearray()
    for i in range(2 * rate):
        t = i / rate
        noise = rng.uniform(-1, 1)
        low_noise += .16 * (noise - low_noise)
        cut = .45 * (noise - low_noise) * math.exp(-32*t)
        phase = 150*t + 210*t*t
        gate = .48 + .52 * math.sin(math.tau*(3*t + 2.5*t*t))**2
        swell = min(1, t/.22) * min(1, max(0, (1.72-t)/.16))
        pull = swell * gate * (.28*math.sin(math.tau*phase) + .12*math.sin(math.tau*2*phase) + .28*low_noise)
        chime = 0.
        for onset, freq in ((1.72, 540), (1.81, 810)):
            age = t-onset
            if age >= 0:
                chime += .43 * min(1, age/.007) * math.exp(-18*age)*math.sin(math.tau*freq*age)
        fade = min(1, t/.003, (2-t)/.015)
        samples.extend(struct.pack('<h', round(32767 * fade * (cut + pull + chime))))
    with wave.open(str(path), 'wb') as stream:
        stream.setparams((1, 2, rate, 0, 'NONE', 'not compressed'))
        stream.writeframes(samples)
    task = u.AssetImportTask()
    for key, value in dict(filename=str(path), destination_path=folder, destination_name=name,
                           automated=True, save=True, replace_existing=True).items():
        task.set_editor_property(key, value)
    u.AssetToolsHelpers.get_asset_tools().import_asset_tasks([task])
    sound = u.load_asset(folder+'/'+name)
    assert task.imported_object_paths and abs(sound.duration-2.) < .01, 'Rewind SoundWave import failed'
    return sound


if __name__ == '__main__':
    build()

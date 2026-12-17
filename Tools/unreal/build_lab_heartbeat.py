"""Build only the Motion Lab parry heartbeat. No level or shared sound edits."""
import math
from pathlib import Path
import random
import struct
import wave

import unreal as u


def heartbeat():
    # Three paired valve sounds. The second beat is shorter and brighter than the first.
    rate = 48000
    samples = [0.] * round(1.6 * rate)
    rng = random.Random(176)
    for onset, strength, pitch in ((.042, 1., 1.), (.595, .89, .97), (1.115, .96, 1.035)):
        for delay, amplitude, base, decay in ((0., 1., 54, .066), (.165, .68, 73, .047)):
            offset = round((onset + delay) * rate)
            filtered = 0.
            for i in range(min(len(samples) - offset, int(rate * .39))):
                t = i / rate
                phase = math.tau * pitch * (base * t + 1.05 * (1 - math.exp(-t / .030)))
                filtered += .026 * (rng.uniform(-1., 1.) - filtered)
                body = math.sin(phase) + .43 * math.sin(1.93 * phase + .8) + .21 * math.sin(3.2 * phase)
                noise = 3.7 * filtered * math.exp(-t / .07)
                envelope = (1 - math.exp(-t / .009)) ** 2 * math.exp(-t / decay)
                samples[offset + i] += amplitude * strength * envelope * (body + noise)
    scale = 28100 / max(map(abs, samples))
    return rate, b''.join(struct.pack('<h', round(x * scale)) for x in samples)


def build():
    folder, name = '/Game/OFFAIR/MotionLab', 'S_LabHeartbeat'
    path = Path(__file__).resolve().parents[2] / 'Saved/LabHeartbeat' / (name + '.wav')
    path.parent.mkdir(parents=True, exist_ok=True)
    rate, data = heartbeat()
    with wave.open(str(path), 'wb') as stream:
        stream.setparams((1, 2, rate, 0, 'NONE', 'not compressed'))
        stream.writeframes(data)
    task = u.AssetImportTask()
    task.set_editor_properties(dict(filename=str(path), destination_path=folder, destination_name=name,
                                    automated=True, save=True, replace_existing=True))
    u.AssetToolsHelpers.get_asset_tools().import_asset_tasks([task])
    sound = u.load_asset(folder + '/' + name)
    assert task.imported_object_paths and abs(sound.duration - 1.6) < .01
    u.log(f'LAB_HEARTBEAT {sound.get_path_name()} {sound.duration:.3f}s')


if __name__ == '__main__':
    build()

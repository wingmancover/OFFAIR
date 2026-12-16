"""Original procedural stand-ins for analogue interference and a distant audience."""
import math
import random
import struct
import wave
import unreal as u
from build_region_recall import OUT,ROOT

RATE=24000


def write(name,samples):
    path=OUT/(name+'.wav')
    peak=max(map(abs,samples))
    with wave.open(str(path),'wb') as wav:
        wav.setparams((1,2,RATE,0,'NONE',''))
        wav.writeframes(struct.pack('<%dh'%len(samples),*(round(v*23100/peak) for v in samples)))
    task=u.AssetImportTask()
    task.set_editor_properties(dict(filename=str(path),destination_path=ROOT,destination_name=name,
                                    automated=True,save=True,replace_existing=True))
    u.AssetToolsHelpers.get_asset_tools().import_asset_tasks([task])
    assert task.imported_object_paths


def sounds():
    rng=random.Random(225)
    static=[]
    for i in range(int(.89*RATE)):
        t=i/RATE
        gate=min(1,t/.03)*math.exp(-4*t)
        comb=.43+.57*math.sin(t*127)**10
        static.append(gate*(rng.uniform(-1,1)*comb+.22*math.sin(6.283*t*(1310-1180*t))
                            +.24*math.sin(6.283*t*61)))
    write('S_Tuning',static)
    # A filtered stadium bed, overlapping rising and falling vowel calls, handclaps
    # and short, uneven balcony reflections. Gain follows the live shutter.
    sound=[0.]*(RATE*15)
    slow=mid=fast=0.
    for i in range(len(sound)):
        noise=rng.uniform(-1,1)
        slow+=.041*(noise-slow)
        mid+=.21*(noise-mid)
        fast+=.47*(noise-fast)
        sound[i]=1.4*(mid-slow)+.34*(fast-mid)+.27*slow
    for _ in range(520):
        start=rng.randrange(len(sound))
        length=rng.randrange(5900,39500)
        freq=rng.uniform(240,615)
        gain=rng.uniform(.025,.096)
        phase=rng.random()
        for j in range(0,min(len(sound)-start,length)):
            t=j/length
            phase+=math.tau*freq/RATE*(1.+t*(1.-t)*1.21-.11*t)
            sound[start+j]+=gain*math.sin(math.pi*t)**2*(math.sin(phase)+.36*math.sin(phase*2)+.17*math.sin(phase*3))
    for _ in range(4000):
        start=rng.randrange(len(sound))
        gain=.15+rng.random()**4
        for j in range(min(len(sound)-start,740)):
            sound[start+j]+=rng.uniform(-1,1)*gain*math.exp(-j/140)
    for i in range(4211,len(sound)):
        sound[i]+=.21*sound[i-4211]+.13*sound[i-2423]
    write('S_Gallery',sound)

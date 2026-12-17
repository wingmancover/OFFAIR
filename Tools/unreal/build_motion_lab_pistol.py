"""Build only two original Motion Lab assets. No map or Blueprint writes."""
import math
from pathlib import Path
import random
import struct
import sys
import wave

import unreal as u

sys.path.insert(0, str(Path(__file__).parent))
from build_motion_lab_token import SLOTS, save_lab_mesh

FOLDER = '/Game/OFFAIR/MotionLab'


def build_hush():
    # Solid, graphic view prop with an OFFAIR test-card motif, in the hand socket frame.
    faces = {slot: [] for slot in SLOTS}

    def connect(color, a, b):
        faces[color].extend((a[i-1], a[i], b[i], b[i-1]) for i in range(len(a)))
        faces[color].extend((a[::-1], b))

    def panel(color, center, span, bevel=.16, slant=0):
        x,y,z = center
        a,b,c = [n*.5 for n in span]
        d = min(b*.8,c*.8,bevel)
        def edge(t):
            return [(t+slant*j,i+y,j+z) for i,j in (
                (b,c-d),(b-d,c),(-b+d,c),(-b,c-d),(-b,-c+d),(-b+d,-c),(b-d,-c),(b,-c+d))]
        connect(color,edge(x-a),edge(x+a))

    def disc(color, x, end, z, r, tip=None, y=0):
        def loop(t, radius):
            return [(t, y+radius*math.cos(i*math.tau/24), z+radius*math.sin(i*math.tau/24))
                    for i in range(24)]
        connect(color,loop(x,r),loop(end,tip if tip is not None else r))

    panel('seam',(-.4,0,-.2),(3.65,2.45,11.7),.65,.145)
    panel('metal',(-1.16,0,-5.56),(4,2.9,1.55),.37,.1)
    panel('amber',(-1.3,0,-6.2),(4.04,2.95,.27))
    panel('metal',(4,0,4.3),(13,3.38,2.9),.48)
    panel('seam',(4.8,0,6.18),(16.4,3.72,3.65),.72)
    panel('ivory',(4.5,0,6.39),(14.8,4.04,3.65),.8)
    panel('metal',(4.6,0,8.06),(14.6,2.14,.55))
    panel('seam',(3,0,8.34),(8.3,1.38,.10))
    panel('cyan',(3,0,8.41),(6.4,.23,.07))
    for s in (-1,1):
        panel('metal',(1.7,s*2.03,6.46),(8.45,.10,1.62),.06,.32)
        panel('cyan',(2.36,s*2.10,6.12),(5.85,.065,.17))
        for k in range(3):
            panel('ivory',(-1.64+.53*k,s*2.11,6.61),(.26,.07,.7),.04,.32)
        panel('amber',(9.2,s*2.04,6.4),(2.9,.1,.54),.05,.22)
        panel('metal',(-2.2,s*1.26,8.42),(1.35,.57,.92))
        panel('cyan',(-2.89,s*1.26,8.6),(.08,.36,.29))
        panel('seam',(5.2,s*1.1,2.4),(2.12,.52,2.35),.14,.25)
        panel('metal',(3.4,s*1.1,1.24),(4.34,.46,.58))
    panel('amber',(-3.44,0,6.54),(.27,3.33,2.95),.52)
    panel('seam',(-3.64,0,6.51),(.27,2.83,2.51),.47)
    # Rear broadcast tally and a row of signal bars.
    disc('metal',-3.92,-3.76,6.56,1.11,1.18)
    disc('cyan',-3.97,-3.9,6.56,.81)
    disc('seam',-4,-3.95,6.56,.56)
    disc('ivory',-4.02,-3.98,6.56,.22)
    panel('seam',(11,0,8.41),(.8,.45,.88))
    panel('amber',(10.52,0,8.69),(.2,.28,.31))
    # Continuous stylised dark silhouette and luminous bands.
    disc('metal',11.9,13.5,6.15,2.02,1.5)
    disc('amber',13.45,14.35,6.15,1.71)
    disc('seam',14.32,25.6,6.15,1.76)
    disc('metal',14.36,15.15,6.15,1.99)
    disc('metal',15.3,22.8,6.15,1.84)
    for k in range(3):
        disc('seam',16+k*.52,16.19+k*.52,6.15,1.89)
    disc('cyan',22.85,23.12,6.15,1.83)
    disc('metal',23.25,25.52,6.15,1.83,1.67)
    disc('amber',25.58,25.7,6.15,1.32)
    disc('seam',25.71,25.75,6.15,1.02)
    save_lab_mesh(FOLDER+'/SM_LabHush',faces)


def build_cue():
    # A short, damped electronic pop and a quieter second click.
    name = 'S_LabHush'
    path = Path(__file__).resolve().parents[2]/'Saved/LabPistolBuild'/(name+'.wav')
    path.parent.mkdir(parents=True,exist_ok=True)
    rate = 48000
    rng = random.Random(31)
    samples = bytearray()
    noise = 0
    for i in range(round(.24*rate)):
        t = i/rate
        noise += .31*(rng.uniform(-1,1)-noise)
        thud = .64*math.sin(math.tau*(108*t+3.6*(1-math.exp(-98*t))))*math.exp(-29*t)
        air = noise*.58*math.exp(-42*t)
        tick = .22*noise*math.exp(-90*abs(t-.058))
        fade = min(1,t/.001,(.24-t)/.022)
        samples.extend(struct.pack('<h',round(29000*fade*(thud+air+tick))))
    with wave.open(str(path),'wb') as stream:
        stream.setparams((1,2,rate,0,'NONE','not compressed'))
        stream.writeframes(samples)
    task = u.AssetImportTask()
    task.set_editor_properties(dict(filename=str(path),destination_path=FOLDER,destination_name=name,
                                    automated=True,save=True,replace_existing=True))
    u.AssetToolsHelpers.get_asset_tools().import_asset_tasks([task])
    sound = u.load_asset(FOLDER+'/'+name)
    assert task.imported_object_paths and abs(sound.duration-.24)<.01
    u.log(f'LAB_HUSH_CUE {sound.get_path_name()} {sound.duration:.3f}s')


if __name__ == '__main__':
    build_hush()
    build_cue()

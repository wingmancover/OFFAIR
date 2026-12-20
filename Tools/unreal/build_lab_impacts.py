"""Generate and import the Motion Lab's short, dry fist contacts. No map edits."""
import math
from pathlib import Path
import random
import struct
import wave

import unreal as u


RATE = 48000
# Body resonance, decay, transient level, cloth cutoff and reflection mix.
CONTACTS = {
    'S_LabJab': (108, .048, .95, .52, .16),
    'S_LabUppercut': (67, .084, .77, .36, .26),
    'S_LabBlock': (135, .056, .59, .18, .11),
}


def contact(base, decay, attack, cutoff, reflection):
    rng = random.Random(base)
    samples = []
    cloth = meat = air = 0.
    for i in range(round(RATE*decay*6)):
        t = i / RATE
        noise = rng.uniform(-1., 1.)
        cloth += cutoff*(noise-cloth)
        meat += .075*(cloth-meat)
        air += .018*(meat-air)
        phase = math.tau*(base*t + 1.13*(1-math.exp(-t/.009)))
        # Slap, then compression of the glove and a short, descending chest resonance.
        snap = (cloth-meat)*attack*3.2*math.exp(-t/.009)
        thud = (meat-air)*3.7*math.exp(-t/(decay*.62))
        low = math.sin(phase)+.44*math.sin(phase*1.77+.3)+.20*math.sin(phase*3.12)
        body = low*(1-math.exp(-t/.0025))*math.exp(-t/decay)
        samples.append((snap+thud+body)*(1-math.exp(-t/.00032)))
    dry = samples.copy()
    for delay, gain in ((.012, .78), (.027, -.65), (.044, .52), (.081, .34)):
        start = round(delay*RATE)
        for i in range(start,len(samples)):
            samples[i] += reflection*gain*dry[i-start]
    samples = [math.tanh(v*.86)*min(1.,(len(samples)-1-i)/480) for i,v in enumerate(samples)]
    scale = 28400/max(map(abs,samples))
    return b''.join(struct.pack('<h',round(x*scale)) for x in samples)


def jab_layer(crack):
    """Brief rushing cloth on release, or two close slaps over the existing low thud."""
    rng = random.Random(804 if crack else 803)
    count = int(RATE*(.18 if crack else .122))
    samples = []
    fast = slow = body = 0.
    for i in range(count):
        t = i/RATE
        x = rng.uniform(-1,1)
        fast += (.72 if crack else .12+.22*t/.122)*(x-fast)
        slow += .09*(x-slow)
        body += .033*(x-body)
        if crack:
            def tap(delay,decay):
                age = max(0,t-delay)
                return (1-math.exp(-age/.00046))*math.exp(-age/decay)
            attack = tap(0,.010)+.65*tap(.012,.017)+.19*tap(.038,.022)
            leather = math.sin(math.tau*(325*t+.9*(1-math.exp(-t/.007))))
            value = (fast-slow)*attack + (1.8*(slow-body)+.34*leather)*tap(.003,.026)
        else:
            value = (1.55*(slow-body)+.5*(fast-slow))*math.exp(-((t-.070)/.029)**2)
        samples.append(math.tanh(2.1*value)*min(1.,i/12,(count-1-i)/350))
    scale = 28100/max(map(abs,samples))
    return b''.join(struct.pack('<h',round(x*scale)) for x in samples)


def guard_sound(kind, duration, seed):
    """Dry transients and a short inharmonic metal tail, no external samples."""
    rng=random.Random(seed)
    count=int(RATE*duration)
    samples=[]
    low=mid=high=0.
    for i in range(count):
        t=i/RATE
        noise=rng.uniform(-1,1)
        low+=.034*(noise-low)
        mid+=.24*(noise-mid)
        high+=.78*(noise-high)
        def sine(phase):
            return math.sin(math.tau*phase)
        if kind=='Clash':
            # A steel attack, a smaller catch and two close resonances that beat.
            v=(high-mid)*2.9*math.exp(-t/.012)
            v+=sum(g*sine(f*t)*math.exp(-t/d) for f,g,d in (
                (488,.34,.073),(1141,.28,.166),(1154,.21,.139),
                (2082,.21,.083),(3307,.13,.069),(5617,.07,.041)))
            if t>.026:
                v+=(mid-low)*.67*math.exp(-(t-.026)/.018)
        elif kind=='Slip':
            # Air cuts past the ear and falls in pitch as the fist recedes.
            w=math.exp(-((t-.058)/.048)**2)
            v=(low*3.6+(mid-low)*.65+(high-mid)*.15)*w
            v+=.22*sine(287*t-560*t*t)*math.exp(-((t-.081)/.055)**2)
        else:
            # Two ratchet clicks under a rising motor before a heavy commitment.
            v=(high-low)*.74*(math.exp(-t/.012)+.7*math.exp(-abs(t-.063)/.009))
            v+=(.26*sine(196*t+390*t*t)+.10*sine(416*t+810*t*t)+.75*low)*math.sin(math.pi*i/count)**2
        samples.append(math.tanh(v)*min(1,i/16,(count-i-1)/900))
    scale=27200/max(map(abs,samples))
    return b''.join(struct.pack('<h',round(v*scale)) for v in samples)


def build(jab_layers_only=False):
    sounds = {'S_LabJabAir':jab_layer(False), 'S_LabJabCrack':jab_layer(True)}
    if not jab_layers_only:
        sounds.update({name:contact(*shape) for name,shape in CONTACTS.items()})
    import_sounds(sounds)


def import_sounds(sounds):
    folder = '/Game/OFFAIR/MotionLab'
    out = Path(__file__).resolve().parents[2]/'Saved/LabImpacts'
    out.mkdir(parents=True,exist_ok=True)
    for name, data in sounds.items():
        path = out/(name+'.wav')
        with wave.open(str(path),'wb') as stream:
            stream.setparams((1,2,RATE,0,'NONE','not compressed'))
            stream.writeframes(data)
        task = u.AssetImportTask()
        task.set_editor_properties(dict(filename=str(path),destination_path=folder,destination_name=name,
                                        automated=True,save=True,replace_existing=True))
        u.AssetToolsHelpers.get_asset_tools().import_asset_tasks([task])
        sound = u.load_asset(folder+'/'+name)
        assert task.imported_object_paths and abs(sound.duration-len(data)/(2*RATE))<.01
        u.log(f'LAB_IMPACT {sound.get_path_name()} {sound.duration:.3f}s')


if __name__=='__main__':
    if '-LabGuardAudio' in u.SystemLibrary.get_command_line():
        import_sounds({'S_LabGuard'+k:guard_sound(k,d,seed) for k,d,seed in
                       [('Clash',.58,951),('Slip',.24,952),('Servo',.31,953)]})
    else:
        build()

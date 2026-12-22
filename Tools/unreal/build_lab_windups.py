"""UE Python. Only bake the Motion Lab wind-ups and their three original sound layers."""
import math
from pathlib import Path
import random
import re
import struct
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from build_lab_flows import plans, LEFT, BONES, flow_name
from build_lab_guard_strikes import FOLDER, FPS, V, pose, world, ramp, plant, write_clip
from build_lab_knee_buckle import axis
from build_lab_impacts import import_sounds, RATE


def sound(kind):
    # Independent release transient so interrupting the wind-up cannot fire it.
    blue=kind=='Charge'
    burst=kind=='Snap'
    duration=.175 if burst else .59 if blue else .74
    count=round(RATE*duration)
    rng=random.Random(480)
    data=[]
    low=mid=phase=0.
    def wave(cycles):
        return math.sin(math.tau*cycles)
    for i in range(count):
        t=i/RATE
        x=i/count
        n=rng.uniform(-1,1)
        low+=.043*(n-low)
        mid+=.34*(n-mid)
        if burst:
            s=.85*wave(158*t-333*t*t)*math.exp(-t/.057)
            s+=.37*wave(378*t)*math.exp(-t/.031)
            s+=(2.8*low+.7*mid)*math.exp(-t/.035)
        else:
            phase+=((438+724*x*x) if blue else (63+38*x))/RATE
            whirr=wave(phase+.042*wave(phase*3.1))
            ratchet=(.5+.5*wave(11*t+10*t*x))**8
            if blue:
                s=.38*whirr+.19*wave(phase*2.007)+.08*wave(phase*3.94)
                s+=(mid-low)*(.32+ratchet*.44)
            else:
                s=.68*whirr+.31*wave(phase*2.01)+.15*wave(phase*3.07)
                s+=low*(1.15+ratchet*1.25)+mid*.13*ratchet
            s*=(.20+.80*x**1.6)*ramp(t,0,.026)
        data.append(math.tanh(s)*min(1,i/40,(count-i-1)/550))
    peak=max(map(abs,data))
    return b''.join(struct.pack('<h',round(x*25900/peak)) for x in data)


def draw_back(curves,p,move,red,w):
    # In Manny space +Y is forward. Preserve both original ankle paths, except
    # for the airborne striking leg. Twist progressively up the spine.
    kick=move in ('FrontKick','Wheel','Knee','PlantedHeel')
    sign=-1 if move in LEFT else 1
    if move=='Press':
        sign=0
    shift=V(0,-10 if red else -4,-11 if red else -3)*w
    if kick:
        shift=shift*.65
    curves['pelvis'][0][-1]+=shift
    yaw=(.33 if red else .24)*sign*w
    lean=(.115 if red else .054)*w
    for j,b in enumerate(BONES[2:],1):
        q=world(p,b).rotation
        delta=axis(0,0,1,yaw/5)*axis(1,0,0,lean/5)
        curves[b][1][-1]=curves[b][1][-1]*q.inversed()*delta*q
    neck=world(p,'neck_01').rotation
    curves['neck_01'][1][-1]=curves['neck_01'][1][-1]*neck.inversed()*axis(0,0,1,-yaw*.76)*neck
    for side in 'lr':
        def chain(parts):
            return [b+'_'+side for b in parts]
        if not (kick and side=='r'):
            leg=['root','pelvis']+chain(('thigh','calf','foot'))
            shoe=world(p,leg[-1])
            # Retain the bend plane of the original step.
            pole=world(p,leg[-2]).translation-world(p,leg[-3]).translation
            plant(curves,leg,shoe.translation,pole,1,shoe.rotation)
        if not kick and (sign==0 or (side=='l')==(sign<0)):
            arm=BONES+chain(('clavicle','upperarm','lowerarm','hand'))
            wrist=world(p,arm[-1]).translation
            elbow=world(p,arm[-2]).translation
            pole=elbow-world(p,arm[-3]).translation
            target=wrist+V(-sign*4,-17 if red else -11,7 if red else 2)*w
            plant(curves,arm,target,pole,w)


def build():
    # Use identical keys at the cut points, after the previous strike has
    # blended out. No modification of any of the 18 source sequences.
    header=(Path(__file__).resolve().parents[2]/'Script/OFFAIR/MotionLabChains.cs').read_text('utf8')
    moves=re.findall(r'\w+',re.search(r'enum GuardMove\s*{([^}]+)}',header).group(1))
    sources={}
    for route in plans():
        clip=u.load_asset(FOLDER+'/'+flow_name(route))
        assert clip
        for j,m in enumerate(route):
            sources.setdefault(m,(clip,j))
    assert set(sources)==set(moves)
    ready=pose(clip,0)
    curves={str(b):([],[],[]) for b in ready.get_bone_names()
            if not str(b).startswith(('ik_', 'VB ', 'weapon_', 'interaction', 'center_of_mass'))}
    # 24 frames per slot. 0..12 draw back, 12..20 release, 4 padding keys
    # isolate the adjacent moves from interpolation and 30 Hz compression.
    for move in moves:
        source,beat=sources[move]
        seq=[pose(source,beat+f/FPS) for f in range(28,37)]
        for red in (False,True):
            for f in range(24):
                p=seq[max(0,min(8,f-12))]
                for bone,(ps,rs,ss) in curves.items():
                    tr=p.get_bone_pose(bone)
                    ps.append(tr.translation)
                    rs.append(tr.rotation)
                    ss.append(tr.scale3d)
                w=ramp(f,0,12)-ramp(f,12,20)
                if w>0:
                    draw_back(curves,p,move,red,w)
    for track in curves.values():
        for data in track:
            data.append(data[-1])
    anim=write_clip('AS_LabWindups',clip,curves,len(moves)*48)
    for i,move in enumerate(moves):
        src,j=sources[move]
        for red in (False,True):
            start=(i*48+24*red)/FPS
            for frame,original in [(0,28),(20,36)]:
                a,b=pose(anim,start+frame/FPS),pose(src,j+original/FPS)
                for joint in ('pelvis','hand_l','hand_r','foot_l','foot_r'):
                    assert (world(a,joint).translation-world(b,joint).translation).length()<1,(move,joint)
            a,b=pose(anim,start),pose(anim,start+.2)
            assert abs(world(b,'foot_l').translation.z-world(a,'foot_l').translation.z)<1
            assert world(b,'pelvis').translation.z<world(a,'pelvis').translation.z-1
    assert u.EditorAssetLibrary.save_loaded_asset(anim,False)
    import_sounds({'S_LabGuard'+name:sound(name) for name in ('Charge','Load','Snap')})
    u.log('LAB_WINDUPS_READY '+str(len(moves)*2))


if __name__=='__main__':
    build()

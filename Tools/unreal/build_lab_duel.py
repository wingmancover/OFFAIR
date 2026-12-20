"""Motion Lab only. Author short planted steps, feint and defence on the guard rig.

One step cycle per 44 cm. X is Manny's left, Y is forward. Keep the feet on
the deck while the actor advances. All clips meet the same raised guard.
"""
from pathlib import Path
import math
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).resolve().parent))
from build_lab_guard_strikes import V, FPS, pose, world, plant, ramp, write_clip
from build_lab_knee_buckle import axis

STEPS={'In':(0,1),'Out':(0,-1),'Left':(1,0),'Right':(-1,0)}
SPINE=['root','pelvis']+['spine_0'+str(i) for i in range(1,6)]


def tracks(ready,name,bones):
    src={b:ready.get_bone_pose(b) for b in bones}
    ref={b:world(ready,b) for b in bones}
    keys={b:([],[],[]) for b in bones}
    x,y=STEPS.get(name,(0,0))
    for f in range(FPS+1):
        t=f/FPS
        for b,(ps,qs,ss) in keys.items():
            ps.append(src[b].translation)
            qs.append(src[b].rotation)
            ss.append(src[b].scale3d)
        sway=math.sin(math.tau*t)
        beat=math.sin(math.pi*t)**2
        brace=ramp(t,0,.42) if name=='Brace' else 1 if name=='Catch' else 0
        catch=(ramp(t,0,.18)-ramp(t,.24,.92)) if name=='Catch' else 0
        feint=(ramp(t,.20,.47)-ramp(t,.49,.94)) if name=='Feint' else 0
        wind=(ramp(t,0,.17)-ramp(t,.17,.36)) if name=='Feint' else 0
        step=name in STEPS
        shift=V((-3 if x+y>0 else 3)*sway if step else 1.7*sway,
                8*feint-4*wind-4*catch, -3*brace-3*catch-(3*sway*sway if step else beat))
        keys['pelvis'][0][-1]=src['pelvis'].translation+shift
        twist=axis(0,0,1,.34*feint-.14*wind+.055*sway)
        lean=axis(1,0,0,-.06*brace+.14*catch-.14*feint)
        chest=ref['pelvis'].rotation
        keys['spine_01'][1][-1]=chest.inversed()*twist*lean*chest*src['spine_01'].rotation
        for side,d in (('l',1),('r',-1)):
            foot=ref['foot_'+side]
            target=foot.translation
            if step:
                first=(x+y)*d>0
                stride=ramp(t,0,.54) if first else ramp(t,.46,1)
                target=target+V(x,y,0)*(44*(stride-t))+V(0,0,7*math.sin(math.pi*stride))
            leg=['root','pelvis','thigh_'+side,'calf_'+side,'foot_'+side]
            plant(keys,leg,target,V(d*.27,1,0),1,foot.rotation)
            arm=SPINE+[b+'_'+side for b in ('clavicle','upperarm','lowerarm','hand')]
            wrist=V(13,37,133) if side=='l' else V(-24,22,139)
            guard=V(d*10,34+d*3-7*catch,154-5*catch)
            target=wrist+(guard-wrist)*brace+shift
            if side=='l':
                target=target+V(-6*feint,17*feint-4*wind,9*feint)
            else:
                target=target+V(-4*feint,-10*feint,3*feint)
            plant(keys,arm,target,V(d*.56,-.12,-1))
    return keys


def build():
    source=u.load_asset('/Game/Characters/Mannequins/Anims/Unarmed/Attack/MM_Attack_01')
    ready=pose(source,0)
    bones=[str(n) for n in ready.get_bone_names()
           if not str(n).startswith(('ik_', 'VB ', 'weapon_', 'interaction', 'center_of_mass'))]
    for name in [*STEPS,'Ready','Feint','Brace','Catch']:
        clip=write_clip('AS_LabDuel'+name,source,tracks(ready,name,bones),FPS)
        lowest=100
        peak=0
        prev={}
        for f in range(FPS+1):
            p=pose(clip,f/FPS)
            for limb in ('hand','lowerarm','upperarm','foot','ball','calf','thigh'):
                for side in 'lr':
                    b=limb+'_'+side
                    tr=world(p,b)
                    if limb in ('foot','ball'):
                        lowest=min(lowest,tr.translation.z)
                    q=tr.rotation
                    if b in prev:
                        r=prev[b]
                        dot=abs(q.x*r.x+q.y*r.y+q.z*r.z+q.w*r.w)
                        peak=max(peak,2*math.degrees(math.acos(min(1,dot))))
                    prev[b]=q
        u.log(f'LAB_DUEL {name} floor {lowest:.2f} angle {peak:.2f}')
        assert lowest>-.25 and peak<36
        assert u.EditorAssetLibrary.save_loaded_asset(clip,False)


if __name__=='__main__':
    build()

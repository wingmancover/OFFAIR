"""Check environment framing and walk the open gate in an offscreen Windows PIE session."""
import sys
from pathlib import Path
import unreal as u
sys.path.insert(0,str(Path(__file__).parent))
import validate_region_puzzle as q

q.OUT=Path(__file__).resolve().parents[2]/'Saved/WatchingEye'


def run():
    assert q.L.load_level('/Game/OFFAIR/Levels/Lvl_TwoRoom_Blockout')
    q.L.editor_request_begin_play()
    yield 3
    q.setup()
    yield from q.until(lambda:q.prop('Initialized') or q.prop('FailureText'))
    q.check('Director initialized',q.prop('Initialized'),q.prop('FailureText'))
    art=[a for a in q.actors.values() if a.actor_has_tag('OFFAIR_ART_WATCHING_EYE')]
    q.check('Cosmetic meshes nonblocking',len(art)>15 and all(not a.get_actor_enable_collision() for a in art),len(art))
    for name,xy,target in [
        ('stage',(410,1800),(4800,1800,331)),
        ('eye',(2140,1770),(4660,1800,728)),
        ('ceiling',(2050,1840),(2800,1090,2400)),
        ('security',(2820,1600),(3050,50,310)),
        ('observer',(6990,4230),(7550,4840,322)),
        ('overlook',(10500,4400),(19450,4620,460))]:
        q.pos(*xy)
        yield .3
        q.look(u.Vector(*target))
        yield from q.shot(name)
    yield from q.confirm_ground_note()
    yield from q.wait_for_control()
    yield from q.teaching()
    q.pos(4200,1800)
    yield .25
    for x,y in ((5070,1800),(6000,1800),(6000,2650),(6000,3200),(6150,3650)):
        q.look(u.Vector(x,y,165))
        end=u.GameplayStatics.get_time_seconds(q.w)+5
        while u.GameplayStatics.get_time_seconds(q.w)<end:
            delta=u.Vector(x,y,100)-q.p.get_actor_location()
            delta.z=0
            if delta.length()<65:
                break
            q.p.add_movement_input(delta.normal(),1,False)
            yield 0
        q.check('Walked to '+str((x,y)),delta.length()<65,str(q.p.get_actor_location()))
        if (x,y)==(5070,1800):
            q.look(u.Vector(6300,1980,258))
            yield from q.shot('walkway')
        if (x,y)==(6000,3200):
            q.look(u.Vector(6690,4050,234))
            yield from q.shot('lab')


q.run=run
if __name__=='__main__':
    q.start()

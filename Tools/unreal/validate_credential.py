"""Rendered PIE regression for the crew pass and close inspection of the B stand."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0,str(Path(__file__).parent))
import validate_rehearsal as art
import validate_region_puzzle as q
import validate_security_override as retry

q.OUT=Path(__file__).resolve().parents[2]/'Saved/Credential'


def drop(where,y):
    yield from q.interact(q.actors['OA_G2_Weapon'],(1270,1200))
    guards=q.guards()
    q.check(where+' regular route',len(guards)==2)
    for a in guards:
        q.freeze(a)
    art.shell('G2',where)
    q.pos(3450,y)
    yield .45
    for i,a in enumerate(guards):
        a.set_actor_location(u.Vector(4000,y-200*(1-i),100),False,True)
        yield .25
        for _ in range(6):
            if a.get_editor_property('Current HP')<=0:break
            yield from q.fire(a)
        if a.get_editor_property('Current HP')>0:
            yield from q.shot('fixture-'+where)
        q.check(where+' actual encounter '+str(i),a.get_editor_property('Current HP')<=0,
                [str(q.p.get_actor_location()),str(a.get_actor_location()),a.get_editor_property('Current HP')])
    yield from q.until(lambda:q.prop('CardDropped'),2)
    card=q.actors['OA_CameraAccessCard']
    glow=card.get_components_by_class(u.PointLightComponent)
    q.check(where+' one pool of light',len(glow)==1 and glow[0].is_visible())
    q.check(where+' readable material and sound',
            card.static_mesh_component.get_material(0).get_name()=='M_F_CrewBadge' and
            q.prop('CardDropSound').get_name()=='S_CredentialDrop')
    cp=card.get_actor_location()
    q.pos(2470,y)
    yield .4
    q.look(card)
    yield from q.shot(where+'-far')
    heights=[]
    light=[]
    for _ in range(18):
        heights.append(card.get_actor_location().z)
        light.append(glow[0].get_editor_property('intensity'))
        yield .16
    q.check(where+' limited vertical movement',5<max(heights)-min(heights)<7.1,[min(heights),max(heights)])
    q.check(where+' breathing light',10<min(light)<14 and 16<max(light)<20,[min(light),max(light)])
    q.pos(cp.x-195,cp.y)
    yield .4
    q.look(card)
    yield from q.shot(where+'-near')
    q.check(where+' pickup focus', 'Pick up camera access card' in q.prop('PromptText'))
    return glow[0]


def run():
    assert q.L.load_level('/Game/OFFAIR/Levels/Lvl_TwoRoom_Blockout')
    q.L.editor_request_begin_play()
    yield 3
    q.setup()
    yield from q.until(lambda:q.prop('Initialized'))
    yield from q.confirm_ground_note()
    yield from q.wait_for_control()
    corner=yield from drop('shadow',3030)
    yield from retry.die()
    card=q.actors['OA_CameraAccessCard']
    q.check('Unclaimed drop resets without granting card',not q.prop('HasAccessCard')
            and not q.prop('CardDropped') and card.get_editor_property('hidden') and not corner.is_visible())
    light=yield from drop('aisle',1720)
    yield .45
    yield from retry.tap('E')
    q.check('Pickup retires cue and hands off to C1',q.prop('CardCollected') and
            q.prop('CameraOutlineVisible') and card.get_editor_property('hidden') and not light.is_visible())
    yield from retry.die()
    q.check('Earned card stays, ground cues do not',q.prop('HasAccessCard') and
            not q.prop('CardDropped') and not light.is_visible() and card.get_editor_property('hidden'))
    yield from retry.connect_from_a()
    q.input_down('E',True)
    yield from q.until(lambda:q.prop('SecurityDisabled'),4)
    q.input_down('E',False)
    yield .3
    yield from retry.tap('Q')
    yield from q.wait_for_control()
    yield from q.interact(q.actors['OA_G1_Weapon'],(1270,2400))
    art.shell('G1','Amber')
    yield from q.interact(q.actors['OA_C1_Housing'],(4000,2350))
    yield from q.unlock_lab()
    yield from retry.tap('Q')
    yield from q.tiles(457)
    yield from q.press_submit()
    q.check('Board opens D2',q.prop('PuzzleSolved'))
    yield from art.pose('approach',(8570,4400),(9170,4650,137))
    center,extent=q.actors['OA_MemoryB_Stem'].get_actor_bounds(False)
    q.check('Support clears bevel',center.z+extent.z<93,center.z+extent.z)
    for name,x in [('left',9120),('front',9200),('right',9280)]:
        yield from art.pose('base-'+name,(x,4520),(9200,4623,102))
    yield from q.interact(q.actors['OA_MemoryB_Case'],(9200,4400))
    q.check('Save B',q.prop('CheckpointSaved') and not q.prop('DebugPrepared'))
    yield from retry.die()
    art.shell('G1','After B')
    q.check('Saved card no longer emits light',q.prop('HasAccessCard') and not light.is_visible())


if __name__=='__main__':
    q.run=run
    q.start()

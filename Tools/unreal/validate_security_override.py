"""PIE regression for retained credentials, C1 and direct-to-B progression."""
import sys
from pathlib import Path
import unreal as u

sys.path.insert(0, str(Path(__file__).parent))
import validate_region_puzzle as q

q.OUT = Path(__file__).resolve().parents[2] / 'Saved/SecurityOverride'


def tap(key):
    q.input_down(key, True)
    yield .08
    q.input_down(key, False)
    yield .18


def die():
    q.call('ApplyRegionDamage', 10000., q.prop('AttemptId'))
    yield from q.wait_for_control()
    yield .3


def connect_from_a():
    q.check('A returns unarmed, with card and active security',
            q.p.get_actor_location().x < 600 and q.prop('HasAccessCard')
            and not q.prop('HasGun') and not q.prop('SecurityDisabled')
            and not q.prop('CameraLearned') and not q.prop('SecurityCharge'))
    q.look(q.actors['OA_C1_Housing'])
    yield .4
    yield from tap('E')
    q.check('C1 accessible from A', q.prop('RemoteActive'), q.prop('PromptText'))
    yield .4
    q.aim_feed_at(q.actors['OA_C1_Camera'], q.prop('SecurityPanel'))
    yield .3
    q.check('Relay is in sight', q.prop('SecurityInSight'))


def run():
    assert q.L.load_level('/Game/OFFAIR/Levels/Lvl_TwoRoom_Blockout')
    q.L.editor_request_begin_play()
    yield 3
    q.setup()
    yield from q.confirm_ground_note()
    yield from q.wait_for_control()
    yield from tap('Tab')
    q.check('Can reread after first return', q.prop('RecordsOpen') and q.prop('RedNoteRead'))
    yield from tap('Tab')
    yield from q.interact(q.actors['OA_G1_Weapon'], (1270,2400))
    q.check('Armed amber encounter',len(q.guards())==10 and q.prop('ChosenWeapon')==1)
    yield from die()
    q.check('Death before card clears the encounter',not q.prop('HasGun') and not q.prop('HasAccessCard')
            and not q.guards() and not q.prop('SecurityDisabled'))
    yield from q.teaching()
    yield from q.tiles(48)
    q.check('Both middle tiles respond',q.prop('PuzzleMask')==48)
    yield from q.tiles(16)
    q.check('Repeat toggles only the center',q.prop('PuzzleMask')==32)
    yield from q.interact(q.actors['OA_PuzzleClearButton'],(6150,3430))
    q.check('Clear preserves the attempt',q.prop('PuzzleMask')==0 and not q.prop('PuzzleSubmitting'))
    previous=q.prop('AttemptId')
    yield from q.tiles(151)
    yield from q.press_submit()
    yield from q.until(lambda: q.prop('AttemptId') == previous+1)
    yield from q.wait_for_control()
    q.check('Card persists and board resets',q.prop('CardCollected') and not q.prop('PuzzleMask')
            and not q.prop('CameraLearned') and q.prop('PassRevealed'))
    yield from connect_from_a()
    q.input_down('E', True)
    yield .8
    q.input_down('E', False)
    yield .2
    q.check('Short hold cancels', not q.prop('SecurityCharge') and not q.prop('OverrideLearned'))
    yield from q.shot('armed')
    # Let the high-res capture finish flushing before timing the next input.
    yield .6
    start = u.GameplayStatics.get_time_seconds(q.w)
    q.input_down('E', True)
    yield from q.until(lambda: q.prop('SecurityDisabled'), 4)
    duration = u.GameplayStatics.get_time_seconds(q.w) - start
    q.input_down('E', False)
    q.check('First override takes three seconds', 2.95 <= duration <= 3.3, duration)
    yield from q.shot('offline')
    q.aim_feed_at(q.actors['OA_C1_Camera'], q.actors['OA_TutorialGate'])
    yield .3
    q.input_down('E', True)
    yield 3.3
    q.input_down('E', False)
    q.check('No gun cannot open D1', q.prop('DoorInSight') and not q.prop('DoorOpening')
            and not q.prop('CameraLearned') and q.actors['OA_TutorialGate'].get_actor_enable_collision())
    yield from tap('Q')
    yield from q.wait_for_control()
    yield from q.interact(q.actors['OA_G1_Weapon'], (1270,2400))
    q.check('Amber bypass', q.prop('HasGun') and not q.guards() and not q.prop('CardDropped'))
    item=q.p.get_editor_property('Current Weapon')
    shell=[m for m in item.get_components_by_class(u.StaticMeshComponent)
           if m.static_mesh==q.actors['OA_G1_Weapon'].static_mesh_component.static_mesh]
    q.check('Amber cosmetic is private to the player',item.get_owner()==q.p and len(shell)==1
            and shell[0].is_visible() and shell[0].get_editor_property('only_owner_see'))
    yield from q.shot('amber-owner')
    yield from q.interact(q.actors['OA_C1_Housing'], (4000,2350))
    yield from q.unlock_lab()
    yield from tap('Q')
    q.pos(6100,3800)
    yield .3
    q.check('T failure remembered', 'His reference' in q.prop('ThoughtText'), q.prop('ThoughtText'))
    previous=q.prop('AttemptId')
    yield from q.press_submit()
    yield from q.until(lambda: q.prop('AttemptId') == previous+1)
    yield from q.wait_for_control()
    yield from connect_from_a()
    yield from tap('E')
    q.check('Next override accepts a tap', q.prop('OverrideLearned') and q.prop('SecurityDisabled'))
    yield from tap('Q')
    yield from q.interact(q.actors['OA_G2_Weapon'], (1270,1200))
    q.check('Cyan bypass', q.prop('HasGun') and not q.guards() and not q.prop('CardDropped'))
    yield from q.interact(q.actors['OA_C1_Housing'], (4000,2350))
    yield from q.unlock_lab()
    yield from tap('Q')
    q.pos(6100,3800)
    yield .3
    q.check('Empty failure not attributed to host', 'My last answer' in q.prop('ThoughtText'), q.prop('ThoughtText'))
    yield from q.tiles(457)
    yield from q.press_submit()
    yield from q.interact(q.actors['OA_MemoryB_Case'], (9200,4400))
    q.check('Bypass route saves B', q.prop('CheckpointSaved') and not q.prop('DebugPrepared'))
    yield from die()
    q.check('B keeps loadout and completed area', q.p.get_actor_location().x > 9000 and q.prop('HasGun')
            and q.prop('HasAccessCard') and q.prop('SecurityDisabled') and q.prop('PuzzleSolved'))


q.run = run
if __name__ == '__main__':
    q.start()

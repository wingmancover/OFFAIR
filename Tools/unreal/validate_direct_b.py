"""PIE: earn the card and save B before any further deaths."""
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent))
import validate_region_puzzle as q

q.OUT = Path(__file__).resolve().parents[2] / 'Saved/DirectB'


def run():
    assert q.L.load_level('/Game/OFFAIR/Levels/Lvl_TwoRoom_Blockout')
    q.L.editor_request_begin_play()
    yield 3
    q.setup()
    yield from q.confirm_ground_note()
    yield from q.wait_for_control()
    yield from q.teaching()
    yield from q.interact(q.actors['OA_C2_Housing'], (7100, 4100))
    yield .6
    q.aim_feed_at(q.actors['OA_C2_Camera'], q.actors['OA_POI_T'].get_actor_location())
    yield 1
    q.check('Found L on first visit', q.prop('PatternObserved'))
    q.key('Q')
    yield .3
    yield from q.tiles(457)
    yield from q.press_submit()
    q.check('Solved before any retained-card retry', q.prop('DeathCount') == 1
            and q.prop('PuzzleSolved') and not q.prop('CheckpointSaved'))
    yield from q.interact(q.actors['OA_MemoryB_Case'], (9200, 4400))
    q.check('Saved B without bypass', q.prop('CheckpointSaved') and q.prop('CardCollected')
            and not q.prop('OverrideLearned') and not q.prop('DebugPrepared'))
    q.call('ApplyRegionDamage', 10000., q.prop('AttemptId'))
    yield from q.wait_for_control()
    yield .3
    q.check('First death with card restores B directly', q.prop('DeathCount') == 2
            and q.p.get_actor_location().x > 9000 and q.prop('HasAccessCard')
            and q.prop('HasGun') and len(q.p.get_editor_property('Owned Weapons')) == 1
            and q.prop('PuzzleSolved') and not q.prop('OverrideLearned')
            and not q.prop('FirstReturnActive') and not q.prop('RemoteActive'))


q.run = run
if __name__ == '__main__':
    q.start()

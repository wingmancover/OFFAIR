"""Add the C1 security relay and paired status signs to the existing teaching room."""
from pathlib import Path
import sys
import unreal as u

sys.path.insert(0, str(Path(__file__).parent))
import build_two_room_layout as layout


def build():
    assert layout.LEVELS.load_level(layout.MAP)
    actors = {a.get_actor_label(): a for a in layout.ACTORS.get_all_level_actors()}
    director = actors['OA_RegionLoopDirector']
    assert director.get_editor_property('TutorialCamera') == actors['OA_C1_Camera']
    assert director.get_editor_property('AccessCard') == actors['OA_CameraAccessCard']
    for name in ('seam', 'metal', 'white', 'cyan', 'amber'):
        layout.MATS[name] = u.load_asset(layout.MAT_DIR + '/M_Lay_' + name)

    def part(name, pos, size, mat, solid=False):
        return actors.get('OA_' + name) or layout.box(name, pos, size, mat, solid, folder='POI_Props')

    def sign(name, label, z, size, color):
        return actors.get('OA_' + name) or layout.text(name, label, (3050, 56, z), 90, size, color)

    part('SecurityFrame', (3050, 28, 314), (548, 26, 214), 'metal')
    panel = part('SecurityPanel', (3050, 46, 314), (530, 12, 198), 'seam', True)
    sign('SecurityLabel', 'SECURITY', 350, 66, (244, 248, 255))
    on = [sign('SecurityArmed', 'ARMED', 265, 42, (255, 185, 72))]
    off = [sign('SecurityOffline', 'OFFLINE', 265, 42, (124, 247, 235))]
    for side in (-1, 1):
        location = (3050 + side * 238, 55, 314)
        on.append(part('SecurityLive' + str(side), location, (10, 4, 148), 'amber'))
        off.append(part('SecuritySafe' + str(side), location, (10, 4, 148), 'cyan'))
    for key in ('G1', 'G2'):
        pos = actors['OA_' + key + '_Plinth'].get_actor_location()
        light = (pos.x - 71, pos.y, 83)
        on.append(part(key + '_AlarmOn', light, (2, 110, 5), 'amber'))
        off.append(part(key + '_AlarmOff', light, (2, 110, 5), 'cyan'))
    for actor in off:
        actor.set_actor_hidden_in_game(True)
    director.set_editor_property('SecurityPanel', panel)
    director.set_editor_property('SecurityOnSigns', on)
    director.set_editor_property('SecurityOffSigns', off)
    assert layout.LEVELS.save_current_level()
    u.log('OFFAIR_SECURITY_PANEL_SAVED')


if __name__ == '__main__':
    build()

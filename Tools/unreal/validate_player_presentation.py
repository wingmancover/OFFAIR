"""Rendered sandbox PIE, temporary camera placements and injected movement."""
from pathlib import Path
import sys
import unreal as ue

sys.path.insert(0, str(Path(__file__).parent))
import validate_region_puzzle as region

region.OUT = Path(__file__).resolve().parents[2] / 'Saved/PlayerPreview'


def capture(label):
    path = region.OUT / (label + '.png')
    previous = path.stat().st_mtime_ns if path.exists() else 0
    ue.SystemLibrary.execute_console_command(region.w, f'HighResShot 960x540 filename="{path.as_posix()}"')
    yield from region.until(lambda: path.exists() and path.stat().st_mtime_ns > previous, 8)
    region.report['captures'].append(str(path))
    # Slate can keep ticking after a screenshot while PIE is still paused.
    captured_at = ue.GameplayStatics.get_time_seconds(region.w)
    yield from region.until(lambda: ue.GameplayStatics.get_time_seconds(region.w) > captured_at)


def run():
    assert region.L.load_level('/Game/OFFAIR/Levels/Lvl_TwoRoom_Sandbox')
    region.L.editor_request_begin_play()
    yield 3
    region.setup()
    pawn, controller = region.p, region.pc
    view, = [model for model in pawn.get_components_by_class(ue.SkeletalMeshComponent) if model != pawn.mesh]
    arms = pawn.get_component_by_class(ue.PoseableMeshComponent)
    region.check('Costume bound on all three components', all(model.get_material(0).get_name() == 'M_OA_Player'
                 for model in (pawn.mesh, view, arms)))
    camera_component = pawn.get_component_by_class(ue.CameraComponent)
    region.report['camera'] = [camera_component.get_editor_property(name)
                               for name in ('first_person_scale', 'first_person_field_of_view')]
    region.check('World and view use bound models', pawn.mesh.skeletal_mesh_asset.get_name() == 'SK_OA_Player'
                 and view.skeletal_mesh_asset.get_name() == 'SK_OA_View')
    region.check('Both animation graphs are active', bool(pawn.mesh.get_anim_instance() and view.get_anim_instance()))
    region.check('Six distinct foley cues', len({cue.get_name() for cue in region.prop('MovementCues') if cue}) == 6)
    region.check('Only one local body at rest', arms and not arms.is_visible() and view.is_visible())
    region.check('Close-up pose uses aligned fingers', arms.get_skinned_asset().get_name() == 'SK_OA_StrideHands')
    camera = region.actors['OA_C1_Camera']
    original = camera.get_actor_transform()
    focus = pawn.get_actor_location()
    vantage = focus + ue.Vector(365, 65, 24)
    camera.set_actor_location_and_rotation(vantage, ue.MathLibrary.find_look_at_rotation(vantage, focus), False, True)
    camera.camera_component.set_field_of_view(58)
    controller.set_view_target_with_blend(camera)
    yield 2
    yield from capture('portrait')
    controller.set_view_target_with_blend(pawn)
    camera.set_actor_transform(original, False, True)
    controller.set_control_rotation(ue.Rotator(pitch=-84))
    yield .45
    yield from capture('look-down')
    controller.set_control_rotation(ue.Rotator())
    yield .3
    region.input_down('LeftShift', True)
    try:
        release = ue.GameplayStatics.get_time_seconds(region.w) + .08
        yield from region.until(lambda: ue.GameplayStatics.get_time_seconds(region.w) >= release)
    finally:
        region.input_down('LeftShift', False)
    region.input_down('W', True)
    try:
        yield .96
        region.check('Tap Shift enables sprint', pawn.character_movement.max_walk_speed == 660)
        region.check('Owner-only arm pose replaces baseline in motion', arms.is_visible() and not view.is_visible()
                     and arms.get_editor_property('only_owner_see'))
        samples = []
        palm_heights = []
        lengths = {}
        region.report['projections'] = []
        manager = ue.GameplayStatics.get_player_camera_manager(region.w, 0)
        for index in range(18):
            for side in ('l', 'r'):
                palm_heights.append(round(arms.get_socket_location('index_01_' + side).z
                                          - arms.get_socket_location('pinky_01_' + side).z, 2))
                for digit in ('thumb', 'index', 'middle', 'ring', 'pinky'):
                    points = [arms.get_socket_location(f'{digit}_0{joint}_{side}') for joint in range(1, 4)]
                    for number, (start, end) in enumerate(zip(points, points[1:])):
                        lengths.setdefault((side, digit, number), []).append((end - start).length())
            samples.append([round(arms.get_socket_location(bone).z, 2) for bone in ('hand_l', 'hand_r')])
            if index in (0, 4, 9):
                ue.GameplayStatics.set_global_time_dilation(region.w, .08)
                yield .16
                eye = pawn.get_component_by_class(ue.CameraComponent)
                region.report['projections'].append([str(eye.get_world_location()), str(manager.get_camera_location()),
                    str(arms.get_world_location()), str(manager.get_camera_rotation()),
                    *[str(arms.get_socket_location(bone)) for bone in ('upperarm_l','lowerarm_l','hand_l','hand_r')]])
                yield from capture('run-' + str(index))
                ue.GameplayStatics.set_global_time_dilation(region.w, 1)
            yield .035
        region.check('Alternating hand movement', max(pair[0] - pair[1] for pair in samples) > 5
                     and min(pair[0] - pair[1] for pair in samples) < -5, samples)
        region.check('Finger segments keep their length', all(min(series) > .5 and max(series) - min(series) < .05
                     for series in lengths.values()))
        region.check('Both index knuckles stay above little fingers', min(palm_heights) > 0, palm_heights)
        controller.set_control_rotation(ue.Rotator(pitch=-35))
        yield .12
        yield from capture('running-down')
    finally:
        ue.GameplayStatics.set_global_time_dilation(region.w, 1)
        region.input_down('W', False)
    yield from region.until(lambda: not arms.is_visible() and view.is_visible(), 2)
    region.check('Stop restores baseline', not arms.is_visible() and view.is_visible())
    region.input_down('D', True)
    yield .3
    region.call('RequestRegionDeath', region.prop('AttemptId'))
    region.input_down('D', False)
    region.check('Death clears additive pose', not arms.is_visible() and view.is_visible())
    yield from region.wait_for_control()
    region.check('Respawn retains both models', pawn.mesh.skeletal_mesh_asset.get_name() == 'SK_OA_Player'
                 and view.skeletal_mesh_asset.get_name() == 'SK_OA_View')


if __name__ == '__main__':
    region.run = run
    region.start()

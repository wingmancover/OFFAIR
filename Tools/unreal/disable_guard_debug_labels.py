"""Disable only the template guards' StateTree debug displays; keep all AI tasks and bindings."""
import unreal as u

TREES = ['/Game/Variant_Shooter/Blueprints/AI/' + name for name in
         ('ST_Shooter_ShootAtTarget', 'ST_Shooter')]


def build():
    assets = u.get_editor_subsystem(u.EditorAssetSubsystem)
    for path in TREES:
        tree = u.load_asset(path)
        states = list(u.StateTreeEditorData.get_editor_data(tree).get_editor_property('sub_trees'))
        count = 0
        while states:
            state = states.pop()
            states.extend(state.get_editor_property('children'))
            tasks = list(state.get_editor_property('tasks'))
            changed = False
            for task in tasks:
                spec = task.export_text()
                marker = 'StateTreeDebugTextTaskInstanceData(bEnabled='
                if marker not in spec:
                    continue
                count += 1
                if marker+'True' in spec:
                    task.import_text(spec.replace(marker+'True', marker+'False'))
                    changed = True
            if changed:
                state.set_editor_property('tasks', tasks)
        assert count, path
        assert assets.save_loaded_asset(tree, False)
        u.log(f'OFFAIR: {count} disabled guard debug displays in {path}')


if __name__ == '__main__':
    build()

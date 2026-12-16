"""Uncapped by this test. Compare matched offscreen PIE runs, not shipping frame rates."""
import sys,time,json,math,statistics
from pathlib import Path
import unreal as u
sys.path.insert(0,str(Path(__file__).parent))
import validate_region_puzzle as q

q.OUT=Path(__file__).resolve().parents[2]/'Saved/TwoRoomProfile'
q.report={'status':'running','checks':[],'captures':[],'input':'PIE scripted controls, fixed stations, no screenshots'}
phase='warmup'
rows=[]
previous=None

def sample(dt):
    global previous
    now=time.perf_counter()
    if previous is not None:
        rows.append((phase,round((now-previous)*1000,3)))
    previous=now

def mark(name):
    global phase
    phase=name

def summarize():
    table={}
    for key in dict.fromkeys(k for k,_ in rows):
        t=sorted(v for k,v in rows if k==key)
        table[key]=[len(t),round(statistics.median(t),2),t[math.ceil(.95*len(t))-1],max(t),sum(v>33.33 for v in t)]
    q.report['frames_median_p95_max_over33ms']=table
    (q.OUT/'frames.json').write_text(json.dumps(rows))
    (q.OUT/'phases.json').write_text(json.dumps(table,indent=2))

def models():
    info=[]
    for a in u.GameplayStatics.get_all_actors_of_class(q.w,u.Actor):
        if a.get_owner()!=q.p and a.get_attach_parent_actor()!=q.p:continue
        for m in a.get_components_by_class(u.MeshComponent):
            info.append([a.get_name(),m.get_name(),str(m.get_editor_property('first_person_primitive_type')),
                         m.get_editor_property('only_owner_see'),m.get_editor_property('owner_no_see'),
                         m.is_visible(),a.get_owner()==q.p])
    q.report['views']=info

def route():
    mark('room')
    yield 5
    mark('letter')
    yield from q.confirm_ground_note()
    yield from q.wait_for_control()
    mark('fight')
    yield from q.reach_training_camera()
    mark('C1')
    yield from q.unlock_lab()
    q.key('Q')
    yield .4
    mark('C2')
    yield from q.interact(q.actors['OA_C2_Housing'],(7100,4100))
    yield .6
    q.aim_feed_at(q.actors['OA_C2_Camera'],q.actors['OA_POI_T'].get_actor_location())
    yield 1
    q.check('Pattern seen',q.prop('PatternObserved'))
    q.key('Q')
    yield .3
    mark('lab')
    yield from q.tiles(457)
    yield from q.press_submit()
    mark('memory')
    yield from q.interact(q.actors['OA_MemoryB_Case'],(9200,4400))
    q.check('Saved',q.prop('CheckpointSaved'))
    yield from q.wait_for_control()
    mark('platform')
    yield 2
    q.pos(10400,4400)
    mark('pullback')
    yield from q.until(lambda:q.prop('VistaActive'))
    for i,label in enumerate(('tilt','opening','crowd','closing','spotlight'),1):
        yield from q.until(lambda:q.prop('AudiencePhase')==i)
        mark(label)
    yield from q.until(lambda:q.prop('TitleActive'))
    mark('title')
    yield from q.until(lambda:not q.prop('TitleActive'))
    mark('restored')
    yield 4
    q.check('Back to player',q.pc.get_view_target()==q.p and not q.pc.is_move_input_ignored())

def run():
    assert q.L.load_level('/Game/OFFAIR/Levels/Lvl_TwoRoom_Blockout')
    q.L.editor_request_begin_play()
    yield 3
    q.setup()
    hud=q.pc.get_hud()
    q.report['size']=[hud.get_editor_property(n) for n in ('CanvasWidth','CanvasHeight')]
    u.SystemLibrary.execute_console_command(q.w,'csvprofile start')
    handle=u.register_slate_post_tick_callback(sample)
    try:
        yield from route()
    finally:
        u.unregister_slate_post_tick_callback(handle)
        u.SystemLibrary.execute_console_command(q.w,'csvprofile stop')
        summarize()
    models()
    yield 1.5

q.run=run
if __name__=='__main__':q.start()

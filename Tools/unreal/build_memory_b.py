"""Import only the new one-shot cues. Never resave the map or the existing glove."""
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).parent))
from build_region_recall import OUT, sound


def build():
    OUT.mkdir(parents=True, exist_ok=True)
    # Faint ringing resolves into a pair of movements against the floor.
    sound('S_Rise',3.55,[(0,1780,.045,.065,.64,-16),(.53,76,.28,.04,.18,-10),
                         (1.63,94,.42,.014,.13,-9),(2.52,80,.12,.04,.16,-5)],.28)
    # Two detuned partials converge as the image resolves, unlike the backward loop.
    sound('S_Recollect',2.78,[(0,146.83,.41,.06,1.12,0),(.09,426,.23,.26,.85,5.5),
                              (.09,454,.23,.26,.85,-5.5),(1.12,587.33,.24,.025,.72,0),
                              (1.14,880,.09,.05,.71,0)],.033)
    sound('S_Paper',.58,[(.27,142,.21,.004,.036,-15),(.28,276,.09,.003,.03,0)],.38)
    # Reprise the recall interval in a lower register under the title.
    sound('S_Ident',2.8,[(0,99,.6,.006,.08,-180),(0,73.415,.45,.012,.92,0),
                         (.033,146.83,.38,.013,.62,0),(.074,220,.25,.032,.68,0),
                         (.09,293.66,.22,.019,.61,0),(.15,440,.09,.03,.61,0)],.022)


if __name__=='__main__':
    build()

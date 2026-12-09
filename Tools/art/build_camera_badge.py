"""Create the editable source artwork and beveled, slotted ID mesh for the Unreal asset author."""
import io
import json
import struct
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

OUT = Path(__file__).resolve().parents[2] / 'Saved/CameraLesson'


def badge_print():
    im = Image.new('RGB', (600, 840), '#172735')
    d = ImageDraw.Draw(im)
    def font(size):
        for name in ('DejaVuSans-Bold.ttf', 'arialbd.ttf'):
            try:
                return ImageFont.truetype(name, size)
            except OSError:
                continue
        raise RuntimeError('Install Arial or DejaVu Sans to regenerate badge lettering.')
    d.rounded_rectangle((12, 12, 587, 827), 25, fill='#dde6e3')
    d.rectangle((12, 132, 587, 236), fill='#193343')
    d.text((33, 154), 'OFFAIR   /   CREW', font=font(46), fill='white')
    d.rounded_rectangle((36, 265, 274, 535), 10, fill='#658792')
    d.ellipse((102, 301, 211, 415), fill='#e3ebe7')
    d.ellipse((58, 421, 260, 598), fill='#e3ebe7')
    d.rectangle((35, 535, 275, 602), fill='#dde6e3')
    d.rounded_rectangle((306, 323, 471, 435), 17, fill='#164b58')
    d.polygon([(475,351),(545,317),(545,442),(475,408)], fill='#164b58')
    d.ellipse((355,349,413,407), fill='#7ad3c9')
    d.text((34, 554), 'CAMERA ACCESS', font=font(55), fill='#112332')
    d.line((34, 644, 561, 644), fill='#19867f', width=11)
    d.text((35, 660), 'SURVEILLANCE   /   C1', font=font(31), fill='#194554')
    x=35
    for w in (4,8,2,4,12,4,8,6,2,6,10,4,2,8,10,4,12,2,4,6,2,10,4,2):
        d.rectangle((x,735,x+w,786),fill='#193343')
        x+=w+4
    d.text((352, 742), 'ID  02–17', font=font(32), fill='#193343')
    buf=io.BytesIO(); im.save(buf, format='PNG')
    return buf.getvalue()


def build():
    OUT.mkdir(parents=True, exist_ok=True)
    positions,uv,indices=[],[],[]
    def face(points):
        i=len(positions)
        for side,x,y in points:
            positions.append((side*.008, (.5-y)*.56, (x-.5)*.40))
            uv.append((1-x if side>0 else x, y))
        for k in range(1,len(points)-1):
            indices.extend((i,i+k,i+k+1))
    # Chamfered outline with a through-slot. Both faces carry the same readable print.
    strips=[[(.08,0),(.88,0),(1,.08),(0,.08)],
            [(0,.08),(.35,.08),(.35,.125),(0,.125)],
            [(.65,.08),(1,.08),(1,.125),(.65,.125)],
            [(0,.125),(1,.125),(1,.96),(0,.96)],
            [(0,.96),(1,.96),(.94,1),(.05,1)]]
    for polygon in strips:
        for side in (1,-1):
            face([(side,x,y) for x,y in (polygon if side>0 else polygon[::-1])])
    for contour in [[(.08,0),(.88,0),(1,.08),(1,.96),(.94,1),(.05,1),(0,.96),(0,.08)],
                    [(.35,.08),(.35,.125),(.65,.125),(.65,.08)]]:
        for a,b in zip(contour,contour[1:]+contour[:1]):
            face([(1,*a),(-1,*a),(-1,*b),(1,*b)])
    blob=bytearray(); views=[]
    def add(data):
        blob.extend(bytes((-len(blob))%4)); views.append(dict(buffer=0,byteOffset=len(blob),byteLength=len(data))); blob.extend(data)
        return len(views)-1
    def packed(values,fmt):
        return b''.join(struct.pack('<'+fmt,*v) for v in values)
    add(packed(positions,'3f')); add(packed(uv,'2f')); add(struct.pack('<'+'H'*len(indices), *indices)); add(badge_print())
    gltf=dict(asset=dict(version='2.0'),scene=0,scenes=[dict(nodes=[0])],nodes=[dict(mesh=0,name='SM_CameraBadge')],
              meshes=[dict(name='SM_CameraBadge',primitives=[dict(attributes=dict(POSITION=0,TEXCOORD_0=1),indices=2,material=0)])],
              materials=[dict(name='M_CameraBadgePrint',doubleSided=True,pbrMetallicRoughness=dict(baseColorTexture=dict(index=0),metallicFactor=0,roughnessFactor=.6))],
              textures=[dict(source=0)],images=[dict(name='T_CameraBadgePrint',bufferView=3,mimeType='image/png')],
              buffers=[dict(byteLength=len(blob))],bufferViews=views,
              accessors=[dict(bufferView=0,componentType=5126,count=len(positions),type='VEC3',min=list(map(min,zip(*positions))),max=list(map(max,zip(*positions)))),
                         dict(bufferView=1,componentType=5126,count=len(uv),type='VEC2'),dict(bufferView=2,componentType=5123,count=len(indices),type='SCALAR')])
    data=json.dumps(gltf).encode(); data+=b' '*((-len(data))%4); blob.extend(bytes((-len(blob))%4))
    (OUT/'SM_CameraBadge.glb').write_bytes(struct.pack('<4sII',b'glTF',2,28+len(data)+len(blob))+
        struct.pack('<I4s',len(data),b'JSON')+data+struct.pack('<I4s',len(blob),b'BIN\0')+blob)


if __name__=='__main__':
    build()

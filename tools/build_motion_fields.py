"""Rebuild the WinForms motion resource. Requires Python, Pillow, NumPy and OpenCV 4.

Run after editing any sprite sheets: python tools/build_motion_fields.py
Only compact correspondence grids ship. The drawing code reconstructs an inbetween
from the original transparent poses at the requested point in animation time.
"""
import argparse
import concurrent.futures
import os
from pathlib import Path
import struct
import threading
import zlib

import cv2
import numpy as np
from PIL import Image
from wave_motion import encoded_pairs


ASSETS = Path(__file__).resolve().parents[1] / 'src' / 'Assets'
W, H, STEP = 192, 208, 5
ROW_LENGTHS = (6, 8, 8, 4, 5, 8, 6, 6, 6, 4, 4, 4, 4, 4, 4, 4, 4)
OUTFITS = ('Xiqi', 'XiqiQipao', 'XiqiCaptain', 'XiqiSecretary', 'XiqiLecturer', 'XiqiNurse',
           'XiqiResearcher', 'XiqiMage', 'XiqiDuelist', 'XiqiFighter')
SPECIAL = {
    0: ('XiqiLeadDance',),
    1: ('XiqiFan',),
    2: ('XiqiHelm',),
    3: ('XiqiDesk', 'XiqiSecretaryBreak', 'XiqiQueenLook', 'XiqiAppointment', 'XiqiSealedLetter'),
    4: ('XiqiChalk', 'XiqiAfterClass'),
    5: ('XiqiNurseBreak', 'XiqiAfterShift'),
    6: ('XiqiResearchNote',),
    7: ('XiqiStarlight',),
    8: ('XiqiVoltage',),
    9: ('XiqiFinalRound',),
}
GX = np.minimum(np.arange(0, W + STEP - 1, STEP), W-1)
GY = np.minimum(np.arange(0, H + STEP - 1, STEP), H-1)
XX, YY = np.meshgrid(np.arange(W, dtype=np.float32), np.arange(H, dtype=np.float32))
LOCAL = threading.local()


def catalog(assets):
    sheets, poses, pairs = {}, {}, set()

    def cell(name, row, col):
        if name not in sheets:
            with Image.open(assets/(name+'.png')) as atlas:
                sheets[name] = (len(sheets)+1, np.array(atlas.convert('RGBA')))
        number, atlas = sheets[name]
        code = (number << 10) | (row << 4) | col
        if code not in poses:
            rgba = atlas[row*H:(row+1)*H, col*W:(col+1)*W]
            assert rgba.shape == (H,W,4) and rgba[:,:,3].max() > 0, (name,row,col)
            alpha = rgba[:,:,3].astype(np.float32)/255.
            # Mid-bright silhouette on black plus internal hair, sleeves and face detail.
            grey = cv2.cvtColor(rgba, cv2.COLOR_RGBA2GRAY)
            feature = ((68.+grey*.73)*alpha).astype(np.uint8)
            poses[code] = (feature, alpha)
        return code

    def link(a,b):
        if a != b:
            pairs.add(tuple(sorted((a,b))))

    def cycle(row, idle):
        for a,b in zip(row,row[1:]+row[:1]):
            link(a,b)
        link(idle,row[0])
        link(row[-1],idle)

    for classic in ('Whale','Xiaozhi'):
        idle = cell(classic,0,0)
        for r, count in enumerate(ROW_LENGTHS):
            if classic=='Whale' and r>=9:
                name, row = ('Affection', r-9) if r<13 else ('Games', r-13)
            else:
                name, row = classic,r
            keys=[cell(name,row,c) for c in range(count)]
            cycle(keys,idle)
            for c in range(6): link(cell(classic,0,c),keys[0])
            if r in (1,2):
                for pose in keys: link(pose,idle)
            if r==6: link(keys[-1],keys[4])

    for i,name in enumerate(OUTFITS):
        idle = cell(name,0,0)
        for r in range(19):
            keys=[cell(name,r,c) for c in range(4)]
            cycle(keys,idle)
            for c in range(4): link(cell(name,0,c),keys[0])
            if r==6: link(keys[-1],keys[2])
        for extra in SPECIAL.get(i,()):
            cycle([cell(extra,0,c) for c in range(4)],idle)
            for c in range(4): link(cell(name,0,c),cell(extra,0,0))
        glide=[cell(name,r,c) for r in (1,2) for c in range(4)]
        cycle(glide,idle)
        bridge=[cell('XiqiGlideBridges',i,c) for c in range(4)]
        for a,b in zip([idle]+bridge,bridge+glide[:1]):
            link(a,b)
        for pose in glide:
            link(bridge[-1],pose)
    return list(sheets),poses,sorted(pairs)


def encode_pair(first, second):
    if not hasattr(LOCAL,'dis'):
        LOCAL.dis=cv2.DISOpticalFlow_create(cv2.DISOPTICAL_FLOW_PRESET_MEDIUM)
        LOCAL.dis.setFinestScale(0)
    (grey_a,alpha_a),(grey_b,alpha_b) = first,second
    forward=LOCAL.dis.calc(grey_a,grey_b,None)
    backward=LOCAL.dis.calc(grey_b,grey_a,None)
    warped_b=cv2.remap(alpha_b,XX+forward[:,:,0],YY+forward[:,:,1],cv2.INTER_LINEAR)
    warped_a=cv2.remap(alpha_a,XX+backward[:,:,0],YY+backward[:,:,1],cv2.INTER_LINEAR)
    overlaps=[]
    for alpha, match in ((alpha_a,warped_b),(alpha_b,warped_a)):
        overlaps.append(np.minimum(alpha,match).sum()/np.maximum(alpha,match).sum())
    # Keep artistic cuts across major scene changes rather than stretching a
    # standing body into a seated one. Ambiguous local details are resolved at render.
    if min(overlaps)<0.60:
        return None
    foreground=(alpha_a>0.01)|(alpha_b>0.01)
    x,y,w,h=cv2.boundingRect(foreground.astype(np.uint8))
    x0,y0=max(0,x-5),max(0,y-5)
    x1,y1=min(W,x+w+5),min(H,y+h+5)
    flow=np.dstack((forward,backward))[np.ix_(GY,GX)]
    flow=np.clip(np.rint(flow*2),-127,127).astype(np.int8)
    # Fully transparent margins need no map far away from the outer contour.
    support=cv2.dilate(foreground.astype(np.uint8),np.ones((27,27),np.uint8))[np.ix_(GY,GX)]
    flow[support==0]=0
    compressor=zlib.compressobj(level=6,wbits=-15)
    data=compressor.compress(flow.tobytes())+compressor.flush()
    return (x0,y0,x1,y1,data)


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--assets',type=Path,default=ASSETS)
    parser.add_argument('--output',type=Path,default=ASSETS/'MotionFields.bin')
    args=parser.parse_args()
    cv2.setNumThreads(1)
    names,poses,pairs=catalog(args.assets)
    def job(pair):
        a,b=pair
        return pair,encode_pair(poses[a],poses[b])
    with concurrent.futures.ThreadPoolExecutor(max_workers=min(6,os.cpu_count() or 2)) as pool:
        packed=[(pair,out) for pair,out in pool.map(job,pairs) if out is not None]
    tmp=args.output.with_suffix('.bin.tmp')
    with tmp.open('wb') as f:
        f.write(struct.pack('<4sBBBBi',b'MF03',STEP,len(GX),len(GY),len(names),len(packed)))
        for name in names:
            encoded=(name+'.png').encode('ascii')
            f.write(bytes((len(encoded),))+encoded)
        for (a,b),(x0,y0,x1,y1,data) in packed:
            f.write(struct.pack('<HHBBBBi',a,b,x0,y0,x1,y1,len(data)))
            f.write(data)
        arms=list(encoded_pairs(args.assets,{name:i+1 for i,name in enumerate(names)}))
        f.write(struct.pack('<B',len(arms)))
        for (a,b),poses_for_pair in arms:
            f.write(struct.pack('<HH',a,b))
            for pose in poses_for_pair:
                f.write(struct.pack('<i',len(pose)))
                f.write(pose)
    tmp.replace(args.output)
    print(f'{len(poses)} poses; {len(packed)} matched pairs, {len(pairs)-len(packed)} cuts; {args.output.stat().st_size:,} bytes')


if __name__=='__main__':
    main()

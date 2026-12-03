"""Articulated wave with a clean background plate and a three-bone arm rig."""
import io
import json
from pathlib import Path
import cv2
import numpy as np
from PIL import Image

W,H=192,208
XX,YY=np.meshgrid(np.arange(W,dtype='f'),np.arange(H,dtype='f'))

def remap(im,x,y):
    return cv2.remap(im,x.astype('f'),y.astype('f'),cv2.INTER_LINEAR)

def premul(rgba):
    a=np.asarray(rgba,dtype='f').copy()/255
    a[:,:,:3]*=a[:,:,3:4]
    return a

def straight(im):
    a=im[:,:,3:4]
    out=im.copy()
    out[:,:,:3]=np.divide(im[:,:,:3],a,out=np.zeros_like(im[:,:,:3]),where=a>0.001)
    return np.clip(out*255+.5,0,255).astype('uint8')

def feature(im):
    return np.clip(60*im[:,:,3]+195*cv2.cvtColor(im[:,:,:3],cv2.COLOR_RGB2GRAY),0,255).astype('uint8')

def transition(a,b,flow,back,t):
    def project(im,f,p):
        x,y=XX-p*f[:,:,0],YY-p*f[:,:,1]
        f2=remap(f,x,y)
        return remap(im,XX-p*(f[:,:,0]+f2[:,:,0])*.5,YY-p*(f[:,:,1]+f2[:,:,1])*.5)
    wa,wb=project(a,flow,t),project(b,back,1-t)
    # A material boundary is kept sharp when one drawing adds a new detail.
    mismatch=np.max(np.abs(wa-wb),axis=2)>.22
    w=np.where(mismatch,0 if t<.5 else 1,t)[:,:,None]
    return (wa*(1-w)+wb*w).astype('f')

def pose_between(a,b,t):
    # Use a shortest angular sweep around the elbow; a linear chord can
    # collapse a raised forearm to a dot halfway through a large wave.
    result=a*(1-t)+b*t
    for n in (2,3):
        va,vb=a[n]-a[n-1],b[n]-b[n-1]
        aa,ab=np.arctan2(va[1],va[0]),np.arctan2(vb[1],vb[0])
        delta=(ab-aa+np.pi)%(2*np.pi)-np.pi
        angle=aa+t*delta; length=np.linalg.norm(va)*(1-t)+np.linalg.norm(vb)*t
        result[n]=result[n-1]+length*np.array([np.cos(angle),np.sin(angle)])
    return result

def position_arm(arm,original,current):
    # Split the illustrated sleeve at its two joints before turning it. Every
    # piece has a rigid inverse transform, so a right-angle bend cannot fold
    # space and stretch a finger across the cuff.
    distances=[]
    for p,q in zip(original,original[1:]):
        ax,ay=q-p; x,y=XX-p[0],YY-p[1]
        along=np.clip((x*ax+y*ay)/max(1,ax*ax+ay*ay),0,1)
        distances.append(np.sqrt((x-along*ax)**2+(y-along*ay)**2))
    nearest=np.minimum.reduce(distances)
    result=np.zeros_like(arm)
    for k in range(3):
        p,q=current[k:k+2]; u,v=original[k:k+2]; ax,ay=q-p
        x,y=XX-p[0],YY-p[1]; length2=max(1,ax*ax+ay*ay)
        along=(x*ax+y*ay)/length2; perp=(-x*ay+y*ax)/length2
        bx,by=v-u
        mask=np.clip(2.5-(distances[k]-nearest),0,1)
        piece=remap(arm*mask[:,:,None],u[0]+along*bx-perp*by,u[1]+along*by+perp*bx)
        result=piece+result*(1-piece[:,:,3:4])
    return result

def rig(name,atlas,guides):
    cells=[premul(atlas[3*H:4*H,c*W:(c+1)*W]) for c in range(4)]
    masks=[]; joints=[]; arms=[]; restored=[]
    for part,im in zip(guides,cells):
        mask=np.zeros((H*3,W*3),np.uint8)
        cv2.fillPoly(mask,[np.rint(np.array(part['outline'])*3).astype('int32')],255)
        mask=cv2.resize(mask,(W,H),interpolation=cv2.INTER_AREA)
        masks.append(mask)
        joints.append(np.array(part['joints'],dtype='f'))
        arms.append(im*(mask[:,:,None]/255.).astype('f'))
        raw=(im*255+.5).astype('uint8')
        # Start with inpaint for covered hair; then borrow visible material
        # from the same character in a neighbouring drawing.
        repaired=np.dstack([cv2.inpaint(raw[:,:,c],mask,4,cv2.INPAINT_TELEA) for c in range(4)])
        restored.append(np.minimum(repaired.astype('f')/255,1))
    dis=cv2.DISOpticalFlow_create(cv2.DISOPTICAL_FLOW_PRESET_MEDIUM); dis.setFinestScale(0)
    clean=[]
    for c,plate in enumerate(restored):
        dest=plate.copy(); need=masks[c].astype('f')/255
        for j in ((c+2)%4,(c+1)%4,(c+3)%4):
            f=dis.calc(feature(plate),feature(restored[j]),None)
            x,y=XX+f[:,:,0],YY+f[:,:,1]; donor=remap(cells[j],x,y)
            visible=1-remap(cv2.dilate(masks[j],np.ones((3,3),np.uint8)),x,y)/255
            w=need*visible
            dest=dest*(1-w[:,:,None])+donor*w[:,:,None]; need-=w
        clean.append(dest.astype('f'))
    return clean,arms,joints,dis

def encoded_pairs(assets,codes):
    guides=json.loads(Path(__file__).with_name('wave_guides.json').read_text(encoding='utf-8'))
    for name,marks in guides.items():
        if name not in codes: continue
        with Image.open(assets/(name+'.png')) as atlas:
            clean,arms,joints,dis=rig(name,np.array(atlas.convert('RGBA')),marks)
        for i in range(4):
            j=(i+1)%4
            f=dis.calc(feature(clean[i]),feature(clean[j]),None)
            g=dis.calc(feature(clean[j]),feature(clean[i]),None)
            images=[]
            for k in range(1,16):
                t=k/16
                bg=transition(clean[i],clean[j],f,g,t)
                bones=pose_between(joints[i],joints[j],t)
                l=position_arm(arms[i],joints[i],bones)
                r=position_arm(arms[j],joints[j],bones)
                # Each half uses one finger drawing on the travelling wrist.
                # This keeps the change from a closed palm to an open one legible.
                mix=0 if t<.5 else 1
                hand=l*(1-mix)+r*mix
                frame=straight(hand+bg*(1-hand[:,:,3:4]))
                buf=io.BytesIO(); Image.fromarray(frame).save(buf,'PNG',compress_level=5); images.append(buf.getvalue())
            a=codes[name]
            src=(a<<10)|(3<<4)|i; target=(a<<10)|(3<<4)|j
            yield (min(src,target),max(src,target)),images if src<target else images[::-1]

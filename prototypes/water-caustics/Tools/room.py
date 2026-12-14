# CPU reference render of the Amber Room demo with the same projection maths as WaterCausticsEffect.shader.
import numpy as np
from PIL import Image
from preview import waves, render
import cv2
R=512
tex=render(waves(32),0.035,disp=0.05,N=2048,R=R).astype(np.float32)
tex=np.minimum(tex,32)
mips=[tex]
for i in range(1,6):
    s=2**i*0.6
    mips.append(np.stack([cv2.GaussianBlur(np.tile(tex[...,c],(3,3)),(0,0),s)[R:2*R,R:2*R] for c in range(3)],-1))
def sample(uv,mip):
    lv=np.clip(np.round(mip).astype(int),0,5)
    x=(np.floor((uv[...,0]%1)*R).astype(int))%R; y=(np.floor((uv[...,1]%1)*R).astype(int))%R
    out=np.zeros(uv.shape[:-1]+(3,),np.float32)
    for l in range(6):
        m=lv==l
        out[m]=mips[l][y[m],x[m]]
    return out
W_,H_=960,540
cam=np.array([0,1.55,-5.3]); pitch=np.radians(3); fov=np.radians(60)
ys,xs=np.mgrid[0:H_,0:W_]
nx=(xs+0.5)/W_*2-1; ny=1-(ys+0.5)/H_*2
th=np.tan(fov/2); asp=W_/H_
d=np.stack([nx*th*asp, ny*th, np.ones_like(nx)],-1)
cp,sp=np.cos(pitch),np.sin(pitch)
d=np.stack([d[...,0], d[...,1]*cp+d[...,2]*sp, -d[...,1]*sp+d[...,2]*cp],-1)
d/=np.linalg.norm(d,axis=-1,keepdims=True)
T=np.full(d.shape[:2],1e9); N=np.zeros_like(d); kind=np.zeros(d.shape[:2],int)
def plane(axis,val,normal,k,cond=None):
    global T,N,kind
    with np.errstate(divide='ignore',invalid='ignore'):
        t=(val-cam[axis])/d[...,axis]
    P=cam+d*t[...,None]
    ok=(t>0)&(t<T)
    if cond is not None: ok&=cond(P)
    T=np.where(ok,t,T); N[ok]=normal; kind[ok]=k
inpool=lambda P:(np.abs(P[...,0])<6)&(P[...,2]>0.5)&(P[...,2]<5.5)
plane(1,5,[0,-1,0],1); plane(2,6,[0,0,-1],1); plane(0,-7,[1,0,0],1); plane(0,7,[-1,0,0],1)
plane(1,0,[0,1,0],2,lambda P:~inpool(P)); plane(1,-0.15,[0,1,0],3,inpool)
P=cam+d*T[...,None]
alb=np.where(kind[...,None]==1,[0.55,0.52,0.47],np.where(kind[...,None]==2,[0.22,0.2,0.18],[0.008,0.009,0.01]))
L=np.array([0,4.6,3.0]); col=np.array([1,0.58,0.18])*6; spotdir=np.array([0,-1,0])
cosO,cosI=np.cos(np.radians(45)),np.cos(np.radians(27.5))
def spotatt(v):
    c=v@spotdir; a=np.clip((c-cosO)/(cosI-cosO),0,1); return a*a
def datt(dist,rng=20):
    w=np.clip(1-(dist/rng)**4,0,1); return w*w/np.maximum(dist**2,1e-4)
toL=L-P; dist=np.linalg.norm(toL,axis=-1); l=toL/dist[...,None]
direct=alb*col*(np.clip((N*l).sum(-1),0,1)*datt(dist)*spotatt(-l))[...,None]+alb*0.01
# caustics reflection
h=-0.15; Pm=np.array([L[0],2*h-L[1],L[2]])
above=P[...,1]-h
t=(h-Pm[1])/(P[...,1]-Pm[1])
Wp=Pm+(P-Pm)*t[...,None]
tr=P-Wp; dd=np.linalg.norm(tr,axis=-1); tr/=np.maximum(dd,1e-6)[...,None]
att=datt(np.linalg.norm(P-Pm,axis=-1))*spotatt((Wp-L)/np.linalg.norm(Wp-L,axis=-1)[...,None])
soft=0.02+0.03*dd
inside=np.minimum(np.minimum(Wp[...,0]+6,6-Wp[...,0]),np.minimum(Wp[...,2]-0.5,5.5-Wp[...,2]))
area=np.clip(inside/soft+0.5,0,1)
tile=2*(1+0.08*dd)
uv=np.stack([Wp[...,0]/tile,Wp[...,2]/tile],-1)
mip=np.minimum(np.abs(dd-4.0)*0.35,3)
c=sample(uv,mip)**1.8
facing=np.clip((N*-tr).sum(-1),0,1)
fade=np.clip(1-dd/16,0,1)**2*np.clip(dd*20,0,1)
Lc=c*col*8*(att*facing*fade*area*(above>0))[...,None]
img=direct+direct*Lc*0.2+Lc*alb*0+Lc*1.0*np.where(kind[...,None]==1,1,1)
def aces(x):
    a,b,c2,d2,e=2.51,0.03,2.43,0.59,0.14; x=x*0.6
    return np.clip((x*(a*x+b))/(x*(c2*x+d2)+e),0,1)
out=aces(img)**(1/2.2)
Image.fromarray((out*255).astype(np.uint8)).save('room.png')
print(np.percentile(img,[50,90,99,99.9]))

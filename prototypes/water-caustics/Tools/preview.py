# CPU reference of the caustics generator (photon binning, same wave model as WaterCausticsGenerator).
import numpy as np, sys
from PIL import Image
def waves(count=24, minF=2, maxF=9, angle=0.6, spread=0.9, exponent=1.0, seed=1):
    rng=np.random.default_rng(seed); ws=[]; used=set()
    tries=0
    while len(ws)<count and tries<5000:
        tries+=1
        f=np.exp(rng.uniform(np.log(minF),np.log(maxF)))
        a=angle+rng.uniform(-1,1)*spread*np.pi
        m,n=int(round(f*np.cos(a))),int(round(f*np.sin(a)))
        if (m,n)==(0,0) or (m,n) in used or (-m,-n) in used: continue
        used.add((m,n)); kl=np.hypot(m,n)
        slope=kl**(-exponent)  # relative slope contribution
        ws.append((m,n,slope/(2*np.pi*kl),rng.uniform(0,2*np.pi),np.sqrt(2*np.pi*kl)))
    ws=np.array(ws)
    rms=np.sqrt(np.sum((ws[:,2]*2*np.pi*np.hypot(ws[:,0],ws[:,1]))**2)/2)
    ws[:,2]/=rms
    return ws
def render(ws,focus,t=0.0,N=1536,R=256,disp=0.0):
    u=(np.arange(N)+0.5)/N; x,y=np.meshgrid(u,u)
    out=[]
    for f in ([focus] if disp==0 else [focus*(1-disp),focus,focus*(1+disp)]):
        gx=np.zeros_like(x); gy=np.zeros_like(x)
        for m,n,a,ph,om in ws:
            c=a*2*np.pi*np.cos(2*np.pi*(m*x+n*y)+ph+om*t)
            gx+=c*m; gy+=c*n
        px=(x+f*gx)%1; py=(y+f*gy)%1
        h,_,_=np.histogram2d(py.ravel(),px.ravel(),bins=R,range=[[0,1],[0,1]])
        out.append(h/(N*N/(R*R)))
    return np.stack(out,-1) if disp else out[0]
if __name__ == "__main__":
    ws=waves()
    imgs=[]
    for focus in [0.01,0.02,0.035,0.05]:
        h=render(ws,focus)
        print(focus, h.mean(), h.max(), np.percentile(h,99))
        imgs.append(np.clip(h/4,0,1))
    row=np.concatenate([np.tile(i,(2,2)) for i in imgs],1)
    Image.fromarray((row**(1/2.2)*255).astype(np.uint8)).save('focus.png')

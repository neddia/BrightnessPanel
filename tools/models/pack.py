"""Packs the chosen CC0 models into models.bin: python pack.py <glb folder> <out.bin> [preview.png]"""
import sys,os,struct,zlib; sys.path.insert(0,os.path.dirname(os.path.abspath(__file__)))
from glb import *
src,out=sys.argv[1],sys.argv[2]
FLIP=np.diag([1,1,-1,1.])   # glTF: front is +z; the app: z goes away from the viewer
A=dict(up=('UpperArm.','LowerArm.','Wrist.'),legs=('UpperLeg.','LowerLeg.','Foot.'))
def limb(n,kind,side):
    if n=='woman2': s='Left' if side=='L' else 'Right'; return [s+x for x in (('Arm','ForeArm','Hand') if kind=='up' else ('UpLeg','Leg','Foot'))]
    r=[x+side for x in A[kind]]
    if kind=='up' and n=='man2': r[2]='Palm.'+side
    if kind=='up' and n=='robot': r[2]='Palm1.'+side
    if kind=='up' and n=='frog': r[2]=None
    return r
def aim(g,M,ids,a,b,d,extra=()):
    """turn everything from joint a on so that a->b points along d"""
    p,q=M[ids[a]][:3,3],M[ids[b]][:3,3]; u=(q-p)/np.linalg.norm(q-p); d=np.array(d,float); d/=np.linalg.norm(d); v=np.cross(u,d); c=u@d
    K=np.array([[0,-v[2],v[1]],[v[2],0,-v[0]],[-v[1],v[0],0]]); R=np.eye(3)+K+K@K/(1+c) if c>-.999 else np.diag([-1,-1,1.]); T=np.eye(4); T[:3,:3]=R; T[:3,3]=p-R@p
    todo={ids[a],*[ids[e] for e in extra]}; go=True
    while go:
        n=len(todo); todo|={c for c,pp in g.par.items() if pp in todo}; go=len(todo)>n
    for i in todo: M[i]=T@M[i]
def s2(d,sd): return (d[0]*(1 if sd=='L' else -1),d[1],d[2])
SIT=dict(L=[(.16,-.08,1),(.02,-1,.06)],a=[(.25,-1,.30),(-.10,-.45,.9)])
P={ 'stand':{}, 'sit':SIT, 'reach':dict(L=SIT['L'],a=[(.18,-.75,.7),(-.22,.10,1)]),
    'floor':dict(L=[(.16,.50,.85),(.02,-.85,.50)],a=[(.18,-.72,.70),(-.28,-.10,.9)]),
    'wave':dict(R=[(.62,.50,.1),(.18,1,.05)]), 'point':dict(R=[(.3,-.02,1),(.02,.12,1)]), 'hold':dict(R=[(.16,-1,.12),(.06,.12,1)]),
    'kneel':dict(LL=[(.12,-.05,1),(0,-1,.0)],LR=[(.08,-1,.12),(0,-.12,-1)],a=[(.15,-.75,.65),(-.15,-.45,.9)]),
    'cheer':dict(a=[(.6,.7,.05),(.15,1,.05)]) }
def person(g,n,base,at,spec):
    ids={x.get('name'):i for i,x in enumerate(g.j['nodes'])}; M=g.world(base,at)
    for sd in 'LR':
        l=limb(n,'legs',sd); d=spec.get('L'+sd) or spec.get('L')
        if d: aim(g,M,ids,l[0],l[1],s2(d[0],sd),l[1:] ); aim(g,M,ids,l[1],l[2],s2(d[1],sd),l[2:])
        u=limb(n,'up',sd); d=spec.get('a') or (spec.get('R') if sd=='R' else None)
        if d:
            aim(g,M,ids,u[0],u[1],s2(d[0],sd))
            if u[2]: aim(g,M,ids,u[1],u[2],s2(d[1],sd))
    return M,ids
people='stand walk run wave point hold sit reach floor kneel cheer lie'.split()
RUN=dict(man='Run',woman='Run',man2='Man_Run',woman2='Running',astro='Run',frog='Run',robot='Robot_Running')
def anim(**k): return {a:(c,t) for a,(c,t) in k.items()}
Q=anim(stand=('Idle',.1),eat=('Eating',.1),walk=('Walk',.3),run=('Gallop',.35),dead=('Death',.97),alert=('Idle_2',.5))
M_=[ # name, file, height in metres, poses, clip of standing, clip of walking, glowing / recolorable materials
 ('ranger','man',1.80,people,'Idle_Neutral','Walk',(),('Green','LightGreen')),('scout','woman',1.72,people,'Idle_Neutral','Walk',(),('Green','LightGreen')),
 ('man','man2',1.80,people,'Man_Idle','Man_Walk',(),('Shirt',)),('woman','woman2',1.70,people,'Idle','Walking',(),()),
 ('astronaut','astro',1.80,people,'Idle_Neutral','Walk',(),()),('frog','frog',1.45,people,'Idle','Walk',(),()),('robot','robot',1.35,people,'Robot_Idle','Robot_Walking',(),('Main',)),
 ('fox','fox',.80,Q),('wolf','wolf',1.05,Q),('dog','dog',.78,Q),('stag','stag',2.15,Q),('deer','deer',1.55,Q),('horse','horse',2.10,Q),('cow','cow',1.55,Q),
 ('sheep','sheep',1.0,anim(stand=('Idle',.1),eat=('Idle',.6))),('llama','llama',1.75,anim(stand=('Idle',.1),eat=('Idle',.6))),
 ('trex','trex',3.7,anim(stand=('TRex_Idle',.1),walk=('TRex_Walk',.3),dead=('TRex_Death',.97))),('triceratops','tric',2.5,anim(stand=('Triceratops_Idle',.1),walk=('Triceratops_Walk',.3),dead=('Triceratops_Death',.97))),
 ('boat','boat',.85),('tent','tent',1.75),('fire','fire',.34),('lantern','lantern',.42,(),0,0,('*lamp',)),('pack','pack',.68),('suitcase','suitcase',.46),
 ('pickup','pickup',1.85,(),0,0,('Headlights',)),('wreckcar','wreckcar',1.5),('chair','chair',.98),('armchair','armchair',1.0,(),0,0,(),('Sofa',)),('telescope','telescope',1.65),('rocket','rocket',9.,(),0,0,(),()),('marker','gravemarker_A',1.0),('ribs','ribcage',.75),('bone','bone_A',.17),('post','post_lantern',2.7,(),0,0,('*lamp',)),('shark','shark',1.35)]
blob=bytearray(); prev=[]; N=0
def pk(a):   # neighbours are alike: store differences, low and high bytes apart
    a=np.asarray(a).astype('i8').ravel(); d=np.diff(a,prepend=0).astype('<i2').view('u1').reshape(-1,2); return d[:,0].tobytes()+d[:,1].tobytes()
for e in M_:
    name,f,height=e[:3]; poses=e[3] if len(e)>3 else (); g=G(f'{src}/{f}.glb'); P0,F,C,NM,J,Wt,B=g.mesh(skip=('Pistol',)); glow=e[6] if len(e)>6 else (); cloth=e[7] if len(e)>7 else ()
    Ms=[]; hands=[]; k=None
    def norm(M,ids,n,lie=False):
        global k
        X=FLIP.copy(); 
        if lie: X=np.array([[1,0,0,0],[0,0,1,0],[0,1,0,0],[0,0,0,1.]])@np.eye(4)   # on the back, face up, head away
        m={q:X@M[q%1000 if q<900000 else q-900000]@b for q,b in B.items()}; V=skin(P0,J,Wt,m)
        if k is None: k=(1.6/np.ptp(V[:,2]) if height==0 else height/np.ptp(V[:,1]))
        S=np.eye(4)*k; S[3,3]=1; lo,hi=V.min(0)*k,V.max(0)*k; S[1,3]=-lo[1]; 
        if not poses: S[0,3]=-(lo[0]+hi[0])/2; S[2,3]=-(lo[2]+hi[2])/2
        m={q:S@a for q,a in m.items()}; h=np.zeros(3); seat=0.
        if ids:
            w=limb(f,'up','R'); p=M[ids[w[2] or w[1]]][:3,3]; h=(S@X@np.r_[p,1])[:3]; q=M[ids[limb(f,'legs','L')[0]]][:3,3]; seat=(S@X@np.r_[q,1])[1]
        return m,V,h,seat
    if poses and isinstance(poses,list):
        norm(*person(g,f,e[4],.1,{}),'stand')
        for p in poses:
            c=RUN[f] if p=='run' else e[5] if p=='walk' else e[4]; M,ids=person(g,f,c,.3 if p=='run' else .05 if p=='walk' else .1,P.get(p,{})); Ms.append((p,*norm(M,ids,p,p=='lie')))
    elif poses:
        for p,(c,t) in poses.items(): Ms.append((p,*norm(g.world(c,t),None,p)))
    else: Ms.append(('',*norm(g.world(),None,'')))
    nj=0
    if poses:
        keys=sorted(B); used=sorted({int(q) for q,w in zip(J.ravel(),Wt.ravel()) if w>0}); ix={q:i for i,q in enumerate(used)}; nj=len(used); assert nj<256,(name,nj)
        # the bind-space vertices in one common scale
        JJ=np.vectorize(lambda q:ix.get(int(q),0))(J); W8=np.round(Wt*255).astype(int); W8[:,0]+=255-W8.sum(1) if (Wt[:,0]>0).all() else 0; V0=P0
    else: V0=skin(P0,J,Wt,Ms[0][1]); JJ=W8=np.zeros((len(V0),4),int)
    c0=(V0.max(0)+V0.min(0))/2; sc=np.ptp(V0,axis=0).max()/2/32000; q=np.round((V0-c0)/sc).astype(int)
    key=np.c_[q,JJ,W8]; u,inv=np.unique(key,axis=0,return_inverse=True); inv=inv.ravel(); F2=inv[F]; ok=(F2[:,0]!=F2[:,1])&(F2[:,1]!=F2[:,2])&(F2[:,0]!=F2[:,2]); F2=F2[ok]; Cf=C[ok]; nm=[x for x,o in zip(NM,ok) if o]
    order=np.full(len(u),-1); r=0
    for v in F2.ravel():
        if order[v]<0: order[v]=r; r+=1
    un=np.zeros((r,u.shape[1]),int); un[order[order>=0]]=u[order>=0]; F2=order[F2]
    col=np.round(np.clip(Cf,0,1)*31)/31*255; fl=np.array([1 if x in glow or ('*lamp' in glow and c[0]>c[2]+80) else 2 if x in cloth else 0 for x,c in zip(nm,col)]); cu,ci=np.unique(np.c_[col.astype(int),fl],axis=0,return_inverse=True); ci=ci.ravel(); assert len(cu)<256,(name,len(cu)); assert r<65536
    b=bytearray(); w=name.encode(); b+=bytes([len(w)])+w+struct.pack('<HHBBB',r,len(F2),len(cu),nj,len(Ms))+struct.pack('<4f',*c0,sc)+cu.astype('u1').tobytes()+ci.astype('u1').tobytes()
    for a in range(3): b+=pk(un[:,a])
    for a in range(3): b+=pk(F2[:,a])
    if nj: b+=un[:,3:7].T.astype('u1').tobytes()+un[:,7:11].T.astype('u1').tobytes()
    for p,m,V,h,seat in Ms:
        w=p.encode(); b+=bytes([len(w)])+w+struct.pack('<4f',*h,seat)
        if nj: b+=np.array([m[q_][:3] for q_ in used]).astype('<f4').tobytes()
        VV=skin(P0,J,Wt,m); prev.append((name+' '+p+f' s{seat:.2f}',VV*[1,1,-1],F,C))
    blob+=b; N+=1; print(name,r,'verts',len(F2),'tris',nj,'joints',len(zlib.compress(bytes(b),9))//1024,'KB')
co=zlib.compressobj(9,zlib.DEFLATED,-15); z=co.compress(bytes([N])+bytes(blob))+co.flush(); open(out,'wb').write(z); print('total',len(z)//1024,'KB from',len(blob)//1024)
if len(sys.argv)>3:
    from PIL import ImageDraw
    L=[p for p in prev if p[0].split()[1] not in('s0.00',)]; c=14; S=Image.new('RGB',(c*138,(len(L)+c-1)//c*152),'white'); d=ImageDraw.Draw(S)
    for i,(t,V,F,C) in enumerate(L): S.paste(draw(V,F,C,136),(i%c*138,i//c*152)); d.text((i%c*138+2,i//c*152+137),t,fill='black')
    S.save(sys.argv[3])

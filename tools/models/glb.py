import json,struct,io,os,numpy as np
from PIL import Image
T={5120:'i1',5121:'u1',5122:'i2',5123:'u2',5125:'u4',5126:'f4'}; N={'SCALAR':1,'VEC2':2,'VEC3':3,'VEC4':4,'MAT4':16}
def quat(q):
    x,y,z,w=q/np.linalg.norm(q); return np.array([[1-2*(y*y+z*z),2*(x*y-z*w),2*(x*z+y*w)],[2*(x*y+z*w),1-2*(x*x+z*z),2*(y*z-x*w)],[2*(x*z-y*w),2*(y*z+x*w),1-2*(x*x+y*y)]])
class G:
    def __init__(s,p):
        b=open(p,'rb').read(); s.dir=os.path.dirname(p); s.bufs=[]
        if b[:4]==b'glTF':
            k=struct.unpack('<I',b[12:16])[0]; s.j=json.loads(b[20:20+k]); s.bufs=[b[28+k:]]
        else:
            s.j=json.loads(b); s.bufs=[open(os.path.join(s.dir,u['uri']),'rb').read() for u in s.j['buffers']]
        s.par={c:i for i,n in enumerate(s.j['nodes']) for c in n.get('children',[])}
        s.img={}
    def acc(s,i):
        a=s.j['accessors'][i]; v=s.j['bufferViews'][a['bufferView']]; n=N[a['type']]; t=np.dtype('<'+T[a['componentType']]); o=v.get('byteOffset',0)+a.get('byteOffset',0); st=v.get('byteStride',0) or t.itemsize*n
        b=np.frombuffer(s.bufs[v['buffer']],'u1',count=st*(a['count']-1)+t.itemsize*n,offset=o); r=np.lib.stride_tricks.as_strided(b,(a['count'],t.itemsize*n),(st,1)).copy().view(t).reshape(a['count'],n)
        return r.astype('f8')/np.iinfo(t).max if a.get('normalized') else r
    def clips(s): return [a.get('name','') for a in s.j.get('animations',[])]
    def world(s,clip=None,at=0.):
        L=[]
        for n in s.j['nodes']: L.append([np.array(n.get('translation',[0,0,0]),float),np.array(n.get('rotation',[0,0,0,1]),float),np.array(n.get('scale',[1,1,1]),float),n.get('matrix')])
        if clip:
            c=[a for a in s.j['animations'] if a.get('name','').split('|')[-1]==clip][0]; end=max(s.acc(q['input']).max() for q in c['samplers'])
            for ch in c['channels']:
                q=c['samplers'][ch['sampler']]; t=s.acc(q['input'])[:,0]; v=s.acc(q['output']); path=ch['target']['path']; 
                if path=='weights' or 'node' not in ch['target']: continue
                if q.get('interpolation')=='CUBICSPLINE': v=v[1::3]
                x=at*end; k=int(np.clip(np.searchsorted(t,x),1,len(t)-1)) if len(t)>1 else 0
                if len(t)>1:
                    f=np.clip((x-t[k-1])/max(1e-9,t[k]-t[k-1]),0,1); a0,a1=v[k-1],v[k]
                    if path=='rotation' and a0@a1<0: a1=-a1
                    val=a0+(a1-a0)*f
                else: val=v[0]
                L[ch['target']['node']][{'translation':0,'rotation':1,'scale':2}[path]]=val
        M=[None]*len(L)
        def W(i):
            if M[i] is None:
                t,r,sc,m=L[i]; m4=np.eye(4)
                if m: m4=np.array(m).reshape(4,4).T
                else: m4[:3,:3]=quat(r)*sc; m4[:3,3]=t
                M[i]=(W(s.par[i])@m4) if i in s.par else m4
            return M[i]
        return [W(i) for i in range(len(L))]
    def color(s,mi,uv,vc):
        m=s.j['materials'][mi] if mi is not None else {}; p=m.get('pbrMetallicRoughness',{}); e=m.get('extensions',{}).get('KHR_materials_pbrSpecularGlossiness',{})
        f=np.array(p.get('baseColorFactor',e.get('diffuseFactor',[1,1,1,1])))[:3]; c=np.repeat(f[None],len(uv) if uv is not None else 1,0); tx=p.get('baseColorTexture') or e.get('diffuseTexture')
        if tx and uv is not None:
            si=s.j['textures'][tx['index']]['source']
            if si not in s.img:
                im=s.j['images'][si]
                if 'uri' in im: d=open(os.path.join(s.dir,im['uri']),'rb').read()
                else: v=s.j['bufferViews'][im['bufferView']]; o=v.get('byteOffset',0); d=s.bufs[0][o:o+v['byteLength']]
                s.img[si]=np.asarray(Image.open(io.BytesIO(d)).convert('RGB'))/255.
            I=s.img[si]; h,w=I.shape[:2]; t=I[(np.floor(uv[:,1]*h).astype(int)%h),(np.floor(uv[:,0]*w).astype(int)%w)]; c=c*(t**2.2)
        if vc is not None: c=c*vc[:,:3]
        return c**(1/2.2), m.get('name','')
    def mesh(s,skip=()):
        """bind-space vertices, faces, face colors, face material names, joints (node ids), weights, bind matrices per joint"""
        P,F,C,J,Wt,NM=[],[],[],[],[],[]; binds={}; n0=0
        base=s.world()
        for i,n in enumerate(s.j['nodes']):
            if 'mesh' not in n or any(k in n.get('name','') for k in skip): continue
            sk=s.j['skins'][n['skin']] if 'skin' in n else None
            for q in s.j['meshes'][n['mesh']]['primitives']:
                A=q['attributes']; p=s.acc(A['POSITION']).astype(float); f=(s.acc(q['indices']).astype(int).reshape(-1,3) if 'indices' in q else np.arange(len(p)).reshape(-1,3))
                uv=s.acc(A['TEXCOORD_0']).astype(float) if 'TEXCOORD_0' in A else None; vc=None
                c,name=s.color(q.get('material'),uv[f].mean(1) if uv is not None else None,None); c=np.repeat(c,len(f),0) if len(c)==1 else c
                if sk:
                    ib=s.acc(sk['inverseBindMatrices']).reshape(-1,4,4).transpose(0,2,1); js=np.array(sk['joints']); ji=js[s.acc(A['JOINTS_0']).astype(int)]; w=s.acc(A['WEIGHTS_0']).astype(float)
                    # one bind matrix per node: different skins may differ, so key by (skin,node)
                    key=n['skin']*1000+ji; 
                    for a,jn in enumerate(js): binds[n['skin']*1000+int(jn)]=ib[a]
                else:
                    key=np.full((len(p),4),900000+i); w=np.tile([1.,0,0,0],(len(p),1)); binds[900000+i]=np.eye(4)
                P.append(p);F.append(f+n0);C.append(c);J.append(key);Wt.append(w/np.maximum(w.sum(1,keepdims=True),1e-9));NM+= [name]*len(f); n0+=len(p)
        return np.vstack(P),np.vstack(F),np.vstack(C),NM,np.vstack(J),np.vstack(Wt),binds
    def pose(s,binds,clip=None,at=0.,tweak=None):
        M=s.world(clip,at); 
        return {k:M[k%1000 if k<900000 else k-900000]@b for k,b in binds.items()}
def skin(P,J,W,M):
    keys=sorted(M); ix={k:i for i,k in enumerate(keys)}; A=np.array([M[k][:3] for k in keys]); jj=np.vectorize(lambda k:ix.get(k,0))(J)
    h=np.c_[P,np.ones(len(P))]; return np.einsum('nk,nkij,nj->ni',W,A[jj],h)
def draw(V,F,C,size=150,yaw=.6):
    """quick look"""
    c,s=np.cos(yaw),np.sin(yaw); X=np.c_[V[:,0]*c+V[:,2]*s,V[:,1],-V[:,0]*s+V[:,2]*c]; pit=.2; X=np.c_[X[:,0],X[:,1]*np.cos(pit)-X[:,2]*np.sin(pit),X[:,1]*np.sin(pit)+X[:,2]*np.cos(pit)]
    lo,hi=X.min(0),X.max(0); k=(size-10)/max(hi[0]-lo[0],hi[1]-lo[1],1e-9); S=np.c_[(X[:,0]-(lo[0]+hi[0])/2)*k+size/2,size/2-(X[:,1]-(lo[1]+hi[1])/2)*k]
    from PIL import ImageDraw
    im=Image.new('RGB',(size,size),(120,150,180)); d=ImageDraw.Draw(im); T=X[F]; n=np.cross(T[:,1]-T[:,0],T[:,2]-T[:,0]); n/=np.linalg.norm(n,axis=1,keepdims=True)+1e-12
    l=np.clip(np.abs(n@np.array([.4,.7,.6])),0,1)*.7+.3
    for i in np.argsort(T[:,:,2].mean(1)): d.polygon([tuple(S[v]) for v in F[i]],fill=tuple(int(255*min(1,x*l[i])) for x in C[i]))
    return im

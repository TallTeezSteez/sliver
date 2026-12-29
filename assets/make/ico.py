import struct,io
from logo import draw
out=[]
for n in (16,20,24,32,40,48,64,256):
    im=draw(n,'A')
    if n==256:
        b=io.BytesIO(); im.save(b,'PNG'); d=b.getvalue()
    else:
        px=im.transpose(1).tobytes('raw','BGRA'); d=struct.pack('<IiiHHIIiiII',40,n,n*2,1,32,0,0,0,0,0,0)+px+bytes(((n+31)//32*4)*n)
    out.append((n,d))
o=6+16*len(out); h=struct.pack('<HHH',0,1,len(out)); 
for n,d in out: h+=struct.pack('<BBBBHHII',n%256,n%256,0,0,1,32,len(d),o); o+=len(d)
open('logo.ico','wb').write(h+b''.join(d for _,d in out)); draw(512,'A').save('Sliver logo.png')

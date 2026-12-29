import cairocffi as c, math
from PIL import Image
def hx(h): return tuple(int(h[i:i+2],16)/255 for i in (1,3,5))
def rr(x,a,b,w,h,r):
    x.new_sub_path(); x.arc(a+w-r,b+r,r,-math.pi/2,0); x.arc(a+w-r,b+h-r,r,0,math.pi/2); x.arc(a+r,b+h-r,r,math.pi/2,math.pi); x.arc(a+r,b+r,r,math.pi,1.5*math.pi); x.close_path()
def grad(x0,y0,x1,y1,stops):
    g=c.LinearGradient(x0,y0,x1,y1)
    for p,h in stops: g.add_color_stop_rgb(p,*hx(h))
    return g
def draw(n,kind):
    s=c.ImageSurface(c.FORMAT_ARGB32,n,n); x=c.Context(s); x.scale(n/100,n/100); small=n<=24
    m=2 if small else 4
    if kind=='A':   # two panes and the bright slice between them, leaning
        rr(x,m,m,100-2*m,100-2*m,22); x.set_source(grad(0,0,100,100,[(0,'#CBA6F7'),(1,'#7287FD')])); x.fill_preserve(); x.clip()
        k=13 if not small else 15; g=5 if not small else 7
        def slab(cx,w): x.move_to(cx+14-w/2,-5); x.line_to(cx+14+w/2,-5); x.line_to(cx-14+w/2,105); x.line_to(cx-14-w/2,105); x.close_path()
        slab(62,k+2*g); x.set_source_rgb(*hx('#181825')); x.fill()
        slab(62,k); x.set_source(grad(0,0,0,100,[(0,'#F9E2AF'),(1,'#FAB387')])); x.fill()
    if kind=='B':   # dark tile, a wide window and a sliver of another
        rr(x,m,m,100-2*m,100-2*m,22); x.set_source(grad(0,0,100,100,[(0,'#313244'),(1,'#181825')])); x.fill()
        rr(x,20,22,38,56,8); x.set_source(grad(20,22,58,78,[(0,'#CBA6F7'),(1,'#89B4FA')])); x.fill()
        rr(x,66,22,14,56,7); x.set_source(grad(0,22,0,78,[(0,'#F9E2AF'),(1,'#FAB387')])); x.fill()
    if kind=='C':   # S out of two offset panes with a slice
        rr(x,m,m,100-2*m,100-2*m,22); x.set_source(grad(0,0,100,100,[(0,'#313244'),(1,'#181825')])); x.fill()
        rr(x,20,20,44,27,8); x.set_source(grad(20,20,64,47,[(0,'#CBA6F7'),(1,'#B4BEFE')])); x.fill()
        rr(x,36,53,44,27,8); x.set_source(grad(36,53,80,80,[(0,'#89B4FA'),(1,'#74C7EC')])); x.fill()
        rr(x,70,20,10,27,5); x.set_source_rgb(*hx('#FAB387')); x.fill()
        rr(x,20,53,10,27,5); x.set_source_rgb(*hx('#FAB387')); x.fill()
    s.flush(); return Image.frombuffer('RGBA',(n,n),bytes(s.get_data()),'raw','BGRa',s.get_stride(),1).copy()
if __name__=='__main__':
    im=Image.new('RGBA',(1100,520),'#202020'); im.paste('#F3F3F3',(0,260,1100,520))
    for row in (0,260):
        for i,k in enumerate('ABC'):
            x=20+i*360
            a=draw(180,k); im.alpha_composite(a,(x,row+40))
            for j,n in enumerate((48,32,24,16)): b=draw(n,k); im.alpha_composite(b,(x+200+(j%2)*60,row+50+(j//2)*70))
            b=draw(16,k).resize((64,64),0); im.alpha_composite(b,(x+200,row+185))
    im.save('sheet.png')

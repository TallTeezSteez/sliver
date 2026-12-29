from PIL import Image,ImageDraw
D=(30,30,46)
def base(c):
    i=Image.new('RGBA',(288,288),(0,0,0,0));d=ImageDraw.Draw(i);d.rounded_rectangle((8,8,280,280),56,fill=c);return i,d
i,d=base((203,166,247)); d.line([(108,92),(56,144),(108,196)],fill=D,width=22,joint='curve'); d.line([(180,92),(232,144),(180,196)],fill=D,width=22,joint='curve'); d.line([(160,76),(128,212)],fill=D,width=20); i.save('Coding.png')
i,d=base((250,179,135)); d.ellipse((72,72,216,216),outline=D,width=20)
for l in ([(144,44),(144,108)],[(144,180),(144,244)],[(44,144),(108,144)],[(180,144),(244,144)]): d.line(l,fill=D,width=20)
i.save('Gaming.png')
i,d=base((166,227,161)); d.rounded_rectangle((64,60,132,132),12,fill=D);d.rounded_rectangle((152,60,224,176),12,fill=D);d.rounded_rectangle((64,152,132,228),12,fill=D);d.rounded_rectangle((152,196,224,228),12,fill=D); i.save('Everyday.png')
i,d=base((137,180,250)); d.rounded_rectangle((64,64,224,224),18,fill=D); d.rectangle((104,64,184,120),fill=(137,180,250)); d.rounded_rectangle((96,152,192,224),8,fill=(137,180,250)); i.save('Save Layout.png')
for n in('Coding','Gaming','Everyday','Save Layout'):
    m=Image.open(n+'.png'); m.save(n+'.ico',sizes=[(16,16),(32,32),(48,48),(256,256)])

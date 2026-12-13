from PIL import Image, ImageDraw
INK=(34,30,38,255); S=(142,144,154,255); W=(186,190,200,255); D=(100,102,114,255); DD=(72,74,86,255)
EYE=(255,170,60,255); EYEC=(255,236,170,255); SOCK=(40,30,34,255)
def outline(im):
    px=im.load(); w,h=im.size; out=im.copy(); op=out.load()
    for y in range(h):
        for x in range(w):
            if px[x,y][3]==0:
                for dx,dy in((1,0),(-1,0),(0,1),(0,-1)):
                    X,Y=x+dx,y+dy
                    if 0<=X<w and 0<=Y<h and px[X,Y][3]!=0 and px[X,Y]!=INK: op[x,y]=INK;break
    return out
def shade(d,box,base=S,hi=W,lo=D):
    x0,y0,x1,y1=box
    d.ellipse(box,fill=lo); d.ellipse((x0,y0,x1-1,y1-2),fill=base); d.ellipse((x0+2,y0+1,x0+(x1-x0)//2,y0+(y1-y0)//2-1),fill=hi)
def arm(d,side,back=False):
    # upper arm out from the shoulder, forearm straight up, fist on top; a round bicep on the upper arm
    s=side
    cx=16+s*10
    d.rectangle((min(16+s*7,cx),19,max(16+s*7,cx),22),fill=S)            # upper arm
    shade(d,(cx-3 if s>0 else cx-3,15,cx+3,21))                          # bicep bulge
    fx=16+s*12
    d.rectangle((fx-1,9,fx+1,17),fill=S); d.line((fx+s,9,fx+s,17),fill=D)  # forearm
    d.rectangle((fx-2,6,fx+2,10),fill=W if not back else S); d.line((fx-2,10,fx+2,10),fill=D)  # fist
    d.point((fx-1,8),fill=D); d.point((fx+1,8),fill=D)
def south():
    im=Image.new('RGBA',(32,32),(0,0,0,0)); d=ImageDraw.Draw(im)
    arm(d,-1); arm(d,1)
    shade(d,(8,8,23,24))                               # cranium
    d.rectangle((11,22,20,27),fill=S); d.rectangle((11,26,20,27),fill=D)   # jaw
    d.ellipse((10,14,14,19),fill=SOCK); d.ellipse((17,14,21,19),fill=SOCK)  # sockets
    d.rectangle((11,16,13,17),fill=EYE); d.point((12,16),fill=EYEC)
    d.rectangle((18,16,20,17),fill=EYE); d.point((19,16),fill=EYEC)
    d.polygon([(15,20),(16,20),(17,22),(14,22)],fill=SOCK)                 # nose
    for x in (12,14,16,18): d.line((x,24,x,26),fill=DD)                    # teeth
    d.line((11,23,20,23),fill=DD)
    d.line((13,10,14,12),fill=D); d.line((14,12,13,13),fill=D)             # a crack
    return outline(im)
def north():
    im=Image.new('RGBA',(32,32),(0,0,0,0)); d=ImageDraw.Draw(im)
    arm(d,-1,True); arm(d,1,True)
    shade(d,(8,8,23,24),base=S,hi=S,lo=D)
    d.rectangle((11,22,20,24),fill=D)
    # the butt: two round cheeks low on the back
    shade(d,(9,19,16,27)); shade(d,(15,19,22,27))
    d.line((15,20,15,27),fill=DD); d.line((16,21,16,27),fill=INK)
    d.line((18,10,17,12),fill=D); d.line((17,12,19,14),fill=D)
    return outline(im)
def east():
    im=Image.new('RGBA',(32,32),(0,0,0,0)); d=ImageDraw.Draw(im)
    # butt sticking out at the back (left)
    shade(d,(5,18,12,26)); d.arc((5,18,12,26),300,60,fill=DD)
    shade(d,(8,8,23,23))
    d.rectangle((15,21,23,27),fill=S); d.rectangle((15,26,23,27),fill=D)   # jaw, forward
    d.ellipse((17,13,22,18),fill=SOCK); d.rectangle((19,15,21,16),fill=EYE); d.point((20,15),fill=EYEC)
    d.polygon([(23,18),(24,20),(22,20)],fill=SOCK)
    for x in (18,20,22): d.line((x,23,x,26),fill=DD)
    d.line((16,23,23,23),fill=DD)
    # near arm, flexed up in front of the skull's side
    d.rectangle((9,19,14,22),fill=S); shade(d,(7,14,14,21))
    d.rectangle((12,8,14,16),fill=S); d.line((14,8,14,16),fill=D)
    d.rectangle((11,5,15,9),fill=W); d.line((11,9,15,9),fill=D)
    return outline(im)
for n,f in(('south',south),('north',north),('east',east)): f().save(f'doom_dropper_{n}.png')
# Doom Core icon: a glowing green crystal
G=(70,220,110,255); GL=(190,255,200,255); GD=(28,140,72,255); GDD=(18,90,52,255)
im=Image.new('RGBA',(16,16),(0,0,0,0)); d=ImageDraw.Draw(im)
d.polygon([(8,1),(12,5),(11,12),(8,14),(5,12),(4,5)],fill=G)
d.polygon([(8,1),(8,14),(11,12),(12,5)],fill=GD)
d.polygon([(8,1),(12,5),(8,6),(4,5)],fill=GL)
d.line((8,6,8,14),fill=GDD); d.point((6,7),fill=GL); d.point((6,8),fill=GL)
im=outline(im); d=ImageDraw.Draw(im)
for p in((2,3),(13,2),(14,10),(1,11)): d.point(p,fill=(150,255,170,200))
im.save('icon_doom_core.png')
sheet=Image.new('RGBA',(32*3+16,32),(60,120,60,255))
for i,n in enumerate(('south','east','north')):
    s=Image.open(f'doom_dropper_{n}.png'); sheet.paste(s,(i*32,0),s)
sheet.paste(im,(96,8),im)
sheet.resize((sheet.width*8,sheet.height*8),Image.NEAREST).save('sheet.png')

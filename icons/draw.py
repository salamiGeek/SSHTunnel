from PIL import Image,ImageDraw
import math,io,struct
def make(n,badge):
 s=8*n
 im=Image.new('RGBA',(s,s))
 d=ImageDraw.Draw(im)
 def xy(*a):return tuple(round(x*s/128) for x in a)
 def w(x):return max(1,round(x*s/128))
 mask=Image.new('L',(s,s));ImageDraw.Draw(mask).rounded_rectangle(xy(2,2,126,126),radius=w(29),fill=255)
 for i in range(s):
  k=i/s
  d.line((0,i,s,i),fill=(round(28-15*k),round(127-78*k),round(244-103*k)))
 im.putalpha(mask)

 d.rounded_rectangle(xy(23,20,101,129),radius=w(39),fill='#f2faff')
 d.rectangle(xy(21,100,103,129),fill=(0,0,0,0))
 d.rounded_rectangle(xy(39,36,85,126),radius=w(23),fill='#092c69')
 d.rectangle(xy(39,63,85,100),fill='#092c69')
 # clip the arch at its footing
 bg=Image.new('RGBA',im.size); g=ImageDraw.Draw(bg)
 for i in range(s):
  k=i/s
  g.line((0,i,s,i),fill=(round(28-15*k),round(127-78*k),round(244-103*k)))
 bg.putalpha(mask)
 im.paste(bg.crop((0,w(101),s,s)),(0,w(101)))
 for color,thick in [('#092c69',25),('#47ffda',13)]:
  d.line(xy(58,73,109,73),fill=color,width=w(thick))
  d.line(xy(92,55,110,73,92,91),fill=color,width=w(thick),joint="curve")
  for a,b in [(58,73),(92,55),(92,91),(110,73)]:
   r=thick/2;d.ellipse(xy(a-r,b-r,a+r,b+r),fill=color)
 if badge:
  d.ellipse(xy(77,77,128,128),fill='#092454')
  d.ellipse(xy(84,84,121,121),fill=badge)
 return im.resize((n,n),Image.LANCZOS)
for name,color in [('Tunnel',None),('Online','#38ef87'),('Waiting','#ffba35'),('Error','#ff525e'),('Idle','#cbd5e1')]:
 sizes=[16,20,24,32,40,48,64,128,256]
 frames=[make(n,color) for n in sizes]
 frames[-1].save('icons/'+name+'.ico',sizes=[(n,n) for n in sizes],append_images=frames[:-1])
 if not color: frames[-1].save('icons/Preview.png')


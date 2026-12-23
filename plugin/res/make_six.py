# Draws our own "6" glyph cell (256x384, = 3x one cell of the game's 6-digit atlas) in the game's digit style:
# fill colour of the game's 4/5 glyphs (41,195,66), soft dark drop shadow. Font: Windows Bahnschrift Regular.
# Needs Python with Pillow. Output: stability_six.png next to this file.
import os
from PIL import Image, ImageDraw, ImageFont, ImageFilter, ImageChops
S=3; CW=256; H=384
f=ImageFont.truetype('C:/Windows/Fonts/bahnschrift.ttf', 400); f.set_variation_by_name('Regular')
m=Image.new('L',(600,600),0); ImageDraw.Draw(m).text((50,0),'6',font=f,fill=255); m=m.crop(m.getbbox())
th=98*S; tw=62*S
m=m.resize((tw,th),Image.LANCZOS)
cell=Image.new('L',(CW,H),0); cell.paste(m,((CW-tw)//2+2*S,16*S))
cell=cell.filter(ImageFilter.GaussianBlur(0.8*S))
sh=ImageChops.offset(cell,2*S,2*S).filter(ImageFilter.GaussianBlur(2*S)).point(lambda a:int(a*0.75))
out=Image.new('RGBA',(CW,H),(8,36,16,0)); out.putalpha(sh)
fill=Image.new('RGBA',(CW,H),(41,195,66,255)); fill.putalpha(cell)
out.alpha_composite(fill)
out.save(os.path.join(os.path.dirname(os.path.abspath(__file__)),'stability_six.png'))

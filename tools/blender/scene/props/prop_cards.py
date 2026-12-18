"""给设计评审整理模型机位。只排版使用原工程渲出的 PNG，不替它们重新描光。"""
import json
from pathlib import Path
import sys
from PIL import Image,ImageChops,ImageDraw,ImageFont

root=Path(__file__).resolve().parents[4]
new,old=map(Path,sys.argv[1:3])
data=json.loads((root/'checkers-brawl'/'Assets'/'Art'/'Models'/'GameplayProps'/'prop-index.json').read_text(encoding='utf8'))
ui=Path(r'C:\Windows\Fonts\msyh.ttc')
bold=Path(r'C:\Windows\Fonts\msyhbd.ttc')
gen='unity/detail' if (new/'unity'/'detail'/'CloudBudReady.png').exists() else 'blender'
source="Unity PostLine 实拍" if gen.startswith('unity') else "Blender 模型检查"
suffix='-unity' if gen.startswith('unity') else ''
ink='#111722'
tile='#202837'
edge='#364255'
white='#edf4fb'
muted='#b0bfd1'
teal='#91e5ce'


def font(n,strong=False):
    return ImageFont.truetype(str(bold if strong else ui),n)


def caption(im,color,title,subtitle):
    draw=ImageDraw.Draw(im)
    draw.text((40,25),title,font=font(36,True),fill=white)
    draw.text((42,75),subtitle,font=font(17),fill=muted)
    draw.line((42,110,im.width-42,110),fill=color,width=2)


def card(im,at,sz,image,label,tag=''):
    x,y=at
    w,h=sz
    d=ImageDraw.Draw(im)
    d.rounded_rectangle((x,y,x+w,y+h),radius=15,fill=tile,outline=edge,width=2)
    r=Image.open(image).convert('RGB')
    maxsize=(w-20,h-66)
    r.thumbnail(maxsize,Image.Resampling.LANCZOS)
    im.paste(r,(x+(w-r.width)//2,y+9+(maxsize[1]-r.height)//2))
    d.text((x+14,y+h-48),label,font=font(20,True),fill=white)
    if tag:
        d.text((x+w-13,y+h-27),tag,font=font(12),fill=muted,anchor='rd')


W,H=1592,940
art=Image.new('RGB',(W,H),ink)
caption(art,teal,'空投抽卡入口 · 三种形态',f'{source}／同一抽卡入口的三种造型。每列上是待领，下是触发；口内不显示卡或实体物资。')
for i,(k,label,m) in enumerate([('CloudBud','浮云陶苞','厚釉花苞 · 金色内釉'),
                               ('DataCapsule','矩阵折翼','薄荷发光带 · 滑翼'),
                               ('GlacierClasp','极光冰颌','厚冰开合 · 暖内胆')]):
    x=42+i*505
    for j,(pose,state) in enumerate([('Ready','待领取'),('Triggered','触发')]):
        card(art,(x,135+j*385),(478,367),new/gen/(k+pose+'.png'),label+' / '+state,m)
art.save(new/('airdrop-forms'+suffix+'.png'))

if not suffix:
    s=Image.new('RGB',(1592,930),ink)
    caption(s,teal,'轮廓检查：去掉有意之外的折面','Blender 相同材质检查机位。圆面要求连续，硬切面、分件与矿纹保留。左旧，右现。')
    for i,(key,label) in enumerate([('SpringBanana','弹跳蕉'),('ArmorShell','铁甲护壳'),('SpringBoots','弹簧靴'),
                                    ('BatteryBoard','电池板'),('AirdropSupply','箱形探索对照'),('ScopeLens','目镜')]):
        x=35+(i%3)*513
        y=137+(i//3)*385
        for j,folder in enumerate((old,new)):
            card(s,(x+252*j,y),(237,348),folder/'blender'/(key+'.png'),label,'旧版' if not j else '连续曲面')
    s.save(new/'curve-before-after.png')


groups={}
for item in data['items']:
    groups.setdefault(item['group'],[]).append(item)
W=1648
sheet=Image.new('RGB',(W,130+308*len(groups)),ink)
caption(sheet,teal,'跳棋乱斗 / 道具图鉴',source+'。模型只提供造型；战斗发放与抽卡另接。')
d=ImageDraw.Draw(sheet)
for i,(group,items) in enumerate(groups.items()):
    y=136+i*308
    d.text((40,y+6),group,font=font(23,True),fill=teal)
    for j,it in enumerate(items):
        card(sheet,(38+j*319,y+43),(304,249),new/gen/(it['name']+'.png'),it['label'],it['name'])
sheet.save(new/('catalog'+suffix+'.png'))
if gen.startswith('unity'):
    labels=['空投 · 待领','空投 · 触发','箱形探索对照','武器','投掷物','弹药','构筑']
    tile=Image.new('RGB',(1350,135+209*len(labels)),ink)
    caption(tile,teal,'实战像素密度检查','Unity PostLine 同一真实投影：每米 36 艺术像素，保持 2× 原像素。只裁空背景，不缩放模型图。')
    d=ImageDraw.Draw(tile)
    for r,label in enumerate(labels):
        img=Image.open(new/'unity'/('native-'+str(r)+'.png')).convert('RGB')
        w,h=img.size
        img=img.crop(((w-990)//2,(h-181)//2-24,(w+990)//2,(h+181)//2-24))
        background=Image.new('RGB',img.size,img.getpixel((0,0)))
        if not ImageChops.difference(img,background).getbbox():
            raise ValueError(f'原始像素裁切后没有道具：{r} {label}')
        y=132+r*209
        d.text((41,y+55),label,font=font(21,True),fill=teal)
        tile.paste(img,(257,y))
    tile.save(new/'native-density.png')
print((new/('airdrop-forms'+suffix+'.png')).stat().st_size,(new/('catalog'+suffix+'.png')).stat().st_size)

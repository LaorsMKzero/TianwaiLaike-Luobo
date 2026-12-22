"""Generate health-card glyphs on a 1024-unit grid. Neutral ink is tinted by the card."""
from pathlib import Path
from math import sin, cos, pi
from PIL import Image, ImageDraw, ImageChops, ImageFilter
import sys

SIZE = 1024
SIDE = 96
EDGE = 10
WHITE = (255, 255, 255, 255)
SHADE = (242, 248, 255, 85)
CLEAR = (0, 0, 0, 0)


def dot(x,y,r,fill=WHITE):
    draw.ellipse((x-r,y-r,x+r,y+r), fill)


def line(coords, width=54, ink=WHITE):
    draw.line(coords, fill=ink, width=width, joint="curve")
    for x,y in (coords[0],coords[-1]):
        dot(x,y,width//2,ink)


def polygon(coords, width=48):
    draw.polygon(coords, fill=SHADE)
    line(coords+[coords[0]], width)


def circle(x,y,r,width=46,fill=None):
    draw.ellipse((x-r,y-r,x+r,y+r), fill, WHITE, width)


def point(angle, distance, x=512, y=512):
    a=angle*pi/180
    return (round(x+distance*cos(a)),round(y+distance*sin(a)))


def arc(x,y,r,lo,hi,width=54):
    line([point(a,r,x,y) for a in range(lo,hi+1)],width)


def eye():
    upper=[(74+round(876*i/80),512-round(260*sin(i*pi/80))) for i in range(81)]
    polygon(upper+[(x,1024-y) for x,y in reversed(upper)],55)
    circle(512,512,207,49,CLEAR)
    dot(512,512,91)
    dot(563,454,37,CLEAR)


def snow():
    for a in range(30,390,60):
        line([point(a,95),point(a,422)],58)
        for b in (-48,48):
            px,py=point(a,202)
            line([(px,py),point(a+b,170,px,py)],52)
    polygon([point(a,133) for a in range(30,390,60)],44)


def chip():
    for k in (335,512,689):
        for lo,hi in ((87,204),(820,937)):
            line([(k,lo),(k,hi)],55)
            line([(lo,k),(hi,k)],55)
    polygon([(213,293),(293,213),(811,213),(811,811),(213,811)],51)
    line([(339,499),(466,626),(697,385)],71)


def speaker():
    polygon([(103,401),(276,401),(490,212),(490,812),(276,623),(103,623)],54)
    line([(278,410),(278,614)],37)
    for radius in (240,414):
        arc(499,512,radius,-50,50,61)


def converter():
    for a in (0,180):
        arc(512,512,385,a-87,a+55,53)
        x,y=point(a+55,385)
        line([point(a-73,163,x,y),(x,y),point(a+3,163,x,y)],56)
    draw.polygon([(527,204),(685,204),(535,454),(692,454),
                  (336,832),(453,559),(311,559)],fill=WHITE)


def repair():
    polygon([(512,90),(855,219),(855,481),(824,632),(747,761),(645,846),
             (512,927),(379,846),(277,761),(200,632),(169,481),(169,219)],54)
    draw.rectangle((461,298,563,689),WHITE)
    draw.rectangle((317,442,707,544),WHITE)


def generic():
    polygon([point(30+a,410) for a in range(0,360,60)],55)
    for a in (90,210,330):
        line([(512,512),point(a,403)],48)


def tile_with_outline(image):
    # Only expand into the exterior. Transparent holes keep their original shape.
    alpha=image.getchannel("A")
    exterior=alpha.point(lambda a: 255 if a else 0)
    ImageDraw.floodfill(exterior,(0,0),128)
    edge=ImageChops.multiply(alpha.filter(ImageFilter.MaxFilter(EDGE*2+1)),
                             exterior.point(lambda n: 255 if n==128 else 0))
    result=Image.new('RGBA',image.size,(2,5,9,0))
    result.putalpha(edge)
    result.alpha_composite(image)
    return result.resize((SIDE,SIDE),Image.Resampling.LANCZOS)


if __name__=="__main__":
    icons=(eye,snow,chip,speaker,converter,repair,generic)
    atlas=Image.new("RGBA",(SIDE*len(icons),SIDE))
    for i,render in enumerate(icons):
        mask=Image.new("RGBA",(SIZE,SIZE))
        draw=ImageDraw.Draw(mask)
        render()
        tile=tile_with_outline(mask)
        bounds=tile.getbbox()
        assert min(*bounds[:2],SIDE-bounds[2],SIDE-bounds[3])>0
        atlas.paste(tile,(SIDE*i,0))
    output = Path(sys.argv[1])
    output.mkdir(parents=True, exist_ok=True)
    atlas.save(output / "moduleGlyphs.png", optimize=True)

    pulse = Image.new("RGBA", (160, 160))
    ImageDraw.Draw(pulse).line(
        [(4,87),(40,87),(60,32),(86,130),(109,66),(121,87),(156,87)],
        fill="white", width=12, joint="curve")
    pulse.save(output / "pulse.png", optimize=True)

    charge = Image.new("RGBA", (160, 160))
    ImageDraw.Draw(charge).polygon(
        [(83,9),(131,9),(92,65),(135,65),(52,155),(68,94),(30,94)], fill="white")
    charge.save(output / "charge.png", optimize=True)

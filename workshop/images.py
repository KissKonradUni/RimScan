"""Pictures for the Workshop page, in the style of the other [K52] mods (building_structures_rw_mod/design/workshop_images.py).
Some contain art of the game, so they go to .dev/workshop and are not committed. Also makes About/Preview.png, and page.png, which shows
roughly how the page will look. The screenshot comes from: SCREEN="1800 1200 1.5" tools/mod.sh test page "0,shot:window,close" --
brrainz.harmony ludeon.rimworld "fixture:Downloader=Totally Normal Chairs" "fixture:Starter=Portrait Maker" "fixture:Loader=Plugin Framework\""""
import html, re, shutil, subprocess, tempfile
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / '.dev/workshop'
PARTS = OUT / 'parts'
PARTS.mkdir(parents=True, exist_ok=True)

shutil.copy('/usr/share/icons/hicolor/256x256/apps/claude-desktop.png', PARTS / 'claude.png')
shutil.copy(ROOT / 'art/Logo-512.png', PARTS / 'logo.png')
for name in ('Dangerous', 'WorthALook'):
    shutil.copy(ROOT / f'src/RimScan.Mod/Textures/RimScan/{name}.png', PARTS / f'{name}.png')
Image.open(ROOT / '.dev/page/Screenshots/window.png').convert('RGB').crop((20, 240, 2230, 1260)).save(PARTS / 'window.png')

CSS = '''<meta charset=utf8><style>*{box-sizing:border-box;margin:0}body{font-family:"Liberation Sans",Arial;color:#fff;background:#3a4550}
.p{background:linear-gradient(#414d59,#343e48);border:3px solid #6f7d8a;box-shadow:inset 0 0 0 3px #252d35;position:relative;overflow:hidden}
h1{font-size:84px;line-height:1.02;letter-spacing:-1px;text-shadow:0 4px 0 #1c2229}
h2{font-size:44px;line-height:1.1}
.m{background:#1b2127;border:2px solid #5c6873;padding:18px 24px;font-size:29px}.m div{display:flex;justify-content:space-between;line-height:45px;gap:30px}
.bad{color:#e0584e}.good{color:#63c763}.bar{height:26px;background:#0e1114;border:2px solid #5c6873;margin-bottom:10px;position:relative}.bar i{position:absolute;inset:0;background:#c9a13c}
.c{border:3px solid #1b2127;outline:2px solid #6f7d8a;background-size:cover;background-position:center}
.l{background:#1b2127;color:#fff;text-align:center;font-size:28px;line-height:46px}
.k{background:#1b2127;border:2px solid #5c6873;padding:18px 20px}.s{color:#d3dae0}</style>'''

EYE = '''<svg width=172 height=172 viewBox="0 0 172 172"><rect x=9 y=9 width=154 height=154 rx=34 fill="#4f7f78"/>
<path d="M32 88 Q86 34 140 88 Q86 142 32 88 Z" fill="#f4f5f3"/><circle cx=86 cy=88 r=25 fill="#1d1a18"/><circle cx=95 cy=79 r=8 fill="#fff"/>
<path d="M36 58 Q86 20 136 58" fill="none" stroke="#f4f5f3" stroke-width=9 stroke-linecap=round /></svg>'''
DOT = '<svg width=40 height=40 viewBox="0 0 18 18"><circle cx=9 cy=9 r=4 fill="#aab4bd"/></svg>'
TICK = '<svg width=40 height=40 viewBox="0 0 18 18"><path d="M3 9.5 L7.5 14 L15.5 4" fill=none stroke="#63c763" stroke-width=3 stroke-linecap=round stroke-linejoin=round /></svg>'
RED, YELLOW = '<img src=parts/Dangerous.png width=40>', '<img src=parts/WorthALook.png width=40>'

# ---- Small drawings, with the outline and the faces of the mod icons ----
INK = 'stroke="#1d1a18" stroke-width="6" stroke-linejoin="round" stroke-linecap="round"'

def smile(x, y):
    """A face with its middle at this point."""
    return (f'<circle cx={x - 13} cy={y - 8} r=4.5 fill="#1d1a18"/><circle cx={x + 13} cy={y - 8} r=4.5 fill="#1d1a18"/>'
        f'<path d="M{x - 11} {y + 4} Q{x} {y + 15} {x + 11} {y + 4}" fill="none" {INK.replace('"6"', '"5"')}/>')

def drawing(shapes, size):
    return f'<svg width={size} height={size} viewBox="0 0 128 128">{shapes}</svg>'

# A gear, a plaster, a camera, a speedometer, and a page that goes up.
GEAR = ''.join(f'<rect x=53 y=8 width=22 height=24 rx=4 fill="#8fa3b3" {INK} transform="rotate({i * 45} 64 64)"/>' for i in range(8)) + f'<circle cx=64 cy=64 r=40 fill="#a9bccb" {INK}/>' + smile(64, 64)
PLASTER = f'<g transform="rotate(-24 64 64)"><rect x=8 y=36 width=112 height=56 rx=26 fill="#e8b98a" {INK}/><rect x=38 y=36 width=52 height=56 fill="#f3d5b3" {INK}/><g fill="#b98a5c"><circle cx=24 cy=56 r=3.5 /><circle cx=24 cy=72 r=3.5 /><circle cx=104 cy=56 r=3.5 /><circle cx=104 cy=72 r=3.5 /></g>{smile(64, 64)}</g>'
CAMERA = f'<path d="M42 34 L50 20 L78 20 L86 34" fill="#7f8b95" {INK}/><rect x=10 y=34 width=108 height=72 rx=12 fill="#97a4ae" {INK}/><circle cx=64 cy=70 r=29 fill="#d9ecee" {INK}/><circle cx=103 cy=48 r=5 fill="#c4582f"/>' + smile(64, 70)
SPEED = (f'<circle cx=64 cy=64 r=54 fill="#e9e6dc" {INK}/><g fill="none" stroke-width=10><path d="M24.2 53.3 A41.2 41.2 0 0 1 43.4 28.3" stroke="#63c763"/>'
    f'<path d="M50 25.3 A41.2 41.2 0 0 1 78 25.3" stroke="#e0b03c"/><path d="M84.6 28.3 A41.2 41.2 0 0 1 103.8 53.3" stroke="#c4582f"/></g><path d="M64 50 L82 33" {INK}/>' + smile(64, 76))
PAGE = f'<path d="M22 10 L76 10 L102 36 L102 118 L22 118 Z" fill="#f4f1e7" {INK}/><path d="M76 10 L76 36 L102 36" fill="#c9c4b4" {INK}/>' + smile(62, 68) + f'<path d="M26 122 L26 86 M12 98 L26 83 L40 98" fill="none" stroke="#1d1a18" stroke-width=17 stroke-linecap=round stroke-linejoin=round /><path d="M26 121 L26 87 M13 98 L26 84 L39 98" fill="none" stroke="#63c763" stroke-width=7 stroke-linecap=round stroke-linejoin=round />'

# For the four steps.
FILE = f'<path d="M26 10 L78 10 L104 36 L104 118 L26 118 Z" fill="#e9e6dc" {INK}/><path d="M78 10 L78 36 L104 36" fill="#bdb8a8" {INK}/><path d="M44 58 L86 58 M44 76 L86 76 M44 94 L70 94" stroke="#7f8b95" stroke-width=7 stroke-linecap=round />'
GLASS = f'<path d="M82 82 L112 112" stroke="#1d1a18" stroke-width=24 stroke-linecap=round /><path d="M86 86 L112 112" stroke="#c4582f" stroke-width=12 stroke-linecap=round /><circle cx=54 cy=54 r=40 fill="#d9ecee" {INK}/><path d="M34 50 Q38 34 54 32" fill="none" stroke="#fff" stroke-width=7 stroke-linecap=round />'
LINKS = f'<g fill="none" stroke-linecap=round><rect x=12 y=44 width=62 height=40 rx=20 stroke="#1d1a18" stroke-width=22 /><rect x=12 y=44 width=62 height=40 rx=20 stroke="#c9a13c" stroke-width=10 /><rect x=54 y=44 width=62 height=40 rx=20 stroke="#1d1a18" stroke-width=22 /><rect x=54 y=44 width=62 height=40 rx=20 stroke="#a9bccb" stroke-width=10 /></g>'
BUBBLE = f'<path d="M22 14 L106 14 Q118 14 118 26 L118 78 Q118 90 106 90 L64 90 L40 114 L40 90 L22 90 Q10 90 10 78 L10 26 Q10 14 22 14 Z" fill="#f4f5f3" {INK}/><path d="M50 40 Q52 28 65 28 Q80 29 79 42 Q78 51 65 56 L65 62" fill="none" stroke="#4f7f78" stroke-width=9 stroke-linecap=round /><circle cx=65 cy=76 r=6 fill="#4f7f78"/>'

def mood(level, rows):
    lines = ''.join(f'<div><span>{text}</span><b class={"good" if value[0] == "+" else "bad"}>{value}</b></div>' for text, value in rows)
    return f'<div class=m><div style="line-height:34px;margin-bottom:6px"><b>Mood</b><i style="font-size:27px;color:#d3dae0">*just a joke</i></div><div class=bar style="display:block"><i style="right:{100 - level}%"></i></div>{lines}</div>'

def step(picture, title, text):
    return f'<div class=k style="flex:1;text-align:center">{drawing(picture, 104)}<div style="font-size:31px;font-weight:bold;margin:8px 0 6px">{title}</div><div class=s style="font-size:25px;line-height:31px">{text}</div></div>'

def rating(icon, color, name, text, count):
    return f'<div style="display:flex;align-items:center;gap:20px;padding:13px 20px;border-bottom:2px solid #38424c">{icon}<b style="width:260px;font-size:30px;color:{color}">{name}</b><span class=s style="flex:1;font-size:25px;line-height:31px">{text}</span><b style="font-size:32px;width:70px;text-align:right">{count}</b></div>'

def example(picture, name, flagged, why):
    tick = '<svg width=42 height=42 viewBox="0 0 42 42" style="position:absolute;right:-12px;bottom:0"><circle cx=21 cy=21 r=19 fill="#3f8f43" stroke="#1b2127" stroke-width=4 /><path d="M12 21.5 L18.5 28 L30 15" fill=none stroke="#fff" stroke-width=5 stroke-linecap=round stroke-linejoin=round /></svg>'
    return (f'<div class=k style="flex:1;text-align:center;padding:18px 12px"><div style="position:relative;width:124px;margin:0 auto">{drawing(picture, 124)}{tick}</div>'
        f'<div style="font-size:27px;font-weight:bold;margin:10px 0 8px">{name}</div><div style="color:#f2bf4d;font-size:21px;line-height:26px;height:52px">{flagged}</div>'
        f'<div class=s style="font-size:22px;line-height:27px;margin-top:8px">{why}</div></div>')

pages = {
    'notice': (1280, 300, f'<div class=p style="height:300px;display:flex;align-items:center;gap:36px;padding:0 44px"><div style="display:flex;gap:4px;align-items:center">{EYE}<img src=parts/claude.png width=192 style="margin:-10px"></div>'
        '<div><div style="font-size:45px;font-weight:bold;margin-bottom:12px;line-height:50px">Designed and reviewed by me,<br>written by Claude</div>'
        '<div class=s style="font-size:27px;line-height:35px">I am a developer with 5+ years of experience, and I know my way around exploits, cryptography and memory safety. If you don\'t like AI made mods, please turn away.</div></div></div>'),
    'header': (1280, 430, '<div class=p style="height:430px;padding:34px 42px;display:flex;gap:40px"><div style="width:760px"><h1 style="margin-bottom:28px">RimScan</h1>'
        + mood(22, [('Installed 400 mods without looking', '-4'), ('A chair mod knows my passwords', '-20'), ('A thrumbo is standing guard', '+10')])
        + '</div><div style="flex:1;display:flex;align-items:center;justify-content:center"><img src=parts/logo.png width=350></div></div>'),
    'window': (1280, 641, '<div style="background:#1b2127"><div style="height:591px;background:url(parts/window.png) center/cover"></div><div class=l style="line-height:50px">The game waits until you decide</div></div>'),
    'how': (1280, 848, '<div class=p style="height:848px;padding:32px 36px"><h2 style="margin-bottom:22px">How RimScan checks a mod</h2><div style="display:flex;gap:14px;margin-bottom:26px">'
        + step(FILE, 'Read', 'It reads the program files of the mod, without running them.')
        + step(GLASS, 'Look', 'Can it start programs, go online, or find your passwords?')
        + step(LINKS, 'Connect', 'Downloading a file and then starting it is worse than each alone.')
        + step(BUBBLE, 'Ask', 'You see what it can do, and you decide.')
        + '</div><div style="display:flex;justify-content:space-between;align-items:baseline;margin-bottom:10px"><b style="font-size:32px">What the ratings mean</b><span class=s style="font-size:25px">among 525 Workshop mods</span></div><div style="background:#1b2127;border:2px solid #5c6873">'
        + rating(RED, '#ff7a6b', 'Looks dangerous', 'Similar to harmful mods, such as downloading a program and starting it. Or hidden code.', 1)
        + rating(YELLOW, '#f2bf4d', 'Worth a look', 'One strong ability, such as starting programs. You are asked about it.', 19)
        + rating(DOT, '#d3dae0', 'Notable', 'Common things, such as writing files. Only listed in the settings.', 93)
        + rating(TICK, '#63c763', 'Nothing found', 'Nothing unusual. That does not prove that the mod is safe.', 412).replace('border-bottom:2px solid #38424c', '')
        + '</div></div>'),
    'good_mods': (1280, 580, '<div class=p style="height:580px;padding:32px 36px"><h2 style="margin-bottom:12px">Good mods get flagged too</h2>'
        '<div class=s style="font-size:27px;line-height:35px;margin-bottom:20px">I trust these authors. RimScan compares code with patterns, and has no opinion on people.</div><div style="display:flex;gap:12px;margin-bottom:24px">'
        + example(GEAR, 'Harmony', 'Can change the code of other mods', 'Most mods need it to change the game.')
        + example(PLASTER, 'Prepatcher', 'Can run code from data', 'It patches the game while it loads.')
        + example(CAMERA, 'Camera mod', 'Can change your subscriptions', 'It shows other mods of its author.')
        + example(SPEED, 'Speed-up mod', 'Can run machine code', 'It has parts of the engine inside.')
        + example(PAGE, 'Shared library', 'Can go online and start programs', 'It uploads your log if you ask it to.')
        + '</div><div style="font-size:33px;font-weight:bold;text-align:center">Always ask: does it make sense for this mod to do that?</div></div>'),
    'preview': (1280, 720, '<div class=p style="height:720px;padding:40px 48px;display:flex;flex-direction:column;align-items:center;justify-content:space-between"><h1 style="font-size:150px">RimScan</h1><img src=parts/logo.png width=430></div>'),
}

def shoot(file, width, height, body, scale=1, target=None):
    file.write_text(body)
    with tempfile.TemporaryDirectory() as profile:
        subprocess.run(['chromium', '--headless', '--disable-gpu', '--hide-scrollbars', '--allow-file-access-from-files', f'--user-data-dir={profile}', f'--window-size={width},{height}',
            f'--force-device-scale-factor={scale}', f'--screenshot={target or file.with_suffix(".png")}', file.as_uri()], capture_output=True, check=True)
    file.unlink()

with ThreadPoolExecutor(3) as pool:
    list(pool.map(lambda p: shoot(OUT / f'{p[0]}.html', p[1][0], p[1][1], CSS + p[1][2]), pages.items()))
Image.open(OUT / 'preview.png').convert('RGB').resize((640, 360), 1).save(ROOT / 'src/RimScan.Mod/About/Preview.png')

# The page as it will look, roughly.
text = html.escape((ROOT / 'workshop/rimscan.txt').read_text(), quote=False)
text = re.sub(r'\[img\][^\[]*/(\w+)\.png\[/img\]', r'<img src="\1.png">', text)
text = re.sub(r'\[h2\](.*?)\[/h2\]\n', r'<h2>\1</h2>', text)
text = re.sub(r'\[b\](.*?)\[/b\]', r'<b>\1</b>', text)
text = re.sub(r'\[code\]\n(.*?)\[/code\]\n?', r'<pre>\1</pre>', text, flags=re.S)
text = re.sub(r'\[\*\](.*?)\n', r'<li>\1</li>', text).replace('[list]\n', '<ul>').replace('[/list]\n', '</ul>')
STYLE = '''<meta charset=utf8><style>body{margin:0;padding:18px;background:#1b2838;color:#acb2b8;font:14px/20px "Liberation Sans",Arial;white-space:pre-line}
h1{color:#fff;font:24px Arial;margin:4px 0 16px}h2{color:#5aa9d6;font:18px Arial;margin:8px 0 2px}b{color:#d6dde3}img{width:640px;display:block;margin-bottom:-14px}ul{margin:0;padding-left:26px;white-space:normal}pre{background:#111a24;border:1px solid #3b4a5a;padding:8px;margin:4px 0;font-size:12px}</style>'''
shoot(OUT / 'page.html', 676, 4200, f'{STYLE}<h1>[K52] RimScan</h1>{text}', 2)
page = Image.open(OUT / 'page.png').convert('RGB')
background, end = page.getpixel((2, 2)), page.height
while end > 100 and page.crop((0, end - 20, page.width, end)).getcolors(1) == [(page.width * 20, background)]:
    end -= 20
page.crop((0, 0, page.width, end + 20)).save(OUT / 'page.png')

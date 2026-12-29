"""Makes the pictures that the map test adds: every kind that Genesis takes, and some that it must turn down."""

import base64, io, json, math, os, random

from PIL import Image, ImageDraw


def make(folder, browser):
    def save(name, picture, **how):
        picture.save(os.path.join(folder, name), **how)

    def write(name, data):
        with open(os.path.join(folder, name), 'wb') as f:
            f.write(data)

    save('tiny.png', sea(300, 200))
    save('small.jpg', sea(800, 600))
    save('t.tiff', sea(600, 600))
    save('big_world-map.png', sea(6000, 4500))
    waves = [sea(900, 600, i) for i in range(8)]
    save('sea.gif', waves[0], save_all=True, append_images=waves[1:], duration=120, loop=0)
    save('sea.webp', waves[0], save_all=True, append_images=waves[1:], duration=120, loop=0)
    write('fake.png', b'<html><script>alert(1)</script>')
    write('world.wonderdraft_map', b'x' * 100)

    # What map makers save for virtual tables: a picture with walls and lights around it.
    png = io.BytesIO()
    sea(1600, 1200).save(png, 'PNG')
    write('crypt.dd2vtt', json.dumps({'format': 0.3, 'resolution': {'pixels_per_grid': 100}, 'line_of_sight': [[1]], 'image': base64.b64encode(png.getvalue()).decode()}).encode())

    # A drawing with something in it that players must not be sent.
    random.seed(4)
    islands = ''.join(f'<polygon points="{coast(x, y, r)}" fill="#e6d9b8" stroke="#5b4a33" stroke-width="5"/>' for x, y, r in ((300, 380, 190), (740, 290, 130), (560, 730, 160)))
    write(
        'isles.svg',
        f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1000 1000"><rect width="1000" height="1000" fill="#8fb7c4"/>{islands}<text x="500" y="500" display="none">SECRET</text></svg>'.encode(),
    )

    storm = film(browser)
    write('storm.webm', storm)
    room = 70 * 1024 * 1024  # over Cloudflare's limit for one file: the same film with an empty box at the end
    write('heavy.webm', storm + b'\xec' + (room | 1 << 56).to_bytes(8, 'big') + bytes(room))


def sea(width, height, step=0):
    picture = Image.new('RGB', (width, height), '#8fb7c4')
    pen = ImageDraw.Draw(picture)
    for i in range(12):
        y = height * (i + 0.5 + step / 8) / 12
        pen.line([(0, y), (width, y - height / 20)], fill='#6f9dac', width=max(1, height // 120))
    pen.ellipse([width * 0.3, height * 0.3, width * 0.6, height * 0.7], fill='#e6d9b8', outline='#5b4a33', width=max(1, height // 150))
    return picture


def coast(x, y, r):
    return ' '.join(f'{x + math.cos(i / 6) * r * random.uniform(.7, 1.1):.0f},{y + math.sin(i / 6) * r * random.uniform(.7, 1.1):.0f}' for i in range(38))


def film(browser):
    """Six seconds of a moving map, recorded by the browser itself."""
    page = browser.new_page()
    data = page.evaluate("""async()=>{
        const c=document.createElement('canvas'),x=c.getContext('2d'); c.width=1280; c.height=960
        const r=new MediaRecorder(c.captureStream(20),{mimeType:'video/webm;codecs=vp8'}),parts=[]
        r.ondataavailable=e=>parts.push(e.data)
        let i=0; const t=setInterval(()=>{x.fillStyle='#2d4a58';x.fillRect(0,0,1280,960);x.fillStyle='#d8e4ea';x.beginPath();x.arc(100+i++*9,480,90,0,7);x.fill()},50)
        r.start(); await new Promise(d=>setTimeout(d,6000)); clearInterval(t)
        await new Promise(d=>{r.onstop=d;r.stop()})
        const b=new Uint8Array(await new Blob(parts).arrayBuffer()); let s=''; for(let k=0;k<b.length;k+=32768)s+=String.fromCharCode(...b.subarray(k,k+32768)); return btoa(s)
    }""")
    page.close()
    return base64.b64decode(data)

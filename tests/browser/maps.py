"""Maps, pins and group markers, for the DM and for players."""

import http.server
import json
import os
import re
import threading
import time

from playwright.sync_api import sync_playwright as P
import map_files
from kit import *

W = world('maps')
srv = genesis(W, publish=temp('mp'))
MJ = lambda: json.load(open(W + '/maps.json'))
G = lambda i: [g for g in json.load(open(W + '/groups.json')) if g['id'] == i][0]


class H(http.server.SimpleHTTPRequestHandler):
    def __init__(s, *a):
        super().__init__(*a, directory=temp('mp'))

    def end_headers(s):
        for l in open(temp('mp/_headers')).read().split('\n')[1:]:
            if ': ' in l:
                s.send_header(*l.strip().split(': ', 1))
        super().end_headers()

    def log_message(s, *a):
        pass


try:
    with P() as p:
        b = p.chromium.launch()
        map_files.make(temp('mf/'), b)
        pg = b.new_page(viewport={'width': 1440, 'height': 900})
        er = []
        pg.on('pageerror', lambda e: er.append(str(e)))
        pg.on('console', lambda m: er.append(m.text + ' ' + m.location['url']) if m.type == 'error' and '400' not in m.text else None)
        pg.on('dialog', lambda d: d.accept())
        for _ in range(60):
            try:
                pg.goto(U)
                break
            except Exception:
                time.sleep(0.5)
        pg.wait_for_selector('main article')
        w = lambda ms=300: pg.wait_for_timeout(ms)
        w()

        def bar(t):
            r = pg.locator('.bar button', has_text=t).first.bounding_box()
            pg.mouse.click(r['x'] + 12, r['y'] + 15)
            w()

        mode = lambda m: (pg.locator('.mode button', has_text=m).click(), w())
        pg.evaluate('scrollTo(0,4000)')
        bar('Maps')
        ok('empty page offers to add one', pg.locator('text=Add a map').count() == 1)
        pg.click('text=Add a map')
        F = pg.locator('.mapform input[type=file]')
        E = lambda: pg.locator('.mapform .error').inner_text()

        def pick(f):
            F.set_input_files(temp('mf/') + f)
            pg.wait_for_function("!/Opening/.test(document.querySelector('.drop b').textContent)", timeout=60000)
            w(100)

        for f, say in (('tiny.png', 'too small'), ('t.tiff', '.tiff'), ('world.wonderdraft_map', 'Wonderdraft'), ('fake.png', "couldn't open")):
            pick(f)
            ok(f'{f}: {E()[:70]}', say in E() and pg.locator('.mapform .save').is_disabled())
        notes = lambda: ' | '.join(pg.locator('.mapform .note').all_inner_texts())
        pick('small.jpg')
        ok('small picture: allowed, with a warning', '800 by 600' in notes())
        pick('crypt.dd2vtt')
        ok('map maker file unpacked', 'walls' in notes() and pg.locator('.drop img').evaluate('e=>e.naturalWidth') == 1600)
        pick('heavy.webm')
        ok(f'too big to send moving: {notes()[:60]}', 'still picture' in notes())
        pick('isles.svg')
        ok('drawing: players get a picture', 'not the drawing itself' in notes())
        pg.fill('.mapform .fields input', 'The Broken Isles')
        pg.screenshot(path=temp('m1.png'))
        pg.locator('.mapform .save').click()
        pg.wait_for_selector('.win', state='detached', timeout=30000)
        w(400)
        P0 = MJ()[0]['picture']
        ok(
            'kept as a drawing, with a flat copy',
            P0['file'].endswith('.svg') and P0['copy'].endswith('.webp') and P0['width'] == 4096 and 'SECRET' in open(W + '/maps/' + P0['file']).read(),
        )
        S = pg.locator('.mapstage')
        box = S.bounding_box()
        pic = lambda: (w(300), pg.locator('.picture').bounding_box())[1]
        r = pic()
        ok(
            f'fits the page ({r["width"]:.0f} in {box["width"]:.0f}x{box["height"]:.0f})',
            abs(r['height'] - box['height']) < 2 and r['x'] >= box['x'] and pg.evaluate('document.documentElement.scrollHeight') <= 901,
        )

        # add pins
        def add(fx, fy, name, note='', **k):
            pg.locator('.mapbar button', has_text='Add pin').click()
            r = pic()
            pg.mouse.click(r['x'] + r['width'] * fx, r['y'] + r['height'] * fy)
            pg.wait_for_selector('.pinform')
            w(150)
            pg.fill('.pin-name', name)
            pg.locator('.pin-name').press('Tab')
            w(100)
            if k.get('unlink'):
                pg.click('text=Remove link')
            if note:
                pg.fill('.pinform textarea', note)
            if k.get('size'):
                pg.locator('.looks label', has_text=k['size']).click()
            if k.get('color'):
                pg.locator('.looks label', has_text=k['color']).click()
            for g in k.get('show', []):
                pg.locator('.pinform .access label', has_text=g).click()
            if k.get('shot'):
                pg.screenshot(path=k['shot'])
            pg.locator('.pinform .save').click()
            pg.wait_for_selector('.win', state='detached')
            w(300)

        add(0.33, 0.36, 'Candlewick', 'Where the party arrived. {dm: The bell is still missing.}', size='Large', color='Blue', show=['All players'], shot=temp('m2.png'))
        q = MJ()[0]['pins'][0]
        ok('pin where I clicked', abs(q['x'] - 0.33) < 0.004 and abs(q['y'] - 0.36) < 0.004)
        ok('same name as an article: linked by itself', q['article'] == 'place/candlewick' and q['knownToAll'] and q['size'] == 'large')
        add(0.72, 0.3, 'Smuggler cove', 'They land at night.', color='Green')
        add(0.64, 0.72, 'The burned mill', 'You did this.', size='Small')
        Q = MJ()[0]
        z = Q['pins'][2]
        pg.request.put(
            U + f"/api/maps/{Q['id']}/pins/{z['id']}",
            data={'pin': {**{k: z.get(k) for k in ('name', 'note', 'x', 'y', 'size', 'color', 'article')}, 'group': 'just-arrived', 'knownToAll': False}, 'show': [], 'hide': []},
        )
        mode('Play')
        w()
        mode('Build')
        w()
        ok('hidden unless ticked', MJ()[0]['pins'][1]['knownToAll'] == False and MJ()[0]['pins'][2]['group'] == 'just-arrived')
        pg.screenshot(path=temp('m3.png'))
        pin = lambda n: pg.locator('.pin', has_text=n)
        # zoom, pan
        r0 = pic()
        mx, my = box['x'] + box['width'] * 0.6, box['y'] + box['height'] * 0.4
        fr = lambda: ((mx - pic()['x']) / pic()['width'], (my - pic()['y']) / pic()['height'])
        pg.mouse.move(mx, my)
        [(pg.mouse.wheel(0, -240), w(30)) for _ in range(5)]
        r1 = pic()
        ok(f'wheel zooms ({r1["width"]/r0["width"]:.1f}x), page stays', r1['width'] > r0['width'] * 3 and pg.evaluate('scrollY') == 0)
        f1 = fr()
        pg.mouse.wheel(0, -120)
        w(60)
        f2 = fr()
        ok('towards the mouse', abs(f1[0] - f2[0]) < 0.004 and abs(f1[1] - f2[1]) < 0.004)
        a = pic()
        pg.mouse.down()
        pg.mouse.move(mx - 150, my - 90, steps=6)
        pg.mouse.up()
        w(60)
        c = pic()
        ok('drag moves it', abs(a['x'] - c['x'] - 150) < 8 and abs(a['y'] - c['y'] - 90) < 8)
        pg.mouse.down()
        pg.mouse.move(mx + 5000, my + 5000, steps=4)
        pg.mouse.up()
        w(60)
        c = pic()
        ok('cannot be lost off the edge', c['x'] <= box['x'] + 1 and c['y'] <= box['y'] + 1)
        s0 = pin('Candlewick').bounding_box()['width']
        ok('pins keep their size', abs(s0 - 50) < 1)
        pg.mouse.move(mx, my)
        [(pg.mouse.wheel(0, 900), w(30)) for _ in range(6)]
        ok('zooming out stops at the whole map', abs(pic()['width'] - r0['width']) < 1)
        S.focus()
        pg.keyboard.press('+')
        pg.keyboard.press('+')
        w(50)
        k1 = pic()
        pg.keyboard.press('ArrowRight')
        w(50)
        ok('keyboard zoom and move', k1['width'] > r0['width'] * 1.9 and pic()['x'] < k1['x'] - 50)
        pg.keyboard.press('0')
        w(50)
        ok('0 shows it all', abs(pic()['width'] - r0['width']) < 1)
        # crosshair by keyboard
        pg.locator('.mapbar button', has_text='Add pin').click()
        w(100)
        ok('focus goes to the map, crosshair shown', pg.evaluate("document.activeElement.classList.contains('mapstage')") and pg.locator('.cross').is_visible())
        pg.screenshot(path=temp('m4.png'))
        pg.keyboard.press('Enter')
        pg.wait_for_selector('.pinform')
        pg.keyboard.press('Escape')
        w(200)
        ok('nothing added when closed', len(MJ()[0]['pins']) == 3)
        pg.locator('.mapbar button', has_text='Add pin').click()
        pg.keyboard.press('Escape')
        w(100)
        ok('Escape cancels placing', pg.locator('.placebar').count() == 0)
        # open, move, list, article
        if pg.locator('.mapside button.quiet', has_text='Close').count():
            pg.locator('.mapside header button').click()
        pin('Smuggler').click()
        w()
        ok('pin opens beside the map', 'They land at night' in pg.locator('.mapside').inner_text() and 'Only you can see this' in pg.locator('.mapside').inner_text())
        pg.locator('.row-start button', has_text='Move').click()
        r = pic()
        pg.mouse.click(r['x'] + r['width'] * 0.8, r['y'] + r['height'] * 0.25)
        w(500)
        q = MJ()[0]['pins'][1]
        ok('moved, still linked to nothing and hidden', abs(q['x'] - 0.8) < 0.01 and not q['knownToAll'])
        pg.locator('.mapside header button').click()
        ok('all in the list', pg.locator('.mapside li').count() == 3)
        pg.locator('.mapside li button', has_text='Candlewick').click()
        w()
        pg.click('text=Read about Candlewick')
        w(400)
        N = pg.locator('#place-candlewick .on-map')
        ok('article ends with the pin', N.is_visible() and 'Where the party arrived' in N.inner_text() and 'The Broken Isles' in N.inner_text())
        N.scroll_into_view_if_needed()
        w()
        pg.screenshot(path=temp('m5.png'))
        N.locator('.text').click()
        w(500)
        r = pin('Candlewick').bounding_box()
        ok('and leads back to it, zoomed in', pic()['width'] > r0['width'] * 2 and box['x'] < r['x'] < box['x'] + box['width'])
        pg.fill('#search', 'smuggler')
        w(150)
        pg.locator('.hits a').first.click()
        w(400)
        ok('search finds pins', 'Smuggler' in pg.locator('.mapside h2').inner_text())
        # play
        mode('Play')
        ok('stays on the map', S.is_visible())
        pg.select_option('.bar select', label='Second table')
        w()
        ok("other group's pin is gone", pin('burned mill').count() == 0)
        pg.select_option('.bar select', label='Just arrived')
        w()
        ok('this group sees theirs', pin('burned mill').count() == 1)
        pg.request.post(U + '/api/publish', data={'yes': True})
        v = http.server.ThreadingHTTPServer(('127.0.0.1', 8096), H)
        threading.Thread(target=v.serve_forever, daemon=True).start()
        L = G('just-arrived')['link']
        L2 = G('second-table')['link']
        m = b.new_context(viewport={'width': 390, 'height': 844}, has_touch=True, is_mobile=True).new_page()
        m.on('pageerror', lambda e: er.append('m ' + str(e)))
        m.on('console', lambda x: er.append('m ' + x.text + ' ' + x.location['url']) if x.type == 'error' and '404' not in x.text else None)
        m.goto(f'http://127.0.0.1:8096/{L}/')
        m.wait_for_selector('main article')
        ok('no map, no button, for players', m.locator('.bar button', has_text='Maps').count() == 0)
        if pg.locator('.mapside header button').count():
            pg.locator('.mapside header button').click()
        pg.click('text=Reveal map')
        pg.wait_for_selector('.mapreveal .group')
        t = pg.locator('.mapreveal').inner_text()
        ok('shows what they will get', 'Where the party arrived' in t and 'bell' not in t and 'Smuggler' not in t and 'mill' not in t)
        w(300)
        pg.screenshot(path=temp('m6.png'))
        pg.locator('.mapreveal .save').click()
        pg.wait_for_selector('.win', state='detached')
        w(400)
        ok('marked as known', pg.locator('.mapbar button', has_text='Known').count() == 1)
        pg.click('[aria-label="Show the whole map"]')
        pg.locator('.mapbar button', has_text='Place group').click()
        r = pic()
        pg.mouse.click(r['x'] + r['width'] * 0.4, r['y'] + r['height'] * 0.42)
        w(500)
        ok('group placed', pg.locator('.here').count() == 1)
        pg.screenshot(path=temp('m7.png'))
        m.evaluate("document.dispatchEvent(new Event('visibilitychange'))")
        m.wait_for_selector('.toast a')
        ok('phone is told', 'The Broken Isles' in m.locator('.toast').inner_text())
        m.locator('.toast a').tap()
        m.wait_for_timeout(300)
        ok('listed under Recently learned', 'The Broken Isles' in m.locator('.recent').inner_text())
        m.locator('.recent a', has_text='Broken').tap()
        m.wait_for_timeout(600)
        ok('opens the map', m.locator('.mapstage').is_visible() and m.locator('.pin').count() == 1 and m.locator('.here').count() == 1)
        ok('phone: fits', m.evaluate('document.documentElement.scrollWidth') == 390 and m.evaluate('document.documentElement.scrollHeight') <= 845)
        m.screenshot(path=temp('m8.png'))
        m.locator('.pin').tap()
        m.wait_for_timeout(300)
        t = m.locator('.mapside').inner_text()
        ok('note without the DM part', 'Where the party arrived' in t and 'bell' not in t)
        m.screenshot(path=temp('m9.png'))
        B = m.locator('.mapstage').bounding_box()
        cd = m.context.new_cdp_session(m)
        cx, cy = B['x'] + B['width'] / 2, B['y'] + B['height'] / 2
        T = lambda k, d: cd.send('Input.dispatchTouchEvent', dict(type=k, touchPoints=[dict(x=cx - d, y=cy, id=1), dict(x=cx + d, y=cy, id=2)] if d else []))
        z0 = m.locator('.picture').bounding_box()['width']
        T('touchStart', 40)
        [T('touchMove', 40 + i * 10) for i in range(1, 9)]
        T('touchEnd', 0)
        m.wait_for_timeout(200)
        z1 = m.locator('.picture').bounding_box()['width']
        ok(f'pinch zooms ({z1/z0:.1f}x), page itself does not', 2 < z1 / z0 < 4 and m.evaluate('visualViewport.scale') == 1)
        m.locator('text=Read about Candlewick').tap()
        m.wait_for_timeout(400)
        ok('to the article and its pin note', m.locator('#a-candlewick .on-map').is_visible())
        site = open(temp(f'mp/{L}/book.json')).read()
        ok('nothing hidden in the file', not re.search('Smuggler|burned mill|bell is|SECRET|knownBy":\\[\"|just-arrived|place/', site[site.index('"maps"') :]))
        fs = os.listdir(temp(f'mp/{L}'))
        ok(f'only the flat picture is sent {len(fs)}', P0['copy'] in fs and P0['file'] not in fs and not any(P0['copy'] == f for f in os.listdir(temp(f'mp/{L2}'))))
        # reveal a pin, take back
        pin('burned mill').click()
        w()
        pg.locator('.row-start button', has_text='Reveal').click()
        pg.wait_for_selector('.mapreveal .group')
        w(200)
        pg.locator('.mapreveal .save').click()
        pg.wait_for_selector('.win', state='detached')
        w(400)
        ok('pin reveal sent alone', 'burned mill' in open(temp(f'mp/{L}/book.json')).read() and 'Smuggler' not in open(temp(f'mp/{L}/book.json')).read())
        pg.locator('.row-start button', has_text='Known').click()
        w(500)
        ok('and taken back', 'burned mill' not in open(temp(f'mp/{L}/book.json')).read())
        pv = b.new_page()
        bad = []
        pv.on('response', lambda r: bad.append(r.url) if r.status > 399 else None)
        pv.goto(PLAYER + '/preview/just-arrived/now/')
        pv.wait_for_selector('main article')
        pv.locator('.bar button', has_text='Maps').click()
        pv.wait_for_timeout(500)
        ok(f'player view shows the map {[x for x in bad if "favicon" not in x][:2]}', pv.locator('.picture img').evaluate('e=>e.naturalWidth') == 4096)
        # what opens beside the book goes to the book first
        def beside(what, start):
            if pg.locator('.bar button', has_text=start).get_attribute('aria-pressed') != 'true':
                bar(start)
            ok(f'{what}: {start} is open first', pg.locator('.bar button', has_text=start).get_attribute('aria-pressed') == 'true')
            bar(what)
            w(500)
            x = pg.locator('.view > .editor, .view > aside, .view > section, .view > form').last.bounding_box()
            seen = pg.locator('.bar button[aria-pressed=true]', has_text=start).count() == 0 and pg.locator('main:has(article)').is_visible() and x and x['y'] < 400 and x['x'] < 1400
            ok(f'{what} from {start} is on screen, beside the book', seen, x)
            pg.keyboard.press('Escape')
            pg.locator('.view > :last-child button', has_text=re.compile('^(Close|Cancel)$')).first.click()
            w()

        beside('Comments', 'Maps')
        mode('Build')
        for start in ('Maps', 'References', 'Story beats'):
            for what in ('Outline', 'To-dos'):
                beside(what, start)
        # moving maps
        bar('Maps')
        for f, vid in (('storm.webm', True), ('sea.gif', False), ('sea.webp', False)):
            pg.locator('.mapbar button', has_text='New map').click()
            pick(f)
            pg.locator('.mapform .access label', has_text='All players').click()
            pg.locator('.mapform .save').click()
            pg.wait_for_selector('.win', state='detached', timeout=30000)
            w(700)
            q = MJ()[-1]['picture']
            ok(f'{f}: moving, with a still', bool(q.get('still')) and q['copy'] == q['file'] and pg.locator('.mapbar [aria-label="Stop the movement"]').count() == 1)
            if vid:
                v0 = pg.evaluate("document.querySelector('.picture video').currentTime")
                w(400)
                ok('video plays', pg.evaluate("document.querySelector('.picture video').currentTime") != v0)
            pg.locator('.mapbar [aria-label="Stop the movement"]').click()
            w(150)
            ok('and stops', pg.evaluate("document.querySelector('.picture video').paused") if vid else q['still'] in pg.locator('.picture img').get_attribute('src'))
            pg.locator('.mapbar [aria-label="Play the movement"]').click()
        n = b.new_context(reduced_motion='reduce').new_page()
        n.goto(U)
        n.wait_for_selector('main article')
        n.locator('.bar button', has_text='Maps').click()
        n.select_option('.mapbar select', label='storm')
        n.wait_for_timeout(400)
        ok('still from the start for people who ask for less movement', n.evaluate("document.querySelector('.picture video').paused"))
        pg.locator('.mapbar button', has_text='New map').click()
        pick('big_world-map.png')
        ok('large picture: smaller copy for phones', '4,096' in notes())
        pg.locator('.mapform .save').click()
        pg.wait_for_selector('.win', state='detached', timeout=60000)
        w(500)
        q = MJ()[-1]
        ok('named from the file, any shape', q['name'] == 'big world map' and q['picture']['width'] == 6000 and q['picture']['height'] == 4500)
        pg.request.post(U + '/api/publish', data={'yes': True})
        m.reload()
        m.wait_for_selector('main article')
        m.locator('.bar button', has_text='Maps').tap()
        m.select_option('.mapbar select', label='storm')
        m.wait_for_timeout(700)
        ok('plays on a phone, under the site rules', m.evaluate("(v=>v.readyState>2&&!v.paused)(document.querySelector('.picture video'))"))
        # edit, replace, delete
        pg.select_option('.mapbar select', label='The Broken Isles')
        w()
        pg.locator('.mapbar [aria-label="Edit this map"]').click()
        pick('small.jpg')
        pg.locator('.mapform .save').click()
        pg.wait_for_selector('.win', state='detached', timeout=30000)
        w(400)
        print(MJ()[0]['picture'], [(p['name'], p['x']) for p in MJ()[0]['pins']])
        ok('new picture, pins stay put', len(MJ()[0]['pins']) == 3 and MJ()[0]['picture']['width'] == 800 and abs(MJ()[0]['pins'][0]['x'] - 0.33) < 0.004)
        pg.locator('.mapbar [aria-label="Edit this map"]').click()
        pg.click('text=Delete map')
        pg.wait_for_selector('.win.deleting')
        w(500)
        [x.uncheck() for x in pg.locator('.win .tick input').all()]
        pg.locator('.win .save').click()
        pg.wait_for_selector('.win', state='detached')
        w(400)
        ok('deleted, and forgotten', len(MJ()) == 4 and 'm-' not in json.dumps(G('just-arrived')))
        # over the wire
        r = pg.request
        f = q['picture']['file']
        h = r.get(U + '/api/maps/files/' + f).headers
        ok('files are shut in', 'sandbox' in h['content-security-policy'] and h['x-content-type-options'] == 'nosniff')
        ok(
            'refuses forms, paths and junk',
            r.put(U + '/api/maps/files', data=b'x', headers={'content-type': 'text/plain'}).status == 415
            and r.get(U + '/api/maps/files/..%2Fgroups.json').status == 404
            and r.put(U + '/api/maps/files', data=b'MZ', headers={'content-type': 'application/x-genesis-map'}).status == 400,
        )
        miss = []
        for t in pg.locator('.mapbar button:visible').all():
            t.hover()
            w(420)
            if not pg.locator('.tip').is_visible():
                miss.append(t.inner_text() or t.get_attribute('aria-label'))
        ok(f'hover text on every map button {miss}', not miss)
        for wd, ht, sz in ((320, 640, 200), (1024, 768, 200)):
            x = b.new_context(viewport={'width': wd, 'height': ht}, has_touch=wd < 500, is_mobile=wd < 500).new_page()
            x.goto(U)
            x.evaluate(f"localStorage.setItem('genesis-text','{{\"font\":\"dyslexic\",\"size\":{sz}}}')")
            x.reload()
            x.wait_for_selector('main article')
            x.locator('.bar button', has_text='Maps').click()
            x.wait_for_timeout(400)
            sh = x.locator('.mapstage').bounding_box()
            ok(
                f'{wd}px at {sz}%: map {sh["width"]:.0f}x{sh["height"]:.0f}, page {x.evaluate("document.documentElement.scrollWidth")}',
                x.evaluate('document.documentElement.scrollWidth') <= wd and sh['height'] > 150,
            )
            x.screenshot(path=temp(f'mz{wd}.png'))
        ok('no errors in the page', not surprises(er), surprises(er))
        b.close()
finally:
    stop(srv)

finish()

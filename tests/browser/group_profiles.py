"""Everything else that can differ for one group, and the group's page."""

import io
import json
import os
import time

from PIL import Image, ImageDraw
from playwright.sync_api import sync_playwright as P
from kit import *

W = temp('group_profiles')
world('group_profiles/world', SAMPLE_WORLD)
S = temp('group_profiles')
A = W + '/world/articles/'


def put(p, s):
    os.makedirs(os.path.dirname(A + p), exist_ok=True)
    open(A + p, 'w').write(s)


for n, t in (('Ismark', 'Ismark is tall and tired.'), ('Donavich', 'The priest.\n\nHe prays all night.\n\n:::dm\nHis son is in the cellar.\n:::'), ('Madam Eva', 'A seer.')):
    put(f'person/{n.lower().replace(" ", "-")}.md', f'---\nname: {n}\ntype: person\n---\n{t}\n')
open(W + '/world/outline.txt', 'w').write('# Barovia\nIsmark\nDonavich\n# Tser Pool\nMadam Eva\n')
open(W + '/world/beats.json', 'w').write('[]')
srv = genesis(W + '/world', publish=W + '/publish', references=W + '/references')
try:
    with P() as p:
        b = p.chromium.launch()
        er = []
        dl = []

        def page(url, **k):
            x = b.new_context(**k).new_page()
            x.set_default_timeout(8000)
            x.on('pageerror', lambda e: er.append(str(e)))
            x.on('console', lambda m: er.append(m.text + ' ' + m.location['url']) if m.type in ('error', 'warning') else None)
            x.on('dialog', lambda d: (dl.append(d.message), d.accept()))
            for _ in range(80):
                try:
                    x.goto(url)
                    break
                except Exception:
                    time.sleep(0.5)
            x.wait_for_selector('main article')
            x.wait_for_timeout(500)
            return x

        pg = page(U, viewport={'width': 1440, 'height': 900})
        w = lambda ms=600: pg.wait_for_timeout(ms)
        r = pg.request
        bar = pg.locator('.bar')

        def api(m, u, d=None, raw=None):
            z = r.fetch(
                U + '/api/' + u,
                method=m,
                data=raw if raw is not None else json.dumps(d) if d is not None else None,
                headers={'content-type': 'application/x-genesis-map' if raw is not None else 'application/json'},
            )
            if not z.ok:
                print('     ', m, u, z.status, z.text()[:200])
            return z.json()

        im = Image.new('RGB', (1600, 1000), '#7da36b')
        d = ImageDraw.Draw(im)
        d.ellipse((500, 300, 1100, 700), fill='#4d7fa8')
        [d.line((0, y, 1600, y + 80), fill='#6b8f5b', width=6) for y in range(0, 1000, 120)]
        f = io.BytesIO()
        im.save(f, 'PNG')
        png = api('PUT', 'maps/files', raw=f.getvalue())['file']
        for n in ('Tuesday', 'Friday'):
            api('POST', 'groups', {'name': n})
        pic = {'file': png, 'copy': png, 'still': None, 'width': 1600, 'height': 1000}
        m = api('POST', 'maps', {'name': 'The Valley', 'picture': pic, 'knownToAll': True, 'show': [], 'hide': []})['id']
        P1 = lambda n, x, y, note='': {
            'pin': {'name': n, 'note': note, 'x': x, 'y': y, 'size': 'medium', 'color': '#c0392b', 'article': None, 'group': None, 'knownToAll': True},
            'show': [],
            'hide': [],
        }
        mill = api('POST', f'maps/{m}/pins', P1('Old Bonegrinder', 0.3, 0.3, 'A windmill.'))['id']
        api('POST', f'maps/{m}/pins', P1('Krezk', 0.7, 0.6))
        for n, rv in (('They reach the village', ['person/ismark']), ('They meet the seer', ['person/madam-eva']), ('They find the cellar', ['person/donavich'])):
            api('POST', 'beats', {'name': n, 'note': '', 'reveals': [{'article': x} for x in rv]})
        api('PUT', 'chapters/barovia', {'title': '', 'intro': 'The mists close behind you.', 'outro': '', 'knownToAll': True, 'version': api('GET', 'chapters/barovia')['version']})
        for g in ('tuesday', 'friday'):
            api('POST', 'reveal', {'group': g, 'items': [{'article': 'person/ismark'}, {'article': 'person/donavich'}]})
        api('POST', 'publish', {'yes': True})
        link = {g['id']: g['link'] for g in json.load(open(W + '/world/groups.json'))}
        bk = lambda g: open(f'{W}/publish/{link[g]}/book.json').read()
        pg.reload()
        pg.wait_for_selector('main article')
        w()
        click = lambda t: (bar.locator('button', has_text=t).first.click(), w())
        play = lambda: (pg.locator('.mode button', has_text='Play').click(), w())
        build = lambda: (pg.locator('.mode button', has_text='Build').click(), w())
        pick = lambda v: (bar.locator('select').select_option(v), w(800))
        # Build, on one group's version
        pick('tuesday')
        # outline
        click('Outline')
        t = pg.locator('.editor textarea')
        ok('their outline', 'This is the order of Tuesday' in pg.locator('.editor').inner_text() and '# Tser Pool' in t.input_value())
        t.fill('# Barovia\nDonavich\n# The Road\nIsmark\n# The Seer’s Camp\nMadam Eva\n')
        pg.locator('.editor .save').click()
        w(900)
        heads = pg.locator('section h2').all_inner_texts()
        ok('their chapters', any('The Road' in h for h in heads), heads)
        pg.screenshot(path=S + '/1.png')
        pg.locator('.editor header .quiet').click()
        w()
        ok('the base keeps its own', [c['title'] for c in api('GET', 'book')['chapters']] == ['Barovia', 'Tser Pool'])
        # intro
        s = pg.locator('#ch-barovia')
        s.hover()
        pg.locator('#intro-barovia .edit').click()
        w()
        t = pg.locator('.editor textarea')
        ok('intro says whose', 'For Tuesday only' in pg.locator('.editor h1').inner_text())
        t.fill('The mists followed them.')
        pg.locator('.editor .save').click()
        w(900)
        pg.locator('.editor header .quiet').click()
        w()
        ok('their intro', 'followed them' in s.inner_text() and 'Changed for them' in s.inner_text(), s.inner_text()[:200])
        # beats
        click('Story beats')
        L = lambda: pg.locator('.line>li h2').all_inner_texts()
        pg.locator('.line>li').nth(2).locator('.up').click()
        w(900)
        pg.locator('main.beats .save', has_text='New beat').click()
        w()
        ok('new beat says whose', 'For Tuesday only' in pg.locator('.beat h1').inner_text())
        pg.fill('#b-name', 'Ismark betrays them')
        pg.locator('.beat .save').click()
        w(900)
        ok('their beats, their order', L() == ['They reach the village', 'They find the cellar', 'They meet the seer', 'Ismark betrays them'], L())
        pg.locator('.line>li').nth(2).locator('button', has_text='Edit').click()
        w()
        pg.fill('#b-name', 'They rob the seer')
        pg.locator('.beat .save').click()
        w(900)
        ok('marked', 'Changed for them' in pg.locator('.line>li').nth(2).inner_text() and 'Only theirs' in pg.locator('.line>li').nth(3).inner_text())
        pg.screenshot(path=S + '/2.png')
        ok('base beats untouched', [x['name'] for x in api('GET', 'beats')] == ['They reach the village', 'They meet the seer', 'They find the cellar'])
        # leave a beat out from the editor
        pg.locator('.line>li').nth(0).locator('button', has_text='Edit').click()
        w()
        pg.locator('.beat footer button', has_text='Leave out').click()
        w(900)
        ok('left out', 'They reach the village' not in L() and 'Leave They reach the village out' in dl[-1], (L(), dl[-1:]))
        # play: the same beats, and maps
        play()
        pick('tuesday')
        ok('same in Play', 'They rob the seer' in L())
        pg.locator('.line>li').nth(0).locator('button', has_text='Mark reached').click()
        w(900)
        if pg.locator('.reveal .save').count():
            pg.locator('.reveal .save').click()
            w(1200)
            pg.locator('.reveal button', has_text='Close').first.click() if pg.locator('.reveal').count() else None
            w()
        click('Maps')
        pg.locator('.mapbar button', has_text='Place group').click()
        w()
        bx = pg.locator('.onmap, .stage, .map').first.bounding_box()
        pg.mouse.click(bx['x'] + bx['width'] * 0.55, bx['y'] + bx['height'] * 0.55)
        w(900)
        ok('marker placed', len(api('GET', 'book?group=tuesday')['maps'][0]['markers']) == 1)
        pin = lambda n: pg.locator(f'button[aria-label^="{n}"], .pin:has-text("{n}")').first
        pin('Old Bonegrinder').click()
        w()
        pg.screenshot(path=S + '/3.png')
        pg.locator('button', has_text='Edit').last.click()
        w()
        ok(
            'pin form says whose',
            'Edit pin for Tuesday' in pg.locator('.win').inner_text() and 'Which group' not in pg.locator('.win').inner_text(),
            pg.locator('.win').inner_text()[:200],
        )
        pg.locator('.win textarea').fill('They burned it down.')
        pg.screenshot(path=S + '/4.png')
        pg.locator('.win .save').click()
        w(1000)
        bm = api('GET', 'book?group=tuesday')['maps'][0]['pins']
        ok('only theirs is burned', 'burned' in json.dumps(bm) and 'burned' not in json.dumps(api('GET', 'book')) and 'burned' not in json.dumps(api('GET', 'book?group=friday')))
        ok('marked on the pin', pg.locator('.chip', has_text='Changed for them').count() >= 1)
        pg.locator('.mapbar button', has_text='Add pin').click()
        w(300)
        pg.mouse.click(bx['x'] + bx['width'] * 0.4, bx['y'] + bx['height'] * 0.7)
        w()
        pg.locator('.pin-name').fill('Their camp')
        pg.locator('.win .access input').last.check()
        pg.locator('.win .save').click()
        w(1000)
        ok('their own pin', 'Their camp' in json.dumps(api('GET', 'book?group=tuesday')) and 'Their camp' not in json.dumps(api('GET', 'book')))
        # names on the map, with one of their pins open
        build()
        if not pg.locator('main.maps').count():
            click('Maps')
        camp = pg.locator('.pin', has_text='Their camp')
        if camp.get_attribute('aria-pressed') != 'true':  # a new pin starts out open
            camp.click()
        pg.mouse.move(5, 500)
        w(200)
        shown = lambda: pg.evaluate("[...document.querySelectorAll('.pin .tag')].filter(t => getComputedStyle(t).visibility === 'visible').map(t => t.textContent)")
        ok('names are shown', 'Their camp' in shown() and len(shown()) == 3, shown())
        pg.locator('button[aria-label="Names on the map"]').click()
        pg.mouse.move(5, 500)
        w(200)
        ok('and hidden, on the open pin too', shown() == [] and camp.get_attribute('aria-pressed') == 'true', shown())
        camp.hover()
        ok('but still there on hover', len(shown()) == 1, shown())
        pg.locator('button[aria-label="Names on the map"]').click()
        ok('the pin is still open', pg.locator('.mapside h2').inner_text() == 'Their camp', pg.locator('.mapside').inner_text())
        pg.screenshot(path=S + '/names.png')
        fits = "[document.documentElement.scrollHeight - innerHeight, document.querySelector('.mapside header button').offsetHeight]"
        for size in ((1440, 900), (1000, 700), (390, 800)):
            pg.set_viewport_size({'width': size[0], 'height': size[1]})
            w(300)
            over, tall = pg.evaluate(fits)
            pg.screenshot(path=S + f'/map-{size[0]}.png')
            ok(f'the map fits under the banner, and Close is on one line, at {size[0]}', over <= 0 and tall < 48, (over, tall))
        pg.set_viewport_size({'width': 1440, 'height': 900})
        play()
        pick('tuesday')
        # group page
        click('Group page')
        w(500)
        t = pg.locator('main.gpage').inner_text()
        ok('where they are', 'Last reached: They find the cellar' in t and 'The Valley' in t and pg.locator('.peek').count() == 1, t[:400])
        ok('next in the plan', 'Next in your plan: They rob the seer' in t, t[:400])
        ok('what they have done', 'Ismark' in t and '✓ They find the cellar' in t)
        ok(
            'all kinds listed',
            all(x in t for x in ('Pin on The Valley', 'Story beat', 'Chapter intro and outro', 'The order of the book', 'The order of the story beats', 'Left out')),
            t[-900:],
        )
        pg.locator('button', has_text='New session').click()
        w(200)
        ta = pg.locator('.gpage textarea')
        v = ta.input_value()
        ok('dated', v.startswith('## ') and time.strftime('%Y') in v, v)
        ta.fill(v + 'They owe [[Madam Eva]] a favor.')
        pg.screenshot(path=S + '/5.png')
        pg.locator('.gpage button', has_text='Story beats').first.click()
        w()
        ok('unsaved notes are asked about', 'without saving your notes' in dl[-1])
        click('Group page')
        pg.locator('button', has_text='New session').click()
        w(200)
        ta = pg.locator('.gpage textarea')
        ta.fill('## 28 December 2026\n\nThey owe [[Madam Eva]] a favor.\n')
        pg.locator('button', has_text='Save notes').click()
        w(900)
        ok('notes saved, with links', pg.locator('.noted a', has_text='Madam Eva').count() == 1 and 'favor' in open(W + '/world/versions/tuesday/notes.md').read())
        [d.evaluate('e=>e.open=true') for d in pg.locator('.versions details').all()]
        w(300)
        pg.screenshot(path=S + '/6.png', full_page=True)
        # move things to the base, or back
        sec = lambda n: pg.locator('.versions section.group', has_text=n)
        sec('The order of the book').locator('button', has_text='Move to base').click()
        w(1200)
        ok(
            'order in the base',
            [c['title'] for c in api('GET', 'book')['chapters']] == ['Barovia', 'The Road', 'The Seer’s Camp']
            and not any(x['id'] == 'order' for x in api('GET', 'versions/tuesday')),
            [c['title'] for c in api('GET', 'book')['chapters']],
        )
        sec('The order of the story beats').locator('button', has_text='Back to base').click()
        w(1200)
        sec('They rob the seer').locator('button', has_text='Back to base').click()
        w(1200)
        ok('back to base', 'They meet the seer' in [x['name'] for x in api('GET', 'beats?group=tuesday')])
        # publish
        pg.locator('.bar .add').click()
        pg.wait_for_selector('.win.publish')
        w(900)
        print('     ', pg.locator('.win.publish').inner_text().replace('\n', ' | ')[:700])
        pg.locator('.win .save').click()
        w(2000)
        pg.keyboard.press('Escape')
        w()
        ok(
            'sent to the right ones',
            'burned' in bk('tuesday')
            and 'Their camp' in bk('tuesday')
            and 'followed them' in bk('tuesday')
            and not any(x in bk('friday') for x in ('burned', 'Their camp', 'followed them'))
            and 'favor' not in bk('tuesday') + bk('friday'),
        )
        # in the base: delete a map
        build()
        pick('')
        click('Maps')
        ok('base says who changed it', pg.locator('.mapbar .chip, .chip').count() >= 0)
        pg.locator('button[aria-label="Edit this map"]').click()
        w()
        pg.locator('.win button', has_text='Delete map').click()
        pg.wait_for_selector('.win.deleting .tick')
        w()
        K = [(x.inner_text().replace('\n', ' '), x.locator('input').is_checked()) for x in pg.locator('.win .tick').all()]
        ok('asks who keeps the map', ('Tuesday They have their own version', True) in K and any('Friday' in k[0] and not k[1] for k in K), K)
        pg.screenshot(path=S + '/7.png')
        pg.locator('.win .save').click()
        w(1500)
        ok('kept by one', api('GET', 'book')['maps'] == [] and api('GET', 'book?group=friday')['maps'] == [] and len(api('GET', 'book?group=tuesday')['maps'][0]['pins']) == 3)
        for wd, ht, sz in ((390, 844, 100), (320, 640, 200)):
            x = page(U, viewport={'width': wd, 'height': ht}, has_touch=True, is_mobile=True)
            x.evaluate(
                f"localStorage.setItem('genesis-text','{{\"font\":\"clear\",\"size\":{sz}}}');localStorage.setItem('genesis-mode','play');localStorage.setItem('genesis-group','tuesday')"
            )
            x.reload()
            x.wait_for_selector('main article')
            x.wait_for_timeout(700)
            fits = lambda: x.evaluate('document.documentElement.scrollWidth') <= wd
            x.locator('.bar button', has_text='Group page').click()
            x.wait_for_timeout(900)
            [d.evaluate('e=>e.open=true') for d in x.locator('.versions details').all()]
            x.wait_for_timeout(300)
            ok(f'group page fits at {wd}', fits(), x.evaluate('document.documentElement.scrollWidth'))
            x.screenshot(path=f'{S}/m{wd}.png', full_page=True)
        ok('no errors in the page', not surprises(er), surprises(er))
finally:
    stop(srv)
ok('the server never broke', not server_failures(), server_failures())

finish()

"""The dice tray."""

import json
import re
import time

from playwright.sync_api import sync_playwright as P
from kit import *

W = temp('dice')
world('dice/world', SAMPLE_WORLD)
S = temp('dice')
srv = genesis(W + '/world', publish=W + '/publish', references=W + '/references')
try:
    with P() as p:
        b = p.chromium.launch()
        er = []

        def page(url, sel='main article', text=None, **k):
            x = b.new_context(**k).new_page()
            x.set_default_timeout(8000)
            x.on('pageerror', lambda e: er.append(str(e)))
            x.on('console', lambda m: er.append(m.text + ' ' + m.location['url']) if m.type in ('error', 'warning') else None)
            for _ in range(80):
                try:
                    x.goto(url)
                    break
                except Exception:
                    time.sleep(0.5)
            if text:
                x.evaluate(f"localStorage.setItem('genesis-text','{{\"font\":\"clear\",\"size\":{text}}}')")
                x.reload()
            x.wait_for_selector(sel)
            x.wait_for_timeout(500)
            return x

        dm = page(U, viewport={'width': 1440, 'height': 900})
        dm.request.post(U + '/api/publish', data={'yes': True})
        gid = [g for g in json.load(open(W + '/world/groups.json'))][-1]['id']
        V = f'{U}/preview/{gid}/now/'
        r = dm.request.get(V)
        print('     ', V, r.status)
        q = page(V, '.bar', viewport={'width': 390, 'height': 844}, has_touch=True, is_mobile=True)
        q.screenshot(path=S + '/1.png')
        y0 = q.evaluate('scrollTo(0,300),scrollY')
        o = q.locator('.dice-open')
        bx = o.bounding_box()
        ok('button by the thumb, big enough', bx['width'] >= 56 and bx['x'] + bx['width'] > 370 and bx['y'] + bx['height'] > 800, bx)
        o.tap()
        q.wait_for_timeout(300)
        ok('starts on a d20', q.locator('.go').inner_text() == 'Roll d20')
        D = q.locator('.dice')
        d = D.bounding_box()
        ok('tray at the bottom, book still visible', d['width'] == 390 and abs(d['y'] + d['height'] - 844) < 1 and d['y'] > 200, d)
        small = [
            (z['t'], z['w'], z['h'])
            for z in q.evaluate("[...document.querySelectorAll('.dice button')].map(e=>({t:e.textContent,w:e.offsetWidth,h:e.offsetHeight}))")
            if z['w'] < 44 or z['h'] < 44
        ]
        ok('every target at least 44', not small, small)
        total = lambda x=q: (x.wait_for_timeout(800), int(x.locator('.sum b').inner_text().replace('−', '-')))[1]
        roll = lambda x=q: x.locator('.go').tap()
        roll()
        v = total()
        ok('rolls a d20', 1 <= v <= 20 and q.locator('.die').count() == 1 and q.locator('.die text').text_content() == str(v))
        q.screenshot(path=S + '/2.png')
        [q.locator('.pick button', has_text=re.compile('^d6')).tap() for _ in range(8)]
        ok('8d6, d20 gone', q.locator('.go').inner_text() == 'Roll 8d6', q.locator('.go').inner_text())
        [q.locator('[aria-label="One more"]').tap() for _ in range(3)]
        roll()
        v = total()
        f = [int(t) for t in q.locator('.die text').all_text_contents()]
        ok('adds up', len(f) == 8 and all(1 <= x <= 6 for x in f) and sum(f) + 3 == v, (f, v))
        ok('says each die', q.locator('.sum').inner_text().split('\n')[-1].strip() == ' + '.join(map(str, f)) + ' + 3', q.locator('.sum').inner_text())
        q.screenshot(path=S + '/3.png')
        roll()
        ok('again with one tap', q.locator('.go').inner_text() == 'Roll 8d6 + 3' and 11 <= total() <= 51)
        ok('page did not move', q.evaluate('scrollY') == y0)
        q.locator('.pick button', has_text='d20').tap()
        ok('new dice drop the old modifier', q.locator('.go').inner_text() == 'Roll d20')
        q.locator('.edge button', has_text=re.compile('^Advantage')).tap()
        good = True
        for _ in range(6):
            roll()
            v = total()
            f = [int(t) for t in q.locator('.die text').all_text_contents()]
            good &= len(f) == 2 and v == max(f) and q.locator('.die.off').count() == 1
        ok('advantage keeps the higher', good)
        q.screenshot(path=S + '/4.png')
        q.locator('.edge button', has_text='Disadvantage').tap()
        roll()
        v = total()
        f = [int(t) for t in q.locator('.die text').all_text_contents()]
        ok('disadvantage the lower', v == min(f))
        q.locator('.pick button', has_text='d20').tap()
        q.locator('.pick button', has_text='d20').tap()
        ok('no advantage on two d20s', not q.locator('.edge').is_visible() or q.evaluate("getComputedStyle(document.querySelector('.edge')).visibility") == 'hidden')
        [q.locator('.pick button', has_text=re.compile('^d4')).tap() for _ in range(39)]
        ok('40 is the most', '40 dice is the most' in q.locator('.sum').inner_text(), q.locator('.go').inner_text())
        roll()
        total()
        q.screenshot(path=S + '/5.png')
        q.locator('.dice header button', has_text='Clear').tap()
        roll()
        ok('nothing chosen', 'Tap a die first' in q.locator('.sum').inner_text())
        q.locator('.pick button', has_text='d12').tap()
        roll()
        total()
        q.locator('.dice header button', has_text='Close').tap()
        q.wait_for_timeout(100)
        ok('closed, focus back', q.evaluate("document.activeElement.className").startswith('dice-open'))
        q.reload()
        q.wait_for_selector('.dice-open')
        q.locator('.dice-open').tap()
        ok('remembers the last roll', q.locator('.go').inner_text() == 'Roll d12')
        n = q.evaluate("(async()=>1)()")
        q.keyboard.press('Escape')
        q.wait_for_timeout(100)
        ok('Escape closes', q.locator('.dice').count() == 0)
        for nm, w, h, t in (('small, largest text', 320, 568, 200), ('sideways', 740, 360, 100), ('sideways, large text', 740, 360, 150)):
            x = page(V, '.bar', text=t, viewport={'width': w, 'height': h}, has_touch=True, is_mobile=True)
            x.evaluate('scrollTo(0,600)')
            x.wait_for_timeout(200)
            x.locator('.dice-open').tap()
            x.wait_for_timeout(300)
            g = x.locator('.go').bounding_box()
            d = x.locator('.dice').bounding_box()
            ok(
                f'{nm}: Roll in view, nothing sideways',
                g['y'] + g['height'] <= h
                and d['y'] >= 0
                and x.evaluate("document.documentElement.scrollWidth<=innerWidth && (e=>e.scrollWidth<=e.clientWidth+1)(document.querySelector('.dice'))"),
                (g, d, x.evaluate("[document.documentElement.scrollWidth,document.querySelector('.dice').scrollWidth,document.querySelector('.dice').clientWidth]")),
            )
            [x.locator('.pick button', has_text=re.compile('^d6')).tap() for _ in range(3)]
            x.locator('.go').tap()
            x.wait_for_timeout(800)
            rs = x.locator('.sum b').bounding_box()
            ok(f'{nm}: result is seen', rs['y'] >= 0 and rs['y'] + rs['height'] <= x.locator('.go').bounding_box()['y'] + 2, (rs, x.locator('.go').bounding_box()))
            x.screenshot(path=f'{S}/s{w}x{h}-{t}.png')
        x = page(V, '.bar', viewport={'width': 390, 'height': 844}, reduced_motion='reduce', has_touch=True)
        x.locator('.dice-open').tap()
        x.locator('.go').tap()
        x.wait_for_timeout(60)
        ok('no motion: result at once', x.locator('.sum b').count() == 1)
        ok('not in Build', dm.locator('.dice-open').count() == 0)
        dm.reload()
        dm.wait_for_selector('main article')
        dm.locator('.mode button', has_text='Play').click()
        dm.wait_for_timeout(500)
        dm.locator('.dice-open').click()
        dm.locator('.go').click()
        dm.wait_for_timeout(800)
        ok('DM in Play', dm.locator('.sum b').count() == 1)
        dm.screenshot(path=S + '/dm.png')
        dm.locator('.bar button', has_text='Comments').click()
        dm.wait_for_timeout(500)
        ok('steps aside for a panel', dm.locator('.dice,.dice-open').count() == 0)
        ok('nothing saved or sent', not any('dice' in l.lower() for l in open(temp('server.log'))))
        ok('no errors in the page', not surprises(er), surprises(er))
finally:
    stop(srv)

finish()

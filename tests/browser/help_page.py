"""The help pages."""

import http.server
import json
import os
import re
import threading
import time

from playwright.sync_api import sync_playwright as P
from kit import *

W = world('help_page')
srv = genesis(W, publish=temp('hp'))
mode = lambda q, m: q.locator('.mode button', has_text=m).click()
ESC = lambda q: (q.keyboard.press('Escape'), q.wait_for_timeout(200))


def part(q, t):
    r = q.locator('.gear').bounding_box()
    q.mouse.click(r['x'] + 20, r['y'] + 20)
    q.wait_for_selector('.settings')
    q.locator('.parts button', has_text=t).click()
    q.wait_for_timeout(200)


class H(http.server.SimpleHTTPRequestHandler):
    def __init__(s, *a):
        super().__init__(*a, directory=temp('hp'))

    def do_GET(s):
        if s.path.startswith('/api/g/'):
            b = b'[]'
            s.send_response(200)
            s.send_header('content-type', 'application/json')
            s.end_headers()
            s.wfile.write(b)
            return
        super().do_GET()

    def log_message(s, *a):
        pass


# does any visible button sit on top of an article's words?
m0 = None
try:
    with P() as p:
        b = p.chromium.launch()
        pg = b.new_page(viewport={'width': 1440, 'height': 900})
        er = []
        pg.on('pageerror', lambda e: er.append(str(e)))
        pg.on('console', lambda m: er.append(m.text + ' ' + m.location['url']) if m.type == 'error' else None)
        for _ in range(40):
            try:
                pg.goto(U)
                break
            except Exception:
                time.sleep(0.5)
        pg.wait_for_selector('main article')
        w = lambda ms=300: pg.wait_for_timeout(ms)
        w()

        def click(q, t):
            if q is not m0 and t == 'Help':
                part(q, 'Help')
                return
            r = q.locator('.bar button', has_text=t).bounding_box()
            q.mouse.click(r['x'] + 15, r['y'] + 15)
            q.wait_for_timeout(300)

        # buttons over text, on hover
        a = pg.locator('#overview-introduction')
        a.scroll_into_view_if_needed()
        a.hover()
        w()
        ok(f'introduction: buttons clear of the text {pg.evaluate(OVER)}', pg.evaluate(OVER) == [])
        pg.screenshot(path=temp('h0.png'))
        a = pg.locator('#term-reachers')
        a.scroll_into_view_if_needed()
        a.hover()
        w()
        r = pg.locator('#term-reachers .acts').bounding_box()
        pg.mouse.move(r['x'] + 20, r['y'] + 14, steps=5)
        w(100)
        ok('can still reach them', pg.evaluate("getComputedStyle(document.querySelector('#term-reachers .acts')).opacity") == '1')
        pg.evaluate('scrollTo(0,5000)')
        click(pg, 'Help')
        ok('DM help has both halves', pg.locator('.guide section').count() == 23)
        ok('sections listed', pg.locator('.jump a').count() == 23)
        ok('book and pane hidden', not pg.locator('main article').first.is_visible() and not pg.locator('#contents').is_visible())
        pg.screenshot(path=temp('h1.png'))
        pg.locator('.jump a', has_text='Writing').click()
        w()
        r = pg.locator('#help-write h2').bounding_box()
        ok('jumps to a section', 60 < r['y'] < 200 and pg.locator('.guide').count() == 1)
        pg.screenshot(path=temp('h2.png'))
        s = pg.locator('#help-write .sample').nth(1).inner_text()
        ok('example shows what players miss', 'bitten' not in s and 'Count' not in s and 'window' in pg.locator('#help-write .sample').first.inner_text())
        pg.locator('#help-send').scroll_into_view_if_needed()
        w()
        pg.evaluate("document.querySelector('#help-send').scrollIntoView()")
        w()
        pg.screenshot(path=temp('h3.png'))
        pg.fill('#search', 'hvalstein')
        pg.locator('.hits a').first.click()
        w()
        ok('search goes to the book', pg.locator('.guide').count() == 0 and 0 < pg.locator('#item-hvalstein').bounding_box()['y'] < 800)
        pg.evaluate('scrollTo(0,5000)')
        w(100)
        click(pg, 'Help')
        pg.click('text=Back to the book')
        w()
        ok('book keeps its place', abs(pg.evaluate('scrollY') - 5000) < 5)
        pg.request.post(U + '/api/publish', data={'yes': True})
        L = json.load(open(W + '/groups.json'))[0]['link']
        v = http.server.ThreadingHTTPServer(('127.0.0.1', 8097), H)
        threading.Thread(target=v.serve_forever, daemon=True).start()
        js = ''.join(open(temp('hp/assets/') + f).read() for f in os.listdir(temp('hp/assets')) if f.endswith('.js'))
        ok("DM's half isn't in the player's files", not re.search('secret_name|After session 4|bitten twice|connect-cloudflare', js))
        m = b.new_context(viewport={'width': 390, 'height': 844}, has_touch=True, is_mobile=True).new_page()
        m.on('pageerror', lambda e: er.append('m ' + str(e)))
        m.goto(f'http://127.0.0.1:8097/{L}/')
        m.wait_for_selector('dialog[open]')
        m.fill('dialog input', 'Sam')
        m.keyboard.press('Enter')
        m.wait_for_timeout(400)
        ok(f'phone: bubbles clear of the text {m.evaluate(OVER)[:4]}', m.evaluate(OVER) == [])
        m.evaluate("document.getElementById('a-reachers').scrollIntoView()")
        m.wait_for_timeout(200)
        m.screenshot(path=temp('h4.png'))
        m.locator('.bar button', has_text='Help').tap()
        m.wait_for_timeout(300)
        ok('player help: only their half', m.locator('.guide section').count() == 9 and 'For the DM' not in m.locator('.guide').inner_text())
        m.screenshot(path=temp('h5.png'))
        m.evaluate("document.querySelector('#help-comments').scrollIntoView()")
        m.wait_for_timeout(200)
        m.screenshot(path=temp('h6.png'))
        m.locator('summary', has_text='share the link').tap()
        ok('questions open', 'comment on it' in m.locator('#help-questions').inner_text())
        m.locator('text=Back to the book').tap()
        m.wait_for_timeout(300)
        ok('and back', m.locator('main article').first.is_visible())
        for wd, sz, n in ((320, 200, 'player'), (390, 140, 'player')):
            m.set_viewport_size({'width': wd, 'height': 700})
            m.evaluate(f"localStorage.setItem('genesis-text','{{\"font\":\"dyslexic\",\"size\":{sz}}}')")
            m.reload()
            m.wait_for_selector('main article')
            m.wait_for_timeout(400)
            o = m.evaluate(OVER)
            m.locator('.bar button', has_text='Help').tap()
            m.wait_for_timeout(300)
            ok(f'{wd}px at {sz}%: fits ({m.evaluate("document.documentElement.scrollWidth")}) {o[:3]}', m.evaluate('document.documentElement.scrollWidth') <= wd and o == [])
        d = b.new_page(viewport={'width': 1024, 'height': 768})
        d.goto(U)
        d.evaluate("localStorage.setItem('genesis-text','{\"font\":\"clear\",\"size\":200}')")
        d.reload()
        d.wait_for_selector('main article')
        d.wait_for_timeout(300)
        click(d, 'Help')
        ok('DM at 200%: fits', d.evaluate('document.documentElement.scrollWidth') <= 1024)
        lv = pg.evaluate("1")
        ok('no errors in the page', not surprises(er), surprises(er))
        b.close()
finally:
    stop(srv)

finish()

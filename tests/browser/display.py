"""Fonts and text size, for the DM and for players."""

import functools
import http.server
import json
import threading
import time

from playwright.sync_api import sync_playwright as P
from kit import *

W = world('display')
srv = genesis(W, publish=temp('dp'))
mode = lambda q, m: q.locator('.mode button', has_text=m).click()
ESC = lambda q: (q.keyboard.press('Escape'), q.wait_for_timeout(200))


def part(q, t):
    r = q.locator('.gear').bounding_box()
    q.mouse.click(r['x'] + 20, r['y'] + 20)
    q.wait_for_selector('.settings')
    q.locator('.parts button', has_text=t).click()
    q.wait_for_timeout(200)


class H(http.server.SimpleHTTPRequestHandler):
    def end_headers(s):
        for l in open(temp('dp/_headers')).read().split('\n')[1:]:
            if ': ' in l:
                s.send_header(*l.strip().split(': ', 1))
        super().end_headers()

    def log_message(s, *a):
        pass


fs = lambda pg, s: pg.evaluate(f"parseFloat(getComputedStyle(document.querySelector('{s}')).fontSize)")
click = lambda pg, l: (lambda b: pg.mouse.click(b['x'] + b['width'] / 2, b['y'] + b['height'] / 2))(l.bounding_box())
try:
    with P() as p:
        b = p.chromium.launch()
        cx = b.new_context(viewport={'width': 1280, 'height': 860})
        pg = cx.new_page()
        er = []
        pg.on('pageerror', lambda e: er.append(str(e)))
        pg.on('console', lambda m: er.append(m.text + ' ' + m.location['url']) if m.type == 'error' else None)
        fonts = []
        pg.on('request', lambda r: fonts.append(r.url) if 'woff' in r.url else None)
        for _ in range(40):
            try:
                pg.goto(U)
                break
            except Exception:
                time.sleep(0.5)
        pg.wait_for_selector('.cover img')
        pg.wait_for_timeout(400)
        ok('standard size unchanged', fs(pg, 'main p') in (18, 21) and fs(pg, 'body') == 18 and fs(pg, 'main h3') == 34)
        ok('extra fonts not downloaded until picked', not any('atkinson' in f or 'dyslexic' in f for f in fonts))
        pg.evaluate("document.getElementById('person-osric-vane').scrollIntoView()")
        top = lambda: pg.evaluate("document.getElementById('person-osric-vane').getBoundingClientRect().top")
        y0 = top()
        part(pg, 'Display')
        pg.wait_for_selector('.palette')
        pg.wait_for_timeout(100)
        pg.screenshot(path=temp('d1.png'))
        big = pg.locator('[aria-label="Larger text"]')
        b0 = big.bounding_box()
        for _ in range(4):
            click(pg, big)
            pg.wait_for_timeout(40)
        ok('140% scales text', abs(fs(pg, 'body') - 25.2) < 0.1)
        b1 = big.bounding_box()
        ok('button stays under the mouse', abs(b0['y'] - b1['y']) < 12 and abs(b0['x'] - b1['x']) < 3)
        ok(f'keeps place ({y0:.0f}->{top():.0f})', abs(top() - y0) < 30)
        click(pg, pg.locator('.fonts button', has_text='OpenDyslexic'))
        pg.wait_for_timeout(500)
        ok(
            'font applied everywhere',
            'OpenDyslexic' in pg.evaluate("getComputedStyle(document.querySelector('main p')).fontFamily")
            and 'OpenDyslexic' in pg.evaluate("getComputedStyle(document.querySelector('main h3')).fontFamily")
            and 'OpenDyslexic' in pg.evaluate("getComputedStyle(document.querySelector('nav')).fontFamily"),
        )
        ok('font file loaded', any('dyslexic' in f for f in fonts))
        ok(f'still at the same place ({top():.0f})', abs(top() - y0) < 40)
        pg.screenshot(path=temp('d2.png'))
        pg.reload()
        pg.wait_for_selector('main article')
        pg.wait_for_timeout(300)
        ok('remembered', pg.evaluate("document.documentElement.style.fontSize") == '114.8%')
        part(pg, 'Display')
        pg.locator('.fonts button', has_text='Extra clear').click()
        for _ in range(12):
            if big.is_enabled():
                big.click()
        ok('stops at 200%', pg.locator('.size output').first.inner_text() == '200%' and not big.is_enabled())
        pg.keyboard.press('Escape')
        pg.evaluate("document.getElementById('person-osric-vane').scrollIntoView()")
        pg.locator('#person-osric-vane .acts button').last.evaluate('e=>e.click()')
        pg.wait_for_selector('.editor textarea')
        pg.wait_for_timeout(300)
        pg.screenshot(path=temp('d3.png'))
        ok('no sideways scroll at 200%', pg.evaluate('document.documentElement.scrollWidth') <= 1280)
        pg.locator('.editor header .quiet').click()
        part(pg, 'Display')
        pg.locator('.reset').scroll_into_view_if_needed()
        pg.locator('.reset').click()
        pg.wait_for_timeout(300)
        ok('reset everything', fs(pg, 'body') == 18 and pg.evaluate('localStorage.length') == 0)
        pg.evaluate("localStorage.setItem('genesis-text','{\"font\":\"x\",\"size\":\"9e9\"}')")
        pg.reload()
        pg.wait_for_selector('main article')
        ok('bad saved value ignored', fs(pg, 'body') == 18)
        r = json.loads(pg.request.post(U + '/api/publish', data={'confirm': True}).text())
        L = r['groups'][0]['link']
        h = http.server.ThreadingHTTPServer(('127.0.0.1', 8098), functools.partial(H, directory=temp('dp')))
        threading.Thread(target=h.serve_forever, daemon=True).start()
        for w, ht, n in ((390, 844, 'm'), (320, 640, 's')):
            m = b.new_context(viewport={'width': w, 'height': ht}, has_touch=True).new_page()
            m.on('console', lambda x: er.append(x.text + ' ' + x.location['url']) if x.type == 'error' else None)
            m.goto(f'http://127.0.0.1:8098/{L}/')
            m.wait_for_selector('.cover img')
            m.click('text=Display')
            m.wait_for_timeout(150)
            if n == 'm':
                m.screenshot(path=temp('d4.png'))
            m.locator('.fonts button', has_text='Extra clear').click()
            g = m.locator('[aria-label="Larger text"]')
            for _ in range(10):
                g.click()
            bb = m.locator('.palette').bounding_box()
            ok(f'{w}px: panel fits at 200%', bb['x'] >= 0 and bb['x'] + bb['width'] <= w and bb['y'] + bb['height'] <= ht + 1)
            m.locator('.reset').scroll_into_view_if_needed()
            ok(f'{w}px: can reach the bottom', m.locator('.reset').is_visible())
            m.keyboard.press('Escape')
            m.evaluate("document.getElementById('a-osric-vane').scrollIntoView()")
            m.wait_for_timeout(300)
            ok(f'{w}px: no sideways scroll at 200% ({m.evaluate("document.documentElement.scrollWidth")})', m.evaluate('document.documentElement.scrollWidth') <= w)
            if n == 'm':
                m.screenshot(path=temp('d5.png'))
            ok(
                f'{w}px: heading clears the bar',
                m.evaluate("document.querySelector('#a-osric-vane h3').getBoundingClientRect().top-document.querySelector('.bar').getBoundingClientRect().bottom") > 0,
            )
        ok('no errors in the page', not surprises(er), surprises(er))
        b.close()
finally:
    stop(srv)

finish()

"""What a new copy of Genesis does, from its first start to the player site it makes."""

import functools
import http.server
import json
import os
import shutil
import threading
import time

from playwright.sync_api import sync_playwright as P
from kit import *

R = temp('new-copy')
shutil.rmtree(R, ignore_errors=True)
shutil.copytree(REPO, R, ignore=lambda d, names: [n for n in names if n in ('world', 'node_modules', 'bin', 'obj', 'publish', 'references', '.git') and not d.endswith('browser')])
mode = lambda q, m: q.locator('.mode button', has_text=m).click()
ESC = lambda q: (q.keyboard.press('Escape'), q.wait_for_timeout(200))


def part(q, t):
    r = q.locator('.gear').bounding_box()
    q.mouse.click(r['x'] + 20, r['y'] + 20)
    q.wait_for_selector('.settings')
    q.locator('.parts button', has_text=t).click()
    q.wait_for_timeout(200)


srv = start('dotnet', 'run', '--project', 'src/Genesis.Api', cwd=R)


class H(http.server.SimpleHTTPRequestHandler):
    def end_headers(s):
        for l in open(R + '/publish/_headers').read().split('\n')[1:]:
            if ': ' in l:
                s.send_header(*l.strip().split(': ', 1))
        super().end_headers()

    def log_message(s, *a):
        pass


try:
    with P() as p:
        b = p.chromium.launch()
        pg = b.new_page(viewport={'width': 1360, 'height': 860})
        er = []
        pg.on('pageerror', lambda e: er.append(str(e)))
        for _ in range(60):
            try:
                pg.goto(U)
                break
            except Exception:
                time.sleep(0.5)
        pg.wait_for_selector('main article')
        ok('fresh clone starts with the sample world', pg.locator('.cover h1').inner_text() == 'Saltmere' and os.path.exists(R + '/world/outline.txt'))
        mode(pg, 'Play')
        pg.locator('.bar button', has_text='Publish').click()
        pg.wait_for_selector('.publish .group')
        ok('preview lists what is new', 'newly see' in pg.locator('.publish .group').nth(1).inner_text())
        pg.locator('.publish footer .save').click()
        pg.wait_for_selector('text=Done. Now upload')
        pg.wait_for_timeout(200)
        pg.screenshot(path=temp('q1.png'))
        ok('nothing new afterwards', 'Up to date' in pg.locator('.publish .group').nth(1).inner_text())
        links = [g['link'] for g in json.load(open(R + '/world/groups.json'))]
        ok('full link shown', (ESC(pg), part(pg, 'Groups')) and f'/{links[0]}/' in pg.locator('.part').inner_text())
        h = http.server.ThreadingHTTPServer(('127.0.0.1', 8099), functools.partial(H, directory=R + '/publish'))
        threading.Thread(target=h.serve_forever, daemon=True).start()
        cx = b.new_context(viewport={'width': 390, 'height': 844}, has_touch=True)
        m = cx.new_page()
        e2 = []
        m.on('console', lambda x: e2.append(x.text + ' ' + x.location['url']) if x.type in ('error', 'warning') else None)
        m.on('pageerror', lambda e: e2.append(str(e)))
        m.goto(f'http://127.0.0.1:8099/{links[1]}/')
        m.wait_for_selector('main article')
        m.wait_for_selector('.cover img')
        m.wait_for_timeout(300)
        m.screenshot(path=temp('q2.png'))
        t = m.locator('body').inner_text()
        ok('player page shows learned secret, not the rest', 'real Vey is dead' in t and 'answers to' not in t and 'bribes' not in t and 'Later on' not in t)
        ok('no editing', m.locator('.edit,.add,.seg').count() == 0)
        m.fill('#search', 'vey')
        m.locator('.hits a').first.click()
        m.wait_for_timeout(200)
        y = m.locator('#a-captain-vey').bounding_box()['y']
        ok(f'search jumps to article ({y:.0f})', 40 < y < 800)
        m.screenshot(path=temp('q3.png'))
        m.click('text=Display')
        m.click('.presets >> text=Tide')
        ok('colors work under the security rules', m.evaluate("getComputedStyle(document.querySelector('.bar')).backgroundColor") == 'rgb(18, 57, 74)')
        ok('phone width', m.evaluate('document.documentElement.scrollWidth') == 390)
        # publish an update; page refreshes when returned to
        f = R + '/world/articles/term/tidebound.md'
        s = open(f).read()
        open(f, 'w').write(s + '\nThey never sleep near water again.\n')
        pg.request.post(U + '/api/publish', data={'confirm': True})
        m.evaluate("document.dispatchEvent(new Event('visibilitychange'))")
        m.wait_for_timeout(500)
        ok('update appears on return', 'never sleep near water' in m.locator('body').inner_text())
        n = cx.new_page()
        n.goto('http://127.0.0.1:8099/')
        ok('front page gives nothing away', n.locator('body').inner_text().strip() == 'Nothing to see here.')
        ok('other sites cannot trigger publish', pg.request.post(U + '/api/publish', form={'a': 'b'}).status == 415)
        print('errors', er, e2, 'files', sum(len(f) for _, _, f in os.walk(R + '/publish')))
        b.close()
finally:
    stop(srv)

finish()

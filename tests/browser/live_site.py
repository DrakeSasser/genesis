"""Publishing and revealing to a site, with a stand-in for Cloudflare."""

import urllib.request
import http.server
import json
import os
import threading
import time

from playwright.sync_api import sync_playwright as P
from kit import *

import cloudflare_api

S = cloudflare_api.start()
W = world('live_site')
env = {k: v for k, v in os.environ.items() if 'proxy' not in k.lower()}
env.update(CLOUDFLARE_API_BASE_URL='http://127.0.0.1:8787', CLOUDFLARE_API_TOKEN='x', CLOUDFLARE_ACCOUNT_ID='0' * 32)
srv = genesis(W, publish=temp('lp'), **({'Wrangler': ' '.join(wrangler())} if os.environ.get('GENESIS_WRANGLER') else {}), env=env)
mode = lambda q, m: q.locator('.mode button', has_text=m).click()
ESC = lambda q: (q.keyboard.press('Escape'), q.wait_for_timeout(200))


def part(q, t):
    r = q.locator('.gear').bounding_box()
    q.mouse.click(r['x'] + 20, r['y'] + 20)
    q.wait_for_selector('.settings')
    q.locator('.parts button', has_text=t).click()
    q.wait_for_timeout(200)


# what the host serves is only what the upload tool sent it
class H(http.server.BaseHTTPRequestHandler):
    def do_GET(s):
        p = s.path.split('?')[0]
        p += 'index.html' if p.endswith('/') else ''
        k = getattr(S, 'site', {}).get(p)
        b = S.files.get(k) if k else None
        s.send_response(200 if b is not None else 404)
        t = {'html': 'text/html', 'js': 'text/javascript', 'css': 'text/css', 'json': 'application/json', 'svg': 'image/svg+xml', 'woff2': 'font/woff2'}.get(
            p.split('.')[-1], 'text/plain'
        )
        s.send_header('content-type', t)
        s.send_header('Content-Security-Policy', "default-src 'self'; img-src 'self' data:; style-src 'self' 'unsafe-inline'; frame-ancestors 'none'")
        s.end_headers()
        s.wfile.write(b or b'gone')

    def log_message(s, *a):
        pass


v = http.server.ThreadingHTTPServer(('127.0.0.1', 8097), H)
threading.Thread(target=v.serve_forever, daemon=True).start()
try:
    with P() as p:
        b = p.chromium.launch()
        pg = b.new_page(viewport={'width': 1360, 'height': 900})
        er = []
        pg.on('pageerror', lambda e: er.append(str(e)))
        pg.on('dialog', lambda d: d.accept())
        for _ in range(60):
            try:
                pg.goto(U)
                break
            except Exception:
                time.sleep(0.5)
        pg.wait_for_selector('main article')
        toast = lambda t, ms=20000: pg.wait_for_function("t=>document.querySelector('.toast').textContent.includes(t)", arg=t, timeout=ms)
        G = lambda n: [g for g in json.load(open(W + '/groups.json')) if g['name'] == n][0]
        mode(pg, 'Play')
        part(pg, 'Player site')
        ok('explains setup when not connected', 'connect-cloudflare.cmd' in pg.locator('.part').inner_text())
        open(W + '/site.json', 'w').write('{ "project": "my-world" }\n')
        pg.reload()
        pg.wait_for_selector('main article')
        part(pg, 'Groups')
        pg.fill('#g-new', 'Tuesday Crew')
        pg.click('text=Add group')
        pg.wait_for_timeout(500)
        ok('added group', G('Tuesday Crew')['link'] != '')
        n = pg.locator('input.name').nth(1)
        n.fill('Sunday Crew')
        n.press('Tab')
        pg.wait_for_timeout(500)
        ok('renamed', G('Sunday Crew')['id'] == 'second-table')
        pg.locator('.part .group', has_text=G('Just arrived')['link']).locator('text=Delete').click()
        pg.wait_for_timeout(400)
        ok('sample group deleted', len(json.load(open(W + '/groups.json'))) == 2)
        ESC(pg)
        pg.locator('.bar .add').click()
        pg.locator('.publish footer .save').click()
        toast('Players have it')
        ok('publish goes live by itself', S.deploys == 1 and S.branch and S.headers)
        ok('window closes itself', pg.locator('.win').count() == 0)
        part(pg, 'Groups')
        pg.wait_for_timeout(300)
        pg.screenshot(path=temp('l1.png'))
        ok(
            'learns its real address',
            json.load(open(W + '/site.json'))['address'] == 'https://my-world-7xk.pages.dev'
            and 'my-world-7xk.pages.dev/' + G('Tuesday Crew')['link'] in pg.locator('.part').inner_text(),
        )
        ESC(pg)
        L = G('Tuesday Crew')['link']
        cx = b.new_context(viewport={'width': 390, 'height': 844}, has_touch=True)
        m = cx.new_page()
        e2 = []
        m.on('console', lambda x: e2.append(x.text + ' ' + x.location['url']) if x.type == 'error' else None)
        m.goto(f'http://127.0.0.1:8097/{L}/')
        m.wait_for_selector('main')
        ok('new group sees almost nothing', m.locator('main article').count() == 1 and m.locator('.recent').count() == 0)
        # scene reveal
        pg.select_option('.bar select', label='Tuesday Crew')
        a = pg.locator('#scene-arrival-in-candlewick')
        a.scroll_into_view_if_needed()
        a.hover()
        a.locator('.beats-here button').click()
        pg.wait_for_selector('.reveal .checks')
        pg.wait_for_timeout(500)
        ok('scene lists 13 things', pg.locator('.reveal .checks').first.locator('input').count() == 13)
        pg.locator('.reveal .checks').first.locator('label', has_text='Maren Holt').click()
        pg.wait_for_timeout(400)
        pg.locator('.reveal .save').click()
        pg.wait_for_selector('text=Revealed to Tuesday Crew')
        toast('Players have it')
        ok('unticked item stayed hidden', 'person/maren-holt' not in G('Tuesday Crew')['articles'] and len(G('Tuesday Crew')['articles']) == 12)
        m.evaluate("document.dispatchEvent(new Event('visibilitychange'))")
        m.wait_for_selector('.toast a')
        ok('open phone is told', '12 new things' in m.locator('.toast').inner_text())
        m.locator('.toast a').click()
        m.wait_for_timeout(200)
        ok('batch listed by name', m.locator('.learned a').count() == 12)
        pg.locator('.editor header .quiet').click()
        # an unfinished edit, then a live reveal of one secret
        f = W + '/articles/place/candlewick.md'
        open(f, 'a').write('\nUNFINISHED THOUGHT\n')
        d0 = S.deploys
        el = pg.locator('#person-osric-vane aside.dm').first
        el.scroll_into_view_if_needed()
        el.locator('.lab button').click()
        pg.wait_for_selector('.reveal .group')
        pg.wait_for_timeout(300)
        t = pg.locator('.reveal').inner_text()
        ok('shows the exact text', 'only captain to sink at anchor' in t and 'Tuesday Crew will newly see' in t and 'tone-deaf' not in t)
        pg.screenshot(path=temp('l2.png'))
        t0 = time.time()
        pg.locator('.reveal .save').click()
        while S.deploys == d0 and time.time() - t0 < 20:
            pg.wait_for_timeout(50)
        print('     reveal to hosted:', round(time.time() - t0, 1), 's')
        ok('one upload per reveal', S.deploys == d0 + 1)
        m.evaluate("scrollTo(0,900)")
        m.wait_for_selector('.toast a', timeout=30000)
        ok('phone picks it up on its own', 'Osric Vane' in m.locator('.toast').inner_text())
        m.screenshot(path=temp('l3.png'))
        body = m.locator('body').inner_text()
        ok('secret is there, other secret and unfinished edit are not', 'only captain to sink at anchor' in body and 'tone-deaf' not in body.lower() and 'UNFINISHED' not in body)
        m.evaluate("scrollTo(0,document.getElementById('recent').offsetTop-70)")
        m.wait_for_timeout(200)
        m.screenshot(path=temp('l4.png'))
        o = json.loads(S.files[S.site['/' + G('Sunday Crew')['link'] + '/book.json']])
        ok("other group's page has no trace", not any('Tuesday' in json.dumps(x) for x in o.values()))
        ok('DM sees who knows', "Known by Sunday Crew, Tuesday Crew" in el.inner_text() or "Known by Tuesday Crew" in el.inner_text())
        pg.locator('.reveal .undo').click()
        pg.wait_for_selector('text=Taken back from')
        toast('Players have it')
        pg.wait_for_timeout(300)
        m.evaluate("document.dispatchEvent(new Event('visibilitychange'))")
        m.wait_for_timeout(500)
        ok('taken back', 'only captain to sink' not in m.locator('body').inner_text())
        # a secret name blocks, ticking it unblocks
        pg.locator('.editor header .quiet').click()
        th = pg.locator('#person-maren-holt aside.dm', has_text='Winter')
        th.first.scroll_into_view_if_needed()
        th.first.locator('.lab button').click()
        pg.wait_for_selector('.reveal .error')
        ok('secret name blocks', pg.locator('.reveal .save').is_disabled())
        pg.screenshot(path=temp('l5.png'))
        pg.locator('.checks label', has_text='secret name').locator('input').check()
        pg.wait_for_timeout(500)
        ok('ticked item stays listed', pg.locator('.checks input:checked').count() == 1)
        print('     then:', pg.locator('.reveal').inner_text()[:700].replace(chr(10), ' / '))
        pg.screenshot(path=temp('l5.png'))
        pg.locator('.editor header .quiet').click()
        # failures
        S.mode = 'down'
        el.locator('.lab button').click()
        pg.wait_for_timeout(500)
        pg.locator('.reveal .save').click()
        toast("Couldn't reach Cloudflare")
        ok('says it is retrying', 'Trying again' in pg.locator('.toast').last.inner_text())
        S.mode = 'ok'
        toast('Players have it', 30000)
        ok('sends itself once back', True)
        S.mode = 'auth'
        pg.locator('.reveal .undo').click()
        toast('sign in again')
        ok('asks to sign in', pg.locator('.toast button').count() == 1)
        S.mode = 'ok'
        pg.locator('.toast button').click()
        toast('Players have it')
        ok('send again works', True)
        # replace a link
        part(pg, 'Groups')
        pg.locator('.part .group', has_text=G('Tuesday Crew')['link']).locator('text=New link').click()
        pg.wait_for_timeout(400)
        toast('Players have it')
        m.reload()
        m.wait_for_timeout(400)
        ok('old link stops working', m.locator('main article').count() == 0)
        # comments, through the real upload tool
        op = urllib.request.build_opener(urllib.request.ProxyHandler({}))
        post = lambda u: op.open(urllib.request.Request(U + '/api/' + u, data=b'{"yes":true}', headers={'Content-Type': 'application/json'}), timeout=90).read()
        d0 = S.deploys
        post('comments/on')
        for _ in range(60):
            if S.deploys > d0:
                break
            time.sleep(0.3)
        J = json.load(open(W + '/site.json'))
        ok(
            'database made, service sent as a program, not a file',
            J['database'].startswith('1111') and S.worker and S.routes and S.headers and not any('worker' in k or 'routes' in k or 'wrangler' in k for k in S.site),
        )
        ok('address kept', J['address'] == 'https://my-world-7xk.pages.dev')
        J.pop('database')
        json.dump(J, open(W + '/site.json', 'w'))
        post('comments/on')
        ok('finds a database left from an earlier try', json.load(open(W + '/site.json'))['database'].startswith('1111'))
        time.sleep(3)
        d0 = S.deploys
        S.worker = False
        post('comments/off')
        for _ in range(60):
            if S.deploys > d0:
                break
            time.sleep(0.3)
        J = json.load(open(W + '/site.json'))
        ok('comments off: sent without the service, database kept', S.deploys > d0 and not S.worker and J['commentsOff'] and 'database' in J)
        post('comments/on')
        ok('and back on', 'commentsOff' not in json.load(open(W + '/site.json')))
        time.sleep(2)
        print('errors', er, [x for x in e2 if '404' not in x])
        b.close()
finally:
    stop(srv)

finish()

"""Comments between players and the DM, on the real comment service run on this computer."""

import json
import os
import re
import subprocess
import time
import urllib.error
import urllib.request

from playwright.sync_api import sync_playwright as P
from kit import *

W = world('comments')
# Styles and sizes inside the words that get commented on, which every side has to see past.
osric = W + '/articles/person/osric-vane.md'
with open(osric, encoding='utf-8') as f:
    styled = f.read().replace('asks for the window seat', 'asks ==L: for the ++window++ seat==').replace('paid the one witness in cheese', 'paid the ==S: one **witness**== in ~~cheese~~')
with open(osric, 'w', encoding='utf-8') as f:
    f.write(styled)
open(W + '/site.json', 'w').write('{"project":"my-world","address":"http://127.0.0.1:8788"}')
groups = [
    dict(id='tuesday', name='Tuesday Crew', articles=['person/osric-vane', 'place/candlewick', 'person/maren-holt'], parts=[]),
    dict(id='sunday', name='Sunday Crew', articles=['person/osric-vane'], parts=['person/osric-vane#boat']),
]
json.dump(groups, open(W + '/groups.json', 'w'))
env = {k: v for k, v in os.environ.items() if 'proxy' not in k.lower()}
env.update(WRANGLER_SEND_METRICS='false', WRANGLER_HIDE_BANNER='true', NO_COLOR='1')
srv = genesis(W, publish=temp('cp'), Wrangler=f'{sys.executable} {HERE}/wrangler_stand_in.py', env=env)
dev = None
mode = lambda q, m: q.locator('.mode button', has_text=m).click()
ESC = lambda q: (q.keyboard.press('Escape'), q.wait_for_timeout(200))


def part(q, t):
    r = q.locator('.gear').bounding_box()
    q.mouse.click(r['x'] + 20, r['y'] + 20)
    q.wait_for_selector('.settings')
    q.locator('.parts button', has_text=t).click()
    q.wait_for_timeout(200)


J = lambda f: json.load(open(W + '/' + f))
op = urllib.request.build_opener(urllib.request.ProxyHandler({}))


def http(m, u, b=None, h={}):
    r = urllib.request.Request(u, method=m, data=json.dumps(b).encode() if b is not None else None, headers={'Content-Type': 'application/json', **h})
    try:
        x = op.open(r, timeout=15)
        return x.status, json.loads(x.read() or b'null')
    except urllib.error.HTTPError as e:
        t = e.read()
        return e.code, (json.loads(t) if t[:1] in b'{[' else t[:80])


SELECT = '''([id,text])=>{const a=document.getElementById(id);const w=document.createTreeWalker(a,4);const all=[];let t='';for(let n=w.nextNode();n;n=w.nextNode()){all.push([n,t.length]);t+=n.data}const i=t.indexOf(text);if(i<0)return false;const at=(x,end)=>{const [n,s]=all.findLast(([,s])=>end?s<x:s<=x);return [n,x-s]};const r=document.createRange();r.setStart(...at(i,false));r.setEnd(...at(i+text.length,true));r.startContainer.parentElement.scrollIntoView({block:'center'});const s=getSelection();s.removeAllRanges();s.addRange(r);return true}'''
HL = "n=>[...(CSS.highlights.get(n)||[])].map(r=>r.toString())"
try:
    with P() as p:
        b = p.chromium.launch()
        pg = b.new_page(viewport={'width': 1440, 'height': 900})
        er = []

        def watch(q, n):
            q.on('pageerror', lambda e: er.append(n + str(e)))
            q.on('console', lambda m: er.append(n + m.text + ' ' + m.location['url']) if m.type == 'error' and not re.search('40[0-9]|429', m.text) else None)

        watch(pg, 'dm ')
        pg.on('dialog', lambda d: d.accept())
        for _ in range(60):
            try:
                pg.goto(U)
                break
            except Exception:
                time.sleep(0.5)
        pg.wait_for_selector('main article')
        w = lambda ms=350: pg.wait_for_timeout(ms)
        w()
        bar = lambda q, t: q.locator('.bar button', has_text=t).first.click()
        # before turning on: private notes only
        mode(pg, 'Play')
        bar(pg, 'Publish')
        pg.wait_for_selector('.publish .group')
        pg.locator('.publish footer .save').click()
        w(1500)
        ESC(pg)
        ok('no service uploaded until asked', not os.path.exists(temp('cdev/site/_worker.js')) and not os.path.exists(temp('cdev/wrangler.json')))
        pg.evaluate(SELECT, ['person-osric-vane', 'paid the one witness in cheese'])
        w()
        pg.locator('.pick-text').click()
        pg.wait_for_selector('.fresh textarea')
        ok('DM-only text can only be private', pg.locator('.fresh input[value=everyone]').is_disabled() and 'DM-only text' in pg.locator('.fresh').inner_text())
        pg.fill('.fresh textarea', 'Remember to foreshadow this')
        pg.locator('.fresh .save').click()
        w()
        ok('private note saved here', J('comments.json')['threads'][0]['private'] and pg.evaluate(HL, 'comment') == ['paid the one witness in cheese'])
        pg.screenshot(path=temp('c1.png'))
        # turn on
        dev_started = False

        def start_dev():
            global dev
            for _ in range(60):
                if os.path.exists(temp('cdev/wrangler.json')):
                    break
                time.sleep(0.3)
            dev = start(*wrangler(), 'pages', 'dev', '--port', '8788', '--ip', '127.0.0.1', '--persist-to', temp('cdev/state'), cwd=temp('cdev'), env=env, log='wrangler.log')

        pg.click('text=Change this in Settings')
        pg.click('text=Let players comment')
        start_dev()
        pg.wait_for_selector("text=Turn off comments", timeout=90000)
        w(800)
        ok('turned on', J('site.json')['database'].startswith('1111') and len(J('site.json')['commentKey']) == 40)
        s = open(temp('cdev/site/_worker.js')).read()
        ok('service has no key and no DM text', J('site.json')['commentKey'] not in s and 'seasick' not in s and '__GENESIS' not in s)
        ok('not in the publish folder', not os.path.exists(temp('cp/_worker.js')))
        ESC(pg)
        pg.locator('.editor header .quiet').click()
        L = {g['id']: g['link'] for g in J('groups.json')}
        B = 'http://127.0.0.1:8788/api/'
        T = B + f"g/{L['tuesday']}/comments"
        S = B + f"g/{L['sunday']}/comments"
        # a player on a phone
        cx = b.new_context(viewport={'width': 390, 'height': 844}, has_touch=True)
        m = cx.new_page()
        watch(m, 'phone ')
        m.on('dialog', lambda d: d.accept())
        m.goto(f"http://127.0.0.1:8788/{L['tuesday']}/")
        m.wait_for_selector('dialog[open]')
        m.screenshot(path=temp('c2.png'))
        m.fill('dialog input', 'Sam')
        m.keyboard.press('Enter')
        m.wait_for_timeout(200)
        m.reload()
        m.wait_for_selector('main article')
        m.wait_for_timeout(600)
        ok('asked for a name once', m.locator('dialog').count() == 0 and m.locator('.bar button', has_text='Comments').count() == 1)
        ok('selecting works', m.evaluate(SELECT, ['a-osric-vane', 'asks for the window seat']))
        m.wait_for_timeout(400)
        m.screenshot(path=temp('c3.png'))
        m.locator('.pick-text').click()
        m.wait_for_selector('.fresh textarea')
        m.fill('.fresh textarea', 'Can we challenge him?')
        m.wait_for_timeout(150)
        m.screenshot(path=temp('c4.png'))
        m.locator('.fresh .save').click()
        m.wait_for_selector('[data-thread]')
        m.wait_for_timeout(300)
        ok('player comment shows', "Can we challenge him?" in m.locator('.comments').inner_text() and 'Sam' in m.locator('.comments').inner_text())
        m.locator('.editor header .quiet').click()
        m.wait_for_timeout(300)
        ok('and is highlighted', m.evaluate(HL, 'comment') == ['asks for the window seat'])
        m.evaluate(SELECT, ['a-candlewick', 'least quiet'])
        m.wait_for_timeout(400)
        m.locator('.pick-text').click()
        m.wait_for_selector('.fresh textarea')
        m.fill('.fresh textarea', 'I want to rob this place')
        m.locator('.fresh input[value=dm]').check()
        m.locator('.fresh .save').click()
        m.wait_for_timeout(700)
        ok('private to DM is labelled', 'Only you and the DM' in m.locator('.comments').inner_text())
        # who gets what, straight from the service
        st, mine = http('GET', T, h={'X-Browser': 'another-browser-entirely'})
        ok('same group, other browser: only the shared one', [t['notes'][0]['text'] for t in mine] == ['Can we challenge him?'])
        ok('no ids or keys leak', not re.search(r'person/|"grp"|"browser"|sunday|tuesday', json.dumps(mine)))
        st, oth = http('GET', S, h={'X-Browser': 'another-browser-entirely'})
        ok('other group sees nothing', oth == [])
        ok('bad link refused', http('GET', B + 'g/nope/comments')[0] == 404)
        ok('DM door needs the key', http('GET', B + 'dm/comments')[0] == 401 and http('GET', B + 'dm/comments', h={'Authorization': 'Bearer ' + 'x' * 40})[0] == 401)
        tid = mine[0]['id']
        H = {'X-Browser': 'another-browser-entirely'}
        ok(
            'other group cannot reply, resolve or delete',
            http('POST', S + '/reply', dict(thread=tid, text='hi', name='Z'), H)[0] == 404 and http('POST', S + '/resolve', dict(thread=tid, resolved=True), H)[0] == 404,
        )
        ok("nor another browser delete", http('POST', T + '/delete', dict(note=mine[0]['notes'][0]['id']), H)[0] == 404)
        ok(
            'cannot quote text they cannot see',
            http('POST', T, dict(article='a-osric-vane', quote='paid the one witness in cheese', text='x', name='Z', audience='everyone'), H)[0] == 409
            and http('POST', T, dict(article='person/maren-holt', quote='', text='x', name='Z'), H)[0] == 409
            and http('POST', T, dict(article='__proto__', quote='', text='x', name='Z'), H)[0] == 409,
        )
        ok(
            'needs a name and words',
            http('POST', T, dict(article='a-candlewick', quote='', text=' ', name='Z'), H)[0] == 400
            and http('POST', T, dict(article='a-candlewick', quote='', text='x', name=''), H)[0] == 400
            and http('POST', T, dict(article='a-candlewick', quote='', text='x' * 2001, name='Z'), H)[0] == 400,
        )
        ok('other websites cannot post', http('POST', T, {}, {'Content-Type': 'text/plain'})[0] == 415)
        # the DM
        pg.evaluate("document.dispatchEvent(new Event('visibilitychange'))")
        pg.reload()
        pg.wait_for_selector('main article')
        w(1200)
        ok('DM told of 2 new', pg.locator('.bar .count').last.inner_text().startswith('2'))
        bar(pg, 'Comments')
        w(800)
        t = pg.locator('.comments').inner_text()
        ok('DM sees both, with names', "Can we challenge him?" in t and 'rob this place' in t and 'Sam' in t and 'Tuesday Crew' in t and 'Only you and them' in t)
        ok('highlighted in the DM book', len(pg.evaluate(HL, 'comment')) == 3)
        pg.screenshot(path=temp('c5.png'))
        th = lambda q, x: q.locator('[data-thread]', has_text=x)
        th(pg, 'challenge him').locator('textarea').fill('You can try.')
        th(pg, 'challenge him').locator('.save').click()
        w(700)
        th(pg, 'rob this').locator('textarea').fill('Bold. Talk to me.')
        th(pg, 'rob this').locator('.save').click()
        w(700)
        pg.evaluate(SELECT, ['person-osric-vane', 'since the roof blew off'])
        w()
        pg.locator('.pick-text').click()
        w()
        pg.locator('.fresh input[value=everyone]').check()
        pg.fill('.fresh textarea', 'Remember this date')
        pg.locator('.fresh .save').click()
        w(800)
        ok('DM comment lists who sees it', 'Seen by Tuesday Crew, Sunday Crew' in pg.locator('.comments').inner_text())
        a = lambda x: http('GET', x, h=H)[1]
        ok('every group that can read it gets it', any('Remember this date' in json.dumps(t) for t in a(T)) and any('Remember this date' in json.dumps(t) for t in a(S)))
        open(W + '/articles/plot/the-paper-kraken.md').read()
        r = http('POST', U + '/api/comments', dict(article='person/osric-vane', quote='', nth=0, text='About The Paper Kraken...', audience='everyone'))
        ok('secret names are stopped', r[0] == 400 and 'Kraken' in r[1]['message'])
        r = http('POST', U + '/api/comments', dict(article='person/hild-icebreaker', quote='', nth=0, text='x', audience='everyone'))
        ok('nor on an article nobody knows', r[0] == 400)
        m.locator('.editor header .quiet').click() if m.locator('.comments').count() else None
        m.evaluate("document.dispatchEvent(new Event('visibilitychange'))")
        m.wait_for_timeout(900)
        ok('player told of 3 new', m.locator('.bar .count').inner_text().startswith('3'))
        bar(m, 'Comments')
        m.wait_for_timeout(700)
        t = m.locator('.comments').inner_text()
        ok('replies arrive, private one too', 'You can try.' in t and 'Bold. Talk to me.' in t and 'Remember this date' in t)
        m.screenshot(path=temp('c6.png'))
        ok('phone: fits', m.evaluate('document.documentElement.scrollWidth') == 390)
        ok('private reply stays private', 'Bold' not in json.dumps(a(T)))
        # sunday replies to the DM thread: tuesday must not see it
        d = [t for t in a(S) if 'Remember this date' in json.dumps(t)][0]
        http('POST', S + '/reply', dict(thread=d['id'], text='Sunday was here', name='Kim'), H)
        ok('replies stay in their group', 'Sunday was here' in json.dumps(a(S)) and 'Sunday was here' not in json.dumps(a(T)))
        ok("players can't resolve the DM's", http('POST', S + '/resolve', dict(thread=d['id'], resolved=True), H)[0] == 403)
        # highlight click, resolve
        m.locator('.editor header .quiet').click()
        m.evaluate("document.getElementById('a-osric-vane').scrollIntoView()")
        m.wait_for_timeout(200)
        q = m.evaluate("(()=>{const r=[...CSS.highlights.get('comment')][0].getClientRects()[0];return [r.x+r.width/2,r.y+r.height/2]})()")
        m.mouse.click(*q)
        m.wait_for_timeout(400)
        ok('tapping a highlight opens it', m.locator('.comments .now').count() == 1)
        m.locator('.comments .now >> text=Resolve').click() if m.locator('.comments .now >> text=Resolve').count() else th(m, 'challenge him').locator('text=Resolve').click()
        m.wait_for_timeout(700)
        th(pg, 'challenge him').locator('button:has-text("Resolve")').click() if th(pg, 'challenge him').locator('button:has-text("Resolve")').count() else None
        w(900)
        ok('resolved ones step back', any(t['resolved'] for t in a(T)))
        # text edited away, then taken back
        f = W + '/articles/place/candlewick.md'
        x = open(f).read()
        open(f, 'w').write(x.replace('least quiet', 'grandest'))
        http('POST', U + '/api/publish', dict(yes=True))
        time.sleep(4)
        st, z = http('GET', T, h={'X-Browser': m.evaluate("localStorage.getItem('genesis-browser')")})
        y = [t for t in z if 'rob this place' in json.dumps(t)][0]
        ok('edited text: comment stays, old words gone', y['changed'] and y['quote'] == '')
        http('POST', U + '/api/reveal/undo', dict(group='tuesday', items=[dict(article='person/osric-vane')]))
        time.sleep(4)
        r = json.dumps(a(T))
        ok('taken back: comments on it go too', 'challenge' not in r and 'Remember this date' not in r and 'Remember this date' in json.dumps(a(S)))
        # a group with an old name inherits nothing
        http('DELETE', U + '/api/groups/sunday')
        http('POST', U + '/api/groups', dict(name='Sunday Crew'))
        http('POST', U + '/api/reveal', dict(group='sunday-crew', items=[dict(article='person/osric-vane')]))
        time.sleep(4)
        n = [g for g in J('groups.json') if g['name'] == 'Sunday Crew'][0]
        r = json.dumps(http('GET', B + f"g/{n['link']}/comments", h=H)[1])
        ok('a new group does not inherit replies', 'Remember this date' in r and 'Sunday was here' not in r)
        ok('old link is dead', http('GET', S)[0] == 404)
        # rate limit, offline copy, delete
        c = [http('POST', T, dict(article='a-candlewick', quote='', text=str(i), name='Spam'), {'X-Browser': 'spammer-spammer-spammer'})[0] for i in range(12)]
        ok('floods are slowed', c.count(200) == 10 and c[-1] == 429)
        pg.reload()
        pg.wait_for_selector('main article')
        bar(pg, 'Comments')
        w(1200)
        stop(dev)
        dev = None
        time.sleep(1.5)
        pg.reload()
        pg.wait_for_selector('main article')
        bar(pg, 'Comments')
        w(1500)
        t = pg.locator('.comments').inner_text()
        ok('offline: last copy still here', "rob this place" in t and "Couldn't reach" in t and 'Remember to foreshadow' in t)
        th(pg, 'foreshadow').locator('text=Delete').click()
        w(700)
        ok('private ones still work offline', not any(t.get('private') for t in J('comments.json')['threads']))
        ok('nothing private was ever sent', not files_with('foreshadow', temp('cdev'), temp('cp')))
        ok('no errors in the page', not surprises(er), surprises(er))
        b.close()
finally:
    stop(srv)
    if dev:
        stop(dev)

finish()

"""Saying which book something is from, and players opening linked entries of a book that may be shared."""

import json
import os
import re
import shutil
import time

from playwright.sync_api import sync_playwright as P
from kit import *

W = world('sources')
[shutil.rmtree(d, ignore_errors=True) for d in (temp('sp'), temp('sr'))]
os.makedirs(temp('src'), exist_ok=True)
srv = genesis(W, publish=temp('sp'), references=temp('sr'))
try:
    with P() as p:
        b = p.chromium.launch()
        h = b.new_page()
        L = 'The keeper of the lamp walks the wall each night and counts the ships that did not come home. ' * 4
        h.set_content(
            '<style>body{font:10pt serif}h2{font:bold 17pt sans-serif}h3{font:bold 13pt sans-serif}</style><h2>Gull Point</h2><p>'
            + L
            + '</p><h3>Lamp of Echoes</h3><p><i>Wondrous item, uncommon</i></p><p>'
            + L
            + '</p><div style="break-before:page"></div><h2>Harrow Light</h2><p>'
            + L
            + '</p><h3>Harrow Keeper</h3><p><i>Medium humanoid (any race), neutral</i></p><p><b>Armor Class</b> 13</p><p><b>Hit Points</b> 22 (4d8 + 4)</p><p>'
            + L
            + '</p>'
        )
        h.pdf(path=temp('src/Salt and Lanterns.pdf'), format='Letter')
        pg = b.new_page(viewport={'width': 1440, 'height': 900})
        er = []
        said = []
        answer = [True]
        pg.add_init_script("try{localStorage.getItem('genesis-refs')||localStorage.setItem('genesis-refs','books')}catch{}")
        pg.on('pageerror', lambda e: er.append(str(e)))
        pg.on('console', lambda m: er.append(m.text + ' ' + m.location['url']) if m.type in ('error', 'warning') else None)
        pg.on('dialog', lambda d: (said.append(d.message), d.accept() if answer[0] else d.dismiss()))
        for _ in range(80):
            try:
                pg.goto(U)
                break
            except Exception:
                time.sleep(0.5)
        pg.wait_for_selector('main article')
        w = lambda ms=300: pg.wait_for_timeout(ms)
        r = pg.request
        w(400)
        A = lambda id: r.get(U + '/api/articles/' + id).json()
        # a book
        pg.locator('.bar button', has_text='References').click()
        pg.locator('button', has_text='Add a book').first.click()
        pg.set_input_files('.win input[type=file]', temp('src/Salt and Lanterns.pdf'))
        pg.wait_for_function("document.querySelector('.win .save')&&!document.querySelector('.win .save').disabled", timeout=60000)
        pg.locator('.win .save').click()
        pg.wait_for_selector('.win', state='detached')
        w(500)
        t = pg.locator('main.refs').inner_text()
        ok('added, private at first', not pg.locator('.refs .tick input').is_checked() and 'Shareable: players can open' in t)
        [d.evaluate('e=>e.open=true') for d in pg.locator('.refs details').all()]
        ok('plain page numbers in the list', 'p. 2' in pg.locator('main.refs').inner_text())
        # write links
        pg.locator('.bar button', has_text='References').click()
        w()

        def edit(anchor):
            a = pg.locator('#' + anchor)
            a.scroll_into_view_if_needed()
            a.locator('.acts button:not(.pen)').last.evaluate('e=>e.click()')
            pg.wait_for_selector('.editor textarea')
            w(400)

        edit('item-hvalstein')
        ta = pg.locator('.editor textarea')
        ok('no list without links', pg.locator('.book-links').count() == 0)
        ta.press('Control+End')
        ta.press_sequentially('\n\nIt is a [[ref:lamp of ec', delay=5)
        w(200)
        pg.keyboard.press('Enter')
        ta.press_sequentially(', guarded by [[ref:Harrow Keeper|someone cold]].', delay=2)
        w(300)
        T = pg.locator('.book-links .tick')
        ok('both listed', T.count() == 2)
        ok('plain link shows its source', T.nth(0).locator('input').is_checked() and 'Players see “Salt and Lanterns, PDF p. 1”' in T.nth(0).inner_text())
        ok('own words hide it', not T.nth(1).locator('input').is_checked() and 'only see the words' in T.nth(1).inner_text() and 'linked to Harrow Keeper' in T.nth(1).inner_text())
        T.nth(1).scroll_into_view_if_needed()
        pg.screenshot(path=temp('src/a1.png'))
        T.nth(1).locator('input').check()
        w(100)
        ok('ticking changes the text', '[[ref:Harrow Keeper|someone cold|show]]' in ta.input_value())
        T.nth(1).locator('input').uncheck()
        T.nth(0).locator('input').uncheck()
        w(100)
        ok('and back; a plain one can hide too', '[[ref:Harrow Keeper|someone cold]]' in ta.input_value() and '[[ref:Lamp of Echoes|Lamp of Echoes]]' in ta.input_value())
        T.nth(0).locator('input').check()
        w(100)
        ok('plain again', '[[ref:Lamp of Echoes]]' in ta.input_value())
        P1 = pg.locator('.pickref')
        P1.locator('input[type=text]').fill('lamp of')
        w(200)
        pg.keyboard.press('Enter')
        w(200)
        ok('article source starts private', not P1.locator('.tick input').is_checked())
        pg.locator('.editor .save').click()
        w(700)
        f = open(W + '/articles/item/hvalstein.md').read()
        ok('saved private', 'reference: "Lamp of Echoes"' in f and 'show_reference' not in f)
        ok('note says so', 'Only you' in pg.locator('#item-hvalstein .in-book').inner_text())
        P1.locator('.tick input').check()
        pg.locator('.editor .save').click()
        w(700)
        ok('ticked is saved', 'show_reference: true' in open(W + '/articles/item/hvalstein.md').read())
        ok('note says players see it', 'Players see the book and page' in pg.locator('#item-hvalstein .in-book').inner_text())
        pg.locator('#item-hvalstein .in-book').scroll_into_view_if_needed()
        pg.screenshot(path=temp('src/a2.png'))
        tips = [e.get_attribute('data-tip') for e in pg.locator('#item-hvalstein .ref').all()]
        ok('hover text says what players get', 'see which book' in tips[0] and 'only see these words' in tips[1])
        pg.locator('.editor header .quiet').click()
        w()
        # publish: private book
        j = A('item/hvalstein')
        j['show'] = ['just-arrived']
        j['hide'] = []
        r.put(U + '/api/articles/item/hvalstein', data=j)
        pg.reload()
        pg.wait_for_selector('main article')
        w(600)
        pg.locator('.mode button', has_text='Play').click()
        w()
        pg.locator('.bar .add').click()
        pg.wait_for_selector('.win.publish')
        w(700)
        t = pg.locator('.win.publish').inner_text()
        ok('publish says where it will point', 'Will newly see these sources: Salt and Lanterns, PDF p. 1' in t and 'able to open' not in t)
        pg.screenshot(path=temp('src/a3.png'))
        pg.locator('.win .save').click()
        w(1500)
        pg.keyboard.press('Escape')
        link = [g for g in json.load(open(W + '/groups.json')) if g['id'] == 'just-arrived'][0]['link']
        H = temp('sp/') + link
        bk = lambda: open(H + '/book.json').read()
        ok(
            'source sent, nothing else',
            '{source: Lamp of Echoes|Salt and Lanterns|1|}' in bk() and 'someone cold.' in bk() and 'Harrow' not in bk() and 'keeper of the lamp' not in bk(),
        )
        ok('nothing private kept with the world', 'keeper of the lamp' not in open(W + '/.published/sources.json').read())
        site(temp('sp'), 8097)
        pl = b.new_page(viewport={'width': 1280, 'height': 900})
        pe = []
        pl.on('pageerror', lambda e: pe.append(str(e)))
        pl.goto(f'http://localhost:8097/{link}/')
        pl.wait_for_selector('main article')
        pl.wait_for_timeout(400)
        ar = pl.locator('main article', has=pl.locator('h3,h4,h5,.rh', has_text=re.compile('Hvalstein', re.I))).first
        t = ar.inner_text()
        ok('player reads the source', 'Lamp of Echoes (Salt and Lanterns, PDF p. 1), guarded by someone cold.' in t and 'From Salt and Lanterns, PDF p. 1' in t)
        ok('nothing to click', ar.locator('.ref').count() == 0)
        ar.scroll_into_view_if_needed()
        pl.screenshot(path=temp('src/a4.png'))
        # make it shareable
        pg.locator('.mode button', has_text='Build').click()
        w()
        pg.locator('.bar button', has_text='References').click()
        w()
        answer[0] = False
        pg.locator('.refs .tick').click()
        w()
        ok('asks first', "allowed to share it" in said[-1] and not pg.locator('.refs .tick input').is_checked())
        answer[0] = True
        pg.locator('.refs .tick').click()
        w(3500)
        ok('on', pg.locator('.refs .tick input').is_checked())
        pg.screenshot(path=temp('src/a5.png'))
        ok('players have no more yet', 'Salt and Lanterns|1|}' in bk())
        n = sum(len(x) for _, _, x in os.walk(temp('sr')) if any(y.endswith('.webp') for y in x))
        ok('drawn in the background', n == 1 and r.get(U + '/api/references/undrawn').json() == [])
        pg.locator('.mode button', has_text='Play').click()
        w()
        pg.locator('.bar .add').click()
        pg.wait_for_selector('.win.publish')
        w(700)
        t = pg.locator('.win.publish').inner_text()
        ok('publish says what they can open', 'Will be able to open, from your books: Lamp of Echoes (Salt and Lanterns)' in t)
        pg.locator('.win .save').click()
        w(1500)
        pg.keyboard.press('Escape')
        fs = [x for x in os.listdir(H) if x.endswith('.webp')]
        ok('one picture sent, no PDF', len(fs) == 1 and not [1 for d, _, x in os.walk(temp('sp')) for y in x if y.endswith('.pdf')])
        ok('only the linked entry', 'someone cold.' in bk() and 'Harrow' not in bk() and 'Gull Point' not in bk())
        pl.reload()
        pl.wait_for_selector('main article')
        pl.wait_for_timeout(400)
        ar.locator('.ref').first.click()
        pl.wait_for_selector('.refcard img')
        pl.wait_for_timeout(500)
        ok(
            'player opens it',
            pl.evaluate("document.querySelector('.refcard img').naturalWidth") > 600 and 'Item, Salt and Lanterns, PDF p. 1' in pl.locator('.refcard').inner_text(),
        )
        pl.screenshot(path=temp('src/a6.png'))
        pl.locator('.refcard button', has_text='Text').click()
        ok('or as words', 'keeper of the lamp' in pl.locator('.words').inner_text())
        pl.keyboard.press('Escape')
        pl.wait_for_timeout(200)
        ok('closes, back to the link', pl.locator('.refcard').count() == 0 and pl.evaluate("document.activeElement.className") == 'ref')
        ok('and from the end of the article', 'See it in Salt and Lanterns, PDF p. 1' in ar.inner_text())
        pl.fill('#search', 'harrow')
        pl.wait_for_timeout(200)
        ok('players can\'t search the book', pl.locator('.hits button:not(.all),.hits a').count() == 0 and 'Nothing found' in pl.locator('.hits').inner_text())
        pl.fill('#search', '')
        # the DM's preview is the same page
        pv = b.new_page()
        pv.goto(PLAYER + '/preview/just-arrived/now')
        ok(
            'preview serves the picture',
            pv.request.get(PLAYER + f'/preview/just-arrived/now/{fs[0]}').headers['content-type'] == 'image/webp'
            and pv.request.get(PLAYER + '/preview/just-arrived/now/0123456789abcdef-0.webp').status == 404,
        )
        # reveal panel shows it
        j = A('item/gullsalt')
        j['body'] += '\n\nSee the [[ref:Harrow Keeper]].'
        j['show'] = []
        j['hide'] = []
        r.put(U + '/api/articles/item/gullsalt', data=j)
        pv2 = r.post(U + '/api/reveal/preview', data={'group': 'just-arrived', 'items': [{'article': 'item/gullsalt'}]}).json()
        ok('not drawn yet: only the source', any('|2|}' in x['text'] for s in pv2['shown'] for x in s['blocks']))
        pg.reload()
        pg.wait_for_selector('main article')
        w(300)
        pg.locator('#item-gullsalt').scroll_into_view_if_needed()
        pg.locator('#item-gullsalt .acts button:not(.pen)').last.evaluate('e=>e.click()')
        pg.wait_for_selector('.reveal .group', timeout=30000)
        w(300)
        ok('revealing draws it first, and shows the link', pg.locator('.reveal .group .ref').count() >= 1)
        pg.locator('.reveal .group').last.scroll_into_view_if_needed()
        pg.screenshot(path=temp('src/a7.png'))
        pg.locator('.reveal .save').click()
        w(1200)
        ok('sent with the reveal', len([x for x in os.listdir(H) if x.endswith('.webp')]) == 2)
        # phone, big text
        for wd, ht, sz in ((390, 844, 100), (320, 640, 200)):
            x = b.new_context(viewport={'width': wd, 'height': ht}, has_touch=True, is_mobile=True).new_page()
            x.goto(f'http://localhost:8097/{link}/')
            x.evaluate(f"localStorage.setItem('genesis-text','{{\"font\":\"clear\",\"size\":{sz}}}')")
            x.reload()
            x.wait_for_selector('main article')
            x.wait_for_timeout(400)
            x.locator('main .ref').first.evaluate('e=>e.click()')
            x.wait_for_selector('.refcard .words')
            ok('opens as words where the picture would be tiny', True)
            x.locator('.refcard button', has_text='Entry').click()
            x.wait_for_selector('.refcard img')
            x.wait_for_timeout(400)
            ok('picture stays readable', x.evaluate("document.querySelector('.refcard img').getBoundingClientRect().width") > 550)
            ok(
                f'fits at {wd}, {sz}%',
                x.evaluate('document.documentElement.scrollWidth') <= wd
                and x.evaluate("(()=>{const w=document.querySelector('.refcard').getBoundingClientRect();return w.left>=0&&w.right<=innerWidth})()"),
            )
            x.screenshot(path=temp(f'src/m{wd}.png'))
            x.close()
        # stop sharing
        pg.locator('.mode button', has_text='Build').click()
        w()
        pg.locator('.bar button', has_text='References').click()
        w()
        pg.locator('.refs .tick').click()
        w(1500)
        ok('stopping takes it down at once', 'keeper of the lamp' not in bk() and not [x for x in os.listdir(H) if x.endswith('.webp')] and 'Salt and Lanterns|1|}' in bk())
        ok('forms refused', r.put(U + '/api/references/pictures/0123456789abcdef/0', data=b'x', headers={'content-type': 'text/plain'}).status == 415)
        ok('no errors in the page', not surprises(er, pe), surprises(er, pe))
        b.close()
finally:
    stop(srv)

finish()

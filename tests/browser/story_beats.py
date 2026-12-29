"""Planning story beats, and reaching them in play."""

import json
import os
import time

from playwright.sync_api import sync_playwright as P
from kit import *

W = world('story_beats')
srv = genesis(W, publish=temp('bp'))
mode = lambda q, m: q.locator('.mode button', has_text=m).click()
ESC = lambda q: (q.keyboard.press('Escape'), q.wait_for_timeout(200))


def part(q, t):
    r = q.locator('.gear').bounding_box()
    q.mouse.click(r['x'] + 20, r['y'] + 20)
    q.wait_for_selector('.settings')
    q.locator('.parts button', has_text=t).click()
    q.wait_for_timeout(200)


G = lambda i: [g for g in json.load(open(W + '/groups.json')) if g['id'] == i][0]
BJ = lambda: json.load(open(W + '/beats.json'))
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
        bar = lambda t: pg.locator('.bar button', has_text=t).first.click()
        card = lambda t: pg.locator('.line > li', has=pg.locator('h2', has_text=t))
        scene = open(W + '/articles/scene/arrival-in-candlewick.md').read()
        # a new group that knows nothing
        mode(pg, 'Play')
        part(pg, 'Groups')
        pg.fill('#g-new', 'Tuesday Crew')
        pg.click('text=Add group')
        w(500)
        ESC(pg)
        bar('Publish')
        pg.locator('.publish footer .save').click()
        w(900)
        ESC(pg)
        pg.evaluate("document.getElementById('person-osric-vane').scrollIntoView()")
        y0 = pg.evaluate('scrollY')
        bar('Story beats')
        pg.wait_for_selector('.beats .line')
        w()
        ok('scene list became a beat', pg.locator('.line > li').count() == 1 and 'Reveals 13 things' in card('Arrival').inner_text() and not os.path.exists(W + '/beats.json'))
        ok('Play: one group, no planning buttons', card('Arrival').locator('.marks').count() == 1 and pg.locator('main.beats .acts, main.beats .save').count() == 0)
        ok('knows it already is shown', 'already know' in card('Arrival').locator('.marks').inner_text())
        ok('book hidden', not pg.locator('main article').first.is_visible() and not pg.locator('nav').is_visible())
        # add: standalone with a secret
        pg.screenshot(path=temp('b7.png'))
        mode(pg, 'Build')
        w()
        ok('still on beats, now for planning', pg.locator('main.beats .save').count() == 1 and pg.locator('.marks').count() == 0)
        pg.click('text=New beat')
        pg.wait_for_selector('.beat #b-name')
        ok('can start typing', pg.evaluate("document.activeElement.id") == 'b-name')
        pg.fill('#b-name', 'The rector slips up')
        k = pg.locator('.beat fieldset .picker input')
        k.fill('osric')
        w(100)
        pg.screenshot(path=temp('b0.png'))
        ok('article suggestions', pg.locator('.beat fieldset .suggest li').first.inner_text() == 'Osric Vane')
        k.press('Enter')
        pg.wait_for_selector('.beat .checks')
        ok('Enter picks, not submits', pg.locator('.beat').count() == 1)
        n = pg.locator('.beat .checks input').count()
        pg.locator('.beat .checks label').nth(1).click()
        k.fill('hval')
        k.press('Enter')
        w()
        pg.fill('.beat textarea', 'Only after the fair.')
        pg.screenshot(path=temp('b1.png'))
        pg.locator('.beat .save').click()
        pg.wait_for_selector('.beat', state='detached')
        w()
        c = card('The rector slips up')
        ok('added', c.count() == 1 and 'Reveals 2 things' in c.inner_text() and 'DM only:' in c.inner_text() and 'Only after the fair.' in c.inner_text())
        ok('saved, scene untouched', len(BJ()) == 2 and BJ()[1]['reveals'][0]['part'] and open(W + '/articles/scene/arrival-in-candlewick.md').read() == scene)
        print('     dm parts offered', n - 1)
        # one with a place and no reveals
        pg.click('text=New beat')
        pg.fill('#b-name', 'They meet in the market')
        q = pg.locator('.beat .picker input').first
        q.fill('tallow')
        q.press('Enter')
        pg.locator('.beat .save').click()
        pg.wait_for_selector('.beat', state='detached')
        w()
        ok('place, no reveals', "Happens in" in card('They meet').inner_text() and 'Reveals nothing yet' in card('They meet').inner_text())
        # order, by keyboard
        u = card('They meet').locator('.up')
        u.focus()
        pg.keyboard.press('Enter')
        w()
        ok('moved up, focus kept', [x['name'] for x in BJ()][1] == 'They meet in the market' and pg.evaluate("document.activeElement.className").find('up') >= 0)
        pg.keyboard.press('Enter')
        w()
        ok('at the top focus goes to down', pg.evaluate("document.activeElement.className").find('down') >= 0 and BJ()[0]['name'].startswith('They'))
        pg.screenshot(path=temp('b2.png'))
        # reach with nothing to reveal
        mode(pg, 'Play')

        def t(c, g='Tuesday Crew'):
            if pg.locator('.bar select').input_value() != g.lower().replace(' ', '-'):
                pg.select_option('.bar select', label=g)
                w()
            return card(c).locator('.marks')

        t('They meet').locator('text=Mark reached').click()
        w()
        ok('marked directly', "Reached" in t('They meet').inner_text() and 'Here now' in t('They meet').inner_text() and pg.locator('.reveal').count() == 0)
        # reach with a reveal, leaving one out
        t('The rector').locator('text=Mark reached').click()
        pg.wait_for_selector('.reveal .checks input')
        w(500)
        ok('starts on that group', 'To Tuesday Crew' in pg.locator('.reveal .to-whom').inner_text() and pg.locator('.bar select').input_value() == 'tuesday-crew')
        pg.locator('.reveal .checks').first.locator('input').nth(1).uncheck()
        w(500)
        s = pg.locator('.reveal').inner_text()
        ok('exact text shown, left-out one gone', 'newly see' in s.lower() and 'seasick' in s)
        pg.screenshot(path=temp('b3.png'))
        pg.locator('.reveal .save').click()
        pg.wait_for_selector('.reveal .undo')
        w()
        g = G('tuesday-crew')
        ok('learned and reached together', g['articles'] == ['person/osric-vane'] and len(g['parts']) == 1 and len(g['reached']) == 2)
        ok('here now moved', "Here now" in t('The rector').inner_text() and 'Here now' not in t('They meet').inner_text() and 'Reveal 1 more' in t('The rector').inner_text())
        pg.locator('.reveal .undo').click()
        w(500)
        g = G('tuesday-crew')
        ok('taking it straight back clears both', g['articles'] == [] and len(g['reached']) == 1)
        pg.locator('.reveal .save').click()
        w(700)
        pg.locator('.editor header .quiet').click()
        t('The rector').locator('text=Reveal').last.click() if t('The rector').locator('button:has-text("Reveal")').count() else None
        w(500)
        ok('fill in the rest later', pg.locator('.reveal').count() == 1 or len(G('tuesday-crew')['articles']) == 2)
        pg.locator('.editor header .quiet').click() if pg.locator('.editor').count() else None
        # already knows it all
        t('Arrival', 'Just arrived').locator('text=Mark reached').click()
        w()
        ok('known already: marked at once', G('just-arrived').get('reached') and pg.locator('.reveal').count() == 0)
        t('Arrival', 'Just arrived').locator('text=Undo').click()
        w()
        ok('undo mark keeps knowledge', G('just-arrived')['reached'] == [] and len(G('just-arrived')['articles']) > 10)
        # search from this page, and back
        pg.fill('#search', 'hild')
        pg.locator('.hits a').first.click()
        w()
        r = pg.locator('#person-hild-icebreaker').bounding_box()
        ok('search opens the book there', r and 40 < r['y'] < 300 and pg.locator('.beats').count() == 0)
        pg.evaluate(f'scrollTo(0,{y0})')
        w(100)

        def real():
            r = pg.locator('.bar button', has_text='Story beats').bounding_box()
            pg.mouse.click(r['x'] + 20, r['y'] + 20)
            w()

        real()
        shown = pg.locator('.beats').count()
        real()
        ok('book keeps its place', shown == 1 and abs(pg.evaluate('scrollY') - y0) < 5)
        # from the book
        a = pg.locator('#scene-arrival-in-candlewick')
        a.scroll_into_view_if_needed()
        a.locator('.beats-here button').click()
        pg.wait_for_selector('.reveal .checks')
        ok('beat button in the scene', 'Story beat' in pg.locator('.reveal h1').inner_text())
        w(500)
        pg.screenshot(path=temp('b4.png'))
        pg.locator('.editor header .quiet').click()
        # edit protects changes, delete, missing
        mode(pg, 'Build')
        bar('Story beats')
        ok('planning mentions who got there', 'Reached by Tuesday Crew' in card('They meet').inner_text())
        card('The rector').locator('text=Edit').click()
        pg.wait_for_selector('.beat .group')
        w()
        ok('edit shows what is ticked', pg.locator('.beat .checks').first.locator('input:checked').count() == 2 and pg.locator('.beat .save').is_disabled())
        pg.fill('#b-name', 'x')
        d = []
        pg.once('dialog', lambda x: (d.append(1), x.dismiss()))
        bar('To-dos')
        ok('asks before losing changes', len(d) == 1 and pg.locator('.beat').count() == 1)
        pg.once('dialog', lambda x: x.accept())
        pg.locator('.editor header .quiet').click()
        w()
        os.remove(W + '/articles/item/hvalstein.md')
        pg.reload()
        pg.wait_for_selector('main article')
        bar('Story beats')
        w()
        ok('deleted article is flagged', 'No longer exists' in card('The rector').inner_text())
        card('The rector').locator('text=Edit').click()
        pg.wait_for_selector('.beat .group')
        ok('and explained', 'no longer exists' in pg.locator('.beat').inner_text())
        pg.locator('.beat footer .quiet').click()
        pg.wait_for_selector('.win.deleting')
        w(400)
        pg.locator('.win .save').click()
        w(700)
        ok('deleted', card('The rector').count() == 0 and len(G('tuesday-crew')['reached']) == 1)
        m = b.new_page(viewport={'width': 390, 'height': 844}, has_touch=True)
        m.goto(U)
        m.wait_for_selector('main article')
        m.evaluate("localStorage.setItem('genesis-text','{\"font\":\"dyslexic\",\"size\":140}')")
        m.reload()
        m.wait_for_selector('main article')
        mode(m, 'Play')
        m.locator('.bar button', has_text='Story beats').click()
        m.wait_for_timeout(400)
        m.screenshot(path=temp('b5.png'), full_page=False)
        print(
            '     ',
            m.evaluate(
                "[document.documentElement.scrollWidth,[...document.querySelectorAll('*')].filter(e=>e.getBoundingClientRect().right>391).map(e=>e.tagName+'.'+e.className+' '+Math.round(e.getBoundingClientRect().right)).slice(0,8)]"
            ),
        )
        ok('phone at 140%: fits', m.evaluate('document.documentElement.scrollWidth') == 390)
        m.evaluate("document.querySelector('.line').scrollIntoView()")
        m.wait_for_timeout(200)
        m.screenshot(path=temp('b6.png'))
        small = pg.evaluate(
            "[...document.querySelectorAll('.beats button')].filter(e=>{const r=e.getBoundingClientRect();return r.width&&(r.width<24||r.height<24)}).map(e=>e.textContent)"
        )
        ok(f'targets big enough {small}', not small)
        ok('phone in Build fits', (mode(m, 'Build'), m.wait_for_timeout(300), m.evaluate('document.documentElement.scrollWidth') == 390)[-1])
        ok('no errors in the page', not surprises(er), surprises(er))
        b.close()
finally:
    stop(srv)

finish()

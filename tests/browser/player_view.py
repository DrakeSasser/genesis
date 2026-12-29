"""Who may see an article, and looking at the page as a player does."""

import json
import time

from playwright.sync_api import sync_playwright as P
from kit import *

W = world('player_view')
srv = genesis(W, publish=temp('qp'))
mode = lambda q, m: q.locator('.mode button', has_text=m).click()
ESC = lambda q: (q.keyboard.press('Escape'), q.wait_for_timeout(200))


def part(q, t):
    r = q.locator('.gear').bounding_box()
    q.mouse.click(r['x'] + 20, r['y'] + 20)
    q.wait_for_selector('.settings')
    q.locator('.parts button', has_text=t).click()
    q.wait_for_timeout(200)


G = lambda i: [g for g in json.load(open(W + '/groups.json')) if g['id'] == i][0]
rd = lambda f: open(W + '/' + f, encoding='utf-8').read()
try:
    with P() as p:
        b = p.chromium.launch()
        cx = b.new_context(viewport={'width': 1440, 'height': 900})
        pg = cx.new_page()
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
        pg.wait_for_timeout(300)
        w = lambda ms=300: pg.wait_for_timeout(ms)
        A = pg.locator('.access')
        box = lambda t: A.locator('label', has_text=t).locator('input')
        F = pg.frame_locator('.pv iframe')
        bar = lambda t: pg.locator('.bar button', has_text=t).first.click()
        # new article
        bar('New article')
        pg.wait_for_selector('.win #new-type option', state='attached')
        pg.fill('#new-name', 'The Glass Bridge')
        pg.select_option('#new-type', 'place')
        ok('DM ticked and locked, players off', box('DM').is_checked() and box('DM').is_disabled() and not box('All players').is_checked() and not box('Just arrived').is_checked())
        ok('says who sees it', 'Only you' in A.inner_text())
        box('All players').check()
        ok('all players covers every group', box('Just arrived').is_checked() and box('Just arrived').is_disabled())
        box('All players').uncheck()
        ok('and gives them back', not box('Just arrived').is_checked())
        box('Just arrived').check()
        w()
        pg.screenshot(path=temp('v1.png'))
        pg.click('text=Create and write')
        pg.wait_for_selector('.win', state='detached')
        pg.wait_for_selector('.editor textarea')
        w()
        ok(
            'kept after creating',
            box('Just arrived').is_checked()
            and not box('Second table').is_checked()
            and G('just-arrived')['pending'] == ['place/the-glass-bridge']
            and '"dm"' in rd('articles/place/the-glass-bridge.md'),
        )
        pg.fill('.editor textarea', 'It sings in the wind. {dm: It is a trap.}')
        pg.keyboard.press('Control+s')
        pg.wait_for_function("document.querySelector('footer [role=status]').textContent=='Saved'")
        pg.screenshot(path=temp('v2.png'))
        pg.locator('.editor header .quiet').click()
        # qa, before publishing
        mode(pg, 'Play')
        w()
        pg.screenshot(path=temp('v3.png'))
        bar('Player view')
        F.locator('main article').first.wait_for()
        w(500)
        now = pg.locator('.strip button', has_text='have now')
        nxt = pg.locator('.strip button', has_text='After you publish')
        ok('before publishing, only the next version', now.is_disabled() and nxt.get_attribute('aria-pressed') == 'true' and "haven't published" in pg.locator('.say').inner_text())
        t = F.locator('body').inner_text()
        ok('shows the new article without its secret', 'It sings in the wind' in t and 'trap' not in t)
        ok('real player page', F.locator('.acts,.add').count() == 0 and F.locator('.display').count() == 1)
        pg.screenshot(path=temp('v4.png'))
        F.locator('.display > button').click()
        F.locator('[aria-label="Larger text"]').click()
        w()
        ok("settings there don't touch mine", pg.evaluate("localStorage.getItem('genesis-text')") is None)
        F.locator('.reset').click()
        pg.click('.strip >> text=Phone')
        w(400)
        r = pg.locator('.pv iframe').bounding_box()
        ok(f'phone size {r["width"]:.0f}', r['width'] == 390 and F.locator('body').evaluate('innerWidth') in (388, 390) and not F.locator('.split').is_visible())
        pg.screenshot(path=temp('v5.png'))
        pg.click('text=Exit player view')
        w()
        ok('back where I was', pg.locator('.pv').count() == 0 and pg.evaluate("document.activeElement.textContent.trim()") == 'Player view')
        # publish, then hide and show
        bar('Publish')
        pg.wait_for_selector('.publish .group')
        w()
        ok('publish lists it', 'The Glass Bridge' in pg.locator('.publish').inner_text())
        pg.locator('.publish footer .save').click()
        w(900)
        ok('released on publish', 'pending' not in rd('groups.json') and 'place/the-glass-bridge' in G('just-arrived')['articles'] and not G('just-arrived').get('learned'))
        ESC(pg)
        mode(pg, 'Build')
        a = pg.locator('#person-hild-icebreaker')
        a.scroll_into_view_if_needed()
        a.locator('.acts button:not(.pen)').last.click(force=True)
        pg.wait_for_selector('.editor textarea')
        w()
        y = rd('articles/person/hild-icebreaker.md')
        box('Just arrived').check()
        ok('counts as unsaved', pg.locator('footer [role=status]').inner_text() == 'Unsaved changes')
        pg.keyboard.press('Control+s')
        w(600)
        ok(
            'access saved, text untouched',
            rd('articles/person/hild-icebreaker.md') == y and G('just-arrived')['pending'] == ['person/hild-icebreaker'] and pg.locator('.editor .save').is_disabled(),
        )
        pg.locator('.editor header .quiet').click()
        mode(pg, 'Play')
        bar('Player view')
        F.locator('main article').first.wait_for()
        w(400)
        ok('starts on what they have now', now.get_attribute('aria-pressed') == 'true' and 'Hild Icebreaker' not in F.locator('main').inner_text())
        nxt.click()
        w(900)
        ok('next version has it', 'Hild Icebreaker' in F.locator('main').inner_text())
        pg.select_option('.strip select', 'second-table')
        w(900)
        ok('other group', "Hild Icebreaker" not in F.locator('main').inner_text() and 'seasick' in F.locator('main').inner_text())
        pg.keyboard.press('Escape')
        w()
        pg.locator('.exit').click() if pg.locator('.pv').count() else None
        w()
        ok('Escape or button exits', pg.locator('.pv').count() == 0)
        mode(pg, 'Build')
        e = pg.locator('#person-osric-vane')
        e.scroll_into_view_if_needed()
        e.locator('.acts button:not(.pen)').last.click(force=True)
        pg.wait_for_selector('.editor textarea')
        w()
        box('Second table').uncheck()
        ok('warns that secrets go too', 'lose any DM-only parts' in A.inner_text())
        pg.keyboard.press('Control+s')
        w(600)
        ok(
            'hidden, with its parts',
            not any('osric-vane' in x for x in G('second-table')['articles'] + G('second-table')['parts']) and 'person/osric-vane' in G('just-arrived')['articles'],
        )
        # over the wire
        r = pg.request
        j = r.get(U + '/preview/just-arrived/now/book.json')
        ok(
            'preview is not cached, and refuses the rest',
            j.headers['cache-control'] == 'no-store'
            and r.get(U + '/preview/just-arrived/now/groups.json').status == 404
            and r.get(U + '/preview/just-arrived/now/cover-dm.svg').status == 404
            and r.get(U + '/preview/nobody/now/').status == 404
            and r.get(U + '/preview/just-arrived/never/').status == 404,
        )
        m = b.new_page(viewport={'width': 390, 'height': 844}, has_touch=True)
        m.goto(U)
        m.wait_for_selector('main article')
        m.evaluate("localStorage.setItem('genesis-text','{\"font\":\"clear\",\"size\":140}')")
        m.reload()
        m.wait_for_selector('main article')
        m.locator('.bar button', has_text='New article').click()
        m.wait_for_selector('.win .access')
        m.wait_for_timeout(200)
        m.screenshot(path=temp('v6.png'))
        ok('phone: form fits', m.evaluate('document.documentElement.scrollWidth') == 390)
        ESC(m)
        mode(m, 'Play')
        m.locator('.bar button', has_text='Player view').click()
        m.wait_for_timeout(900)
        m.screenshot(path=temp('v7.png'))
        ok('phone: page keeps most of the screen', m.locator('.pv iframe').bounding_box()['height'] > 300)
        ok('no errors in the page', not surprises(er), surprises(er))
        b.close()
finally:
    stop(srv)

finish()

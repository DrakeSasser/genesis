"""Build and Play, the windows over them, and that nothing falls off a small screen."""

import time

from playwright.sync_api import sync_playwright as P
from kit import *

W = world('layout')
srv = genesis(W, publish=temp('lyp'))


def clk(q, l):
    r = l.bounding_box()
    q.mouse.click(r['x'] + min(15, r['width'] / 2), r['y'] + r['height'] / 2)
    q.wait_for_timeout(250)


try:
    with P() as p:
        b = p.chromium.launch()
        pg = b.new_page(viewport={'width': 1440, 'height': 900})
        er = []
        pg.on('pageerror', lambda e: er.append(str(e)))
        pg.on('console', lambda m: er.append(m.text + ' ' + m.location['url']) if m.type == 'error' else None)
        for _ in range(60):
            try:
                pg.goto(U)
                break
            except Exception:
                time.sleep(0.5)
        pg.wait_for_selector('main article')
        w = lambda ms=300: pg.wait_for_timeout(ms)
        w()
        mode = lambda m: clk(pg, pg.locator('.mode button', has_text=m))
        bar = lambda t: clk(pg, pg.locator('.bar button', has_text=t).first)
        names = lambda: [x.strip() for x in pg.locator('.bar button').all_inner_texts() if x.strip()]
        ok(f'starts in Build {names()}', names()[:2] == ['Build', 'Play'] and 'New article' in names() and 'Story beats' in names() and 'Publish' not in ''.join(names()))
        a = pg.locator('#person-hild-icebreaker')
        ok('Build: edit, no reveal', a.locator('.acts button:not(.pen)').all_inner_texts()[1:] == ['Edit'] and pg.locator('.lab button').count() == 0)

        # the top of the page is short, and shows all of the art
        pg.wait_for_selector('.cover .art img')
        for wide, most in ((1920, 190), (1440, 170), (1000, 125), (390, 170)):
            pg.set_viewport_size({'width': wide, 'height': 900})
            w(200)
            c, art, edge = (pg.locator(x).bounding_box() for x in ('.cover', '.cover .art img', '.cover .horizon'))
            shape = pg.locator('.cover .art img').evaluate('e => e.naturalWidth / e.naturalHeight')
            ok(
                f'short cover at {wide}: {c["height"]:.0f}px',
                c['height'] <= most and abs(art['width'] / art['height'] - shape) < 0.25 and edge['width'] >= wide - 20 and edge['height'] == art['height'],
                (c, art, edge),
            )
        pg.set_viewport_size({'width': 1440, 'height': 900})
        w(200)

        # hover text on everything new
        def tips():
            miss = []
            for t in pg.locator('.bar button:visible, .bar select').all():
                t.hover()
                w(420)
                if not pg.locator('.tip').is_visible():
                    miss.append(t.inner_text() or t.get_attribute('aria-label'))
            pg.mouse.move(700, 500)
            w(200)
            return miss

        ok(f'Build: hover text on every button {(x:=tips())}', not x)
        pg.evaluate('scrollTo(0,5000)')
        w()
        J = "(()=>{const b=document.querySelector('.bar').getBoundingClientRect().bottom;window.P=[...document.querySelectorAll('main :is(p,li,h3)')].find(e=>e.getBoundingClientRect().top>b+4);return P.getBoundingClientRect().top})()"
        y = pg.evaluate(J)
        mode('Play')
        ok('switching keeps my place', abs(pg.evaluate('P.getBoundingClientRect().top') - y) < 2)
        ok(f'Play buttons {names()}', 'Story beats' in names() and 'Comments' in names() and 'New article' not in names() and 'Outline' not in names())
        ok(f'Play: hover text on every button {(x:=tips())}', not x)
        # which group
        e = pg.locator('#person-osric-vane')
        ok(
            'no edit in Play',
            e.locator('.acts button:not(.pen)').all_inner_texts()[1:] == ['✓ Known']
            and a.locator('.acts button:not(.pen)').last.inner_text() == 'Reveal\u200bto Just arrived'.replace('\u200b', '')
            or print(a.locator('.acts button:not(.pen)').last.inner_text()),
        )
        lab = lambda: e.locator('.lab button').all_inner_texts()
        ok('nothing secret known yet', set(lab()) == {'Reveal'})
        pg.select_option('.bar select', label='Second table')
        w()
        ok('other group: their secrets are marked', '✓ Known' in lab() and 'Second table' in a.locator('.acts button:not(.pen)').last.inner_text())
        pg.reload()
        pg.wait_for_selector('main article')
        w()
        ok('mode and group remembered', pg.locator('.bar select').input_value() == 'second-table')
        pg.select_option('.bar select', label='Just arrived')
        # waiting for a publish isn't known yet
        r = pg.request
        J2 = r.get(U + '/api/articles/person/hild-icebreaker').json()
        J2['show'] = ['just-arrived']
        J2['hide'] = []
        r.put(U + '/api/articles/person/hild-icebreaker', data=J2)
        pg.reload()
        pg.wait_for_selector('main article')
        w()
        ok('waiting for a publish is not marked as known', 'Reveal' in a.locator('.acts button:not(.pen)').last.inner_text())
        ok('counted on Publish', pg.locator('.bar .add .count').inner_text().startswith('15'))
        # reveal follows the group in the bar
        a.scroll_into_view_if_needed()
        a.locator('.acts button:not(.pen)').last.evaluate('e=>e.click()')
        pg.wait_for_selector('.reveal .group')
        ok('goes straight to them', 'To Just arrived' in pg.locator('.reveal .to-whom').inner_text())
        pg.select_option('.bar select', label='Second table')
        w(500)
        ok('switching group moves it', 'To Second table' in pg.locator('.reveal .to-whom').inner_text())
        mode('Build')
        ok('switching mode closes it', pg.locator('.reveal').count() == 0)
        # unsaved work is safe
        a.locator('.acts button:not(.pen)').last.evaluate('e=>e.click()')
        pg.wait_for_selector('.editor textarea')
        w()
        pg.locator('.editor textarea').press_sequentially('x')
        d = []
        pg.once('dialog', lambda x: (d.append(1), x.dismiss()))
        mode('Play')
        ok('asks before leaving an edit', d and pg.locator('.editor textarea').count() == 1 and pg.locator('.mode [aria-pressed=true]').inner_text() == 'Build')
        clk(pg, pg.locator('.gear'))
        pg.keyboard.press('Escape')
        w()
        ok('settings leave it alone', pg.locator('.editor textarea').input_value().count('x') > 0)
        pg.once('dialog', lambda x: x.accept())
        mode('Play')
        ok('or leaves', pg.locator('.editor').count() == 0)
        # windows
        clk(pg, pg.locator('.gear'))
        w()
        ok('focus inside, and trapped', pg.evaluate("!!document.activeElement.closest('dialog')"))
        pg.locator('.parts button', has_text='Player site').hover()
        w(450)
        t = pg.locator('.tip')
        ok(
            'hover text shows over a window',
            t.is_visible()
            and pg.evaluate(
                "(()=>{const r=document.querySelector('.tip').getBoundingClientRect();document.querySelector('.tip').style.pointerEvents='auto';return document.elementFromPoint(r.x+5,r.y+5)?.className})()"
            )
            == 'tip',
        )
        pg.locator('.parts button', has_text='Player site').click()
        w()
        ok('site: explains connecting', 'connect-cloudflare.cmd' in pg.locator('.part').inner_text())
        pg.mouse.click(200, 500)
        w()
        ok('click outside closes', pg.locator('.win').count() == 0)
        pg.locator('.gear').focus()
        pg.keyboard.press('Enter')
        w()
        pg.keyboard.press('Escape')
        w()
        ok('focus goes back', pg.evaluate("document.activeElement.classList.contains('gear')"))
        bar('Story beats')
        ok('beats page', pg.locator('main.beats').is_visible())
        mode('Build')
        ok('Build keeps the beats page', pg.locator('main.beats').count() == 1)
        bar('Story beats')
        ok('and closes it', pg.locator('main article').first.is_visible())
        s = pg.locator('#scene-arrival-in-candlewick .beats-here button')
        s.evaluate('e=>e.click()')
        pg.wait_for_selector('.beat #b-name')
        ok('in Build, a beat opens for editing', True)
        pg.locator('.editor header .quiet').click()
        bar('New article')
        pg.fill('#new-name', 'Half typed')
        pg.mouse.click(30, 500)
        w()
        ok('clicking outside does not lose a half-typed name', pg.input_value('#new-name') == 'Half typed')
        pg.keyboard.press('Escape')
        w()
        # no groups at all
        for g in r.get(U + '/api/publish').json()['groups']:
            r.delete(U + '/api/groups/' + g['id'])
        pg.reload()
        pg.wait_for_selector('main article')
        mode('Play')
        ok('no groups: offers to add one', 'Add a group' in names() and 'Player view' not in names())
        bar('Publish')
        w()
        pg.locator('.publish .save').click()
        w()
        ok('so does Publish', pg.locator('.settings #g-new').is_visible())
        pg.fill('#g-new', 'A group with a really quite unusually long name for a party')
        pg.keyboard.press('Enter')
        w(600)
        pg.keyboard.press('Escape')
        w()
        ok('added and chosen', pg.locator('.bar select').count() == 1)
        pg.screenshot(path=temp('y0.png'))
        # sizes
        k = 0
        for wd, h, sz in ((1440, 900, 100), (1024, 768, 200), (390, 844, 100), (320, 640, 200)):
            m = b.new_context(viewport={'width': wd, 'height': h}, has_touch=wd < 500, is_mobile=wd < 500).new_page()
            m.on('pageerror', lambda e: er.append('m ' + str(e)))
            m.goto(U)
            m.evaluate(f"localStorage.setItem('genesis-text','{{\"font\":\"dyslexic\",\"size\":{sz}}}')")
            for md in ('build', 'play'):
                m.evaluate(f"localStorage.setItem('genesis-mode','{md}')")
                m.reload()
                m.wait_for_selector('main article')
                m.wait_for_timeout(400)
                bad = []
                if m.evaluate('document.documentElement.scrollWidth') > wd:
                    bad.append('page')
                if wd == 390 and m.evaluate(OVER):
                    bad.append(m.evaluate(OVER)[:3])
                bh = m.locator('.bar').bounding_box()['height']
                m.screenshot(path=temp(f'y{(k:=k+1)}.png'))
                for name in ['settings'] + (['publish'] if md == 'play' else ['new']):
                    m.locator('.gear' if name == 'settings' else '.bar .add').evaluate('e=>e.click()')
                    m.wait_for_timeout(300)
                    for t in (['Display', 'Groups', 'Player site'] if name == 'settings' else ['']):
                        if t:
                            m.locator('.parts button', has_text=t).click()
                            m.wait_for_timeout(120)
                        if m.evaluate(
                            "(()=>{const d=document.querySelector('.win'),r=d.getBoundingClientRect(),s=d.querySelector('.scroll');return r.left<0||r.right>innerWidth+1||r.top<0||r.bottom>innerHeight+1||s.scrollWidth>s.clientWidth+1||s.clientHeight<90})()"
                        ):
                            bad.append(name + ' ' + t)
                        if wd == 320:
                            m.screenshot(path=temp(f'z{name}{t[:2]}.png'))
                    m.keyboard.press('Escape')
                    m.wait_for_timeout(150)
                ok(f'{wd}px at {sz}%, {md}: fits, bar {bh:.0f}px {bad}', not bad)
        ok('no errors in the page', not surprises(er), surprises(er))
        b.close()
finally:
    stop(srv)

finish()

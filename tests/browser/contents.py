"""The contents pane: folding, widening, hiding, the keyboard, and a phone."""

import re
import time

from playwright.sync_api import sync_playwright as P
from kit import *

W = world('contents')
srv = genesis(W, publish=temp('pp'))
mode = lambda q, m: q.locator('.mode button', has_text=m).click()
ESC = lambda q: (q.keyboard.press('Escape'), q.wait_for_timeout(200))


def part(q, t):
    r = q.locator('.gear').bounding_box()
    q.mouse.click(r['x'] + 20, r['y'] + 20)
    q.wait_for_selector('.settings')
    q.locator('.parts button', has_text=t).click()
    q.wait_for_timeout(200)


try:
    with P() as p:
        b = p.chromium.launch()
        cx = b.new_context(viewport={'width': 1920, 'height': 1000})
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
        pg.wait_for_selector('.cover img')
        pg.wait_for_timeout(300)
        bx = lambda s: pg.locator(s).first.bounding_box()
        vis = lambda t: pg.locator('nav a', has_text=re.compile('^' + re.escape(t) + '$')).is_visible()
        tog = lambda n: pg.locator(f'nav .tog[aria-label^="{n}"]')
        tip = lambda: pg.locator('.tip').inner_text() if pg.locator('.tip').count() and pg.locator('.tip').is_visible() else ''
        m = bx('main p')
        ok(f'text fills a 1920 screen (ends at {m["x"]+m["width"]:.0f})', m['x'] + m['width'] > 1880)
        ok('group headings listed', vis('Words to Know') and vis('Shore 4: The Salt Pans of Karnholt'))
        ok(
            'every section with something inside has a toggle',
            pg.evaluate("[...document.querySelectorAll('nav li')].every(l=>!!l.querySelector(':scope>.row .tog')===!!l.querySelector(':scope>ul>li'))"),
        )
        print('     toggles', pg.locator('nav li .tog').count())
        pg.screenshot(path=temp('p0.png'))
        pg.evaluate("document.getElementById('person-maren-holt').scrollIntoView()")
        pg.wait_for_timeout(100)
        tog('Words to Know').click()
        ok('collapse a group', not vis('Reachers') and vis('Introduction') and tog('Words to Know').get_attribute('aria-expanded') == 'false')
        tog('Shore 1').click()
        ok('collapse nested', not vis('The Tallow Market') and vis('Shore 4: The Salt Pans of Karnholt'))
        tog('Shore 1').click()
        ok('expand again', vis('The Tallow Market'))
        pg.reload()
        pg.wait_for_selector('nav a')
        ok('collapsed sections remembered', not vis('Reachers') and vis('Humans'))
        c = pg.locator('[aria-label="Collapse all sections"]')
        e = pg.locator('[aria-label="Expand all sections"]')
        c.click()
        ok('collapse all leaves the 8 chapters', sum(a.is_visible() for a in pg.locator('nav a').all()) == 8 and 'collapsed' in pg.locator('nav .sr').inner_text())
        pg.mouse.move(900, 500)
        pg.wait_for_timeout(200)
        pg.screenshot(path=temp('p1.png'))
        pg.locator('nav .head').click()
        e.click()
        ok('expand all, even when Contents is closed', all(a.is_visible() for a in pg.locator('nav a').all()))
        # hover text
        miss = []
        q = pg.locator('nav button:visible, .bar .icon, .split')
        for i in range(q.count()):
            el = q.nth(i)
            el.scroll_into_view_if_needed()
            pg.mouse.move(1000, 700)
            pg.wait_for_timeout(140)
            r = el.bounding_box()
            pg.mouse.move(r['x'] + r['width'] / 2, r['y'] + r['height'] / 2 if r['height'] < 200 else 600)
            pg.wait_for_timeout(430)
            if not tip() or not (el.get_attribute('aria-label') or el.inner_text()):
                miss.append(el.get_attribute('aria-label'))
        ok(f'hover text on all {q.count()} new controls {miss}', not miss)
        e.hover()
        pg.wait_for_timeout(450)
        t = bx('.tip')
        pg.mouse.move(t['x'] + t['width'] / 2, t['y'] + t['height'] / 2, steps=4)
        pg.wait_for_timeout(300)
        ok('hover text can be pointed at', bool(tip()))
        pg.screenshot(path=temp('p2.png'))
        pg.keyboard.press('Escape')
        ok('Escape closes it', not tip())
        pg.locator('[aria-label="Expand all sections"]').focus()
        kb = 0
        for _ in range(90):
            pg.keyboard.press('Tab')
            pg.wait_for_timeout(30)
            if pg.evaluate("document.activeElement.matches('nav button,.split')"):
                kb += bool(tip())
                (
                    tip()
                    or print(
                        '     no tip:',
                        pg.evaluate(
                            "[document.activeElement.className,document.activeElement.textContent.slice(0,40),JSON.stringify(document.activeElement.getBoundingClientRect())]"
                        ),
                    )
                )
                kn = 1 + (kn if _ and 'kn' in dir() else 0)
        ok(f'hover text also on keyboard focus ({kb} of {kn})', kb == kn)
        small = pg.evaluate(
            "[...document.querySelectorAll('nav button,.split,.bar .icon')].filter(e=>{const r=e.getBoundingClientRect();return r.width&&(r.width<24||r.height<24)}).length"
        )
        ok('targets at least 24px', small == 0)
        # drag
        pg.evaluate("document.getElementById('person-maren-holt').scrollIntoView()")
        pg.evaluate('scrollBy(0,600)')
        pg.wait_for_timeout(200)
        J = "(()=>{const b=document.querySelector('.bar').getBoundingClientRect().bottom;window.P=[...document.querySelectorAll('main :is(p,li)')].find(e=>e.getBoundingClientRect().bottom>b+100);return P.getBoundingClientRect().top})()"
        y0 = pg.evaluate(J)
        s = bx('.split')
        x = s['x'] + 12
        w0 = bx('nav')['width']
        pg.mouse.move(x, 500)
        pg.mouse.down()
        pg.mouse.move(x + 90, 500, steps=6)
        pg.mouse.move(x + 200, 500, steps=6)
        pg.wait_for_timeout(60)
        ok(f'pane follows the mouse ({bx("nav")["width"]-w0:.0f} of 200)', abs(bx('nav')['width'] - w0 - 200) < 4)
        pg.mouse.up()
        y1 = pg.evaluate('P.getBoundingClientRect().top')
        ok(f'keeps place while resizing ({y0:.0f}->{y1:.0f})', abs(y1 - y0) < 60)
        m = bx('main')
        ok('text refills the space', m['x'] + m['width'] > 1880 and pg.evaluate('getSelection().toString()') == '')
        pg.mouse.move(1200, 600)
        pg.wait_for_timeout(200)
        pg.screenshot(path=temp('p3.png'))
        pg.mouse.move(x + 300, 500)
        ok('stops when released', abs(bx('nav')['width'] - w0 - 200) < 4)
        pg.reload()
        pg.wait_for_selector('nav a')
        ok('width remembered', abs(bx('nav')['width'] - w0 - 200) < 4)
        pg.evaluate('scrollTo(0,3000)')
        pg.wait_for_timeout(100)
        x = bx('.split')['x'] + 12
        pg.mouse.move(x, 500)
        pg.mouse.down()
        pg.mouse.move(0, 500, steps=5)
        a = bx('nav')['width']
        pg.mouse.move(1900, 500, steps=5)
        z = bx('nav')['width']
        pg.mouse.up()
        ok(f'limits {a:.0f}..{z:.0f}', a >= 140 and z <= 960)
        pg.mouse.dblclick(bx('.split')['x'] + 12, 500)
        ok('double-click resets', abs(bx('nav')['width'] - w0) < 2)
        sp = pg.locator('.split')
        sp.focus()
        pg.keyboard.press('ArrowRight')
        pg.keyboard.press('ArrowRight')
        ok('arrow keys resize', sp.get_attribute('aria-valuenow') == '120' and abs(bx('nav')['width'] - w0 * 1.2) < 3)
        pg.keyboard.press('Home')
        ok('Home key', sp.get_attribute('aria-valuenow') == '60')
        # hide
        y0 = pg.evaluate(J)
        h = pg.locator('.bar .icon')
        h.focus()
        pg.keyboard.press('Enter')
        ok(
            'hidden entirely, text takes the room',
            not pg.locator('nav').is_visible() and not sp.is_visible() and bx('main')['x'] < 30 and h.get_attribute('aria-expanded') == 'false',
        )
        ok('focus stays on the button', pg.evaluate("document.activeElement.className").startswith('icon'))
        pg.wait_for_timeout(100)
        pg.screenshot(path=temp('p4.png'))
        pg.reload()
        pg.wait_for_selector('main article')
        ok('stays hidden after reload', not pg.locator('nav').is_visible())
        h.hover()
        pg.wait_for_timeout(450)
        ok('button says Show', tip().startswith('Show'))
        h.click()
        ok('shown again', pg.locator('nav').is_visible())
        # display panel
        part(pg, 'Display')
        pg.click('text=Shorter lines')
        r = bx('main p')
        ok(f'shorter lines ({r["width"]:.0f}px)', r['width'] < 800)
        pg.click('[aria-label="Wider contents"]')
        ok('width buttons work without dragging', sp.get_attribute('aria-valuenow') == '70')
        pg.screenshot(path=temp('p5.png'))
        pg.locator('.reset').click()
        ok('reset covers layout', sp.get_attribute('aria-valuenow') == '100' and bx('main p')['width'] > 1000 and pg.evaluate('localStorage.length') == 0)
        pg.keyboard.press('Escape')
        # editing still fine
        pg.locator('#person-osric-vane .acts button').last.click(force=True)
        pg.wait_for_selector('.editor textarea')
        ok('editing hides pane and button', not pg.locator('nav').is_visible() and not h.is_visible() and not sp.is_visible())
        pg.wait_for_timeout(200)
        pg.screenshot(path=temp('p6.png'))
        y0 = pg.evaluate(J)
        pg.locator('.editor header .quiet').click()
        pg.wait_for_timeout(100)
        y1 = pg.evaluate('P.getBoundingClientRect().top')
        ok(f'closing the editor keeps place ({y0:.0f}->{y1:.0f})', abs(y1 - y0) < 60)
        # 200% text, narrow desktop
        pg.set_viewport_size({'width': 1024, 'height': 768})
        pg.evaluate("localStorage.setItem('genesis-text','{\"font\":\"dyslexic\",\"size\":200}')")
        pg.reload()
        pg.wait_for_selector('nav a')
        pg.wait_for_timeout(400)
        print(
            '     widths',
            pg.evaluate(
                "[document.documentElement.scrollWidth,document.querySelector('nav').scrollWidth,document.querySelector('nav').clientWidth,[...document.querySelectorAll('*')].filter(e=>e.getBoundingClientRect().right>1024.5).map(e=>e.tagName+'.'+e.className+':'+e.textContent.slice(0,30)).slice(0,6)]"
            ),
        )
        ok(
            '200% text: no sideways scroll',
            pg.evaluate('document.documentElement.scrollWidth') <= 1024 and pg.evaluate("(n=>n.scrollWidth<=n.clientWidth)(document.querySelector('nav'))"),
        )
        pg.evaluate("document.getElementById('person-osric-vane').scrollIntoView()")
        pg.wait_for_timeout(100)
        pg.screenshot(path=temp('p7.png'))
        # phone and touch, with the pane "hidden" saved
        m = b.new_context(viewport={'width': 390, 'height': 844}, has_touch=True, is_mobile=True).new_page()
        m.on('pageerror', lambda e: er.append(str(e)))
        m.goto(U)
        m.wait_for_selector('main article')
        m.evaluate("localStorage.setItem('genesis-layout','{\"pane\":100,\"hidden\":true,\"lines\":\"full\"}')")
        m.reload()
        m.wait_for_selector('main article')
        ok(
            'phone: contents never unreachable, starts closed',
            m.locator('nav .head').is_visible() and not m.locator('nav a').first.is_visible() and not m.locator('.bar .icon').is_visible() and not m.locator('.split').is_visible(),
        )
        m.locator('nav .head').tap()
        m.locator('nav').scroll_into_view_if_needed()
        m.wait_for_timeout(300)
        r = m.locator('nav li .tog').first.bounding_box()
        ok(
            f'phone: big targets ({r["width"]:.0f}x{r["height"]:.0f}), no hover text',
            r['width'] >= 40 and r['height'] >= 40 and not (m.locator('.tip').count() and m.locator('.tip').is_visible()),
        )
        ok('phone: no sideways scroll', m.evaluate('document.documentElement.scrollWidth') == 390)
        m.evaluate("document.querySelector('nav').scrollIntoView();scrollBy(0,-70)")
        m.wait_for_timeout(150)
        m.screenshot(path=temp('p8.png'))
        f = b.new_context(viewport={'width': 1280, 'height': 800}, forced_colors='active', color_scheme='dark').new_page()
        f.goto(U)
        f.wait_for_selector('main article')
        f.evaluate("document.getElementById('person-osric-vane').scrollIntoView()")
        f.wait_for_timeout(300)
        f.screenshot(path=temp('p9.png'))
        ok('no errors in the page', not surprises(er), surprises(er))
        b.close()
finally:
    stop(srv)

finish()

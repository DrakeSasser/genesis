"""Choosing colors, and keeping them."""

import time

from playwright.sync_api import sync_playwright as P
from kit import *

W = world('colors')
srv = genesis(W)
mode = lambda q, m: q.locator('.mode button', has_text=m).click()
ESC = lambda q: (q.keyboard.press('Escape'), q.wait_for_timeout(200))


def part(q, t):
    r = q.locator('.gear').bounding_box()
    q.mouse.click(r['x'] + 20, r['y'] + 20)
    q.wait_for_selector('.settings')
    q.locator('.parts button', has_text=t).click()
    q.wait_for_timeout(200)


var = lambda pg, s, p: pg.evaluate(f"getComputedStyle(document.querySelector('{s}')).{p}")
try:
    with P() as p:
        b = p.chromium.launch()
        cx = b.new_context(viewport={'width': 1280, 'height': 800})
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
        pg.wait_for_timeout(400)
        ok('standard look unchanged', var(pg, '.cover', 'backgroundColor') == 'rgb(247, 200, 67)' and var(pg, '.bar', 'backgroundColor') == 'rgb(43, 40, 56)')
        part(pg, 'Display')
        pg.screenshot(path=temp('p1.png'))
        pg.click('.presets >> text=Tide')
        pg.wait_for_timeout(200)
        ok('preset applies', var(pg, '.cover', 'backgroundColor') == 'rgb(124, 198, 214)' and '%237cc6d6' in pg.get_attribute('.cover img', 'src'))
        pg.screenshot(path=temp('p2.png'))
        pg.fill('#c-main', '#d977c5')
        pg.wait_for_timeout(150)
        ok('custom color applies live', var(pg, '.cover', 'backgroundColor') == 'rgb(217, 119, 197)')
        pg.keyboard.press('Escape')
        ok('escape closes', pg.locator('.palette').count() == 0)
        pg.reload()
        pg.wait_for_selector('.cover img')
        ok('remembered after reload', var(pg, '.cover', 'backgroundColor') == 'rgb(217, 119, 197)')
        pv = pg.context.new_page()
        pv.goto(PLAYER + '/preview/just-arrived/next/')
        pv.wait_for_selector('.display')
        ok('players get the picker too, with the standard look', var(pv, '.cover', 'backgroundColor') == 'rgb(247, 200, 67)', var(pv, '.cover', 'backgroundColor'))
        pv.close()
        other = b.new_context().new_page()
        other.goto(U)
        other.wait_for_selector('.cover img')
        ok('another browser is unaffected', var(other, '.cover', 'backgroundColor') == 'rgb(247, 200, 67)')
        part(pg, 'Display')
        pg.click('text=Reset everything')
        pg.wait_for_timeout(100)
        ok('reset', var(pg, '.cover', 'backgroundColor') == 'rgb(247, 200, 67)' and pg.evaluate("localStorage.length") == 0)
        pg.mouse.click(300, 700)
        pg.locator('.palette').wait_for(state='detached')
        ok('click away closes', pg.locator('.palette').count() == 0)
        pg.evaluate("localStorage.setItem('genesis-colors','{\"main\":\"red;}\",\"second\":1}')")
        pg.reload()
        pg.wait_for_selector('.cover img')
        ok('bad saved value ignored', var(pg, '.cover', 'backgroundColor') == 'rgb(247, 200, 67)')
        d = b.new_context(viewport={'width': 1280, 'height': 800}, color_scheme='dark').new_page()
        d.goto(U)
        d.wait_for_selector('.cover img')
        part(d, 'Display')
        d.click('.presets >> text=Forest')
        d.keyboard.press('Escape')
        d.evaluate("document.getElementById('person-osric-vane').scrollIntoView()")
        d.wait_for_timeout(200)
        d.screenshot(path=temp('p3.png'))
        m = b.new_context(viewport={'width': 390, 'height': 844}, has_touch=True).new_page()
        m.goto(U)
        m.wait_for_selector('.cover img')
        part(m, 'Display')
        m.click('.presets >> text=Rose')
        m.wait_for_timeout(200)
        m.screenshot(path=temp('p4.png'))
        ok('phone width', m.evaluate('document.documentElement.scrollWidth') == 390)
        bb = m.locator('.win').bounding_box()
        ok('panel fits phone', bb['x'] >= 0 and bb['x'] + bb['width'] <= 390)
        ok('no errors in the page', not surprises(er), surprises(er))
        b.close()
finally:
    stop(srv)

finish()

"""Starting another world, switching between them, and a world without a player page."""

import json
import time

from playwright.sync_api import sync_playwright as P
from kit import *

W = world('worlds')
OTHERS = temp('worlds-worlds')
shutil.rmtree(OTHERS, ignore_errors=True)
srv = genesis(W)


def files(folder):
    return {os.path.relpath(os.path.join(d, f), folder): open(os.path.join(d, f), 'rb').read() for d, _, fs in os.walk(folder) for f in fs}


def settings(pg, part):
    pg.locator('.gear').click()
    pg.locator('.parts button', has_text=part).click()
    pg.wait_for_timeout(200)


def buttons(pg):
    return ' | '.join(x.strip() for x in pg.locator('.bar button').all_inner_texts() if x.strip())


def titled(pg, name):
    pg.locator('.cover h1', has_text=name).wait_for(timeout=20000)
    pg.wait_for_timeout(400)


try:
    with P() as p:
        b = p.chromium.launch()
        c = b.new_context(viewport={'width': 1440, 'height': 900})
        pg = c.new_page()
        pg.set_default_timeout(10000)
        er = []
        pg.on('pageerror', lambda e: er.append(str(e)))
        said = []
        pg.on('dialog', lambda d: (said.append(d.message), d.accept()))
        for _ in range(80):
            try:
                pg.goto(U)
                break
            except Exception:
                time.sleep(0.5)
        titled(pg, "Orrin's Reach")
        main = files(W)
        ok('one world to begin with', not os.path.exists(OTHERS))
        pg.locator('nav button[aria-expanded=true]').nth(1).click()  # something remembered for this world only
        folded = pg.evaluate("localStorage.getItem('genesis-closed')")

        # Start one
        settings(pg, 'Worlds')
        ok('lists this one', "Open now" in pg.locator('.worlds').inner_text() and pg.locator('.worlds li').count() == 1)
        pg.screenshot(path=temp('one.png'))
        pg.fill('#w-new', "orrin's reach")
        pg.keyboard.press('Enter')
        pg.locator('.settings .error', has_text='already').wait_for()
        ok('not two of the same name', pg.locator('.worlds li').count() == 1)
        old = c.new_page()  # a second tab, left open on the first world
        old.goto(U)
        titled(old, "Orrin's Reach")
        pg.fill('#w-new', 'One Night in Vallaki')
        began = time.time()
        pg.keyboard.press('Enter')
        titled(pg, 'One Night in Vallaki')
        ok(f'opens a new one ({time.time() - began:.1f} s)', time.time() - began < 10)
        ok('empty, with a chapter to write in', pg.locator('main article').count() == 0 and 'The Adventure' in pg.locator('main').first.inner_text())
        ok('nothing folded here', pg.evaluate("localStorage.getItem('genesis-closed')") == folded and folded and pg.locator('nav button[aria-expanded=false]').count() == 0)
        pg.screenshot(path=temp('new.png'))

        # The tab from before
        old.locator('main article .acts button', has_text='Edit').first.evaluate('e => e.click()')
        old.locator('.moved').wait_for()
        ok('an old tab says so', 'One Night in Vallaki' in old.locator('.moved').inner_text(), old.locator('.moved').inner_text())
        r = old.request.fetch(U + '/api/articles', method='POST', data=json.dumps({'name': 'Lost', 'type': 'place', 'chapter': 'The World', 'knownToAll': False, 'groups': []}), headers={'content-type': 'application/json', 'X-World': 'world'})
        ok('and can not save here', r.status == 421 and not any('lost' in f for f in files(OTHERS)), r.status)
        old.screenshot(path=temp('old.png'))
        old.locator('.moved button').click()
        titled(old, 'One Night in Vallaki')
        ok('reloading brings it along', True)
        old.close()

        # Write and play without players' pages
        pg.locator('.bar .add', has_text='New article').click()
        pg.fill('#new-name', 'Blinsky')
        pg.locator('.win .save').click()
        pg.wait_for_selector('.editor textarea')
        pg.locator('.editor textarea').fill('A toymaker.\n\n:::dm\nHe is lonely.\n:::')
        pg.keyboard.press('Control+s')
        pg.wait_for_timeout(700)
        pg.locator('.editor header button', has_text='Close').click()
        ok('saved in its own folder', os.path.exists(OTHERS + '/one-night-in-vallaki/articles/person/blinsky.md'))
        pg.locator('.mode button', has_text='Play').click()
        pg.wait_for_timeout(300)
        ok('no publishing or comments', 'Publish' not in buttons(pg) and 'Comments' not in buttons(pg) and 'Add a group' in buttons(pg), buttons(pg))
        pg.locator('.bar button', has_text='Add a group').click()
        pg.fill('#g-new', 'Friday')
        pg.keyboard.press('Enter')
        pg.wait_for_selector('.settings input.name')
        t = pg.locator('.settings').inner_text()
        ok('groups have no links', 'link' not in t.lower(), t)
        pg.screenshot(path=temp('groups.png'))
        pg.locator('.parts button', has_text='Player site').click()
        t = pg.locator('.settings .part').inner_text()
        ok('says there is no page, and what one is for', 'No player page' in t and 'Cloudflare' in t and 'comments' not in t.lower(), t)
        pg.screenshot(path=temp('nopage.png'))
        pg.keyboard.press('Escape')
        pg.wait_for_timeout(200)
        ok('no comment buttons on articles', pg.locator('main .cmt').count() == 0)
        pg.locator('main article .acts button', has_text='Reveal').first.click()
        pg.locator('.reveal .save').click()
        pg.locator('.reveal', has_text='Revealed to Friday').wait_for()
        t = pg.locator('.reveal').inner_text()
        ok('reveals, with no talk of publishing', 'publish' not in t.lower() and 'upload' not in t.lower(), t)
        pg.locator('.reveal header button').click()
        pg.wait_for_timeout(300)
        ok('and remembers it', pg.locator('main article .acts', has_text='Known').count() == 1)
        pg.locator('.bar button', has_text='Player view').click()
        f = pg.frame_locator('.pv iframe')
        f.locator('main article').first.wait_for(timeout=15000)
        ok('shows them what they know', 'toymaker' in f.locator('main').first.inner_text() and 'lonely' not in f.locator('main').first.inner_text() and pg.locator('.pv [aria-label="Which version"]').count() == 0)
        pg.screenshot(path=temp('view.png'))
        pg.locator('.pv .exit').click()
        ok('nothing was made for a site', not os.path.exists(OTHERS + '/.publish'))

        # Give it one, and take it back
        settings(pg, 'Player site')
        pg.locator('button', has_text='Add a player page').click()
        pg.locator('.settings', has_text='Live updates').wait_for()
        ok('a page can be added', 'connect-cloudflare.cmd' in pg.locator('.settings').inner_text() and 'Publish' in buttons(pg) and 'Comments' in buttons(pg))
        pg.locator('button', has_text='Remove the player page').click()
        pg.locator('.settings', has_text='No player page').wait_for()
        ok('and put away again', 'Publish' not in buttons(pg))

        # Rename, and go back
        pg.locator('.parts button', has_text='Worlds').click()
        pg.fill('.worlds input.name', 'Two Nights in Vallaki')
        pg.keyboard.press('Tab')
        titled(pg, 'Two Nights in Vallaki')
        ok('renamed', json.load(open(OTHERS + '/one-night-in-vallaki/world.json', encoding='utf-8'))['title'] == 'Two Nights in Vallaki')
        pg.screenshot(path=temp('two.png'))
        ok('every button says what it does', all(x.inner_text() or x.get_attribute('aria-label') for x in pg.locator('.worlds button').all()))
        pg.locator(".worlds button[aria-label=\"Open Orrin's Reach\"]").click()
        titled(pg, "Orrin's Reach")
        ok('back to the first, still in Play', pg.locator('.mode button[aria-pressed=true]').inner_text().startswith('Play') and 'Publish' in buttons(pg) and 'Comments' in buttons(pg))
        ok('still folded the way it was', pg.locator('nav button[aria-expanded=false]').count() == 1)
        now = files(W)
        ok('and not a byte of it changed', now == main, [k for k in set(now) | set(main) if now.get(k) != main.get(k)])

        # Unsaved writing is asked about
        pg.locator('.mode button', has_text='Build').click()
        pg.locator('main article .acts button', has_text='Edit').first.click()
        pg.locator('.editor textarea').fill('Half a thought')
        settings(pg, 'Worlds')
        said.clear()
        pg.locator('.worlds button', has_text='Open').click()
        titled(pg, 'Two Nights in Vallaki')
        ok('asks before leaving unsaved writing', len(said) == 1 and 'without saving' in said[0], said)

        # Genesis closed and opened again
        pg.goto('about:blank')
        stop(srv)
        srv = genesis(W)
        for _ in range(80):
            try:
                pg.goto(U)
                break
            except Exception:
                time.sleep(0.5)
        titled(pg, 'Two Nights in Vallaki')
        ok('remembers which was open', True)

        # A world with a broken file has a way out
        open(OTHERS + '/one-night-in-vallaki/world.json', 'w').write('{ broken')
        pg.reload()
        pg.locator('.fatal button', has_text="Open Orrin's Reach instead").click()
        titled(pg, "Orrin's Reach")
        ok('a broken world has a way out', True)

        # Phone, with large text
        m = b.new_context(viewport={'width': 390, 'height': 800}, has_touch=True, is_mobile=True).new_page()
        m.goto(U)
        m.evaluate("localStorage.setItem('genesis-text', JSON.stringify({ font: 'dyslexic', size: 140 }))")
        m.reload()
        titled(m, "Orrin's Reach")
        settings(m, 'Worlds')
        m.screenshot(path=temp('phone.png'))
        ok('fits a phone with large text', m.evaluate("[...document.querySelectorAll('.settings, .settings .scroll, .worlds, .worlds li')].every(e => e.scrollWidth <= e.clientWidth + 1)"))
        ok('no errors in the page', not er, er)
        b.close()
finally:
    stop(srv)

finish()

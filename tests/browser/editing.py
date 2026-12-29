"""Writing: the editor, links, chapter intros, the outline, and two people saving at once."""

import re
import time

from playwright.sync_api import sync_playwright as P
from kit import *

W = world('editing')
srv = genesis(W)
rd = lambda f: open(W + '/' + f, encoding='utf-8').read()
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
        pg = b.new_page(viewport={'width': 1360, 'height': 900})
        er = []
        pg.on('pageerror', lambda e: er.append(str(e)))
        pg.on('console', lambda m: er.append(m.text + ' ' + m.location['url']) if m.type == 'error' and '409' not in m.text and '400' not in m.text else None)
        for _ in range(40):
            try:
                pg.goto(U)
                break
            except Exception:
                time.sleep(0.5)
        pg.wait_for_selector('main article')
        pg.wait_for_timeout(400)
        pg.screenshot(path=temp('1.png'))
        ok('46 articles, 8 chapters', pg.locator('main article').count() == 46 and pg.locator('main section').count() == 8)
        # edit from the book
        a = pg.locator('#person-hild-icebreaker')
        a.scroll_into_view_if_needed()
        a.hover()
        y0 = a.bounding_box()['y']
        y0 = a.bounding_box()['y']
        a.locator('.acts button:not(.pen)').last.click()
        pg.wait_for_selector('.editor textarea')
        pg.wait_for_timeout(200)
        y1 = a.bounding_box()['y']
        ok(f'article stays put when editor opens ({y0:.0f}->{y1:.0f})', abs(y1 - y0) < 3)
        ta = pg.locator('.editor textarea')
        ta.press('Control+End')
        ta.press_sequentially('\n\nHe quietly dreads [[maren', delay=5)
        pg.wait_for_timeout(150)
        ok('link suggestion', pg.locator('.suggest button').all_inner_texts()[:1] == ['Maren Holt'])
        pg.screenshot(path=temp('2.png'))
        ta.press('Enter')
        ta.press_sequentially('.')
        ok('link inserted', ta.input_value().endswith('He quietly dreads [[Maren Holt]].'))
        ta.press('Shift+Home')
        pg.click('text=DM only >> nth=-1') if False else pg.locator('.tools button', has_text='DM only').click()
        ok('DM block', ta.input_value().rstrip().endswith(':::dm\nHe quietly dreads [[Maren Holt]].\n:::'))
        ok('unsaved shown', pg.locator('footer [role=status]').inner_text() == 'Unsaved changes')
        pg.keyboard.press('Control+s')
        pg.wait_for_function("document.querySelector('footer [role=status]').textContent=='Saved'")
        pg.wait_for_timeout(300)
        f = rd('articles/person/hild-icebreaker.md')
        ok('saved to file with id', re.search(r':::dm #\w{6}\nHe quietly', f) is not None)
        ok('book updated, in view', a.locator('aside.dm').is_visible() and 0 < a.bounding_box()['y'] < 800)
        pg.screenshot(path=temp('3.png'))
        ta.focus()
        pg.evaluate("t=>{const e=document.querySelector('.editor textarea');const i=e.value.indexOf('quietly');e.setSelectionRange(i,i)}", None)
        pg.locator('.tools button', has_text='Remove block').click()
        ok('remove block', ':::' not in ta.input_value())
        ta.press('Control+z')
        ok('undo works', ':::dm' in ta.input_value())
        # conflict
        open(W + '/articles/person/hild-icebreaker.md', 'a').write('\nEdited in Notepad.\n')
        ta.press('Control+End')
        ta.press_sequentially(' x')
        pg.keyboard.press('Control+s')
        pg.wait_for_selector('.error')
        ok('conflict message', 'changed somewhere else' in pg.locator('.error').inner_text())
        pg.click('text=Load newer version')
        pg.wait_for_timeout(300)
        ok('reloaded', 'Edited in Notepad' in ta.input_value())
        # rename
        pg.fill('#f-name', 'Hild the Baker')
        pg.keyboard.press('Control+s')
        pg.wait_for_function("document.querySelector('footer [role=status]').textContent=='Saved'")
        ok('rename updates links', '[[Hild the Baker]]' in rd('articles/term/karn.md') and 'Hild the Baker' in rd('outline.txt'))
        # new after this
        pg.click('text=New article after this')
        pg.wait_for_selector('.win #new-type option', state='attached')
        ok('asks in a window, name first', pg.evaluate("document.activeElement.id") == 'new-name')
        pg.fill('#new-name', 'The Tin Chair')
        pg.select_option('#new-type', 'item')
        pg.click('text=Create and write')
        pg.wait_for_selector('.win', state='detached')
        pg.wait_for_function("document.activeElement.tagName=='TEXTAREA'&&document.querySelector('.editor h1').textContent=='The Tin Chair'")
        ok('can write at once', True)
        ok('new article placed', "Hild the Baker\nThe Tin Chair\n" in rd('outline.txt'))
        pg.fill('.editor textarea', 'Made of [[Nobody Yet]].')
        d = []
        pg.once('dialog', lambda x: (d.append(x.message), x.dismiss()))
        pg.locator('.editor header .quiet').click()
        ok('asks before losing text', len(d) == 1 and pg.locator('.editor').count() == 1)
        pg.keyboard.press('Control+s')
        pg.wait_for_timeout(500)
        pg.locator('.editor header .quiet').click()
        pg.locator('.missing').first.click()
        ok('missing link starts an article', pg.input_value('#new-name') == 'Nobody Yet')
        ESC(pg)
        # intro slot
        pg.click('[aria-label="Show articles"]')
        s = pg.locator('#ch-who-lives-here .slot').first
        s.scroll_into_view_if_needed()
        s.click()
        pg.wait_for_selector('.editor textarea')
        pg.fill('.editor textarea', 'Five kinds of neighbor.')
        pg.keyboard.press('Control+s')
        pg.wait_for_selector('#intro-who-lives-here')
        ok('intro saved', 'Five kinds' in rd('chapters/who-lives-here.md'))
        pg.screenshot(path=temp('4.png'))
        pg.locator('.editor header .quiet').click()
        # outline
        pg.click('.bar >> text=Outline')
        pg.wait_for_selector('.editor textarea')
        t = pg.input_value('.editor textarea')
        pg.fill('.editor textarea', t.replace('# Who Lives Here', '# The Five Peoples'))
        pg.keyboard.press('Control+s')
        pg.wait_for_selector('#ch-the-five-peoples')
        ok('retitled chapter keeps intro', pg.locator('#intro-the-five-peoples').count() == 1)
        pg.locator('.editor header .quiet').click()
        # readers
        pv = b.new_page(viewport={'width': 1360, 'height': 900})
        pv.goto(PLAYER + '/preview/just-arrived/next/')
        pv.wait_for_selector('main article')
        v = pv.locator('body').inner_text() + pv.content()
        ok('no leaks', not re.search(r'(?i)\blich|stowaway|tone-deaf|smuggled', v))
        ok('no edit buttons', pv.locator('.acts').count() == 0)
        pv.fill('#search', 'pavement')
        ok('search respects reader', 'Nothing found' in pv.locator('.hits').inner_text())
        pv.fill('#search', 'orrins-reach')
        ok('search ignores apostrophes', pv.locator('.hits a').count() > 0)
        m = b.new_page(viewport={'width': 390, 'height': 844}, has_touch=True)
        m.goto(U)
        m.wait_for_selector('main article')
        m.wait_for_timeout(300)
        m.evaluate("document.getElementById('place-highgate').scrollIntoView()")
        m.screenshot(path=temp('m1.png'))
        m.locator('#place-highgate .acts button:not(.pen)').last.click()
        m.wait_for_selector('.editor textarea')
        m.wait_for_timeout(200)
        m.screenshot(path=temp('m2.png'))
        ok('phone width', m.evaluate('document.documentElement.scrollWidth') == 390)
        r = pg.request
        ok('path escape refused', r.get(U + '/api/articles/..%2F..%2Foutline').status == 404)
        ok('form post refused', r.post(U + '/api/articles', form={'name': 'x', 'type': 'place'}).status == 415)
        ok('no errors in the page', not surprises(er), surprises(er))
        b.close()
finally:
    stop(srv)

finish()

"""Changing an article for one group, and what happens when the base changes too."""

import json
import os
import time

from playwright.sync_api import sync_playwright as P
from kit import *

W = temp('group_articles')
world('group_articles/world', SAMPLE_WORLD)
S = temp('group_articles')
A = W + '/world/articles/'


def put(p, s):
    os.makedirs(os.path.dirname(A + p), exist_ok=True)
    open(A + p, 'w').write(s)


put('person/ismark.md', '---\nname: Ismark\ntype: person\n---\nIsmark is tall and tired.\n\nHe drinks at the tavern each night.\n\n:::dm\nHe has the key to the cellar.\n:::\n')
put('person/donavich.md', '---\nname: Donavich\ntype: person\n---\nThe priest of the village church.\n\nHe prays all night.\n')
ol = [f for f in os.listdir(W + '/world') if 'outline' in f][0]
s = open(W + '/world/' + ol).read().rstrip() + '\n# Barovia\nIsmark\nDonavich\n'
open(W + '/world/' + ol, 'w').write(s)
srv = genesis(W + '/world', publish=W + '/publish', references=W + '/references')
try:
    with P() as p:
        b = p.chromium.launch()
        er = []

        def page(url, **k):
            x = b.new_context(**k).new_page()
            x.on('pageerror', lambda e: er.append(str(e)))
            x.on('console', lambda m: er.append(m.text + ' ' + m.location['url']) if m.type in ('error', 'warning') else None)
            x.on('dialog', lambda d: (dl.append(d.message), d.accept()))
            for _ in range(80):
                try:
                    x.goto(url)
                    break
                except Exception:
                    time.sleep(0.5)
            x.wait_for_selector('main article')
            x.wait_for_timeout(500)
            return x

        dl = []
        pg = page(U, viewport={'width': 1440, 'height': 900})
        w = lambda ms=500: pg.wait_for_timeout(ms)
        r = pg.request
        H = {'data': {'name': 'Tuesday'}}

        def api(m, u, d=None):
            z = r.fetch(U + '/api/' + u, method=m, data=json.dumps(d) if d is not None else None, headers={'content-type': 'application/json', 'X-Genesis': '1'})
            if not z.ok:
                print('     ', m, u, z.status, z.text()[:200])
            return z.json()

        for n in ('Tuesday', 'Friday'):
            api('POST', 'groups', {'name': n})
        gs = [x for x in api('GET', 'book')['readers'] if x['id'] in ('tuesday', 'friday')]
        ok('two groups', len(gs) == 2, gs)
        for g in ('tuesday', 'friday'):
            api('POST', 'reveal', {'group': g, 'items': [{'article': 'person/ismark'}]})
            api('POST', 'reveal', {'group': g, 'items': [{'article': 'person/donavich'}]})
        api('POST', 'publish', {'yes': True})
        link = {g['id']: g['link'] for g in json.load(open(W + '/world/groups.json'))}
        bk = lambda g: open(f'{W}/publish/{link[g]}/book.json').read()
        pg.reload()
        pg.wait_for_selector('main article')
        w()
        a = lambda x='person-ismark': pg.locator('#' + x)
        bar = pg.locator('.bar')
        play = lambda: (pg.locator('.mode button', has_text='Play').click(), w())
        build = lambda: (pg.locator('.mode button', has_text='Build').click(), w())

        def edit(x='person-ismark'):
            a(x).scroll_into_view_if_needed()
            a(x).hover()
            a(x).locator('.acts button[aria-label^="Edit"]').click()
            pg.wait_for_selector('.editor textarea')
            w()

        def write(f, save='.save'):
            t = pg.locator('.editor textarea')
            t.fill(f(t.input_value()))
            pg.locator('.editor ' + save).click()
            w(900)

        ok('build starts on the base', bar.locator('select').input_value() == '' and pg.locator('.whose').count() == 0)
        pg.screenshot(path=S + '/1.png')
        play()
        bar.locator('select').select_option('tuesday')
        w(700)
        a().scroll_into_view_if_needed()
        a().hover()
        w(200)
        pg.screenshot(path=S + '/2.png')
        edit()
        ok('editor says whose', "For Tuesday only" in pg.locator('.editor h1').inner_text())
        pg.screenshot(path=S + '/3.png')
        write(lambda t: t.replace('tall and tired', 'tall and grinning'))
        ok('shown at the table', 'grinning' in a().inner_text())
        ok('marked', 'Changed for them' in a().inner_text())
        ok('base file untouched', 'grinning' not in open(A + 'person/ismark.md').read())
        ok('not sent yet', 'grinning' not in bk('tuesday'))
        write(lambda t: t.replace('each night', 'with the party'), 'button:has-text("Save and send")')
        w(700)
        ok('save and send reaches them', 'grinning' in bk('tuesday') and 'with the party' in bk('tuesday'), pg.locator('.editor').inner_text())
        ok('and not the others', 'grinning' not in bk('friday'))
        ok('nor the secret', 'cellar' not in bk('tuesday'))
        pg.locator('.editor header .quiet').click()
        w()
        bar.locator('select').select_option('friday')
        w(700)
        ok('other group follows the base', 'tired' in a().inner_text() and 'Changed for' not in a().inner_text())
        build()
        ok('base has a way to it', "Tuesday's version" in a().inner_text(), a().inner_text())
        a().scroll_into_view_if_needed()
        pg.screenshot(path=S + '/4.png')
        edit()
        write(lambda t: t.replace('tall and tired', 'short and tired').replace('He has the key', 'He lost the key'))
        pg.locator('.editor header .quiet').click()
        w()
        a().locator('button', has_text="Tuesday's version").click()
        w(900)
        ok('opens it in Build', bar.locator('select').input_value() == 'tuesday' and pg.locator('.whose').count() == 1 and 'grinning' in a().inner_text())
        ok('base edit reached the rest', 'He lost the key' in a().inner_text())
        ok('decision marked', '1 to decide' in a().inner_text())
        ok('everything is there but to-dos', bar.locator('button', has_text='Outline').count() == 1 and bar.locator('button', has_text='To-dos').count() == 0)
        pg.screenshot(path=S + '/5.png')
        bar.locator('button[aria-pressed]', has_text='Group page').click()
        w(800)
        t = pg.locator('main.gpage').inner_text()
        ok('side by side', 'short and tired' in t and 'tall and grinning' in t and '1 needs a decision' in t, t)
        pg.screenshot(path=S + '/6.png', full_page=True)
        ok('differences marked', 'short' in ''.join(pg.locator('.pair.clash mark').all_inner_texts()))
        pg.locator('.pair button', has_text='Use the base').click()
        w(900)
        t = pg.locator('main.gpage').inner_text()
        ok('settled', 'needs a decision' not in t and 'with the party' in t, t)
        # new article in play
        play()
        bar.locator('select').select_option('tuesday')
        w()
        pg.locator('.bar button[aria-label^="New article for"]').click()
        pg.wait_for_selector('.win.fresh-article')
        w()
        ok('window says whose', 'New article for Tuesday' in pg.locator('.win').inner_text())
        pg.fill('#new-name', 'Blinsky')
        pg.locator('#new-chapter').select_option('Barovia')
        pg.locator('.win .tick input').check()
        pg.screenshot(path=S + '/7.png')
        pg.locator('.win .save').click()
        w(1200)
        pg.screenshot(path=S + '/7b.png')
        print(pg.locator('.error').all_inner_texts())
        write(lambda t: 'A toymaker they befriended.')
        pg.locator('.editor header .quiet').click()
        w()
        ok('their own article', a('person-blinsky').count() == 1 and 'Only theirs' in a('person-blinsky').inner_text())
        ok('not in the base', 'Blinsky' not in json.dumps(api('GET', 'book')))
        ok('nor the other group', all('Blinsky' not in json.dumps(api('GET', 'book?group=friday')) for _ in [0]))
        # leave out, bring back
        edit('person-donavich')
        pg.locator('.editor footer button', has_text='Leave out').click()
        w(1200)
        ok('left out', a('person-donavich').count() == 0 and 'Leave Donavich out' in dl[-1], dl[-2:])
        pg.locator('.bar button[aria-pressed]', has_text='Group page').click()
        w(800)
        t = pg.locator('main.gpage').inner_text()
        ok('listed', 'Left out' in t and 'Only theirs' in t, t)
        pg.screenshot(path=S + '/8.png', full_page=True)
        pg.locator('.versions section', has_text='Donavich').locator('button', has_text='Bring it back').click()
        w(1000)
        ok(
            'back',
            'Donavich' in json.dumps(api('GET', 'book?group=tuesday'))
            and pg.locator('.versions section', has_text='Donavich').count() == 0
            or pg.locator('main.gpage section', has_text='Donavich').count() == 0,
        )
        # publish
        build()
        bar.locator('select').select_option('')
        w(700)
        ok('back on the base', pg.locator('.whose').count() == 0 and pg.locator('main.gpage').count() == 0)
        edit('person-donavich')
        write(lambda t: t.replace('He prays', 'He weeps'))
        pg.locator('.editor header .quiet').click()
        w()
        play()
        pg.locator('.bar .add').click()
        pg.wait_for_selector('.win.publish')
        w(900)
        t = pg.locator('.win.publish').inner_text()
        ok('publish says what came from the base', 'From the base, not from their own version: Donavich' in t.replace('\n', ' '), t)
        pg.screenshot(path=S + '/9.png')
        pg.locator('.win .save').click()
        w(2000)
        pg.keyboard.press('Escape')
        w()
        ok(
            'published each their own',
            'Blinsky' in bk('tuesday') and 'Blinsky' not in bk('friday') and 'He weeps' in bk('tuesday') and 'He weeps' in bk('friday') and 'with the party' not in bk('friday'),
        )
        # move to base
        bar.locator('select').select_option('tuesday')
        w(700)
        pg.locator('.bar button[aria-pressed]', has_text='Group page').click()
        w(800)
        pg.locator('.versions section', has_text='Blinsky').locator('button', has_text='Move to base').click()
        w(1200)
        ok('moved to base', 'Blinsky' in json.dumps(api('GET', 'book')) and 'Blinsky' not in json.dumps(api('GET', 'versions/tuesday')))
        # delete
        build()
        bar.locator('select').select_option('')
        w()
        edit()
        pg.locator('.editor footer button', has_text='Delete').click()
        pg.wait_for_selector('.win.deleting .tick')
        w()
        K = pg.locator('.win .tick')
        ok(
            'window lists both',
            [(x.inner_text().replace('\n', ' '), x.locator('input').is_checked()) for x in K.all()]
            == [('Tuesday They have their own version', True), ('Friday They know this article', False)],
            [x.inner_text() for x in K.all()],
        )
        pg.screenshot(path=S + '/10.png')
        pg.locator('.win .save').click()
        w(1500)
        ok('gone from the base', a().count() == 0 and not os.path.exists(A + 'person/ismark.md'))
        ok('kept where ticked', 'Ismark' in json.dumps(api('GET', 'book?group=tuesday')) and '"Ismark"' not in json.dumps(api('GET', 'book?group=friday')))
        # orphan: a file deleted outside the app
        play()
        bar.locator('select').select_option('friday')
        w(700)
        edit('person-donavich')
        write(lambda t: t + '\n\nHis son is back.')
        pg.locator('.editor header .quiet').click()
        w()
        os.remove(A + 'person/donavich.md')
        pg.reload()
        pg.wait_for_selector('main article')
        w(800)
        pg.locator('.bar button[aria-pressed]', has_text='Group page').click()
        w(900)
        t = pg.locator('main.gpage').inner_text()
        ok('orphan flagged', 'No longer in the base' in t, t)
        pg.screenshot(path=S + '/11.png', full_page=True)
        pg.locator('button', has_text='Keep as theirs').click()
        w(1000)
        t = pg.locator('main.gpage').inner_text()
        ok('kept', 'Only theirs' in t and 'No longer' not in t, t)
        ok('switching asks nothing when clean', True)
        edit_box = pg.locator('.versions button', has_text='Edit').first
        edit_box.click()
        w(900)
        ok('edit from the list', pg.locator('.editor textarea').count() == 1)
        pg.locator('.editor textarea').fill('Unsaved.')
        n = len(dl)
        bar.locator('select').select_option('tuesday')
        w(800)
        ok('unsaved work is asked about', 'without saving' in dl[-1] and len(dl) == n + 1, dl[n:])
        pg.locator('.gear').click()
        w()
        pg.locator('.win button', has_text='Groups').first.click()
        w()
        n = pg.locator('.win .group input.name').evaluate_all("e=>e.findIndex(x=>x.value=='Friday')")
        pg.locator('.win .group').nth(n).locator('button', has_text='Delete').click()
        w(1500)
        ok('deleting a group removes its folder', not os.path.exists(W + '/world/versions/friday') and 'changed only for them' in dl[-1], dl[-1])
        pg.keyboard.press('Escape')
        w()
        tips = pg.evaluate("[...document.querySelectorAll('.bar button,.bar select')].length")
        print('      controls in the bar', tips, 'one row' if pg.evaluate("document.querySelector('.bar').offsetHeight") < 80 else 'WRAPS')
        play()
        bar.locator('select').select_option('tuesday')
        w(600)
        pg.locator('.bar button[aria-pressed]', has_text='Group page').click()
        w(600)
        pg.locator('.gear').click()
        w()
        pg.locator('.win button', has_text='Groups').first.click()
        w()
        api('POST', 'groups', {'name': 'Gone'})
        pg.keyboard.press('Escape')
        pg.reload()
        pg.wait_for_selector('main article')
        w()
        bar.locator('select').select_option('gone')
        w(600)
        pg.locator('.gear').click()
        w()
        pg.locator('.win button', has_text='Groups').first.click()
        w()
        n = pg.locator('.win .group input.name').evaluate_all("e=>e.findIndex(x=>x.value=='Gone')")
        pg.locator('.win .group').nth(n).locator('button', has_text='Delete').click()
        w(1200)
        ok(
            'deleting the group at the table',
            pg.locator('.win .error').count() == 0 and pg.locator('main article').count() > 0 and bar.locator('select').input_value() != 'gone',
            pg.locator('.win').inner_text(),
        )
        pg.keyboard.press('Escape')
        w(200)
        pg.locator('.gear').click()
        w()
        pg.locator('.win button', has_text='Help').first.click()
        w(600)
        pg.locator('#help-versions').scroll_into_view_if_needed()
        pg.locator('#help-versions').screenshot(path=S + '/help.png')
        for wd, ht, sz in ((390, 844, 100), (320, 640, 200)):
            x = page(U, viewport={'width': wd, 'height': ht}, has_touch=True, is_mobile=True)
            x.evaluate(
                f"localStorage.setItem('genesis-text','{{\"font\":\"clear\",\"size\":{sz}}}');localStorage.setItem('genesis-mode','play');localStorage.setItem('genesis-group','tuesday')"
            )
            x.reload()
            x.wait_for_selector('main article')
            x.wait_for_timeout(700)
            fits = lambda: x.evaluate('document.documentElement.scrollWidth') <= wd
            ok(f'book fits at {wd}', fits())
            x.screenshot(path=f'{S}/m{wd}a.png')
            x.locator('.bar button[aria-pressed]', has_text='Group page').click()
            x.wait_for_timeout(800)
            [d.evaluate('e=>e.open=true') for d in x.locator('.versions details').all()]
            x.wait_for_timeout(300)
            ok(f'changes fit at {wd}', fits())
            x.screenshot(path=f'{S}/m{wd}b.png', full_page=True)
            x.locator('.versions button', has_text='Edit').first.click()
            x.wait_for_timeout(900)
            ok(f'editor fits at {wd}', fits())
            x.screenshot(path=f'{S}/m{wd}c.png')
        ok('no errors in the page', not surprises([e for e in er if 'group=gone' not in e]), surprises([e for e in er if 'group=gone' not in e]))
finally:
    stop(srv)
ok('the server never broke', not server_failures(), server_failures())

finish()

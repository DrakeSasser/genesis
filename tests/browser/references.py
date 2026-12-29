"""The DM's own PDFs: finding entries in them, looking them up, linking them, and never sending one to anybody."""

import json
import os
import shutil
import subprocess
import time

from PIL import Image
from playwright.sync_api import sync_playwright as P
from kit import *

W = world('references')
[shutil.rmtree(d, ignore_errors=True) for d in (temp('rp'), temp('rr'))]
srv = genesis(W, publish=temp('rp'), references=temp('rr'))
try:
    with P() as p:
        b = p.chromium.launch()
        h = b.new_page()
        lorem = 'The keeper of the lamp walks the wall each night and counts the ships that did not come home. ' * 4

        def brew(path, cols):
            h.set_content(
                f'<style>body{{font:10pt serif;columns:{cols};column-gap:30pt}}h1{{font:bold 26pt sans-serif}}h2{{font:bold 17pt sans-serif}}h3{{font:bold 13pt sans-serif}}</style><h1>Salt and Lanterns</h1><p>{lorem*2}</p>'
                + ''.join(
                    f'<h2>{t}</h2><p>{lorem}</p>'
                    + (
                        f'<h3>{t} Keeper</h3><p><i>Medium humanoid (any race), neutral</i></p><p><b>Armor Class</b> 13</p><p><b>Hit Points</b> 22 (4d8 + 4)</p><p>{lorem}</p>'
                        if k % 2
                        else f'<h3>Lamp of {t}</h3><p><i>Wondrous item, uncommon</i></p><p>{lorem}</p>'
                    )
                    for k, t in enumerate(['Gull Point', 'The Drowned Stair', 'Harrow Light', 'Widow Rock', 'Low Bell'])
                )
            )
            h.pdf(path=path, format='A5' if cols == 1 else 'Letter')

        brew(temp('ref/brew1.pdf'), 1)
        brew(temp('ref/brew2.pdf'), 2)
        Image.effect_noise((800, 1000), 40).convert('RGB').save(temp('ref/scan.pdf'), save_all=True, append_images=[Image.new('RGB', (800, 1000), 'white')] * 2)
        open(temp('ref/not.pdf'), 'w').write('hello')
        # A whole book: a page for each entry, in the shapes that real ones use.
        item = lambda name, text: f'<h3>{name}</h3><p><i>Wondrous item, uncommon</i></p><p>{text} {lorem}</p>'
        creature = lambda name, kind, text: f'<h3>{name}</h3><p><i>{kind}, neutral</i></p><p><b>Armor Class</b> 13</p><p><b>Hit Points</b> 22 (4d8 + 4)</p><p>{text} {lorem}</p>'
        entries = [
            item('Selkie Song Comb', 'Whoever combs their hair with it can talk to seals.'),
            item('Two-Gulls Sling', 'It throws two stones, and one of them always misses.'),
            item('Sling Bullets', 'Each stone rolls back into the pouch at dusk.'),
            item('Harbor Bell', 'It rings when nobody is late.'),
            creature('Hundred-Handed Knitter', 'Huge giant', 'It has never run out of wool.'),
            creature('Kelpmane Lion', 'Large beast', 'Its mane is mostly crabs.'),
            creature('0ar Nymph', 'Medium fey (any)', 'She lives in one boat, and knows if you borrow it.'),
            creature('Tide Clerk', 'Small construct', 'It counts waves.'),
            creature('Lamp Moth', 'Tiny beast', 'It only wants to help.'),
        ]
        h.set_content(
            '<style>body{font:11pt serif}h2{font:bold 20pt sans-serif}h3{font:bold 14pt sans-serif}section{break-before:page}</style><h2>Tales of the Low Tide</h2><p>'
            + lorem * 6
            + '</p>'
            + ''.join(
                f'<section>{e}<p>{lorem*5}</p></section>' for e in ['<h2>Things Washed Ashore</h2><p>' + lorem + '</p>', *entries, '<h2>Tide Tables</h2><p>' + lorem + '</p>']
            )
        )
        h.pdf(path=temp('ref/Tales of the Low Tide.pdf'), format='Letter')
        pg = b.new_page(viewport={'width': 1440, 'height': 900})
        pg.add_init_script("try{localStorage.getItem('genesis-refs')||localStorage.setItem('genesis-refs','books')}catch{}")
        er = []
        bad = []
        pg.on('pageerror', lambda e: er.append(str(e)))
        pg.on('console', lambda m: er.append(m.text + ' ' + m.location['url']) if m.type in ('error', 'warning') else None)
        pg.on('dialog', lambda d: d.accept(d.default_value + ' 2') if d.type == 'prompt' else d.accept())
        pg.on('response', lambda r: bad.append(r.url) if r.status > 399 else None)
        pg.on('request', lambda r: bad.append('OUT ' + r.url) if not r.url.startswith(('http://localhost', 'data:', 'blob:')) else None)
        for _ in range(60):
            try:
                pg.goto(U)
                break
            except Exception:
                time.sleep(0.5)
        pg.wait_for_selector('main article')
        w = lambda ms=300: pg.wait_for_timeout(ms)
        w(500)

        def bar(t):
            r = pg.locator('.bar button', has_text=t).first.bounding_box()
            pg.mouse.click(r['x'] + 12, r['y'] + 15)
            w()

        mode = lambda m: (pg.locator('.mode button', has_text=m).click(), w())
        drawn = lambda n=0: pg.wait_for_function(
            "n=>{const c=document.querySelectorAll('.page-part canvas')[n];if(!c||c.width<50)return false;const d=c.getContext('2d').getImageData(0,0,c.width,c.height).data;let k=0;for(let i=0;i<d.length;i+=4000)if(d[i]+d[i+1]+d[i+2]<600)k++;return k>3}",
            arg=n,
            timeout=30000,
        )
        bar('References')
        ok('empty page explains itself', 'no books here yet' in pg.locator('main.refs').inner_text())

        def add(f, wait=True):
            if not pg.locator('.win').count():
                pg.click('text=Add a book')
            pg.locator('.win input[type=file]').set_input_files(f)
            pg.wait_for_function("!/Opening|Reading/.test(document.querySelector('.drop b').textContent)", timeout=90000)
            w(150)

        add(temp('ref/not.pdf'))
        ok('not a PDF', 'couldn\'t be opened' in pg.locator('.win .error').inner_text())
        add(temp('ref/scan.pdf'))
        ok('scan is explained', 'no text in it' in pg.locator('.win .note').inner_text())
        add(temp('ref/brew1.pdf'))
        n1 = pg.locator('.win .note').inner_text()
        add(temp('ref/brew2.pdf'))
        n2 = pg.locator('.win .note').inner_text()
        print('     one column:', n1[:110], '| two:', n2[:110])
        ok('homebrew: items and creatures found', '2 creatures' in n1 and '2 items' in n1 and '2 creatures' in n2 and '3 items' in n2)
        pg.locator('.win .save').click()
        pg.wait_for_selector('.win', state='detached')
        w()
        ok('listed', pg.locator('.refs section h2').all_inner_texts() == ['brew2'])
        add(temp('ref/Tales of the Low Tide.pdf'))
        n = pg.locator('.win .note').inner_text()
        ok('a longer book', '5 creatures' in n and '4 items' in n and '12 pages' in n, n)
        pg.locator('.win .save').click()
        pg.wait_for_selector('.win', state='detached', timeout=60000)
        w(400)
        ok('both listed', pg.locator('.refs section').count() == 2)
        ok('kept outside the world', len(os.listdir(temp('rr/.'))) == 2 and not any('pdf' in f for _, _, fs in os.walk(W) for f in fs))
        # look up
        pg.fill('.ref-search', 'selkie comb')
        w(500)
        ok('found by name', pg.locator('.ref-hits b').first.inner_text() == 'Selkie Song Comb')
        pg.locator('.ref-hits button').first.click()
        pg.wait_for_selector('.refcard')
        drawn()
        w(200)
        t = pg.locator('.refcard').inner_text()
        ok('card names the page', 'Item, Tales of the Low Tide, PDF p. 3' in t)
        pg.screenshot(path=temp('ref/r2.png'))
        pg.locator('.refbar button', has_text='Text').click()
        w()
        t = pg.locator('.words').inner_text()
        ok('words, for bigger text or a screen reader', 'talk to seals' in t and 'SLING' not in t.upper())
        pg.locator('.refbar button', has_text='Page').click()
        drawn()
        w(200)
        pg.click('[aria-label="Next page"]')
        w(100)
        ok('can turn pages', 'PDF p. 4' in pg.locator('.turn').inner_text())
        pg.locator('.refbar button', has_text='Entry').click()
        w()
        pg.keyboard.press('Escape')
        w()
        pg.fill('.ref-search', 'rolls back into the pouch')
        w(600)
        ok('found by words in it', 'Sling Bullets' in pg.locator('.ref-hits').last.inner_text())
        pg.fill('.ref-search', '')
        w()
        # link from an article
        bar('References')
        a = pg.locator('#item-selkie-s-comb')
        a.scroll_into_view_if_needed()
        a.locator('.acts button').last.evaluate('e=>e.click()')
        pg.wait_for_selector('.pickref')
        w()
        t = pg.locator('.pickref').inner_text()
        ok('guesses which entry it is', 'Is this Selkie Song Comb?' in t)
        pg.screenshot(path=temp('ref/r3.png'))
        pg.click('text=Yes, link it')
        ta = pg.locator('.editor textarea')
        ta.press('Control+End')
        ta.press_sequentially(' Compare the ')
        pg.locator('.tools button', has_text='Book link').click()
        ta.press_sequentially('two-gulls')
        w(150)
        ok('book link suggests', pg.locator('.box .suggest button').first.inner_text() == 'Two-Gulls Sling')
        ta.press('Enter')
        ta.press_sequentially('.')
        pg.keyboard.press('Control+s')
        pg.wait_for_function("document.querySelector('.editor footer [role=status]').textContent=='Saved'")
        w(300)
        f = open(W + '/articles/item/selkie-s-comb.md').read()
        ok('kept as names, not as text', 'reference: "Selkie Song Comb"' in f and '[[ref:Two-Gulls Sling]]' in f and 'seals' not in f)
        pg.locator('.editor header .quiet').click()
        w()
        N = a.locator('.in-book')
        ok('article shows what it is', 'Wondrous item' in N.inner_text() and 'Only you' in N.inner_text())
        a.scroll_into_view_if_needed()
        w()
        pg.screenshot(path=temp('ref/r4.png'))
        a.locator('.ref').click()
        pg.wait_for_selector('.refcard')
        drawn()
        ok('link opens the card', pg.locator('.refcard h1').inner_text() == 'Two-Gulls Sling')
        pg.keyboard.press('Escape')
        w()
        N.locator('.text').click()
        pg.wait_for_selector('.refcard')
        drawn()
        ok('so does the note', pg.locator('.refcard h1').inner_text() == 'Selkie Song Comb')
        pg.keyboard.press('Escape')
        w()
        # at the table
        mode('Play')
        pg.fill('#search', 'hundred-handed')
        w(150)
        pg.screenshot(path=temp('ref/r5.png'))
        pg.locator('.hits button').first.click()
        pg.wait_for_selector('.refcard')
        drawn()
        w(300)
        ok('search at the table opens the creature', 'Creature' in pg.locator('.refcard').inner_text() and pg.locator('.refcard >> text=Fix this entry').count() == 0)
        pg.screenshot(path=temp('ref/r6.png'))
        pg.keyboard.press('Escape')
        w()
        bar('References')
        ok('Play: look, not change', pg.locator('text=Add a book').count() == 0 and pg.locator('.refs section button', has_text='Remove').count() == 0)
        mode('Build')
        ok('stays on references', pg.locator('text=Add a book').count() == 1)
        # corrections
        pg.fill('.ref-search', 'oar nymph')
        w(400)
        ok('misread zero put right', pg.locator('.ref-hits b').first.inner_text() == 'Oar Nymph')
        pg.fill('.ref-search', 'medium fey')
        w(400)
        pg.locator('.ref-hits button').first.click()
        pg.wait_for_selector('.refcard')
        w()
        pg.click('text=Fix this entry')
        pg.wait_for_selector('.refform')
        w(400)
        pg.locator('.refform input').first.fill('Nymph of Testing')
        pg.click('text=Mark it out again')
        drawn()
        r = pg.locator('.paper canvas').bounding_box()
        pg.mouse.move(r['x'] + r['width'] * 0.5, max(r['y'], 300) + 20)
        pg.mouse.down()
        pg.mouse.move(r['x'] + r['width'] * 0.95, max(r['y'], 300) + 250, steps=5)
        pg.mouse.up()
        w(200)
        ok('can drag over a part', pg.locator('.paper i').count() == 1)
        pg.screenshot(path=temp('ref/r7.png'))
        pg.locator('.win .save').click()
        pg.wait_for_selector('.win', state='detached')
        w(400)
        pg.fill('.ref-search', 'nymph of')
        w(300)
        ok('renamed', pg.locator('.ref-hits b').first.inner_text() == 'Nymph of Testing')
        pg.fill('.ref-search', '')
        sec = pg.locator('.refs section', has_text='brew2')
        sec.locator('text=Add an entry').click()
        drawn()
        pg.locator('.refform input').first.fill('My table')
        pg.click('text=Whole page')
        pg.locator('.win .save').click()
        pg.wait_for_selector('.win', state='detached')
        w(300)
        sec.locator('button', has_text='Rename').click()
        w(400)
        ok('book renamed', pg.locator('.refs section h2').first.inner_text() == 'brew2 2')
        pg.locator('.refs section', has_text='brew2').locator('button', has_text='Remove').click()
        w(500)
        ok('book removed', pg.locator('.refs section').count() == 1 and len(os.listdir(temp('rr'))) == 1)
        pg.click('text=Add a book')
        add(temp('ref/brew1.pdf'))
        pg.locator('.win .save').click()
        pg.wait_for_selector('.win', state='detached')
        w()
        # players
        r = pg.request
        j = r.get(U + '/api/articles/item/selkie-s-comb').json()
        j['show'] = ['just-arrived']
        j['hide'] = []
        r.put(U + '/api/articles/item/selkie-s-comb', data=j)
        r.post(U + '/api/publish', data={'yes': True})
        L = [g for g in json.load(open(W + '/groups.json')) if g['id'] == 'just-arrived'][0]['link']
        s = open(temp(f'rp/{L}/book.json')).read()
        ok(
            'players get the words and their source',
            'Compare the {source: Two-Gulls Sling|' in s and '|Tales of the Low Tide|' in s and 'reference' not in s and 'ref:' not in s and 'Wondrous' not in s,
        )
        ok(
            'no book anywhere near the site',
            not files_with('%PDF|talk to seals', temp('rp'), W, skip='rules'),
        )
        js = ''.join(open(temp('rp/assets/') + x).read() for x in os.listdir(temp('rp/assets')) if x.endswith('.js'))
        ok("the player page can't even open one", 'getDocument' not in js and 'api/references' not in js)
        ok(
            'refuses forms and junk',
            r.put(U + '/api/references/file', data=b'x', headers={'content-type': 'text/plain'}).status == 415
            and r.put(U + '/api/references/file', data=b'nope', headers={'content-type': 'application/x-genesis-reference'}).status == 400
            and r.get(U + '/api/references/..%2f..%2fworld/file').status == 404,
        )
        print('     requests that left or failed:', [x for x in bad if '/api/references/' not in x and '/api/maps' not in x][:5])
        for wd, ht, sz in ((1280, 800, 100), (390, 844, 100), (320, 640, 200)):
            x = b.new_context(viewport={'width': wd, 'height': ht}, has_touch=wd < 500, is_mobile=wd < 500).new_page()
            x.goto(U)
            x.evaluate(f"localStorage.setItem('genesis-text','{{\"font\":\"clear\",\"size\":{sz}}}');localStorage.setItem('genesis-mode','play')")
            x.reload()
            x.wait_for_selector('main article')
            x.wait_for_timeout(500)
            bh = x.locator('.bar').bounding_box()['height']
            x.fill('#search', 'kelpmane')
            x.locator('.hits button').first.evaluate('e=>e.click()')
            x.wait_for_selector('.refcard canvas')
            x.wait_for_timeout(1800)
            fit = x.evaluate("(()=>{const s=document.querySelector('.win .scroll');return document.documentElement.scrollWidth<=innerWidth&&s.scrollWidth<=s.clientWidth+1})()")
            x.screenshot(path=temp(f'ref/s{wd}.png'))
            x.keyboard.press('Escape')
            x.locator('.bar button', has_text='References').click()
            x.wait_for_timeout(300)
            ok(f'{wd}px at {sz}%: fits, bar {bh:.0f}px', fit and x.evaluate('document.documentElement.scrollWidth') <= wd)
        ok('no errors in the page', not surprises(er), surprises(er))
        b.close()
finally:
    stop(srv)

finish()

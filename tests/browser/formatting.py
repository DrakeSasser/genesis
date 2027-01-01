"""Styles, sizes, lists and web links: the buttons, and how they look to the DM and to players."""

import json
import time

from playwright.sync_api import sync_playwright as P
from kit import *

W = world('formatting')
srv = genesis(W, publish=temp('fp'))
rd = lambda f: open(W + '/' + f, encoding='utf-8').read()
ESC = lambda q: (q.keyboard.press('Escape'), q.wait_for_timeout(200))
HILD = 'articles/person/hild-icebreaker.md'

# What's there, the button, and what it becomes. Two | are the ends of what's selected, and one is the cursor.
CASES = [
    ('a |word| b', 'Bold', 'a **|word|** b'),
    ('a **|word|** b', 'Bold', 'a |word| b'),
    ('a |**word**| b', 'Bold', 'a |word| b'),
    ('a| word |b', 'Bold', 'a **|word|** b'),
    ('a wo|rd b', 'Bold', 'a **|word|** b'),
    ('a | b', 'Bold', 'a **|** b'),
    ('**|word|**', 'Italics', '***|word|***'),
    ('***|word|***', 'Bold', '*|word|*'),
    ('***|word|***', 'Italics', '**|word|**'),
    ('|a **b** c|', 'Bold', '**|a b c|**'),
    ('**hello |my| world**', 'Bold', '|hello my world|'),
    ('|w| x', 'Underline', '++|w|++ x'),
    ('++**|w|**++', 'Bold', '++|w|++'),
    ('|a b|', 'Strikethrough', '~~|a b|~~'),
    ('|one\n\ntwo|', 'Bold', '**|one**\n\n**two|**'),
    ('|**one**\n\n**two**|', 'Bold', '|one\n\ntwo|'),
    ('|- one\n- two|', 'Bold', '- **|one**\n- **two|**'),
    ('|:::dm\nsecret\n:::|', 'Bold', ':::dm\n**|secret|**\n:::'),
    ('see [[Maren |Holt|]] now', 'Bold', 'see **|[[Maren Holt]]|** now'),
    ('a {todo: na|me} b', 'Bold', 'a **|{todo: name}|** b'),
    ('a {dm: the |oar|} b', 'Bold', 'a {dm: the **|oar|**} b'),
    ('a |b c| d', 'Large text', 'a ==L: |b c|== d'),
    ('a ==L: |b c|== d', 'Extra large text', 'a ==XL: |b c|== d'),
    ('a ==S: |b c|== d', 'Normal text', 'a |b c| d'),
    ('==L: a |b| c==', 'Small text', '==S: |a b c|=='),
    ('|one\ntwo|', 'Bullets', '|- one\n- two|'),
    ('|- one\n- two|', 'Numbers', '|1. one\n2. two|'),
    ('|1. one\n2. two|', 'Numbers', '|one\ntwo|'),
    ('x\n|one\ntwo|\ny', 'Bullets', 'x\n\n|- one\n- two|\n\ny'),
    ('x\ntit|le\ny', 'Heading', 'x\n\n## title|\n\ny'),
    ('## tit|le', 'Heading', 'title|'),
]
SAMPLE = """Plain and **bold** and *slanted* and ++lined++ and ~~gone~~ with [a map](https://www.example.com/map).

==S: small words== then ==L: large **words**== then ==XL: huge words== but C++ stays. {dm: ==L: Covert== ++thing++}

- one
- ==L: two=="""


def split(t):
    a = t.index('|')
    b = t.rfind('|')
    return (t.replace('|', ''), a, a if a == b else b - 1)


def joined(v, s, e):
    return v[:s] + '|' + v[s:] if s == e else v[:s] + '|' + v[s:e] + '|' + v[e:]


try:
    with P() as p:
        b = p.chromium.launch()
        cx = b.new_context(viewport={'width': 1360, 'height': 900})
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
        w = lambda ms=200: pg.wait_for_timeout(ms)
        a = pg.locator('#person-hild-icebreaker')
        a.scroll_into_view_if_needed()
        a.locator('.acts button:not(.pen)').last.click(force=True)
        pg.wait_for_selector('.editor textarea')
        w()
        ta = pg.locator('.editor textarea')
        first = ta.input_value()
        button = lambda n: pg.locator('.format').get_by_role('button', name=n, exact=True)
        state = lambda: joined(*ta.evaluate('t=>[t.value,t.selectionStart,t.selectionEnd]'))

        def put(t):
            v, s, e = split(t)
            ta.fill(v)
            ta.evaluate('(t,[s,e])=>{t.focus();t.setSelectionRange(s,e)}', [s, e])

        for was, name, want in CASES:
            put(was)
            button(name).click()
            ok(f'{name}: {was!r}', state() == want, state())
        # keys
        for key, want in (('b', '**|word|**'), ('i', '*|word|*'), ('u', '++|word|++')):
            put('|word|')
            ta.press('Control+' + key)
            ok(f'Ctrl+{key.upper()}', state() == want, state())
        ta.press('Control+z')
        ok('Ctrl+Z takes it back', ta.input_value() == 'word', ta.input_value())
        ok('every button says what it does', all(x.get_attribute('aria-label') or len(x.inner_text()) > 2 for x in pg.locator('.format button').all()))
        button('Large text').hover()
        w(700)
        ok('with words on hover', pg.locator('[role=tooltip], .tip').count() and "reader's own text size" in pg.locator('[role=tooltip], .tip').first.inner_text())
        # web links
        ok('one row in an ordinary window', pg.evaluate("new Set([...document.querySelectorAll('.format button')].map(e=>Math.round(e.getBoundingClientRect().top))).size") == 1)
        put('see |my map| now')
        button('Web link').click()
        w()
        ok('address is asked for', pg.evaluate("document.activeElement.className").startswith('web-to') and pg.locator('.weblink .web-words').input_value() == 'my map')
        pg.screenshot(path=temp('f1.png'))
        pg.keyboard.type('javascript:alert(1)')
        pg.keyboard.press('Enter')
        w()
        ok('only real addresses', "isn't a web address" in pg.locator('.weblink [role=alert]').inner_text() and ta.input_value() == 'see my map now')
        pg.fill('.weblink .web-to', 'www.example.com/a (b)')
        pg.keyboard.press('Enter')
        w()
        ok('link added', state() == 'see [my map](https://www.example.com/a%20%28b%29)| now' and pg.locator('.weblink').count() == 0, state())
        put('see [my m|ap](https://a.example/) now')
        ta.press('Control+k')
        w()
        ok('Ctrl+K changes the one you are in', pg.locator('.weblink .web-to').input_value() == 'https://a.example/' and pg.locator('.weblink .web-words').input_value() == 'my map')
        ESC(pg)
        ok('Escape only closes the row', pg.locator('.weblink').count() == 0 and ta.count() == 1 and pg.evaluate("document.activeElement.tagName") == 'TEXTAREA')
        put('|')
        ta.press('Control+k')
        w()
        pg.keyboard.type('a.example')
        pg.keyboard.press('Enter')
        w()
        ok('without words, the address shows', state() == '[a.example](https://a.example/)|', state())
        # in the book
        ta.fill(SAMPLE)
        ta.press('Control+s')
        pg.wait_for_function("document.querySelector('footer [role=status]').textContent=='Saved'")
        ok('saved as typed', SAMPLE in rd(HILD), rd(HILD))
        look = """q=>{const a=document.getElementById(q);const px=(s)=>parseFloat(getComputedStyle(a.querySelector(s)).fontSize);const l=a.querySelector('a.web');
            return {u:a.querySelector('u').textContent,s:a.querySelector('s').textContent,b:[...a.querySelectorAll('strong')].map(x=>x.textContent).includes('bold')&&'bold',i:a.querySelector('em').textContent,
            size:[px('.size-s'),px('p'),px('.size-l'),px('.size-xl')],href:l.href,target:l.target,rel:l.rel,text:a.textContent}}"""
        v = pg.evaluate(look, 'person-hild-icebreaker')
        ok('styles in the book', (v['u'], v['s'], v['b'], v['i']) == ('lined', 'gone', 'bold', 'slanted') and 'C++ stays' in v['text'] and '==' not in v['text'], v)
        ok('sizes in order', v['size'] == sorted(set(v['size'])) and v['size'][0] >= 14, v['size'])
        ok('web link opens its own tab', (v['href'], v['target'], v['rel']) == ('https://www.example.com/map', '_blank', 'noopener noreferrer'), v)
        a.scroll_into_view_if_needed()
        pg.screenshot(path=temp('f2.png'))
        # found by search, without the marks
        box = pg.locator('input[type=search]').first
        box.fill('large words')
        w(400)
        hits = pg.locator('.hits').inner_text()
        ok('search sees past them', 'large words' in hits and '==' not in hits and '++lined' not in hits, hits)
        box.fill('')
        # a phone's width: the buttons wrap, and nothing sticks out
        pg.set_viewport_size({'width': 390, 'height': 844})
        w(400)
        if ta.count():
            button('Web link').click()
            w()
            ok('fits a small window', pg.evaluate("[...document.querySelectorAll('.format button,.weblink input,.weblink button')].every(e=>{const r=e.getBoundingClientRect();return r.width>=(e.tagName=='INPUT'?150:30)&&r.left>=0&&r.right<=innerWidth})"))
            pg.screenshot(path=temp('f3.png'))
            ESC(pg)
        pg.set_viewport_size({'width': 1360, 'height': 900})
        # other places that take text
        pg.locator('.editor header .quiet').click()
        w()
        pg.locator('.bar button, nav button', has_text='Outline').first.click()
        pg.wait_for_selector('.editor textarea')
        w()
        ok('no formatting in the outline', pg.locator('.format').count() == 0)
        old = ta.input_value()
        ta.press('Control+b')
        ok('nor by key', ta.input_value() == old)
        pg.locator('.editor header .quiet').click()
        # what players get
        groups = json.load(open(W + '/groups.json', encoding='utf-8'))
        groups[0]['articles'].append('person/hild-icebreaker')
        json.dump(groups, open(W + '/groups.json', 'w', encoding='utf-8'))
        pg.reload()
        pg.wait_for_selector('main article')
        pg.locator('.mode button', has_text='Play').click()
        pg.locator('.bar button', has_text='Publish').first.click()
        pg.wait_for_selector('.publish .group')
        pg.locator('.publish footer .save').click()
        w(1500)
        link = json.load(open(W + '/groups.json', encoding='utf-8'))[0]['link']
        sv = site(temp('fp'), 8097)
        ok('the secret stays home', not files_with('Covert', temp('fp')))
        m = b.new_context(viewport={'width': 390, 'height': 844}, has_touch=True).new_page()
        m.on('pageerror', lambda e: er.append(str(e)))
        m.goto(f'http://127.0.0.1:8097/{link}/')
        m.wait_for_selector('main article', state='attached')
        if m.locator('dialog[open] input').count():
            m.fill('dialog input', 'Sam')
            m.keyboard.press('Enter')
        v = m.evaluate(look, 'a-hild-icebreaker')
        ok('players see the same', (v['u'], v['s'], v['target']) == ('lined', 'gone', '_blank') and '==' not in v['text'] and '++ ' not in v['text'].replace('C++ ', ''), v)
        m.click('text=Display')
        for _ in range(10):
            m.locator('[aria-label="Larger text"]').click()
        big = m.evaluate(look, 'a-hild-icebreaker')['size']
        ok('sizes grow with the reader\'s own', all(abs(y / x - big[1] / v['size'][1]) < 0.05 for x, y in zip(v['size'], big)) and big[1] > v['size'][1] * 1.5, (v['size'], big))
        ESC(m)
        ok('and still fit a phone', m.evaluate('document.documentElement.scrollWidth') <= 390)
        m.evaluate("document.getElementById('a-hild-icebreaker').scrollIntoView()")
        m.wait_for_timeout(300)
        m.screenshot(path=temp('f4.png'))
        ok('no errors in the pages', not surprises(er), surprises(er))
        ok('no failures in the server', not server_failures(), server_failures())
        b.close()
finally:
    stop(srv)

finish()

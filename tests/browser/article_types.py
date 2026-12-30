"""The built-in article types, and adding, renaming and removing others in Settings."""

import glob
import json
import re
import time

from playwright.sync_api import sync_playwright as P
from kit import *

W = world('article_types')
# Two added types that are in use, one of them in a group's own version too.
for old, new in (('person', 'villager'), ('event', 'festival')):
    for f in glob.glob(W + '/articles/**/*.md', recursive=True):
        text = open(f, encoding='utf-8').read()
        if f'type: "{old}"' in text:
            open(f, 'w', encoding='utf-8').write(text.replace(f'type: "{old}"', f'type: "{new}"'))
title = json.load(open(W + '/world.json', encoding='utf-8'))['title']
json.dump({'title': title, 'types': ['villager', 'festival', 'spare']}, open(W + '/world.json', 'w', encoding='utf-8'))
srv = genesis(W)


def of_type(t):
    return sorted(f for f in glob.glob(W + '/articles/**/*.md', recursive=True) if f'type: "{t}"' in open(f, encoding='utf-8').read())


def settings(pg):
    pg.locator('.gear').click()
    pg.locator('.parts button', has_text='Article types').click()
    pg.wait_for_selector('.built-in li')


def row(pg, name):
    return pg.locator(f'.types li[data-type="{name}"]')


def listed(pg):
    return [r.get_attribute('data-type') for r in pg.locator('.types li[data-type]').all()]


def says(pg, text):
    pg.locator('.settings [role=status]', has_text=text).wait_for(timeout=8000)


try:
    with P() as p:
        b = p.chromium.launch()
        pg = b.new_page(viewport={'width': 1440, 'height': 900})
        pg.set_default_timeout(8000)
        er = []
        pg.on('pageerror', lambda e: er.append(str(e)))
        for _ in range(80):
            try:
                pg.goto(U)
                pg.wait_for_selector('main article')
                break
            except Exception:
                time.sleep(0.5)

        settings(pg)
        people = of_type('villager')
        ok('lists the added types', listed(pg) == ['villager', 'festival', 'spare'], listed(pg))
        ok('says how many articles use one', f'{len(people)} articles' in row(pg, 'villager').inner_text(), row(pg, 'villager').inner_text())
        built_in = pg.locator('.built-in li')
        ok('and the built-in ones, which can not be changed', built_in.count() == 14 and pg.locator('.built-in button').count() == 0 and built_in.first.inner_text().startswith('place'))
        ok('every button says what it does', all(x.get_attribute('aria-label') for x in pg.locator('.types .do button').all()))
        row(pg, 'villager').locator('.rename').hover()
        pg.wait_for_timeout(700)
        ok('and on hover', pg.locator('.tip', has_text='every article that has it').count() == 1 or pg.get_by_text('Change its name on every article that has it').count() > 0)
        pg.screenshot(path=temp('list.png'))

        # Add
        pg.fill('#t-new', 'Magic shop')
        pg.keyboard.press('Enter')
        says(pg, 'Magic shop added')
        ok('adds one at the end', listed(pg)[-1] == 'Magic shop' and pg.input_value('#t-new') == '')
        pg.fill('#t-new', 'magic SHOP')
        pg.keyboard.press('Enter')
        pg.wait_for_selector('.settings .error')
        ok('not the same one twice', 'already' in pg.locator('.settings .error').inner_text() and len(listed(pg)) == 4)
        pg.fill('#t-new', 'Person')
        pg.keyboard.press('Enter')
        pg.locator('.settings .error', has_text='"person"').wait_for()
        ok('nor a built-in one', len(listed(pg)) == 4)
        pg.fill('#t-new', 'map')
        pg.keyboard.press('Enter')
        pg.locator('.settings .error', has_text='something else').wait_for()
        ok('nor a word that Genesis uses', len(listed(pg)) == 4)

        # Rename, with the keyboard
        row(pg, 'villager').locator('.rename').focus()
        pg.keyboard.press('Enter')
        pg.wait_for_timeout(150)
        ok('goes to the name', pg.evaluate("document.activeElement.value") == 'villager')
        pg.keyboard.press('Escape')
        pg.wait_for_timeout(200)
        ok('Escape leaves the row, not the window', pg.locator('.types form').count() == 0 and pg.locator('.settings').count() == 1)
        ok('and goes back to its button', pg.evaluate("document.activeElement.getAttribute('aria-label')") == 'Rename villager')
        pg.keyboard.press('Enter')
        pg.wait_for_timeout(150)
        pg.keyboard.press('Control+a')
        pg.keyboard.type('place')
        pg.keyboard.press('Enter')
        pg.locator('.types form .error', has_text='already').wait_for()
        ok('not the name of another, and says so on the spot', of_type('villager') == people)
        pg.keyboard.press('Control+a')
        pg.keyboard.type('NPC')
        pg.screenshot(path=temp('rename.png'))
        pg.keyboard.press('Enter')
        says(pg, 'Renamed to NPC')
        ok('renames it on every article', of_type('NPC') == people and not of_type('villager'))
        ok('keeps its place', listed(pg)[0] == 'NPC')
        ok('stays on its button', pg.evaluate("document.activeElement.getAttribute('aria-label')") == 'Rename NPC')

        # Remove
        row(pg, 'spare').locator('.remove').click()
        ok('an unused one just goes', 'No article uses it' in row(pg, 'spare').inner_text())
        row(pg, 'spare').locator('.save').click()
        says(pg, 'spare removed')
        events = of_type('festival')
        row(pg, 'festival').locator('.remove').click()
        row(pg, 'festival').locator('.save').click()
        pg.wait_for_timeout(300)
        ok('one in use asks what instead', of_type('festival') == events and 'festival' in listed(pg))
        row(pg, 'festival').locator('select').select_option('scene')
        pg.screenshot(path=temp('remove.png'))
        row(pg, 'festival').locator('.save').click()
        says(pg, 'changed to scene')
        ok('and changes them', not of_type('festival') and set(events) <= set(of_type('scene')) and 'festival' not in listed(pg))
        kept = json.load(open(W + '/world.json', encoding='utf-8'))
        ok('kept in world.json, with the title', kept['title'] == "Orrin's Reach" and kept['types'] == listed(pg), kept)
        pg.keyboard.press('Escape')
        pg.wait_for_selector('.settings', state='detached')

        # Where types are chosen
        pg.locator('.mode button', has_text='Build').click()
        pg.get_by_role('button', name=re.compile('New article')).first.click()
        pg.wait_for_selector('#new-type option', state='attached')
        choices = pg.locator('#new-type option').all_inner_texts()
        ok('a new article can have them', 'Magic shop' in choices and 'NPC' in choices and 'person' in choices and 'villager' not in choices, choices)
        ok('and starts on one that exists', pg.input_value('#new-type') in choices)
        pg.fill('#new-name', 'The Odd Jar')
        pg.select_option('#new-type', 'Magic shop')
        pg.locator('.win .save').click()
        pg.wait_for_selector('#f-type')
        ok('the editor knows it', pg.input_value('#f-type') == 'Magic shop')
        ok('in a folder of its own', os.path.exists(W + '/articles/magic-shop/the-odd-jar.md'))
        pg.close()

        # A phone, with large text
        m = b.new_context(viewport={'width': 390, 'height': 800}, has_touch=True, is_mobile=True).new_page()
        m.on('pageerror', lambda e: er.append(str(e)))
        m.goto(U)
        m.wait_for_selector('main article')
        m.evaluate("localStorage.setItem('genesis-text', JSON.stringify({ font: 'dyslexic', size: 140 }))")
        m.reload()
        m.wait_for_selector('main article')
        settings(m)
        row(m, 'NPC').locator('.remove').click()
        m.wait_for_timeout(200)
        m.screenshot(path=temp('phone.png'))
        ok('fits a phone with large text', m.evaluate("[...document.querySelectorAll('.settings, .settings .scroll, .types, .types li')].every(e => e.scrollWidth <= e.clientWidth + 1)"))
        ok('buttons are big enough to tap', all(x.bounding_box()['height'] >= 32 for x in m.locator('.types .do button').all()))
        ok('no errors in the page', not surprises(er), surprises(er))
        b.close()
finally:
    stop(srv)
ok('the server never broke', not server_failures(), server_failures())

finish()

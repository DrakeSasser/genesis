"""Turns the free D&D rules (SRD 5.1 and 5.2.1, both CC-BY-4.0) into rules/2014.json and rules/2024.json.

    git clone https://github.com/nemo-illusionist/ttrpg_srd_markdown
    git -C ttrpg_srd_markdown checkout 82d9f3f53050ebec2c8ac3e3efa65fdc584128d1
    git clone https://github.com/downfallx/dnd-5e-srd-markdown
    git -C dnd-5e-srd-markdown checkout 1b4b99dcb786cdd1a2fb26f8acec1551191f1ca4
    python tools/rules_import.py ttrpg_srd_markdown dnd-5e-srd-markdown

The 2024 creatures are from the second one, because the first leaves out all of their reactions and some other details. The
second has a few wrong numbers, so ability scores come from the first, and FIXED has the rest. Both were compared with
Open5e's data, and wherever two of the three agreed against one, those two were used.

Run once, and again only for a new version. It splits the text into entries and never changes the rules' wording. The
exceptions: names are put the usual way round ("Clothes, fine"), notes on a name's family are taken off it ("Balor (Demon)"),
and damage types in the 2014 text are lower case again, as they were printed.
"""
import json
import re
import sys
from pathlib import Path

CREDIT = {
    '2014': 'This work includes material taken from the System Reference Document 5.1 ("SRD 5.1") by Wizards of the Coast LLC and available at https://dnd.wizards.com/resources/systems-reference-document. The SRD 5.1 is licensed under the Creative Commons Attribution 4.0 International License available at https://creativecommons.org/licenses/by/4.0/legalcode.',
    '2024': 'This work includes material from the System Reference Document 5.2.1 ("SRD 5.2.1") by Wizards of the Coast LLC, available at https://www.dndbeyond.com/srd. The SRD 5.2.1 is licensed under the Creative Commons Attribution 4.0 International License, available at https://creativecommons.org/licenses/by/4.0/legalcode.',
}
# 2024 names and what they were called in 2014, where it is clearly the same thing.
RENAMED = {
    'monster': {
        'Animated Flying Sword': 'Flying Sword', 'Animated Rug of Smothering': 'Rug of Smothering', 'Piranha': 'Quipper', 'Swarm of Piranhas': 'Swarm of Quippers',
        'Venomous Snake': 'Poisonous Snake', 'Giant Venomous Snake': 'Giant Poisonous Snake', 'Swarm of Venomous Snakes': 'Swarm of Poisonous Snakes',
        'Seahorse': 'Sea Horse', 'Giant Seahorse': 'Giant Sea Horse', 'Tough': 'Thug', 'Cultist Fanatic': 'Cult Fanatic', 'Priest Acolyte': 'Acolyte',
        'Warrior Infantry': 'Tribal Warrior', 'Warrior Veteran': 'Veteran', 'Bugbear Warrior': 'Bugbear', 'Gnoll Warrior': 'Gnoll', 'Hobgoblin Warrior': 'Hobgoblin',
        'Kobold Warrior': 'Kobold', 'Goblin Warrior': 'Goblin', 'Sahuagin Warrior': 'Sahuagin', 'Merfolk Skirmisher': 'Merfolk', 'Centaur Trooper': 'Centaur',
        'Minotaur of Baphomet': 'Minotaur', 'Sphinx of Lore': 'Gynosphinx', 'Sphinx of Valor': 'Androsphinx', 'Half-Dragon': 'Half-Red Dragon Veteran',
        'Azer Sentinel': 'Azer', 'Shrieker Fungus': 'Shrieker',
    },
    'item': {
        'Ammunition of Slaying': 'Arrow of Slaying', 'Dragon Orb': 'Orb of Dragonkind', 'Iron Bands': 'Iron Bands of Binding', 'Mysterious Deck': 'Deck of Many Things',
        'Potions of Healing': 'Potion of Healing',
    },
    'class': {'Warrior of the Open Hand': 'Way of the Open Hand', 'Draconic Sorcery': 'Draconic Bloodline', 'Fiend Patron': 'The Fiend', 'Evoker': 'School of Evocation'},
    'rule': {
        'Knocking Out a Creature': 'Knocking a Creature Out', 'Suffocation': 'Suffocating', 'Utilize': 'Use an Object', 'Magic': 'Cast a Spell', 'Death Saving Throw': 'Death Saving Throws',
        'Saving Throw': 'Saving Throws', 'Advantage': 'Advantage and Disadvantage', 'Disadvantage': 'Advantage and Disadvantage', 'Ability Check': 'Ability Checks',
    },
    'spell': {'Befuddlement': 'Feeblemind', 'Shining Smite': 'Branding Smite'},
}
# Numbers the second copy has wrong.
FIXED = {'Awakened Tree': ('14 (3d6 + 4)', '13 (2d8 + 4)'), 'Axe Beak': ('6 (1d8 + 2)', '5 (1d6 + 2)')}
RARITY = re.compile(r'^\*.*\b(common|uncommon|rare|legendary|artifact|rarity varies)\b[^*]*\*', re.I)
SMALL = {'of', 'the', 'and', 'or', 'a', 'to', 'for', 'in', 'with', 'from', 'by', 'on'}


class Part:
    def __init__(self, level, title, parent):
        self.level, self.title, self.parent, self.lines, self.parts = level, title, parent, [], []

    @property
    def own(self):
        return tidy('\n'.join(self.lines))

    def whole(self, skip=()):
        return tidy(self.own + ''.join(f"\n\n{'#' * p.level} {p.title}\n\n{p.whole(skip)}" for p in self.parts if p.title not in skip))

    def walk(self):
        for p in self.parts:
            yield p
            yield from p.walk()

    def under(self, title):
        p = self
        while p:
            if p.title == title:
                return True
            p = p.parent
        return False


def tidy(text):
    text = re.sub(r'^Table: (.+)$', r'**\1**', text, flags=re.M)
    text = re.sub(r'^• ', '- ', text, flags=re.M)
    text = re.sub(r'^\|(.*)\|[ \t]*$', lambda m: '|' + '|'.join(' ' + c.strip() + ' ' if not re.fullmatch(r'\s*:?-+:?\s*', c) else c.strip() for c in m[1].split('|')) + '|', text, flags=re.M)
    return re.sub(r'\n{3,}', '\n\n', text).strip()


def read(path, change=str):
    top = at = Part(0, path.stem, None)
    for line in change(path.read_text(encoding='utf-8')).splitlines():
        m = re.match(r'(#+) +(.*?)\s*$', line)
        if not m:
            at.lines.append(line)
            continue
        level, title = len(m[1]), m[2].replace('**', '').replace(' …', '').replace('’', "'").strip()
        while at.level >= level:
            at = at.parent
        at.parts.append(Part(level, title, at))
        at = at.parts[-1]
    return top


def slug(s):
    return re.sub(r'[^a-z0-9]+', '-', re.sub(r"['’]", '', s.lower())).strip('-')


def title(s):
    """"Clothes, fine" is "Fine Clothes"."""
    s = re.sub(r'\s*\(.*\)$', '', s.strip().strip('*~ ')).strip()
    if s.count(', ') == 1 and '+' not in s:
        a, b = s.split(', ')
        s = f'{b} {a}'
    words = s.split(' ')
    return ' '.join(w if i and w.lower() in SMALL else w[:1].upper() + w[1:] for i, w in enumerate(words))


def rows(text):
    """Every row of every table: its name, and the other columns by heading."""
    head = None
    for line in text.splitlines():
        if not line.startswith('|'):
            head = None
            continue
        cells = [c.strip() for c in line.strip().strip('|').split('|')]
        if head is None:
            head = cells
        elif not set(''.join(cells)) <= set(':- ') and any(cells[1:]):
            yield cells[0], [(h, c) for h, c in zip(head[1:], cells[1:]) if c and c not in '-—']


class Book:
    def __init__(self, edition):
        self.edition, self.entries, self.ids = edition, [], {}

    def add(self, kind, name, about, text):
        text = re.sub(r'\n{3,}', '\n\n', text).strip()
        if not text:
            return None
        base = id = f'{kind}-{slug(name)}'
        n = 2
        while id in self.ids:
            id, n = f'{base}-{n}', n + 1
        if self.edition == '2014':
            text = re.sub(r'\b(Acid|Bludgeoning|Cold|Fire|Force|Lightning|Necrotic|Piercing|Poison|Psychic|Radiant|Slashing|Thunder)(?= damage\b)', lambda m: m[1].lower(), text)
        entry = {'id': id, 'kind': kind, 'name': name, 'about': about, 'text': text}
        self.ids[id] = entry
        self.entries.append(entry)
        return entry

    def rules(self, top, skip=()):
        """An entry for every heading. A long one keeps its own text, and lists its parts instead of repeating them."""
        def go(part):
            at = len(self.entries)
            made = [m for m in (go(p) for p in part.parts if p.title not in skip) if m]
            if part.level == 0 or part.title in skip:
                return None
            text = part.whole(skip)
            if len(text) > 6000 and made:
                text = f'{part.own}\n\n**In this part**\n\n' + '\n'.join(f"- {{rule: {m['name']}|{m['id']}}}" for m in made)
            entry = self.add('rule', part.title, part.parent.title if part.parent.level else 'Rules', text)
            if entry:
                self.entries.insert(at, self.entries.pop()) # before its parts, as in the book
            return entry
        go(top)

    def magic(self, top):
        items = {p.title: RARITY.match(p.own) for p in top.walk()}
        items = {name: m[0].strip('*') for name, m in items.items() if m}
        for p in top.walk():
            if p.title in items:
                self.add('item', p.title, items[p.title], p.whole(items)) # the source has some of them nested by mistake
        return set(items)

    def spells(self, top):
        for p in top.walk():
            first = p.own.split('\n')[0]
            if '**Casting Time:**' in p.own and first.startswith('*'):
                self.add('spell', p.title, re.sub(r' \(.*', '', first.strip('*')), p.whole())

    def monsters(self, top):
        for p in top.walk():
            if '**Armor Class:**' not in p.own:
                continue
            name = re.sub(r' \((?!Svirfneblin)[^)]*\)$', '', p.title)
            name = {'Gnome, Deep (Svirfneblin)': 'Deep Gnome (Svirfneblin)', 'Elf, Drow': 'Drow'}.get(name, name)
            rating = re.search(r'\*\*(?:CR|Challenge):?\*\*:? *([\d/]+)', p.own)
            kind = re.sub(r', [^,(]*$', '', p.own.split('\n')[0].strip('*'))
            self.add('monster', name, kind + (f', CR {rating[1]}' if rating else ''), p.whole())

    def classes(self, folder):
        for path in sorted(folder.glob('*.md')):
            for c in read(path).parts:
                if not c.parts:
                    continue
                self.add('class', c.title, 'Class', c.whole())
                for p in c.walk():
                    sub = re.match(rf'{c.title} Subclass: (.*)', p.title)
                    if sub:
                        self.add('class', sub[1], f'{c.title} subclass', p.whole())
                        continue
                    name = re.sub(r'^Level (\d+): ', '', p.title)
                    level = re.match(r'Level (\d+): ', p.title)
                    if re.search(r'Spell List|^As a |Class Features$|^Becoming|Ability Score Improvement|^Hit Points$|^Proficiencies$|^Equipment$|Subclass$|Spells?$|^Multiclass|^Level \d|^Cantrips|^\w+ Features$|^Starting Equipment$|^Spellcasting (Ability|Focus)$|^Ritual Casting$|^Epic Boon$|^Spell Slots$|^Spells Known', name) or len(p.whole()) < 40:
                        continue
                    self.add('feature', name, c.title + (f', level {level[1]}' if level else ''), p.whole())

    def rename(self):
        for kind, names in RENAMED.items():
            for new, old in names.items():
                if f'{kind}-{slug(new)}' not in self.ids:
                    raise SystemExit(f'No {kind} called {new}')
                self.ids[f'{kind}-{slug(new)}']['was'] = old

    def write(self, path):
        head = json.dumps({'edition': self.edition, 'credit': CREDIT[self.edition]}, ensure_ascii=False)[:-1]
        body = ',\n'.join(json.dumps(e, ensure_ascii=False) for e in self.entries)
        path.write_text(f'{head}, "entries": [\n{body}\n]}}\n', encoding='utf-8', newline='\n')


def creature(text):
    """A 2024 stat block, from HTML and line breaks to the same markdown as the rest."""
    text = text.replace('−', '-').replace('<hr>', '')
    text = re.sub(r'\s*<br>\s*\n&emsp;\s*', '\n\n', text)
    def scores(m):
        cells = [re.sub(r'<[^>]+>', '', c).strip() for c in re.findall(r'<td.*?</td>', m[0], re.S)]
        four = [cells[i:i + 4] for i in range(0, len(cells), 4)]
        if [f[0] for f in four] != ['STR', 'DEX', 'CON', 'INT', 'WIS', 'CHA']:
            raise SystemExit(f'Odd ability scores: {cells}')
        line = lambda name, i: f"| {name} | {' | '.join(f[i] for f in four)} |"
        return '\n\n' + '\n'.join([line('', 0), '|---|:---:|:---:|:---:|:---:|:---:|:---:|', line('SCORE', 1), line('MOD', 2), line('SAVE', 3)]) + '\n\n'
    text = re.sub(r'<table>.*?</table>', scores, text, flags=re.S)
    text = re.sub(r'\*\*AC\*\* (.*?)\s*\*\*Initiative\*\* (.*?)\s*(?:<br>)?\s*\n\*\*HP\*\* (.*?)\s*(?:<br>)?\s*\n\*\*Speed\*\* (.*?)[ \t]*(?:<br>)?[ \t]*\n',
                  r'- **Armor Class:** \1\n- **Hit Points:** \3\n- **Speed:** \4\n- **Initiative:** \2\n', text)
    text = re.sub(r'^\*\*(Skills|Gear|Senses|Languages|CR|Resistances|Immunities|Vulnerabilities)\*\* (.*?)\s*(?:<br>)?\s*$', r'- **\1:** \2', text, flags=re.M)
    text = re.sub(r'\s*<br>\s*(?=\n|$)', '\n', text)
    text = re.sub(r'(?<![\w*])_([^_\n]+)_(?![\w*])', r'*\1*', text)
    if re.search(r'<\w|&emsp;', text):
        raise SystemExit('Left over: ' + re.search(r'.{0,60}(<\w|&emsp;).{0,60}', text)[0])
    return text


def gear(book, equipment, described):
    """Things to buy: what is written about each, with its row from the price tables. Rows nothing is written about get an entry too."""
    prices = {}
    for p in equipment.walk():
        if re.search(r'Weapon|Armor|Adventuring Gear|Tools|Mounts|Barding|Saddles|Vehicles|^Properties', p.title) and p.title != 'Weapon Proficiency':
            for name, cells in rows(p.own):
                if any(h in ('Cost', 'Speed') for h, _ in cells):
                    prices.setdefault(slug(title(name)), (title(name), cells))
    seen = set()
    for name, about, text in described:
        price = next((prices[k] for k in (slug(name), slug(name) + 's', slug(name.removesuffix(' Armor'))) if k in prices), None)
        extra = [f'**{h}:** {c}' for h, c in price[1] if f'**{h}:**' not in text] if price else []
        seen |= {slug(name), slug(name) + 's', slug(name.removesuffix(' Armor'))}
        book.add('gear', name, about, text + ('\n\n' + '  \n'.join(extra) if extra else ''))
    for key, (name, cells) in prices.items():
        if key not in seen:
            kind = 'Weapon' if any(h == 'Damage' for h, _ in cells) else 'Armor' if any(h.startswith('Armor Class') for h, _ in cells) else 'Equipment'
            book.add('gear', name, kind, '  \n'.join(f'**{h}:** {c}' for h, c in cells))


def make2024(root, creatures):
    b = Book('2024')
    glossary = read(root / '08_RulesGlossary.md')
    b.rules(glossary, ('Rules Definitions',))
    for p in glossary.walk():
        if p.level != 4:
            continue
        tag = re.match(r'(.*?) \[(.*)\]$', p.title)
        name, tag = (tag[1], tag[2]) if tag else (p.title, 'Rules Glossary')
        b.add('condition' if tag == 'Condition' else 'rule', name, tag, p.whole())
    b.rules(read(root / '01_PlayingTheGame.md'))
    b.rules(read(root / '02_CharacterCreation.md'))
    b.classes(root / '03_Classes')
    origins = read(root / '04_CharacterOrigins.md')
    for p in origins.walk():
        if p.level == 4 and p.under('Species Descriptions'):
            b.add('species', p.title, 'Species', p.whole())
        elif p.level == 4 and p.under('Background Descriptions'):
            b.add('background', p.title, 'Background', p.whole())
    b.rules(origins, ('Species Descriptions', 'Background Descriptions'))
    feats = read(root / '05_Feats.md')
    b.add('rule', 'Feats', 'Rules', feats.parts[0].parts[0].whole({p.title for p in feats.walk() if p.level == 3 and p.title.endswith('Feats')}))
    for p in feats.walk():
        if p.level == 4 and p.own.startswith('*'):
            b.add('feat', p.title, p.own.split('\n')[0].strip('*'), p.whole())
    equipment = read(root / '06_Equipment.md')
    things = [p for p in equipment.walk() if p.level == 4 and (p.under('Tools') or p.under('Adventuring Gear')) and not p.under('Crafting Nonmagical Items')]
    def thing(p):
        cost = re.search(r'\(([^)]*)\)$', p.title)
        return title(p.title), ('Tool' if p.under('Tools') else 'Equipment') + (f', {cost[1]}' if cost else ''), p.whole()
    gear(b, equipment, [thing(p) for p in things])
    b.rules(equipment, {p.title for p in things})
    top = read(root / '07_Spells.md')
    b.spells(top)
    b.rules(top, {p.title for p in top.parts[0].parts if p.title.endswith('Spells') and p.title.startswith('Level') or p.title.startswith('Cantrips')})
    b.rules(read(root / '09_GameplayToolbox.md'))
    items = read(root / '10_MagicItems.md')
    b.rules(items, b.magic(items))
    b.rules(read(root / '11_Monsters.md'))
    first = Book('2024')
    for f in ('12_MonstersA-Z', '13_Animals'):
        first.monsters(read(root / f'{f}.md'))
    first = {e['name']: e['text'] for e in first.entries}
    for f in ('monsters-A-Z', 'animals'):
        b.monsters(read(creatures / f'{f}.md', creature))
    table = re.compile(r'\| SCORE \|.*\n\| MOD \|.*\n\| SAVE \|.*')
    for e in b.entries:
        if e['kind'] == 'monster':
            text = first.pop(e['name'])
            e['text'] = e['text'].replace(table.search(e['text'])[0], table.search(text)[0]).replace(*FIXED.get(e['name'], ('', '')))
    if list(first) != ['Succubus']: # the only one the second copy doesn't have
        raise SystemExit(f'Creatures only in the first copy: {list(first)}')
    b.add('monster', 'Succubus', 'Medium Fiend, CR 4', re.sub(r'(reach \d+ ft\.) (\d+ \()', r'\1 *Hit:* \2', first['Succubus']))
    b.rename()
    return b


def make2014(root):
    b = Book('2014')
    conditions = read(root / '11_Conditions.md')
    b.add('rule', 'Conditions', 'Rules', conditions.parts[0].own)
    for p in conditions.walk():
        if p.level == 4:
            b.add('condition', p.title, 'Condition', p.whole())
    for f in ('01_Abilities', '02_Adventuring', '03_Combat'):
        b.rules(read(root / f'{f}.md'))
    races = read(root / '04_Races.md')
    for p in races.parts[0].parts:
        if p.title == 'Racial Traits':
            continue
        b.add('species', p.title, 'Race', p.whole())
        for s in p.parts:
            if s.level == 3:
                b.add('species', s.title if s.title != 'Lightfoot' else 'Lightfoot Halfling', f'{p.title} subrace', s.whole())
    b.rules(races, {p.title for p in races.parts[0].parts if p.title != 'Racial Traits'})
    details = read(root / '05_CharacterDetails.md')
    for p in details.walk():
        if p.title == 'Acolyte':
            b.add('background', p.title, 'Background', p.whole())
    b.rules(details, ('Acolyte',))
    b.classes(root / '06_Classes')
    b.rules(read(root / '07_Multiclassing.md'))
    feats = read(root / '08_Feats.md')
    b.add('rule', 'Feats', 'Rules', feats.parts[0].own)
    for p in feats.walk():
        if p.level == 4:
            b.add('feat', p.title, 'Feat', p.whole())
    equipment = read(root / '09_Equipment.md')
    things = []
    for p in equipment.walk():
        if p.title in ('Adventuring Gear', 'Tools', 'Light Armor', 'Medium Armor', 'Heavy Armor', 'Mounts and Vehicles'):
            kind = 'Tool' if p.title == 'Tools' else 'Armor' if 'Armor' in p.title else 'Equipment'
            for m in re.finditer(r'\*\*_(.+?)\._\*\* (.+?)(?=\n\n\*\*|\n\n\||\Z)', p.own, re.S):
                cost = re.search(r'\(([^)]*)\)$', m[1])
                name = title(m[1]) + (' Armor' if m[1] in ('Padded', 'Leather', 'Studded Leather', 'Hide', 'Half Plate', 'Splint', 'Plate') else '')
                things.append((name, kind + (f', {cost[1]}' if cost else ''), m[2].strip()))
    gear(b, equipment, things)
    b.rules(equipment)
    top = read(root / '10_Spells.md')
    b.spells(top)
    b.rules(top, {p.title for p in top.parts[0].parts if re.match(r'Level \d|Cantrips \(', p.title)})
    b.rules(read(root / '12_GamemasteringToolbox.md'))
    items = read(root / '13_MagicItems.md')
    b.rules(items, b.magic(items))
    b.rules(read(root / '14_Monsters.md'))
    monsters = read(root / '15_MonstersA-Z.md')
    b.monsters(monsters)
    for p in monsters.walk():
        if p.title in ('Customizing NPCs', 'Half-Dragon Template'):
            b.add('rule', p.title, 'Monsters', p.whole())
    return b


if __name__ == '__main__':
    source = Path(sys.argv[1]) / 'src' / 'dnd'
    out = Path(__file__).parent.parent / 'rules'
    out.mkdir(exist_ok=True)
    make2024(source / 'srd-5.2' / 'en', Path(sys.argv[2])).write(out / '2024.json')
    make2014(source / 'srd-5.1' / 'en').write(out / '2014.json')

<script lang="ts">
  import Blocks from './Blocks.svelte'
  import Icon from './Icon.svelte'
  import type { Block } from './api'

  const example: { source: string; dm: Block[]; players: Block[] } = {
    source: `The burgomaster's daughter. She hasn't left the house in weeks. {dm: She has been bitten twice.}

Her father was {todo: how did he die?}.

:::dm
The Count has come to the window every night, and she has started to answer him.
:::`,
    dm: [
      { kind: 'text', text: "The burgomaster's daughter. She hasn't left the house in weeks. {dm: She has been bitten twice.}\n\nHer father was {todo: how did he die?}." },
      { kind: 'dm', text: 'The Count has come to the window every night, and she has started to answer him.' },
    ],
    players: [{ kind: 'text', text: "The burgomaster's daughter. She hasn't left the house in weeks.\n\nHer father was." }],
  }
  const marks = [
    ['[[Madam Eva]]', 'A link. If a group has not learned about her, they see plain text'],
    ['[[Madam Eva|the fortune-teller]]', 'The same link, with different words showing'],
    ['[[ref:Tarokka Deck]]', 'A link to something in your own books. Players see the name and which book it is in'],
    ['[[ref:Tarokka Deck|the cards]]', 'The same, with your own words. Players only see the words'],
    ['[[rule:Frightened]]', 'A link to the built-in rules. Players can open it. Also works for spells, creatures, items and the rest'],
    ['[[monster:Zombie|the thing in the crypt]]', 'The same, with your own words. Players only see the words'],
    ['**bold**  *italics*  ++underline++  ~~crossed out~~', 'The usual styles. They can be combined'],
    ['==S: small==  ==L: large==  ==XL: extra large==', "Text size. It follows each reader's own text size in Display"],
    ['[a map](https://www.example.com)', 'A link to a website. It opens in a new tab, and players see it too'],
    [':::dm … :::', 'A DM-only part. Can be revealed on its own later. Put one secret in each'],
    ['{dm: … }', 'A DM-only note inside a sentence. Players never get it'],
    [':::hook … :::', 'Something that might happen. Players never get it'],
    [':::read-aloud … :::', 'Text to read out at the table. Players see it too'],
    ['{todo: … }', 'A gap to fill in. Listed under To-dos, and cut out for players'],
    ['{check insight 15}', 'A skill check. Players see the skill, not the DC'],
  ]
</script>

<section id="help-dm">
  <h2>For the DM: how it fits together</h2>
  <p>You write <b>small articles</b>, one for each person, place or idea. Genesis puts them in order and shows them as <b>one long book</b>. You never edit the book, only the articles in it.</p>
  <p>Players get their own copy of that book on a separate website, with everything they haven't learned removed before it's sent.</p>
  <div class="wide-table"><table>
    <thead><tr><th scope="col">Where</th><th scope="col">What it's for</th><th scope="col">What you'll find</th></tr></thead>
    <tbody>
      <tr><th scope="row">Build</th><td>Writing your world</td><td>New articles, the base or one group's version, the outline, maps, story beats, your books, to-dos, and <b>Edit</b> on every article</td></tr>
      <tr><th scope="row">Play</th><td>Running a session, and looking after your groups</td><td>The group's page, maps, marking story beats, your books, comments, the player view, publishing, and <b>Reveal</b> on every article</td></tr>
      <tr><th scope="row"><span class="inline-icon"><Icon name="gear" /></span> Settings</th><td>Things you rarely change</td><td>Display, your worlds, groups and their links, article types, the player site, and this page</td></tr>
    </tbody>
  </table></div>
  <p>Switching between Build and Play keeps your place in the book.</p>
</section>

<section id="help-write">
  <h2>Writing</h2>
  <ol>
    <li>In <b>Build</b>, choose <b>New article</b>. Give it a name, a type and a chapter. Types are for sorting your own notes. If none of the built-in ones fit, add your own in <b>Settings</b>, then <b>Article types</b>.</li>
    <li>Choose <b>who can see it</b>. Leave it alone and only you can.</li>
    <li>Write. The top row of buttons changes how words look: select them first, or click inside a single word. Press the button again to undo it. <kbd>Ctrl</kbd>+<kbd>B</kbd>, <kbd>I</kbd> and <kbd>U</kbd> also work, and <kbd>Ctrl</kbd>+<kbd>K</kbd> adds a web link.</li>
    <li>The second row adds DM-only parts, links to other articles and to-dos.</li>
    <li>Save with <b>Ctrl+S</b>. The book updates beside you.</li>
  </ol>
  <figure>
    <figcaption>One article, three ways: Ireena Kolyana</figcaption>
    <div class="three">
      <div><h4>What you write</h4><pre>{example.source}</pre></div>
      <div class="sample"><h4>What you see</h4><Blocks blocks={example.dm} /></div>
      <div class="sample"><h4>What players see</h4><Blocks blocks={example.players} /></div>
    </div>
    <p class="help">"Her father was." reads badly, because the to-do was cut out. Genesis warns you about gaps like that before you publish.</p>
  </figure>
  <div class="wide-table"><table>
    <thead><tr><th scope="col">Type this</th><th scope="col">To get this</th></tr></thead>
    <tbody>{#each marks as [type, get] (type)}<tr><td><code>{type}</code></td><td>{get}</td></tr>{/each}</tbody>
  </table></div>
  <p><b>Outline</b> sets the order of the book. <code># Title</code> starts a chapter, <code>= Title</code> is a heading, and two spaces put an article inside the one above.</p>
  <p><b>Show articles</b> (<span class="inline-icon"><Icon name="edges" /></span>) shows where each article begins and who knows it, and lets you write a chapter's intro or outro.</p>
</section>

<section id="help-todos">
  <h2>To-dos</h2>
  <p>Click any highlighted gap to fill it in, or work through the list under <b>To-dos</b>.</p>
  <p>If you use exactly the same words in several places, such as <code>{'{todo: name of the inn}'}</code>, you can fill them all in at once. Genesis shows you each one first.</p>
</section>

<section id="help-send">
  <h2>Getting it to players</h2>
  <p>Add a group in <b>Settings</b>, publish once, and send them their link. In <b>Play</b>, choose which group you're with at the top. Anything they already have is marked <b>✓ Known</b>. After that there are two ways to send things:</p>
  <div class="wide-table"><table>
    <thead><tr><td></td><th scope="col">Reveal</th><th scope="col">Publish</th></tr></thead>
    <tbody>
      <tr><th scope="row">Use it</th><td>During play</td><td>Between sessions</td></tr>
      <tr><th scope="row">Sends</th><td>One thing, to one group</td><td>All your edits, to every group</td></tr>
      <tr><th scope="row">Where</th><td>The button on an article or DM-only part, or a story beat</td><td>The button at the top. Its number counts your unsent changes</td></tr>
      <tr><th scope="row">Players notice</th><td>Yes, as something new they learned</td><td>No, the page just updates</td></tr>
    </tbody>
  </table></div>
  <p>A reveal never sends your half-finished edits elsewhere. Both show you what will change before anything goes out.</p>
  <p><b>If a name alone is a spoiler,</b> add <code>secret_name: true</code> at the top of that article's file. Genesis then refuses to send anything that mentions it.</p>
</section>

<section id="help-versions">
  <h2>When a group goes its own way</h2>
  <p>Your world as you wrote it is <b>the base</b>. Every group starts from it, and it stays ready for the next one. When something changes for one group, change it for them alone.</p>
  <p>Say the Tuesday group talked Ismark into traveling with them:</p>
  <ol>
    <li>In <b>Play</b>, with Tuesday at the top, choose the pencil on his article and write what's different.</li>
    <li><b>Save</b> keeps it for your next publish. <b>Save and send now</b> puts that one article on their page straight away.</li>
    <li>Your other groups still have the Ismark who never leaves the village. So does the base.</li>
  </ol>
  <p>To write something only they have, such as a toymaker they befriended, choose <b>+</b> in Play. <b>Leave out</b>, in the editor, takes an article out of their story.</p>
  <p><b>If you edit the base later,</b> every group gets it, except for the paragraphs they have their own version of:</p>
  <div class="wide-table"><table>
    <thead><tr><th scope="col">You change this in the base</th><th scope="col">Tuesday gets</th></tr></thead>
    <tbody>
      <tr><td>A paragraph they never touched</td><td>Your edit</td></tr>
      <tr><td>A paragraph they have their own version of</td><td>Theirs, until you decide</td></tr>
      <tr><td>You make something DM-only that theirs still says</td><td>It's hidden from them too, until you decide</td></tr>
      <tr><td>You delete the article</td><td>They keep theirs, unless you untick them</td></tr>
    </tbody>
  </table></div>
  <p>To change more for one group, choose it in the list at the top of <b>Build</b>. The outline, chapter intros, story beats and maps are then theirs to change too, and a bar reminds you whose version you're in.</p>
  <p><b>Leave out</b> takes something out of their story, and you can bring it back. In the base the same button is <b>Delete</b>. It asks which groups get to keep it.</p>
</section>

<section id="help-group">
  <h2>The group page</h2>
  <p>Open <b>Group page</b> in Play before a session. It shows where they are in the story and on your maps, what they've done by date, and:</p>
  <ul>
    <li><b>Your notes.</b> Choose <b>New session</b> and write what happened, such as "They promised [[Madam Eva]] they'd come back". Links work, and players never see any of it.</li>
    <li><b>What's different for them.</b> Everything you changed only for this group, next to the base. Anything there can go <b>Back to base</b>, or <b>Move to base</b> if you want it for everyone.</li>
  </ul>
  <p>A number on the button means you and the base changed the same thing, so something needs a decision. It can wait: you can play and publish without deciding.</p>
</section>

<section id="help-beats">
  <h2>Story beats</h2>
  <p>A beat is a moment when the party learns something, such as "They find the burgomaster's body". Plan them in <b>Build</b>, where you list what each one reveals.</p>
  <p>In <b>Play</b>, the same page shows how far the group you're with has got. When they reach a beat, choose <b>Mark reached</b>, untick anything they missed, and send the rest together.</p>
  <p>Every group starts with the same beats, and each has its own progress. They can happen in any order. To plan different beats for one group, choose it at the top of <b>Build</b> first.</p>
</section>

<section id="help-map-dm">
  <h2>Making and using maps</h2>
  <p>In <b>Build</b>, open <b>Maps</b> and add a file. Almost any picture works, and so do moving maps (MP4, WebM or GIF) and Universal VTT files from map makers. About 4,000 pixels across is a good size.</p>
  <p>Then choose <b>Add pin</b> and click the spot. A pin can have a note, a size, a color and a linked article. If its name matches an article, Genesis links them for you. Notes work like articles, so <code>{'{dm: … }'}</code> and links both work.</p>
  <ul>
    <li><b>Maps and pins start hidden.</b> A pin with a dashed edge is hidden from players.</li>
    <li><b>A pin can be for one group,</b> such as "They burned this mill down". Add or edit it in Play, and no other group ever gets it.</li>
    <li><b>In Play,</b> reveal the map, reveal pins as they find things, and place the group's star. Moving the star shows on their page straight away. New and edited pins wait until you reveal or publish them.</li>
  </ul>
  <p><b>Anything drawn into the picture is shown with it.</b> Use a version without your secrets, and add those as pins.</p>
</section>

<section id="help-rules">
  <h2>The built-in rules</h2>
  <p>The free 2024 and 2014 D&D rules are built in: conditions, spells, classes, species, feats, equipment, magic items, creatures and the general rules. Open <b>References</b>, then <b>Rules</b>. The search box at the top finds them by name too, and <b>Search all the rules</b> at the end of its list looks in their text.</p>
  <ul>
    <li><b>2024 comes first.</b> If something is in both editions, its card has <b>2014</b> and <b>Compare</b>, which shows them next to each other.</li>
    <li><b>To link to one,</b> choose <b>Rules link</b> while editing and start typing, or choose <b>Copy link</b> on its card. Write <code>[[rule:Exhaustion@2014]]</code> for the older version.</li>
    <li><b>It isn't everything.</b> Only part of the published books is free. The Count himself isn't in it, but a vampire is. For the rest, add your own books.</li>
  </ul>
  <p><b>What players see:</b></p>
  <ul>
    <li>They have a <b>Rules</b> button of their own, with everything except creatures and magic items. To add those, use <b>Settings</b>, then <b>Player site</b>.</li>
    <li><b>A plain link</b> opens for them. A link to a creature or magic item doesn't, until you tick its box under the text. So “A {'[[monster:Dire Wolf]]'} howls” is safe to write.</li>
    <li><b>A link with your own words</b> shows only those words, until you tick its box.</li>
  </ul>
</section>

<section id="help-refs">
  <h2>Looking things up in your books</h2>
  <p>In <b>Build</b>, open <b>References</b>, choose <b>Your books</b>, and add a PDF of a book you own. Genesis finds the creatures, items, tables and sections in it. After that, the search box at the top finds them too, in Build and in Play.</p>
  <p>Say your copy of the adventure has a Tarokka Deck in it, and you have an article about the one Madam Eva uses:</p>
  <ul>
    <li><b>To say they're the same thing,</b> edit the article and choose the book's entry under <b>In your books</b>. You'll see it at the end of the article.</li>
    <li><b>To mention it anywhere,</b> choose <b>Book link</b>, or type <code>[[ref:Tarokka Deck]]</code>. Clicking the link opens that part of the page.</li>
    <li><b>If a name or its edges are wrong,</b> open it and choose <b>Fix this entry</b>. Genesis is guessing from the headings, so a few will be.</li>
    <li><b>If a page is slow to appear,</b> choose <b>Text</b> to read the words straight away. Books made for printing can take a few seconds the first time.</li>
    <li><b>To have a book read again,</b> add the same PDF again. That replaces its entries, so you'd lose any you've fixed.</li>
  </ul>
  <p><b>What players see:</b></p>
  <ul>
    <li><b>A plain link</b> shows them the book's name and the page, so anyone who owns it can look it up.</li>
    <li><b>A link with your own words</b> shows only those words. If you write “a voice from the mists” and link it to Strahd, the page would give him away. To show the source as well, tick its box under the text.</li>
    <li><b>What an article is</b> stays private until you tick its box under <b>In your books</b>.</li>
    <li><b>To let them open an entry,</b> tick <b>Shareable</b> on the book in <b>References</b>. Only use it for books you wrote or are allowed to share. They get the entries you link to, never the whole book.</li>
  </ul>
  <p>Page numbers are the PDF's own, so they can differ from the printed ones.</p>
</section>

<section id="help-talk">
  <h2>Your comments and theirs</h2>
  <ul>
    <li><b>Only you</b> comments never leave this computer. Use them for planning.</li>
    <li><b>Every group that can see this text</b> goes to exactly those groups. Replies stay in the group that wrote them.</li>
    <li>Players can write to <b>only you</b>. It's a good way to pass a note.</li>
  </ul>
</section>

<section id="help-check">
  <h2>Checking what players see</h2>
  <p><b>Player view</b>, in Play, opens the real page your players get, as it is now or as it will be after you publish. Look through it before you send a new group their link.</p>
</section>

<section id="help-session">
  <h2>Around a session</h2>
  <div class="three">
    <div><h3>Before</h3><ul><li>Check your story beats</li><li>Read through the <b>Player view</b></li><li><b>Publish</b></li></ul></div>
    <div><h3>During</h3><ul><li>Search for what you need</li><li><b>Mark reached</b> or <b>Reveal</b> as they learn things</li><li>Leave everything else for later</li></ul></div>
    <div><h3>After</h3><ul><li>Answer comments</li><li>Write down what changed</li><li>Back up your world</li></ul></div>
  </div>
</section>

<section id="help-worlds">
  <h2>More than one world</h2>
  <p>In <b>Settings</b>, then <b>Worlds</b>, you can start another world and switch between them. Each is a book of its own, with its own groups, maps and story beats. They share your references, the rules and your display settings.</p>
  <p>A new world has <b>no page for players</b>. That suits a one-shot: you run it from your screen, and <b>Reveal</b> only keeps track of what they know. The buttons for publishing and comments aren't there. If the world grows, add a page under <b>Player site</b>, then run <code>connect-cloudflare.cmd</code> while that world is open. Each page is a separate site with its own links.</p>
</section>

<section id="help-safe">
  <h2>Keeping it safe</h2>
  <p>Your books are in the <code>references</code> folder, which isn't saved to any repository. Copy it somewhere safe yourself.</p>
  <p>The <code>world</code> folder is the only copy of your writing. Other worlds are in <code>worlds</code>, a folder each, and any you want to keep need the same. Save it to its own <b>private</b> repository after each session:</p>
  <pre>cd world
git add .
git commit -m "After session 4"
git push</pre>
  <p>Anyone who can use this computer while Genesis is open can see everything. If Genesis says Cloudflare needs you to sign in again, run <code>connect-cloudflare.cmd</code>. It keeps your site and its comments.</p>
</section>

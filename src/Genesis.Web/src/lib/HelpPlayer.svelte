<script lang="ts">
  import Blocks from './Blocks.svelte'
  import Icon from './Icon.svelte'

  /** What the headings are part of: the player's page has only this, the DM's has more after it. */
  let { comments = true }: { /** False until the DM turns comments on. */ comments?: boolean } = $props()
</script>

<section id="help-start">
  <h2>What you're looking at</h2>
  <p>This is everything your party has learned about the world so far. It's laid out like a printed adventure book, but it starts almost empty and fills in as you play.</p>
  <p><b>If something isn't here, your characters haven't learned it yet.</b> Nothing is hidden on the page for you to dig up. Your DM adds things when your characters find them out.</p>
</section>

<section id="help-read">
  <h2>Finding your way around</h2>
  <ul>
    <li><b>Search</b> is at the top. Spelling has to be right, but accents and apostrophes don't matter.</li>
    <li><b>Contents</b> lists every chapter. On a phone it's above the book, and you tap to open it. On a computer it's on the left, and you can collapse sections, drag it wider or hide it.</li>
    <li><b>Underlined names</b> jump to that article. If a name isn't underlined, there's nothing more to read about it yet.</li>
    <li><b>A book's name and page in brackets</b> tells you where something is from, if you have that book. A <b>double underline</b> opens that part of the book here.</li>
  </ul>
  <figure>
    <figcaption>An article looks like this</figcaption>
    <div class="sample">
      <h3>Village of Barovia</h3>
      <Blocks blocks={[{ kind: 'text', text: 'A gray, quiet village where most of the houses are boarded up. The only light comes from [the tavern](#help-read), and nobody is on the street after dark.' }, { kind: 'read-aloud', text: 'A child’s voice carries through the fog, and then stops.' }]} />
    </div>
    <p class="help">The indented part is what your DM read out at the table.</p>
  </figure>
</section>

<section id="help-maps">
  <h2>Maps</h2>
  <p>When your DM shares a map, a <b>Maps</b> button appears at the top.</p>
  <ul>
    <li><b>Look around:</b> drag to move. Scroll, pinch or use the + and − buttons to zoom. With a keyboard, use the arrow keys, + and −, and 0 to see all of it.</li>
    <li><b>Pins</b> mark places you know about. Choose one to read its note. Every pin is also in the list beside the map.</li>
    <li><b>The star</b> is where your party is now.</li>
    <li>If a pin is about something in the book, its note is at the end of that article too.</li>
    <li>If the map moves and you'd rather it didn't, there's a button to stop it.</li>
  </ul>
</section>

<section id="help-rules-players">
  <h2>Looking up the rules</h2>
  <p>The <b>Rules</b> button at the top has the free D&D rules: conditions, spells, classes, equipment and more. The search box at the top finds them by name too, and <b>Search all the rules</b> at the end of its list looks in their text.</p>
  <ul>
    <li><b>2024</b> and <b>2014</b> are the two versions of the rules. Ask your DM which one you play. If something is in both, <b>Compare</b> shows them together.</li>
    <li>A rule with a <b>double underline</b> in the book opens here. So do conditions and spells named inside other rules.</li>
    <li>It's the free part of the rules, so some things from the published books aren't in it.</li>
  </ul>
</section>

<section id="help-dice">
  <h2>Rolling dice</h2>
  <p>Short a die? The gold button in the bottom corner opens a tray with all of them. <b>Only you see what you roll.</b></p>
  <ul>
    <li>It's ready for a d20. For anything else, tap each die as many times as you need it, then <b>Roll</b>. For 8d6, that's eight taps on d6.</li>
    <li><b>Roll</b> again repeats the same dice. Tapping a die after a roll starts over.</li>
    <li>Use − and + for a modifier. With one d20 you can choose advantage or disadvantage.</li>
  </ul>
</section>

<section id="help-new">
  <h2>When you learn something new</h2>
  <p>Leave the page open while you play. When your DM reveals something, a message appears at the bottom within about half a minute. Tap it to see what's new. You don't need to reload.</p>
  <p><b>Recently learned</b>, at the top of the book, keeps your last few discoveries in case you missed one.</p>
  <figure>
    <figcaption>The message looks like this</figcaption>
    <div class="sample"><span class="fake-toast"><b>You learned something new:</b> Madam Eva</span></div>
  </figure>
</section>

{#if comments}
  <section id="help-comments">
    <h2>Comments</h2>
    <p>Use them for theories, questions, or a reminder about something you want to follow up.</p>
    <ol>
      <li>Select some text and choose <b>Comment</b>. To comment on a whole article, use the <span class="inline-icon"><Icon name="comment" /></span> beside its name.</li>
      <li>Choose who can see it: <b>your group and the DM</b>, or <b>only the DM</b>.</li>
      <li>Highlighted text has a comment on it. Tap it to read and reply.</li>
    </ol>
    <figure>
      <figcaption>A comment looks like this</figcaption>
      <div class="sample">
        <p>The only light comes from <span class="fake-mark">the tavern</span>, and nobody is on the street after dark.</p>
        <p class="said"><b>Sam</b> Why is it the only place still open?</p>
        <p class="said"><b>DM</b> Good question. Somebody inside might know.</p>
      </div>
    </figure>
    <p><b>About your name:</b> it's only a label, so people know who wrote what. There's no password. You can change it at the bottom of the comments.</p>
    <p><b>Private comments stay in this browser.</b> If you change phones or clear your browser, you won't see your "only the DM" comments any more. Your DM still will.</p>
  </section>
{/if}

<section id="help-display">
  <h2>Make it easier to read</h2>
  <p><b>Display</b>, at the top, changes the page for you and nobody else:</p>
  <ul>
    <li><b>Text size,</b> up to double.</li>
    <li><b>Font,</b> with one made for low vision and one that some dyslexic readers prefer.</li>
    <li><b>Line length,</b> on a computer. Shorter lines are easier to follow.</li>
    <li><b>Colors,</b> from a preset or your own. Dark mode follows your device.</li>
  </ul>
  <p>Everything works with a keyboard and with a screen reader. If something doesn't, tell your DM.</p>
</section>

<section id="help-questions">
  <h2>Common questions</h2>
  <details><summary>Something I read before is gone</summary><p>Your DM can take things back, usually because they were revealed too early. Pretend you didn't see it.</p></details>
  <details><summary>Can another group see what we know?</summary><p>No. If your DM runs more than one group, each has its own page, its own link and its own comments.</p></details>
  <details><summary>Can I share the link?</summary><p>Only with people in your group. Anyone who has it can read your page{comments ? ' and comment on it' : ''}.</p></details>
  <details><summary>How do I get back here next time?</summary><p>Bookmark the page, or add it to your phone's home screen from the browser's share menu. If you opened it inside a chat app, open it in your normal browser first.</p></details>
  <details><summary>It says the link no longer works</summary><p>Your DM has made a new one. Ask them for it.</p></details>
</section>

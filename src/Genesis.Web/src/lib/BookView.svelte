<script lang="ts">
  import type { Snippet } from 'svelte'
  import type { Book, BookMap, BookPin, Item, Mode, Panel } from './api'
  import Blocks from './Blocks.svelte'
  import Icon from './Icon.svelte'
  import PinNotes from './PinNotes.svelte'
  import { tip } from './tip'
  import VersionChip from './VersionChip.svelte'

  let { book, seams, mode = 'build', group = '', open, beat, comment, counts, pins, showPin, quiet, after, version = '', showChanges, showVersion }: { book: Book; seams: boolean
    /** For the DM: whether articles offer Edit or Reveal. */ mode?: Mode; /** The name of the group at the table. */ group?: string; open: (p: Panel) => void; /** Opens a story beat by id. */ beat?: (id: string) => void
    /** Opens the comments on an article, by its anchor. Absent when there are no comments here. */ comment?: (anchor: string) => void; /** Open comments on each article. */ counts?: Map<string, number>
    /** Map pins about each article. */ pins?: Map<string, { map: BookMap; pin: BookPin }[]>; showPin?: (map: string, pin: string) => void; quiet?: (p: BookPin) => boolean
    /** The group whose version this is. */ version?: string; /** Compares one of their articles with the base. */ showChanges?: (id: string) => void; /** From the base, opens a group's version by its name. */ showVersion?: (group: string, article: string) => void
    /** For the DM: what else goes at the end of an article. */ after?: Snippet<[Item]> } = $props()
  const dm = $derived(book.reader === 'dm')
  const build = $derived(dm && mode === 'build')
  const play = $derived(dm && mode === 'play')
  const has = (i: Item) => i.knownBy.includes(group) && !i.waiting?.includes(group)

  const revealArticle = (i: Item) => open({ kind: 'reveal', title: `${i.name}, without its DM-only parts`, items: [{ article: i.id! }] })
  const revealPart = (i: Item) => (play ? (index: number) => open({ kind: 'reveal', title: `One DM-only part of ${i.name}`, items: [{ article: i.id!, index }] }) : undefined)
  const openOn = (i: Item) => counts?.get(i.anchor) ?? 0
  const level = (depth: number) => 'h' + Math.min(3 + depth, 5)
</script>

{#snippet edge(slug: string, title: string, which: 'intro' | 'outro', blocks: Book['chapters'][0]['intro'])}
  {#if blocks.length}
    <div class={which} id="{which}-{slug}">
      {#if build || (play && version)}<button class="edit" onclick={() => open({ kind: 'chapter', slug, title, which })}>Edit {which}</button>{/if}
      <Blocks {blocks} />
    </div>
  {:else if build && seams}
    <button class="slot" onclick={() => open({ kind: 'chapter', slug, title, which })}>Write an {which} for this chapter (optional)</button>
  {/if}
{/snippet}

{#each book.chapters as c (c.slug)}
  <section id="ch-{c.slug}">
    <h2><small>Chapter {c.number}</small>{c.title}</h2>
    {#if dm && (c.version || c.versionsOf?.length)}<div class="beats-here"><VersionChip of={c} changes={showChanges && (() => showChanges('chapters/' + c.slug))} version={build ? showVersion && ((g) => showVersion(g, 'chapters/' + c.slug)) : undefined} /></div>{/if}
    {@render edge(c.slug, c.title, 'intro', c.intro)}
    {#each c.items as i (i.anchor)}
      {#if i.isGroup}
        <svelte:element this={level(i.depth)} class="grp" id={i.anchor}>{i.name}</svelte:element>
      {:else}
        <article id={i.anchor} class={{ run: i.runIn, lead: i.lead }}>
          {#if dm || comment}
            <div class={{ acts: true, some: counts?.has(i.anchor) }}>
              {#if comment}<button class="cmt" aria-label="Comments on {i.name}{openOn(i) ? `: ${openOn(i)} open` : ''}" onclick={() => comment(i.anchor)} {@attach tip(openOn(i) ? `${openOn(i)} open ${openOn(i) === 1 ? 'comment' : 'comments'}` : 'Comment on this article')}><Icon name="comment" />{#if openOn(i)}{openOn(i)}{/if}</button>{/if}
              {#if play && has(i)}<button aria-label="{group} know {i.name}" onclick={() => revealArticle(i)} {@attach tip(`${group} already know this. Look at it, or take it back`)}>✓ Known</button>
              {:else if play}<button aria-label="Reveal {i.name}{group && ` to ${group}`}" onclick={() => revealArticle(i)} {@attach tip(`Show this to ${group || 'a group'}. You see the exact text first`)}>Reveal{#if group}<span class="to">to {group}</span>{/if}</button>
              {/if}
              {#if play && version}<button class="pen" aria-label="Edit {i.name} for {version}" onclick={() => open({ kind: 'article', id: i.id! })} {@attach tip(`Change this for ${version} only`)}><Icon name="pencil" /></button>
              {:else if build}<button aria-label="Edit {i.name}" onclick={() => open({ kind: 'article', id: i.id! })}>Edit</button>{/if}
            </div>
            {#if seams && build}<span class="seam">{i.id}, {i.words} words, {i.knownBy.length ? 'known by ' + i.knownBy.join(', ') : 'hidden from every group'}</span>{/if}
          {/if}
          {#if !i.runIn && !i.lead}
            <svelte:element this={level(i.depth)}>{i.name.replace(/^(Feat|Metamagic|Warlock): (.*)$/, '$2 ($1)')}</svelte:element>
          {/if}
          {#if dm && (i.version || i.versionsOf?.length)}<div class="beats-here"><VersionChip of={i} changes={showChanges && (() => showChanges(i.id!))} version={build ? showVersion && ((g) => showVersion(g, i.id!)) : undefined} /></div>{/if}
          {#if i.beats?.length}<div class="beats-here">{#each i.beats as b (b.id)}<button type="button" class="quiet" onclick={() => beat?.(b.id)}>Story beat: {b.name}</button>{/each}</div>{/if}
          {#if i.facts.length}<Blocks blocks={[{ kind: 'stats', text: '', rows: i.facts }]} />{/if}
          {#if i.blocks.length}
            <Blocks blocks={i.blocks} runIn={i.runIn ? i.name : ''} reveal={revealPart(i)} to={group} />
          {:else}
            <p>{#if i.runIn}<strong class="rh">{i.name}.</strong>{/if} <em class="empty">Nothing written yet.</em></p>
          {/if}
          {#if pins?.has(i.anchor) && showPin}<PinNotes pins={pins.get(i.anchor)!} show={showPin} {quiet} />{/if}
          {@render after?.(i)}
        </article>
      {/if}
    {:else}
      <p class="empty">No articles in this chapter yet.</p>
    {/each}
    {@render edge(c.slug, c.title, 'outro', c.outro)}
  </section>
{/each}

{#if book.unplaced.length}
  <section id="unplaced">
    <h2>Not in the book yet</h2>
    <p>These articles exist but aren't listed in the outline.</p>
    <ul>{#each book.unplaced as a (a.id)}<li>{#if build}<button class="text" onclick={() => open({ kind: 'article', id: a.id })}>{a.name}</button>{:else}{a.name}{/if}</li>{/each}</ul>
  </section>
{/if}

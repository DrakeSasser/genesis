<script lang="ts">
  import { untrack } from 'svelte'
  import { aboutRule, rules, type Edition, type Rule, type RuleHit, type RuleKind } from './rules.svelte'
  import { tip } from './tip'

  // Everything in the free rules, to browse and search. The DM has it under References and players under Rules.
  let { open, player = false }: { open: (r: Rule) => void; player?: boolean } = $props()

  let edition = $state<Edition>('2024')
  let query = $state('')
  let inText = $state.raw<RuleHit[]>([])
  let error = $state('')
  let looking = $state(false)
  let timer = 0
  const all = $derived(rules.list(edition))
  const byName = $derived(rules.search(query, edition, 30))
  const more = $derived(inText.filter((h) => !byName.some((r) => r.id === h.rule.id)))

  const terms = ['Rules Glossary', 'Action', 'Area of Effect', 'Attitude', 'Hazard']
  const parts: { name: string; has: (r: Rule) => boolean; note?: (r: Rule) => string }[] = [
    { name: 'Conditions', has: kind('condition') },
    { name: 'Glossary', has: (r) => r.kind === 'rule' && terms.includes(r.about), note: (r) => (r.about === terms[0] ? '' : r.about) },
    { name: 'Rules by chapter', has: (r) => r.kind === 'rule' && r.about === 'Rules' && r.name !== terms[0] },
    { name: 'Spells', has: kind('spell'), note: (r) => r.about.replace(/^Level (\d) (.*)/, 'level $1') .replace(/.*Cantrip.*/i, 'cantrip') },
    { name: 'Classes', has: (r) => r.kind === 'class', note: (r) => (r.about === 'Class' ? '' : r.about) },
    { name: 'Species', has: kind('species'), note: (r) => (/^(Species|Race)$/.test(r.about) ? '' : r.about) },
    { name: 'Backgrounds', has: kind('background') },
    { name: 'Feats', has: kind('feat'), note: (r) => r.about.replace(/ Feat.*|^Feat$/, '').toLowerCase() },
    { name: 'Equipment', has: kind('gear') },
    { name: 'Magic items', has: kind('item'), note: (r) => /very rare|uncommon|common|rare|legendary|artifact|rarity varies/i.exec(r.about)?.[0].toLowerCase() ?? '' },
    { name: 'Creatures', has: kind('monster'), note: (r) => /CR [\d/]+/.exec(r.about)?.[0] ?? '' },
  ]
  function kind(k: RuleKind) { return (r: Rule) => r.kind === k }

  $effect(() => { if (rules.asked) { query = rules.asked; rules.asked = ''; untrack(look) } })
  function look() {
    clearTimeout(timer)
    const q = query.trim()
    if (q.length < 4) { inText = []; looking = false; return }
    looking = true
    timer = window.setTimeout(async () => {
      try { const h = await rules.inText(q, edition); error = ''; if (q === query.trim()) { inText = h; looking = false } } catch (e) { error = (e as Error).message; looking = false }
    }, 300)
  }
</script>

<div class="rule-head">
  <input class="ref-search" type="search" placeholder="Search the rules" aria-label="Search the rules" autocomplete="off" bind:value={query} oninput={look} />
  <div class="seg" role="group" aria-label="Edition">
    {#each ['2024', '2014'] as const as e (e)}<button type="button" class="quiet" aria-pressed={edition === e} onclick={() => { edition = e; look() }} {@attach tip(e === '2024' ? 'The current rules' : 'The older rules, to compare with')}>{e}</button>{/each}
  </div>
</div>
{#if error}<div class="error" role="alert">{error}</div>{/if}

{#if query.trim()}
  <ul class="ref-hits" aria-label="Found by name">
    {#each byName as r (r.id)}<li><button type="button" onclick={() => open(r)}><b>{r.name}</b><span class="help">{aboutRule(r)}</span></button></li>{/each}
  </ul>
  {#if more.length}<h2>Found in the text</h2>
    <ul class="ref-hits">{#each more as h (h.rule.id)}<li><button type="button" onclick={() => open(h.rule)}><b>{h.rule.name}</b><span class="help">{h.before}<mark>{h.match}</mark>{h.after}</span></button></li>{/each}</ul>{/if}
  <p class="empty" role="status">{looking ? 'Looking in the text too.' : !byName.length && !more.length ? `Nothing found in the ${edition} rules.` : ''}</p>
{:else}
  <section class="group">
    {#each parts.map((p) => ({ ...p, list: all.filter(p.has) })) as { list, ...p } (p.name)}
      {#if list.length}<details><summary>{p.name} ({list.length})</summary>
        <ul class="ref-list">{#each p.name === 'Rules by chapter' ? list : list.toSorted((a, b) => a.name.localeCompare(b.name)) as r (r.id)}<li><button type="button" class="text" onclick={() => open(r)}>{r.name}</button>{#if p.note?.(r)}{" "}<span class="help">{p.note(r)}</span>{/if}</li>{/each}</ul></details>{/if}
    {/each}
  </section>
{/if}
<details class="credit"><summary>Where these rules come from</summary>
  <p class="help">These are the parts of the D&D rules that are free for anyone to use{player ? '. Your own books may say more' : ', not everything in the published books'}.</p>
  {#each ['2024', '2014'] as e (e)}<p class="help">{rules.credit[e]}</p>{/each}
</details>

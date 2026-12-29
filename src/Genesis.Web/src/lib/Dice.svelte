<script lang="ts">
  import { onDestroy, tick } from 'svelte'
  import { count, MOST, result, roll, rollAll, say, SIDES, type Die, type Pool } from './dice'
  import { tip } from './tip'

  // A few dice for anyone who is short of one. Made for a thumb: the button is where it rests, and the tray leaves the book where it was.
  let { away = false }: { /** Something else is using that part of the screen. */ away?: boolean } = $props()

  const KEY = 'genesis-dice'
  function last(): { pool: Pool; mod: number } {
    try {
      const x = JSON.parse(localStorage.getItem(KEY) ?? '')
      const pool = Object.fromEntries(SIDES.filter((s) => Number.isInteger(x.pool?.[s]) && x.pool[s] > 0).map((s) => [s, x.pool[s]]))
      if (count(pool) && count(pool) <= MOST) return { pool, mod: Number.isInteger(x.mod) ? Math.max(-99, Math.min(99, x.mod)) : 0 }
    } catch { /* nothing kept, or not allowed to look */ }
    return { pool: { 20: 1 }, mod: 0 }
  }
  const start = last()
  let open = $state(false)
  let pool = $state.raw<Pool>(start.pool)
  let mod = $state(start.mod)
  let edge = $state(0)
  let used = $state(true) // the dice shown were rolled already, so choosing one starts over
  let modUsed = true
  let dice = $state.raw<(Die & { shown: number; from: string })[]>([])
  let turn = $state(0)
  let rolling = $state(false)
  let said = $state.raw<{ total: number; detail: string }>()
  let hint = $state('')
  let timers: ReturnType<typeof setTimeout>[] = []
  let opener = $state<HTMLButtonElement>()
  let go = $state<HTMLButtonElement>()

  const stop = () => { timers.forEach(clearInterval); timers = [] }
  onDestroy(stop)

  async function toggle(next: boolean) {
    open = next
    if (!next) edge = 0 // easy to forget, and then the next roll is wrong
    await tick()
    ;(next ? go : opener)?.focus({ preventScroll: true })
  }
  function add(s: number) {
    if (used) { pool = {}; edge = 0; if (modUsed) mod = 0; used = false }
    if (count(pool) >= MOST) { hint = `${MOST} dice is the most at once`; said = undefined; return }
    pool = { ...pool, [s]: (pool[s] ?? 0) + 1 }
    if (pool[20] !== 1) edge = 0
    hint = ''
  }
  function change(by: number) { mod = Math.max(-99, Math.min(99, mod + by)); modUsed = false }
  function clear() { stop(); rolling = false; pool = {}; mod = 0; edge = 0; used = false; dice = []; said = undefined; hint = '' }

  function throwThem() {
    if (!count(pool)) { hint = 'Tap a die first'; said = undefined; return }
    stop()
    const rolled = rollAll(pool, edge)
    const [end, still] = [result(rolled, pool, mod), matchMedia('(prefers-reduced-motion: reduce)').matches]
    const toss = () => `--x:${roll(160) - 80}px;--r:${-roll(500) - 200}deg`
    dice = rolled.map((d) => ({ ...d, shown: still ? d.value : roll(d.sides), from: toss() }))
    turn++; used = modUsed = true; hint = ''; said = undefined; rolling = !still
    try { localStorage.setItem(KEY, JSON.stringify({ pool, mod })) } catch { /* only forgets it */ }
    const land = () => { stop(); rolling = false; dice = dice.map((d) => ({ ...d, shown: d.value })); said = end }
    if (still) return land()
    timers = [setInterval(() => (dice = dice.map((d) => ({ ...d, shown: roll(d.sides) }))), 70), setTimeout(land, 560)]
  }

  const shapes: Record<number, string> = { 4: 'M20 3 38 35H2Z', 6: 'M5 5H35V35H5Z', 8: 'M20 2 37 20 20 38 3 20Z', 10: 'M20 2 38 17 20 38 2 17Z', 12: 'M20 2 37 14 31 35H9L3 14Z', 20: 'M20 2 36 11V29L20 38 4 29V11Z', 100: 'M20 2 38 17 20 38 2 17Z' }
</script>

<svelte:window onkeydown={(e) => { if (e.key === 'Escape' && open && !document.querySelector('dialog[open]')) toggle(false) }} />

{#if !away}
  {#if !open}
    <button class="dice-open" aria-label="Dice" bind:this={opener} onclick={() => toggle(true)} {@attach tip('Roll some dice. Only you see them')}>
      <svg viewBox="0 0 40 40" aria-hidden="true"><path d="M20 2 36 11V29L20 38 4 29V11ZM20 10 29 26H11ZM20 2V10M36 11 20 10 4 11 11 26 4 29M36 11 29 26 36 29M11 26 20 38 29 26" /></svg>
    </button>
  {:else}
    <section class="dice" aria-label="Dice">
      <div>
      <header><button type="button" onclick={clear} {@attach tip('Start over with no dice')}>Clear</button><button type="button" onclick={() => toggle(false)}>Close</button></header>
      <div class={{ felt: true, some: dice.length > 8, many: dice.length > 18 }} aria-hidden="true">
        {#key turn}{#each dice as d, i (i)}<svg class={{ die: true, off: d.dropped && !rolling }} style={d.from} viewBox="0 0 40 40"><path d={shapes[d.sides]} class={{ twenty: d.sides === 20 }} /><text x="20" y={d.sides === 4 ? 30 : 26} text-anchor="middle" font-size={d.shown > 99 ? 13 : 16}>{d.shown}</text></svg>{/each}{/key}
      </div>
      <p class="sum" aria-live="polite" aria-atomic="true">{#if said}<b>{said.total}</b> {said.detail}{:else if !rolling}{hint || 'Tap dice to choose them, then roll'}{/if}</p>
      </div>
      <div>
      <div class="pick" role="group" aria-label="Add a die">
        {#each SIDES as s (s)}<button type="button" class={{ has: !!pool[s] }} aria-label="d{s}{pool[s] ? `, ${pool[s]} chosen` : ''}" onclick={() => add(s)}>d{s}{#if pool[s]}<i>{pool[s]}</i>{/if}</button>{/each}
      </div>
      <div class={{ edge: true, none: pool[20] !== 1 }} role="group" aria-label="Advantage">
        {#each [[-1, 'Disadvantage'], [0, 'Normal'], [1, 'Advantage']] as [v, name] (v)}<button type="button" aria-pressed={edge === v} onclick={() => (edge = v as number)}>{name}</button>{/each}
      </div>
      <div class="mod" role="group" aria-label="Modifier">
        <button type="button" aria-label="One less" onclick={() => change(-1)}>−</button><output>{mod ? (mod > 0 ? '+' : '−') + Math.abs(mod) : 'No modifier'}</output><button type="button" aria-label="One more" onclick={() => change(1)}>+</button>
      </div>
      <button type="button" class="go" bind:this={go} onclick={throwThem}>{count(pool) ? `Roll ${say(pool, mod)}` : 'Roll'}</button>
      </div>
    </section>
  {/if}
{/if}

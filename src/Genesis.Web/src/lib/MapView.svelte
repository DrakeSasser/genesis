<script lang="ts">
  import type { BookMap, BookPin, PinSize } from './api'

  let { map, src, selected = $bindable(), names, playing, placing = false, quiet, placed }: {
    map: BookMap; src: (file: string) => string; /** The id of the open pin. */ selected?: string; names: boolean; playing: boolean
    /** For the DM: the next click picks a spot. */ placing?: boolean; /** Pins players can't see are drawn differently. */ quiet?: (p: BookPin) => boolean; placed?: (at: { x: number; y: number }) => void
  } = $props()

  // Where the view is: how far in, and which spot of the map is in the middle. Everything on screen is worked out from these.
  let zoom = $state(1)
  let middle = $state({ x: 0.5, y: 0.5 })
  let w = $state(0)
  let h = $state(0)
  let stage: HTMLElement
  let video = $state<HTMLVideoElement>()

  const fits = $derived(w && h ? Math.min(w / map.width, h / map.height) : 0)
  const most = $derived(Math.max(4, 3 / (fits || 1))) // until one dot of the picture is three on the screen
  const across = $derived(map.width * fits * zoom)
  const down = $derived(map.height * fits * zoom)
  const keep = (at: number, size: number, room: number) => (size <= room ? 0.5 : Math.min(1 - room / 2 / size, Math.max(room / 2 / size, at)))
  const left = $derived(w / 2 - keep(middle.x, across, w) * across)
  const top = $derived(h / 2 - keep(middle.y, down, h) * down)
  const isVideo = $derived(/\.(mp4|webm)$/.test(map.file))
  const sizes: Record<PinSize, number> = { small: 26, medium: 36, large: 50 }

  const spot = (px: number, py: number) => ({ x: (px - left) / across, y: (py - top) / down })
  function zoomAt(to: number, px = w / 2, py = h / 2) {
    const under = spot(px, py)
    zoom = Math.min(most, Math.max(1, to))
    look({ x: under.x - (px - w / 2) / across, y: under.y - (py - h / 2) / down })
  }
  /** Before the page has been laid out there is nothing to keep within, so the spot is used as it is. */
  function look(at: { x: number; y: number }) { middle = across ? { x: keep(at.x, across, w), y: keep(at.y, down, h) } : { x: at.x, y: at.y } }
  const slide = (dx: number, dy: number) => look({ x: middle.x - dx / across, y: middle.y - dy / down })

  export const zoomBy = (by: number) => zoomAt(zoom * by)
  export function fit() { zoom = 1; middle = { x: 0.5, y: 0.5 } }
  /** Brings a spot to the middle, close enough to see what is around it. */
  export function goTo(at: { x: number; y: number }) { zoom = Math.max(zoom, Math.min(most, 2.5)); look(at) }
  export const placeHere = () => place(w / 2, h / 2)
  export const atFit = () => zoom === 1
  export const focus = () => stage.focus({ preventScroll: true })

  function place(px: number, py: number) {
    const at = spot(px, py)
    if (at.x >= 0 && at.x <= 1 && at.y >= 0 && at.y <= 1) placed?.(at)
  }

  const fingers = new Map<number, { x: number; y: number }>()
  let moved = false // so letting go after a drag doesn't open a pin
  const local = (e: PointerEvent | WheelEvent | MouseEvent) => { const r = stage.getBoundingClientRect(); return { x: e.clientX - r.left, y: e.clientY - r.top } }
  function press(e: PointerEvent) {
    if (e.button) return
    if (e.isPrimary) { fingers.clear(); moved = false } // in case letting go was missed, such as outside the window
    fingers.set(e.pointerId, local(e))
  }
  function drag(e: PointerEvent) {
    const was = fingers.get(e.pointerId)
    if (!was) return
    if (e.pointerType === 'mouse' && !e.buttons) return lift(e)
    const now = local(e)
    if (!moved && Math.hypot(now.x - was.x, now.y - was.y) < 5 && fingers.size === 1) return
    if (!moved) { moved = true; for (const id of fingers.keys()) stage.setPointerCapture(id) }
    const other = [...fingers].find(([id]) => id !== e.pointerId)?.[1]
    if (other) {
      const gap = (a: { x: number; y: number }) => Math.max(10, Math.hypot(a.x - other.x, a.y - other.y))
      zoomAt((zoom * gap(now)) / gap(was), (now.x + other.x) / 2, (now.y + other.y) / 2)
      slide((now.x - was.x) / 2, (now.y - was.y) / 2)
    } else slide(now.x - was.x, now.y - was.y)
    fingers.set(e.pointerId, now)
  }
  function lift(e: PointerEvent) {
    fingers.delete(e.pointerId)
    if (!fingers.size) setTimeout(() => (moved = false)) // the click that follows a drag comes first, if there is one
  }
  function click(e: MouseEvent) {
    if (moved) { e.stopPropagation(); e.preventDefault(); moved = false; return }
    if (!placing) return
    e.stopPropagation()
    const p = local(e)
    place(p.x, p.y)
  }
  function key(e: KeyboardEvent) {
    if (e.target !== stage || e.ctrlKey || e.metaKey || e.altKey) return
    const step = 80
    const act = {
      ArrowLeft: () => slide(step, 0), ArrowRight: () => slide(-step, 0), ArrowUp: () => slide(0, step), ArrowDown: () => slide(0, -step),
      '+': () => zoomBy(1.4), '=': () => zoomBy(1.4), '-': () => zoomBy(1 / 1.4), '0': fit, Enter: placing ? placeHere : undefined,
    }[e.key]
    if (!act) return
    e.preventDefault()
    act()
  }
  /** Listens directly, because the page would otherwise scroll as well. */
  function wheel(el: HTMLElement) {
    const on = (e: WheelEvent) => { e.preventDefault(); const p = local(e); zoomAt(zoom * Math.exp(-e.deltaY * (e.deltaMode ? 0.05 : e.ctrlKey ? 0.01 : 0.0018)), p.x, p.y) }
    el.addEventListener('wheel', on, { passive: false })
    return () => el.removeEventListener('wheel', on)
  }
  /** Tabbing to a pin that is out of view brings it in. */
  function seen(p: BookPin) {
    const [x, y] = [left + p.x * across, top + p.y * down]
    if (x < 20 || y < 40 || x > w - 20 || y > h - 10) look(p)
  }

  $effect(() => { if (video) { if (playing) video.play().catch(() => {}); else video.pause() } })
</script>

<!-- The map can take focus so the arrow keys work on it. Every pin on it is a real button, and all of them are in the list beside it. -->
<!-- svelte-ignore a11y_no_noninteractive_tabindex, a11y_no_noninteractive_element_interactions -->
<div class={{ stage: true, mapstage: true, placing }} role="group" aria-label="{map.name}. Arrow keys move the map, plus and minus zoom, 0 shows all of it.{placing ? ' Enter puts it under the crosshair.' : ''}" tabindex="0"
  bind:this={stage} bind:clientWidth={w} bind:clientHeight={h} onpointerdown={press} onpointermove={drag} onpointerup={lift} onpointercancel={lift} onclickcapture={click} onkeydown={key}
  ondblclick={(e) => { if (!placing && !(e.target as Element).closest('button')) { const p = local(e); zoomAt(zoom * 2, p.x, p.y) } }} {@attach wheel}>
  <div class="picture" style:width="{map.width}px" style:height="{map.height}px" style:transform="translate({left}px,{top}px) scale({fits * zoom})">
    {#if isVideo}<!-- svelte-ignore a11y_media_has_caption --><video bind:this={video} src={src(map.file)} poster={map.still ? src(map.still) : undefined} muted loop playsinline preload="auto"></video>
    {:else}<img src={src(!playing && map.still ? map.still : map.file)} alt="" draggable="false" />{/if}
  </div>
  {#if fits}
    {#each map.pins as p (p.id)}
      <button type="button" class={{ pin: true, on: p.id === selected, quiet: quiet?.(p) }} style:left="{left + p.x * across}px" style:top="{top + p.y * down}px" style:--pin={p.color} style:--size="{sizes[p.size]}px"
        aria-label="{p.name}{quiet?.(p) ? ', hidden from players' : ''}" aria-pressed={p.id === selected} onfocus={() => seen(p)} onclick={() => (selected = p.id === selected ? undefined : p.id)}>
        <svg viewBox="0 0 24 30" aria-hidden="true"><path class="edge" d="M12 29C7 21 2 17 2 11a10 10 0 0 1 20 0c0 6-5 10-10 18z" /><circle cx="12" cy="11" r="3.6" /></svg>
        <span class={{ tag: true, shown: names }}>{p.name}</span>
      </button>
    {/each}
    {#each map.markers as m (m.group)}
      <div class="here" style:left="{left + m.x * across}px" style:top="{top + m.y * down}px"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 3l2.6 5.6 6.1.7-4.5 4.2 1.2 6L12 16.5 6.600 19.500l1.200-6L3.300 9.300l6.100-.7z" /></svg><b>{m.name}</b></div>
    {/each}
  {/if}
  {#if placing}<div class="cross" aria-hidden="true"></div>{/if}
</div>

import { tick } from 'svelte'

const barBottom = () => document.querySelector('.bar')?.getBoundingClientRect().bottom ?? 0

/** The article at the top of the screen and its chapter. Empty near the top of the page. */
export function place(): string[] {
  const top = barBottom() + 90
  const at = [...document.querySelectorAll<HTMLElement>('main article, main section')].filter((e) => { const r = e.getBoundingClientRect(); return r.top < top && r.bottom > top - 90 }).pop()
  return scrollY > 200 && at ? [at.id, at.closest('section')?.id ?? ''].filter(Boolean) : []
}

/** The exact paragraph or heading at the top of the screen. */
function line(): Element | undefined {
  const bar = barBottom()
  return scrollY > 200 ? [...document.querySelectorAll('main :is(h2,h3,h4,h5,p,li,dl)')].filter((e) => { const r = e.getBoundingClientRect(); return r.top < bar + 90 && r.bottom > bar }).pop() : undefined
}

/**
 * Remembers where that is now. Call the result once the page has changed to go back there.
 * When only the layout changes, `exact` holds on to the same paragraph instead of the start of its article,
 * or to the element given, such as the button that was just clicked.
 */
export function hold(exact: boolean | Element = false) {
  const at = exact instanceof Element ? exact : exact ? line() : undefined
  const y = at?.getBoundingClientRect().top ?? 0
  const spots = place().map((id) => ({ id, y: document.getElementById(id)?.getBoundingClientRect().top ?? 0 }))
  return async () => {
    await tick()
    if (at?.isConnected) return scrollTo(0, scrollY + at.getBoundingClientRect().top - y)
    for (const s of spots) {
      const e = document.getElementById(s.id)
      if (e) return scrollTo(0, scrollY + e.getBoundingClientRect().top - s.y)
    }
  }
}

/** Tells the stylesheet how tall the top bar is, since it wraps on small screens and with large text. */
export function measureBar(bar: HTMLElement) {
  const set = () => document.documentElement.style.setProperty('--bar', `${bar.offsetHeight}px`)
  const watch = new ResizeObserver(set)
  watch.observe(bar)
  set()
  return () => watch.disconnect()
}

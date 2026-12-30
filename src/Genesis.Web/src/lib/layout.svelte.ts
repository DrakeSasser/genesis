import { SvelteSet } from 'svelte/reactivity'
import { inWorld } from './world.svelte'

/** How wide the contents pane is (as a percentage of its standard width), whether it is hidden, and whether text fills the screen. */
export interface Layout { pane: number; hidden: boolean; lines: 'full' | 'short' }

export const narrowest = 60
export const paneStep = 10
export const standardLayout: Layout = { pane: 100, hidden: false, lines: 'full' }
export const sameLayout = (a: Layout, b: Layout) => a.pane === b.pane && a.hidden === b.hidden && a.lines === b.lines

const KEY = 'genesis-layout'
const CLOSED = 'genesis-closed'
const PANE_REM = 15.625 // the standard width; app.css has the same number

function read(key: string): any {
  try { return JSON.parse(localStorage.getItem(key) ?? '') } catch { return null }
}
function write(key: string, value: unknown) {
  try {
    if (value === null) localStorage.removeItem(key)
    else localStorage.setItem(key, JSON.stringify(value))
  } catch { /* still applies until the page closes */ }
}

const remPx = () => parseFloat(getComputedStyle(document.documentElement).fontSize)
/** The pane never takes more than half the window. */
export const widest = () => Math.max(narrowest, Math.floor((innerWidth / 2 / (PANE_REM * remPx())) * 100))
export const toPercent = (px: number) => Math.round((px / (PANE_REM * remPx())) * 100)

const saved = read(KEY)
export const layout: Layout = $state({
  pane: Number.isFinite(saved?.pane) ? Math.min(1000, Math.max(narrowest, saved.pane)) : standardLayout.pane,
  hidden: saved?.hidden === true,
  lines: saved?.lines === 'short' ? 'short' : 'full',
})

export function applyLayout() {
  const root = document.documentElement
  root.style.setProperty('--pane', String(layout.pane))
  root.dataset.pane = layout.hidden ? 'hidden' : 'shown'
  root.dataset.lines = layout.lines
}

export function setLayout(change: Partial<Layout>, keep = true) {
  if (change.pane !== undefined) change.pane = Math.min(widest(), Math.max(narrowest, change.pane))
  Object.assign(layout, change)
  applyLayout()
  if (keep) write(KEY, sameLayout(layout, standardLayout) ? null : layout)
}

/** Sections the reader has collapsed in the contents pane. New sections start expanded. */
export const closed = new SvelteSet<string>()
export function loadClosed() {
  const list = read(inWorld(CLOSED))
  if (Array.isArray(list)) for (const x of list) if (typeof x === 'string') closed.add(x)
}
export const saveClosed = () => write(inWorld(CLOSED), closed.size ? [...closed] : null)

import type { Attachment } from 'svelte/attachments'

// One shared box. It follows the reader's font, size and colors, which the browser's own hover text can't do.
// It also opens on keyboard focus, closes with Escape, and stays while the mouse is over it.
let box: HTMLElement | undefined
let owner: HTMLElement | undefined
let mouseY: number | undefined
let timer = 0
let key = '' // moving onto a button explains it, but having focus handed back to it, such as after closing a window, doesn't
addEventListener('keydown', (e) => { key = e.key }, true)

function hide(of?: Element) {
  if (of && of !== owner) return
  clearTimeout(timer)
  owner = undefined
  if (box) box.hidden = true
}

function show(el: HTMLElement, text: string, y?: number) {
  if (!box) {
    box = document.createElement('div')
    box.className = 'tip'
    box.setAttribute('aria-hidden', 'true') // every button already has a spoken name
    box.addEventListener('pointerenter', () => clearTimeout(timer))
    box.addEventListener('pointerleave', () => { if (mouseY !== undefined) hide() }) // not when it was opened by keyboard
    addEventListener('keydown', (e) => { if (e.key === 'Escape') hide() })
    addEventListener('scroll', () => place(), { capture: true, passive: true }) // tabbing through a long list scrolls it
  }
  const home = el.closest('dialog') ?? document.body // nothing outside an open dialog can be drawn over it
  if (box.parentElement !== home) home.append(box)
  owner = el
  mouseY = y
  box.textContent = text
  box.hidden = false
  place()
}

function place() {
  if (!box || !owner) return
  const r = owner.getBoundingClientRect()
  if (r.bottom < 0 || r.top > innerHeight) return hide()
  const tall = r.height > 120 // the divider: sit beside it, level with the mouse
  let left = tall ? r.right + 4 : r.left + r.width / 2 - box.offsetWidth / 2
  let top = tall ? (mouseY ?? innerHeight / 2) - box.offsetHeight / 2 : r.bottom + 6
  if (top + box.offsetHeight > innerHeight - 8) top = tall ? innerHeight - box.offsetHeight - 8 : r.top - box.offsetHeight - 6
  left = Math.max(8, Math.min(left, innerWidth - box.offsetWidth - 8))
  box.style.left = `${left}px`
  box.style.top = `${Math.max(8, top)}px`
}

/** Explains a small button on hover or keyboard focus. Give the button an aria-label as well. */
export const tip = (text: string): Attachment<HTMLElement> => (el) => {
  let y: number | undefined
  const on = <K extends keyof HTMLElementEventMap>(type: K, f: (e: HTMLElementEventMap[K]) => void) => el.addEventListener(type, f)
  const wait = (ms: number, f: () => void) => { clearTimeout(timer); timer = window.setTimeout(f, ms) }
  on('pointerenter', (e) => { if (e.pointerType !== 'touch') { y = e.clientY; wait(350, () => show(el, text, y)) } })
  on('pointermove', (e) => { y = e.clientY })
  on('pointerleave', () => wait(120, () => hide(el)))
  on('pointerdown', () => hide())
  on('focus', () => { if (key === 'Tab' && el.matches(':focus-visible')) show(el, text) })
  on('blur', () => hide(el))
  return () => hide(el)
}

/** The same for buttons inside article text, which are plain HTML with a data-tip. Goes on the element around them. */
export const tips: Attachment<HTMLElement> = (root) => {
  const at = (e: Event) => (e.target as Element).closest<HTMLElement>('[data-tip]')
  const on = <K extends keyof HTMLElementEventMap>(type: K, f: (e: HTMLElementEventMap[K]) => void) => root.addEventListener(type, f)
  const wait = (ms: number, f: () => void) => { clearTimeout(timer); timer = window.setTimeout(f, ms) }
  on('pointerover', (e) => { const el = at(e); if (el && e.pointerType !== 'touch') wait(350, () => show(el, el.dataset.tip!, e.clientY)) })
  on('pointerout', (e) => { const el = at(e); if (el && !el.contains(e.relatedTarget as Node)) wait(120, () => hide(el)) })
  on('pointerdown', () => hide())
  on('focusin', (e) => { const el = at(e); if (el?.matches(':focus-visible')) show(el, el.dataset.tip!) })
  on('focusout', (e) => { const el = at(e); if (el) hide(el) })
}

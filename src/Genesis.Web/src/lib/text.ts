export interface TextStyle { font: string; size: number }

interface Font {
  id: string; name: string; note: string
  /** Reading text, buttons and labels, and headings. */
  text: string; ui: string; head: string; headWeight: number
  /** Evens out how large each font looks at the same size. */
  fit: number
}
const one = (id: string, name: string, note: string, family: string, fit: number): Font =>
  ({ id, name, note, text: family, ui: family, head: family, headWeight: 700, fit })

const alegreyaSans = '"Alegreya Sans", system-ui, sans-serif'
export const fonts: Font[] = [
  { id: 'classic', name: 'Classic', note: 'Like a printed rulebook', text: 'Alegreya, Georgia, serif', ui: alegreyaSans, head: 'Federo, Georgia, serif', headWeight: 400, fit: 1 },
  { ...one('clean', 'Clean', 'Simple, no serifs', alegreyaSans, 1.02), head: 'Federo, Georgia, serif', headWeight: 400 },
  one('clear', 'Extra clear', 'Atkinson Hyperlegible, made for low vision', '"Atkinson Hyperlegible Next", system-ui, sans-serif', 0.93),
  one('dyslexic', 'OpenDyslexic', 'Weighted letters that some dyslexic readers prefer', 'OpenDyslexic, system-ui, sans-serif', 0.82),
  one('device', 'Your device', 'The font your phone or computer uses', 'system-ui, sans-serif', 0.93),
]

export const smallest = 80
export const largest = 200
export const step = 10
export const standardText: TextStyle = { font: 'classic', size: 100 }
export const sameText = (a: TextStyle, b: TextStyle) => a.font === b.font && a.size === b.size

const KEY = 'genesis-text'

export function loadText(): TextStyle {
  try {
    const t = JSON.parse(localStorage.getItem(KEY) ?? '')
    return {
      font: fonts.some((f) => f.id === t?.font) ? t.font : standardText.font,
      size: Number.isFinite(t?.size) ? Math.min(largest, Math.max(smallest, Math.round(t.size / step) * step)) : standardText.size,
    }
  } catch { return { ...standardText } }
}

export function saveText(t: TextStyle) {
  try {
    if (sameText(t, standardText)) localStorage.removeItem(KEY)
    else localStorage.setItem(KEY, JSON.stringify(t))
  } catch { /* still applies until the page closes */ }
}

/** Fetches a font before it is used, so the page changes once instead of twice. Gives up waiting on a slow connection. */
export async function loadFont(id: string) {
  const family = fonts.find((f) => f.id === id)?.text.split(',')[0]
  if (!family) return
  const faces = ['400', '700', 'italic 400'].map((style) => document.fonts.load(`${style} 16px ${family}`))
  await Promise.race([Promise.allSettled(faces), new Promise((done) => setTimeout(done, 1500))])
}

/** Every text size in the stylesheet is in rem, so changing the root size scales all of them. The percentage keeps the reader's own browser setting. */
export function applyText(t: TextStyle) {
  const f = fonts.find((x) => x.id === t.font) ?? fonts[0]
  const root = document.documentElement.style
  root.setProperty('--text', f.text)
  root.setProperty('--sans', f.ui)
  root.setProperty('--head', f.head)
  root.setProperty('--headw', String(f.headWeight))
  root.fontSize = `${Math.round(t.size * f.fit * 100) / 100}%`
}

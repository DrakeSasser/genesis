export interface Colors { main: string; second: string }

export const presets: (Colors & { name: string })[] = [
  { name: 'Sunlit', main: '#f7c843', second: '#2b2838' },
  { name: 'Forest', main: '#9cc56f', second: '#1f3a2d' },
  { name: 'Tide', main: '#7cc6d6', second: '#12394a' },
  { name: 'Ember', main: '#e8684a', second: '#3a1f1d' },
  { name: 'Rose', main: '#eba0b4', second: '#4a1f38' },
  { name: 'Stone', main: '#c9c5bc', second: '#2f3336' },
]
export const standard: Colors = { main: presets[0].main, second: presets[0].second }

const KEY = 'genesis-colors'
const isHex = (s: unknown): s is string => typeof s === 'string' && /^#[0-9a-f]{6}$/i.test(s)
export const same = (a: Colors, b: Colors) => a.main.toLowerCase() === b.main.toLowerCase() && a.second.toLowerCase() === b.second.toLowerCase()

/** The choice belongs to whoever is reading, so it stays in their browser. */
export function load(): Colors {
  try {
    const c = JSON.parse(localStorage.getItem(KEY) ?? '')
    if (isHex(c?.main) && isHex(c?.second)) return { main: c.main, second: c.second }
  } catch { /* nothing saved, or storage is off */ }
  return { ...standard }
}

export function save(c: Colors) {
  try {
    if (same(c, standard)) localStorage.removeItem(KEY)
    else localStorage.setItem(KEY, JSON.stringify(c))
  } catch { /* the colors still apply until the page closes */ }
}

type Rgb = [number, number, number]
const rgb = (hex: string): Rgb => [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16)) as Rgb
const hex = (c: number[]) => '#' + c.map((v) => Math.round(v).toString(16).padStart(2, '0')).join('')
const mix = (a: string, b: string, t: number) => { const [x, y] = [rgb(a), rgb(b)]; return hex(x.map((v, i) => v + (y[i] - v) * t)) }

const luminance = (c: string) => {
  const [r, g, b] = rgb(c).map((v) => { v /= 255; return v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4 })
  return 0.2126 * r + 0.7152 * g + 0.0722 * b
}
export const contrast = (a: string, b: string) => {
  const [x, y] = [luminance(a), luminance(b)]
  return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05)
}

/** Near-black or white, whichever reads better on this color. Mid tones need true black to be readable. */
const textOn = (c: string) => ['#17171c', '#ffffff', '#000000'].find((t) => contrast(c, t) >= 4.5)!

/** Moves a color towards another until it stands out enough from what is behind it. */
function until(c: string, towards: string, behind: string, enough: number) {
  for (let t = 0; t < 1; t += 0.04) { const m = mix(c, towards, t); if (contrast(m, behind) >= enough) return m }
  return towards
}

function hsl(c: string): [number, number, number] {
  const [r, g, b] = rgb(c).map((v) => v / 255)
  const [hi, lo] = [Math.max(r, g, b), Math.min(r, g, b)]
  const [l, d] = [(hi + lo) / 2, hi - lo]
  if (!d) return [0, 0, l]
  const h = hi === r ? ((g - b) / d + 6) % 6 : hi === g ? (b - r) / d + 2 : (r - g) / d + 4
  return [h * 60, d / (1 - Math.abs(2 * l - 1)), l]
}
function fromHsl(h: number, s: number, l: number) {
  const f = (n: number) => { const k = (n + h / 30) % 12; return 255 * (l - s * Math.min(l, 1 - l) * Math.max(-1, Math.min(k - 3, 9 - k, 1))) }
  return hex([f(0), f(8), f(4)])
}

/** Every color the page uses, worked out from two. Text always keeps at least 4.5:1 contrast. */
export function palette({ main, second }: Colors, dark: boolean): Record<string, string> {
  const bg = dark ? mix('#17171a', second, 0.12) : '#ffffff'
  const far = dark ? '#ffffff' : '#000000'
  const ink = until(dark ? '#eeeef2' : mix('#1b1b20', second, 0.2), far, bg, 10)
  const deep = until(second, far, bg, 1.4)
  const deepink = textOn(deep)
  const tint = dark ? mix(bg, '#ffffff', 0.07) : mix(bg, second, 0.08)
  const tinted = [second, main].map(hsl).find(([, s]) => s > 0.08)
  const link = tinted ? until(fromHsl(tinted[0], Math.max(0.45, Math.min(tinted[1], 0.7)), dark ? 0.8 : 0.42), far, tint, 4.5) : ink
  return {
    '--bg': bg, '--ink': ink, '--mut': until(mix(bg, ink, 0.66), ink, tint, 4.5), '--line': mix(bg, ink, 0.18), '--tint': tint,
    '--gold': main, '--on': textOn(main),
    '--deep': deep, '--deepink': deepink, '--deeplink': until(main, deepink, deep, 4.5),
    '--link': link,
    // Marks the chosen button when the two colors are too alike to show it.
    '--ring': contrast(main, deep) < 1.6 ? deepink : '#00000000',
  }
}

export function apply(c: Colors) {
  const root = document.documentElement.style
  const [light, dark] = [palette(c, false), palette(c, true)]
  for (const k of Object.keys(light)) {
    if (same(c, standard)) root.removeProperty(k) // the stylesheet has the standard colors
    else root.setProperty(k, `light-dark(${light[k]}, ${dark[k]})`)
  }
}

/** Redraws the cover art in the chosen colors. It is shown as an image, so nothing inside it can run. */
export function recolor(svg: string, c: Colors, dark: boolean) {
  const p = palette(c, dark)
  const [sky, ground] = same(c, standard) ? (dark ? ['#d9a520', '#3b3655'] : [c.main, c.second]) : [p['--gold'], p['--deep']]
  const city = contrast(sky, '#ffffff') < 1.25 ? mix(sky, '#000000', 0.3) : '#ffffff'
  return svg.replaceAll('#fff"', city + '"').replaceAll('#f7c843', sky).replaceAll('#2b2838', ground)
}

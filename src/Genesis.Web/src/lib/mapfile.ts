import { api, type MapPicture } from './api'

// Everything the browser can open works as a map. The browser also makes the copy players get, so Genesis needs no picture library:
// a still map is redrawn flat, which leaves behind hidden layers in a drawing, camera details, and pixels no phone needs.

const largestCopy = 4096
const smallest = 500
const sendable = 25 * 1024 * 1024 // Cloudflare's limit for one file
const keepable = 95 * 1024 * 1024 // GitHub's, less a little

export interface ReadyMap { file: Blob; copy: Blob; still: Blob | null; width: number; height: number; name: string; moving: boolean; /** Things worth knowing before saving. */ notes: string[] }

const projects: Record<string, string> = {
  wonderdraft_map: 'Wonderdraft', dungeondraft_map: 'Dungeondraft', map: "Azgaar's map generator", ccx: 'Campaign Cartographer', fcw: 'Campaign Cartographer',
  psd: 'Photoshop', kra: 'Krita', xcf: 'GIMP', ai: 'Illustrator', procreate: 'Procreate',
}
const cantOpen = ['tif', 'tiff', 'heic', 'heif', 'pdf', 'jxl', 'raw', 'tga', 'avi', 'mkv', 'zip']

const size = (bytes: number) => `${Math.round(bytes / 1024 / 1024)} MB`

export async function openMap(chosen: File): Promise<ReadyMap> {
  const ext = chosen.name.split('.').pop()?.toLowerCase() ?? ''
  const name = chosen.name.replace(/\.[^.]*$/, '').replace(/[_-]+/g, ' ').trim()
  if (projects[ext]) throw new Error(`That's a ${projects[ext]} project file, which only ${projects[ext]} can open. Export it as a picture (PNG, JPG or WebP) and choose that.`)
  if (cantOpen.includes(ext)) throw new Error(`Browsers can't open .${ext} files. Save it as PNG, JPG or WebP${['avi', 'mkv'].includes(ext) ? ', or as MP4 or WebM if it moves' : ''}, and choose that.`)

  let file: Blob = chosen
  const notes: string[] = []
  if (['dd2vtt', 'df2vtt', 'uvtt'].includes(ext)) {
    file = await unpack(chosen)
    notes.push('Genesis took the picture out of this file. Its walls, doors and lights are for virtual tabletops, so they were left out.')
  }
  if (file.size > keepable) throw new Error(`That file is ${size(file.size)}. The limit is 95 MB, so export a smaller one.`)

  const type = file.type || kinds[ext] || ''
  const picture = type.startsWith('video/') ? await openVideo(file) : await openImage(file, type)
  const { source, width, height, drawing, moving } = picture
  const longest = Math.max(width, height)
  if (!drawing && longest < smallest) throw new Error(`That picture is only ${width} by ${height} pixels, which is too small for a map. Export a larger one.`)
  if (!drawing && longest < 1500) notes.push(`It's ${width} by ${height} pixels, so it will look soft when you zoom in. About 4,000 is a good size.`)

  const flat = await draw(source, width, height, Math.min(1, largestCopy / longest))
  picture.done()
  if (moving) {
    const fits = file.size <= sendable
    if (!fits) notes.push(`This moving map is ${size(file.size)}. Cloudflare allows 25 MB for each file, so players will get a still picture of it. You'll still see it move. To send it moving, export a shorter or smaller one.`)
    return { file, copy: fits ? file : flat, still: flat, width, height, name, moving, notes }
  }
  if (longest > largestCopy) notes.push(`Players get a copy that is ${largestCopy.toLocaleString()} pixels across, so phones can open it. You keep the full size.`)
  if (drawing) notes.push('Players get a picture of this drawing, not the drawing itself, so nothing hidden in it is sent.')
  return { file, copy: flat, still: null, width, height, name, moving, notes }
}

export async function sendMap(m: ReadyMap): Promise<MapPicture> {
  const file = await api.mapFile(m.file)
  const still = m.still ? await api.mapFile(m.still) : null
  return { file, copy: m.copy === m.file ? file : m.copy === m.still ? still! : await api.mapFile(m.copy), still, width: m.width, height: m.height }
}

const kinds: Record<string, string> = {
  mp4: 'video/mp4', m4v: 'video/mp4', mov: 'video/mp4', webm: 'video/webm', svg: 'image/svg+xml', gif: 'image/gif', webp: 'image/webp', avif: 'image/avif', png: 'image/png', apng: 'image/png', jpg: 'image/jpeg', jpeg: 'image/jpeg', bmp: 'image/bmp',
}

/** Universal VTT: a text file from a map maker, with the picture inside it. */
async function unpack(f: File): Promise<Blob> {
  try {
    const image: string = JSON.parse(await f.text()).image
    const bytes = Uint8Array.from(atob(image.replace(/^data:.*?,/, '').replace(/\s/g, '')), (c) => c.charCodeAt(0))
    const type = bytes[0] === 0x89 ? 'image/png' : bytes[0] === 0xff ? 'image/jpeg' : 'image/webp'
    return new Blob([bytes], { type })
  } catch { throw new Error("There's no picture inside that file. Export it as a PNG, JPG or WebP instead.") }
}

interface Opened { source: CanvasImageSource; width: number; height: number; /** Made of shapes, so it has no size of its own. */ drawing: boolean; moving: boolean; done: () => void }

async function openImage(file: Blob, type: string): Promise<Opened> {
  const drawing = type === 'image/svg+xml'
  let shape: { width: number; height: number } | undefined
  let shown = file
  if (drawing) {
    // A drawing may not say how big it is, or say something tiny, so it is given the size to be drawn at.
    const svg = new DOMParser().parseFromString(await file.text(), 'image/svg+xml').documentElement
    if (svg.nodeName !== 'svg') throw new Error("That drawing is damaged, so it can't be opened.")
    const box = svg.getAttribute('viewBox')?.trim().split(/[\s,]+/).map(Number)
    const [w, h] = box?.length === 4 && box[2] > 0 && box[3] > 0 ? [box[2], box[3]] : [parseFloat(svg.getAttribute('width') ?? ''), parseFloat(svg.getAttribute('height') ?? '')]
    if (!(w > 0 && h > 0)) throw new Error("That drawing doesn't say how big it is. Give it a viewBox, or export it as PNG.")
    const k = largestCopy / Math.max(w, h)
    shape = { width: Math.round(w * k), height: Math.round(h * k) }
    if (!box) svg.setAttribute('viewBox', `0 0 ${w} ${h}`)
    svg.setAttribute('width', String(shape.width))
    svg.setAttribute('height', String(shape.height))
    shown = new Blob([new XMLSerializer().serializeToString(svg)], { type })
  }
  const url = URL.createObjectURL(shown)
  const img = new Image()
  img.src = url
  try { await img.decode() } catch {
    URL.revokeObjectURL(url)
    throw new Error("Your browser couldn't open that picture. If it's very large, export it at 8,000 pixels or less. Otherwise save it as PNG, JPG or WebP.")
  }
  const { width, height } = shape ?? { width: img.naturalWidth, height: img.naturalHeight }
  return { source: img, width, height, drawing, moving: !drawing && (await moves(file, type)), done: () => URL.revokeObjectURL(url) }
}

/** Whether a picture file has more than one frame. GIF, WebP, PNG and AVIF all can. */
async function moves(file: Blob, type: string) {
  if (!('ImageDecoder' in window)) return type === 'image/gif'
  const Decoder = (window as unknown as { ImageDecoder: new (o: object) => { tracks: { ready: Promise<void>; selectedTrack?: { animated: boolean } }; close(): void } }).ImageDecoder
  try {
    const d = new Decoder({ data: await file.arrayBuffer(), type })
    await d.tracks.ready
    const animated = !!d.tracks.selectedTrack?.animated
    d.close()
    return animated
  } catch { return type === 'image/gif' }
}

async function openVideo(file: Blob): Promise<Opened> {
  const url = URL.createObjectURL(file)
  const v = document.createElement('video')
  v.muted = true
  v.preload = 'auto'
  try {
    await new Promise<void>((ok, no) => { v.onloadeddata = () => ok(); v.onerror = () => no(); setTimeout(no, 30_000); v.src = url })
    await new Promise<void>((ok) => { v.onseeked = () => ok(); setTimeout(ok, 3000); v.currentTime = Math.min(0.1, (v.duration || 1) / 2) }) // the very first frame is often black
    if (!v.videoWidth) throw 0
  } catch {
    URL.revokeObjectURL(url)
    throw new Error("Your browser couldn't play that video. Export it as MP4 (H.264) or WebM.")
  }
  return { source: v, width: v.videoWidth, height: v.videoHeight, drawing: false, moving: true, done: () => URL.revokeObjectURL(url) }
}

async function draw(source: CanvasImageSource, width: number, height: number, scale: number): Promise<Blob> {
  const c = document.createElement('canvas')
  c.width = Math.max(1, Math.round(width * scale))
  c.height = Math.max(1, Math.round(height * scale))
  const g = c.getContext('2d')!
  g.imageSmoothingQuality = 'high'
  g.drawImage(source, 0, 0, c.width, c.height)
  const make = (type: string, quality: number) => new Promise<Blob | null>((done) => c.toBlob(done, type, quality))
  for (const quality of [0.88, 0.75, 0.55]) {
    let b = await make('image/webp', quality)
    if (b && b.type !== 'image/webp') b = await make('image/jpeg', quality) // Safari can't make WebP
    if (b && b.size <= sendable) return b
  }
  throw new Error("Genesis couldn't make a copy of that picture for players. Try a smaller export.")
}

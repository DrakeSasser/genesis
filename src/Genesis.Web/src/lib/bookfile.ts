import type { PDFDocumentProxy, PDFPageProxy } from 'pdfjs-dist'
import { api } from './api'
import { findEntries, textIn, type Area, type FoundEntry, type PageText } from './findentries'

// Reads PDFs with Mozilla's pdf.js. It is only fetched the first time a book is opened, and everything stays on this computer.

async function reader() {
  const [pdf, worker] = await Promise.all([import('pdfjs-dist'), import('pdfjs-dist/build/pdf.worker.min.mjs?url')])
  pdf.GlobalWorkerOptions.workerSrc = worker.default
  return pdf
}
const extras = { standardFontDataUrl: '/pdf/standard_fonts/', wasmUrl: '/pdf/wasm/', iccUrl: '/pdf/iccs/', verbosity: 0 }

async function pageText(page: PDFPageProxy): Promise<PageText> {
  const view = page.getViewport({ scale: 1 })
  const { items } = await page.getTextContent()
  return {
    width: view.width, height: view.height,
    scraps: items.flatMap((i) => {
      if (!('str' in i)) return []
      const [x, y] = view.convertToViewportPoint(i.transform[4], i.transform[5]) as number[]
      return [{ text: i.str, x, y, width: i.width, size: Math.hypot(i.transform[2], i.transform[3]), end: i.hasEOL, font: i.fontName }]
    }),
  }
}

export interface ReadBook { title: string; pages: number; entries: FoundEntry[]; /** No words in it, only pictures of pages. */ scanned: boolean }

export async function readBook(file: File, at: (page: number, of: number) => void): Promise<ReadBook> {
  const pdf = await reader()
  const task = pdf.getDocument({ url: URL.createObjectURL(file), ...extras })
  let doc: PDFDocumentProxy
  try { doc = await task.promise } catch (e) {
    if ((e as Error).name === 'PasswordException') throw new Error('That PDF needs a password. Save a copy without one, and add that.')
    throw new Error("That PDF couldn't be opened. It may be damaged, or not really a PDF.")
  }
  try {
    const pages: PageText[] = []
    for (let n = 1; n <= doc.numPages; n++) {
      at(n, doc.numPages)
      const page = await doc.getPage(n)
      pages.push(await pageText(page))
      page.cleanup()
    }
    const words = pages.reduce((n, p) => n + p.scraps.reduce((k, s) => k + s.text.trim().length, 0), 0)
    const info = (await doc.getMetadata().catch(() => null))?.info as { Title?: string } | undefined
    const named = info?.Title?.trim()
    return {
      title: named && !/untitled|\.(indd|docx?|pdf)$|^microsoft word/i.test(named) ? named : file.name.replace(/\.pdf$/i, '').replace(/[_]+/g, ' ').trim(),
      pages: pages.length, entries: findEntries(pages, await bookmarks(doc)), scanned: words < pages.length * 60,
    }
  } finally { await task.destroy() }
}

async function bookmarks(doc: PDFDocumentProxy) {
  const out: { name: string; page: number }[] = []
  type Mark = Awaited<ReturnType<PDFDocumentProxy['getOutline']>>[number]
  const walk = async (list: Mark[]) => {
    for (const b of list) {
      try {
        const dest = typeof b.dest === 'string' ? await doc.getDestination(b.dest) : b.dest
        if (dest?.[0]) out.push({ name: b.title.trim(), page: typeof dest[0] === 'number' ? dest[0] : await doc.getPageIndex(dest[0]) })
      } catch { /* it points nowhere */ }
      if (b.items?.length) await walk(b.items)
    }
  }
  await walk((await doc.getOutline().catch(() => null)) ?? [])
  return out
}

// ---- showing a book that has been added

const open = new Map<string, Promise<PDFDocumentProxy>>()
function book(id: string) {
  let doc = open.get(id)
  if (!doc) {
    doc = reader().then((pdf) => pdf.getDocument({ url: `/api/references/${id}/file`, ...extras }).promise)
    doc.catch(() => open.delete(id))
    open.set(id, doc)
  }
  return doc
}
export function forget(id: string) { open.get(id)?.then((d) => d.loadingTask.destroy(), () => {}); open.delete(id) }

/** How big part of a page is, in the book's own points. */
export async function sizeOf(id: string, area: Area) {
  const view = (await (await book(id)).getPage(area.page + 1)).getViewport({ scale: 1 })
  return { width: view.width * area.w, height: view.height * area.h }
}

/** Draws part of a page on a new canvas this many dots wide. */
function paint(page: PDFPageProxy, area: Area, dots: number) {
  const one = page.getViewport({ scale: 1 })
  const scale = dots / (one.width * area.w)
  const paper = document.createElement('canvas')
  paper.width = Math.round(one.width * area.w * scale)
  paper.height = Math.round(one.height * area.h * scale)
  return { paper, task: page.render({ canvas: paper, viewport: page.getViewport({ scale, offsetX: -area.x * one.width * scale, offsetY: -area.y * one.height * scale }) }) }
}

/** Part of a page as a picture, for players. Sharp enough to zoom in on a phone. */
async function picture(id: string, area: Area) {
  const page = await (await book(id)).getPage(area.page + 1)
  const { paper, task } = paint(page, area, Math.min(1600, page.getViewport({ scale: 1 }).width * area.w * 3))
  await task.promise
  return new Promise<Blob>((done, failed) => paper.toBlob((b) => (b?.type === 'image/webp' ? done(b) : failed(new Error("This browser can't make the pictures. Use Chrome or Edge."))), 'image/webp', 0.85))
}

let drawing: Promise<number> | undefined
/** Makes the pictures of linked entries that players may open. One that fails is left out, and players see its source instead. */
export function drawShared() {
  return (drawing ??= (async () => {
    let made = 0
    for (const e of await api.undrawn()) {
      try { for (const [n, a] of e.areas.entries()) await api.keepPicture(e.key, n, await picture(e.book, a)); made++ } catch (x) { console.warn('Not drawn for players:', x) }
    }
    return made
  })().catch(() => 0).finally(() => (drawing = undefined)))
}

/** Draws part of a page. Returns a way to stop. */
export function draw(canvas: HTMLCanvasElement, id: string, area: Area, width: number, failed: (e: Error) => void, done: () => void) {
  let stop = () => {}
  let on = true
  ;(async () => {
    const page = await (await book(id)).getPage(area.page + 1)
    if (!on) return
    const { paper, task } = paint(page, area, width * Math.min(3, devicePixelRatio || 1)) // drawn out of sight, so a redraw doesn't flash
    stop = () => task.cancel()
    await task.promise
    if (!on) return
    canvas.width = paper.width
    canvas.height = paper.height
    canvas.getContext('2d')!.drawImage(paper, 0, 0)
    done()
  })().catch((e: Error) => { if (on && e.name !== 'RenderingCancelledException') failed(e) })
  return () => { on = false; stop() }
}

/** The words in part of a page, for an entry the DM marks out by hand. */
export async function wordsIn(id: string, area: Area) {
  return textIn(await pageText(await (await book(id)).getPage(area.page + 1)), area)
}

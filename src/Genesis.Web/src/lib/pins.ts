import type { BookMap, BookPin } from './api'

/** The pins about each article, by the article's anchor. */
export function pinsByArticle(maps: BookMap[]) {
  const all = new Map<string, { map: BookMap; pin: BookPin }[]>()
  for (const map of maps) for (const pin of map.pins) if (pin.anchor) all.set(pin.anchor, [...(all.get(pin.anchor) ?? []), { map, pin }])
  return all
}

/** Where a link to a map or a pin goes, or undefined for any other link. */
export function mapLink(href: string | null | undefined, maps: BookMap[]) {
  if (href?.startsWith('#map-')) return { map: href.slice(5) }
  if (href?.startsWith('#pin-')) { const pin = href.slice(5); return { map: maps.find((m) => m.pins.some((p) => p.id === pin))?.id, pin } }
}

import { ruleLink, rules } from './rules.svelte'

/** One link to the DM's books or to the free rules, in a text the DM is writing. */
export interface BookLink { /** "ref", or for the rules "rule" or a kind of thing. */ kind: string; name: string; words: string; /** Players can see where it's from, or open it. */ show: boolean }

const LINK = /\[\[(ref|rule|condition|spell|class|species|feat|background|gear|item|monster|feature):([^\]|]+)(?:\|([^\]]+))?\]\]/g

/** With no words of its own, a link shows the name, so there's nothing to give away. Creatures and items are still up to the DM. */
const shownPlain = (kind: string, name: string) => { if (kind === 'ref') return true; const r = rules.find(`${kind}:${name}`)[0]; return !!r && rules.opens(r.kind) }
const wordsOf = (kind: string, name: string) => (kind === 'ref' ? name : name.replace(/\s*@\d+$/, '').replace(/-/g, ' '))

function read(kind: string, name: string, rest?: string): BookLink {
  name = name.trim()
  if (!rest?.trim()) return { kind, name, words: wordsOf(kind, name), show: shownPlain(kind, name) }
  const m = /^([^]*\S[^]*)\|\s*show\s*$/i.exec(rest)
  return m ? { kind, name, words: m[1].trim(), show: true } : { kind, name, words: rest.trim(), show: false }
}
const write = ({ kind, name, words, show }: BookLink) => `[[${kind}:${name}${words === wordsOf(kind, name) && show === shownPlain(kind, name) ? '' : `|${words}${show ? '|show' : ''}`}]]`

export const isRule = (l: BookLink) => ruleLink.test(l.kind + ':')
export const linksIn = (text: string) => [...text.matchAll(LINK)].map((m) => read(m[1], m[2], m[3]))
/** The same text, with one link opened to players or kept from them. */
export function setShown(text: string, which: number, show: boolean) {
  let n = 0
  return text.replace(LINK, (all, kind: string, name: string, rest?: string) => (n++ === which ? write({ ...read(kind, name, rest), show }) : all))
}

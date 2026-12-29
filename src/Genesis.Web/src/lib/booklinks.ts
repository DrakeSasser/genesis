/** One [[ref:…]] link in a text the DM is writing. */
export interface BookLink { name: string; words: string; /** Players can see where it's from. */ show: boolean }

const LINK = /\[\[ref:([^\]|]+)(?:\|([^\]]+))?\]\]/g

function read(name: string, rest?: string): BookLink {
  name = name.trim()
  if (!rest?.trim()) return { name, words: name, show: true } // the words are the name, so there's nothing to give away
  const m = /^([^]*\S[^]*)\|\s*show\s*$/i.exec(rest)
  return m ? { name, words: m[1].trim(), show: true } : { name, words: rest.trim(), show: false }
}
const write = ({ name, words, show }: BookLink) => `[[ref:${name}${words === name && show ? '' : `|${words}${show ? '|show' : ''}`}]]`

export const linksIn = (text: string) => [...text.matchAll(LINK)].map((m) => read(m[1], m[2]))
/** The same text, with one link showing its source to players or keeping it from them. */
export function setShown(text: string, which: number, show: boolean) {
  let n = 0
  return text.replace(LINK, (all, name: string, rest?: string) => (n++ === which ? write({ ...read(name, rest), show }) : all))
}

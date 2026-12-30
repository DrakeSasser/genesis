/** "Ismark's", and "The Regulars'", for a name the DM chose. */
export const whose = (name: string) => name + (/s$/i.test(name) ? "'" : "'s")

/** The words of two texts, marked where they differ, for showing them side by side. */
export interface Piece { text: string; changed: boolean }

export function compareWords(a: string, b: string): [Piece[], Piece[]] {
  const [x, y] = [a, b].map((t) => t.match(/\s+|[^\s]+/g) ?? [])
  if (x.length * y.length > 1_000_000) return [[{ text: a, changed: true }], [{ text: b, changed: true }]]
  const n: Uint16Array[] = Array.from({ length: x.length + 1 }, () => new Uint16Array(y.length + 1))
  for (let i = x.length - 1; i >= 0; i--) for (let j = y.length - 1; j >= 0; j--) n[i][j] = x[i] === y[j] ? n[i + 1][j + 1] + 1 : Math.max(n[i + 1][j], n[i][j + 1])
  const [left, right]: [Piece[], Piece[]] = [[], []]
  const put = (to: Piece[], text: string, changed: boolean) => { const last = to[to.length - 1]; if (last?.changed === changed) last.text += text; else to.push({ text, changed }) }
  let [i, j] = [0, 0]
  while (i < x.length || j < y.length) {
    if (i < x.length && j < y.length && x[i] === y[j]) { put(left, x[i++], false); put(right, y[j++], false) }
    else if (j >= y.length || (i < x.length && n[i + 1][j] >= n[i][j + 1])) put(left, x[i++], true)
    else put(right, y[j++], true)
  }
  return [whole(left), whole(right)]
}

/** A space between two changed words is marked with them, so a changed phrase reads as one. */
function whole(pieces: Piece[]): Piece[] {
  const result: Piece[] = []
  pieces.forEach((p, i) => {
    const changed = p.changed || (!p.text.trim() && !!pieces[i - 1]?.changed && !!pieces[i + 1]?.changed)
    const last = result[result.length - 1]
    if (last?.changed === changed) last.text += p.text
    else result.push({ text: p.text, changed })
  })
  return result
}

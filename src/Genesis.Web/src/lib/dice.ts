/** The dice tray's sums. Rolls stay in the page: they aren't saved or sent to anyone. */
export const SIDES = [4, 6, 8, 10, 12, 20, 100]
export const MOST = 40 // dice in one roll

/** How many of each die, by its sides. */
export type Pool = Record<number, number>
export interface Die { sides: number; value: number; /** The one that doesn't count, with advantage or disadvantage. */ dropped?: boolean }

/** Every side is equally likely: numbers that would favor the low ones are drawn again. */
export function roll(sides: number): number {
  const fair = Math.floor(2 ** 32 / sides) * sides
  const n = new Uint32Array(1)
  do crypto.getRandomValues(n); while (n[0] >= fair)
  return (n[0] % sides) + 1
}

export const count = (pool: Pool) => SIDES.reduce((n, s) => n + (pool[s] ?? 0), 0)

/** @param edge 1 for advantage, -1 for disadvantage. It only means something for a single d20. */
export function rollAll(pool: Pool, edge = 0): Die[] {
  const dice: Die[] = SIDES.flatMap((sides) => Array.from({ length: pool[sides] ?? 0 }, () => ({ sides, value: roll(sides) })))
  const one = dice.find((d) => d.sides === 20)
  if (edge && one && pool[20] === 1) {
    const other: Die = { sides: 20, value: roll(20) }
    dice.splice(dice.indexOf(one) + 1, 0, other)
    ;((edge > 0 ? other.value > one.value : other.value < one.value) ? one : other).dropped = true
  }
  return dice
}

const plus = (n: number) => (n ? (n > 0 ? ' + ' : ' − ') + Math.abs(n) : '')
/** "8d6 + 3" */
export const say = (pool: Pool, mod: number) => SIDES.filter((s) => pool[s]).map((s) => `${pool[s] > 1 ? pool[s] : ''}d${s}`).join(' + ') + plus(mod)

export function result(dice: Die[], pool: Pool, mod: number): { total: number; detail: string } {
  const kept = dice.filter((d) => !d.dropped)
  const lost = dice.find((d) => d.dropped)
  const d20 = kept.filter((d) => d.sides === 20)
  const natural = d20.length === 1 && (d20[0].value === 20 || d20[0].value === 1) ? `Natural ${d20[0].value}. ` : ''
  const sum = kept.length > 10 ? say(pool, mod) : kept.length > 1 || mod ? kept.map((d) => d.value).join(' + ') + plus(mod) : ''
  return { total: kept.reduce((n, d) => n + d.value, mod), detail: natural + (lost ? `Kept ${d20[0].value}, not ${lost.value}. ` : '') + sum }
}

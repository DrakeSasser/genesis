/** `site` is true once players have its page, so it can't simply be put away again. */
export interface WorldInfo { id: string; title: string; folder: string; articles: number; playerPage: boolean; site: boolean }

/** The world on this page. For the DM only: a player's page never sets it, and has just the one. */
export const world = $state({
  id: '',
  all: [] as WorldInfo[],
  /** Whether players have a page of their own. If not, nothing here talks about publishing. */
  playerPage: true,
  /** Set when Genesis has another world open, so this page can't be used any more. */
  moved: '',
})

export function setWorlds({ open, worlds }: { open: string; worlds: WorldInfo[] }) {
  world.id = open
  world.all = worlds
  world.playerPage = worlds.find((w) => w.id === open)?.playerPage ?? true
}

/** Where the browser remembers something that only makes sense in one world. The main world's names are the ones from before there were others. */
export const inWorld = (key: string) => (world.id && world.id !== 'world' ? `${key}:${world.id}` : key)

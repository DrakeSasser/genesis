# Genesis: Spec

Living documentation for people and AI assistants. **Part 1 is what exists today. Part 2 is what is agreed and coming next. Part 3 is older ideas that are not built.** Nothing in Parts 2 and 3 should be read as working.

Last checked against the code: 29 December 2026. Examples use the invented sample world, never the real one.

**Keeping this true:** change this file in the same piece of work as the code. When something from Part 2 is built, rewrite it as fact in Part 1 and add its decisions to section 10. A check in `tests/Genesis.Tests` fails if a source file isn't listed in section 3.

# Part 1: What exists

## 1. What this is

A personal app for writing a D&D campaign book: a setting, its people and factions, homebrew, and a plot. It is written once and run for several groups, who each see only what they have learned.

**Write small, read whole.** Each article is short and edited alone. The book is compiled from the articles and is never edited directly, so there is no second copy to keep in step.

| | DM | Player |
|---|---|---|
| What it is | The app, running on the DM's computer | A website made for one group. Its book is read-only |
| Way in | `http://localhost:5210`, on that computer only. No login | That group's private link, on any device |
| Holds | The whole world, read live from files | Only what that group has learned |
| Can do | Write, reveal, publish, comment, fill in to-dos, manage groups | Read, search, comment, change display settings, see Recently learned |

There are no accounts or roles. The two are separate programs with separate data.

### Rules that settle arguments

1. Creating an article needs a name and a type. Nothing else is ever required.
2. Every world has the same built-in article types, so code may go by them. The DM can add others, which only sort their notes: nothing may depend on one of those.
3. DM-only text is removed before a player file is written. Hiding it in the browser does not count.
4. When visibility is unclear, or a marker is broken, treat the text as DM-only.
5. The files in `world/` are the only copy that matters. Everything else can be rebuilt.
6. What one group has learned never appears in another group's files.
7. The DM sees exactly what will change before it changes, for anything sent to players or done in several places at once.

## 2. Features

| Feature | How it works | Section |
|---|---|---|
| Worlds | Several books on one computer, one open at a time. They share the DM's PDFs and the rules. New ones have no player page | 4a |
| Build, Play and Settings | The DM's page has two modes with their own buttons, and a settings window | 6 |
| Book | Every article in outline order, laid out like a printed module | 6 |
| Editor | Side by side with the book. Refuses to overwrite a newer version of a file | 6 |
| Outline | Plain text that sets the order, nesting and chapters | 4 |
| Chapter intros and outros | Optional text around a chapter | 4 |
| Search | In the browser, over the text that reader can see. Ignores accents, apostrophes and punctuation | 6 |
| To-dos | Every gap in one list. Exact matches can be filled in together | 6 |
| Groups | Several player groups, each with its own knowledge and link | 5 |
| Group versions | A group can change, add, drop and reorder anything: articles, chapters, story beats, maps and pins. Only the differences are stored, and the rest follows the base | 5a |
| Group page | Where a group is, the DM's notes, what it has done, and what is different for it, next to the base | 5a |
| Deleting | Lists the groups that have their own version or know it, and lets them keep it | 5a |
| Dice | A tray for anyone short of a die, on the player page and in Play. Rolls stay on that screen | 7d |
| Reveal | Shows a group an article or one DM-only block, after showing the exact text. Can be taken back | 5 |
| Maps | Pictures or moving maps with zoom, pins, notes, and a marker for each group. A pin's note also shows in its article | 7a |
| References | The DM's own PDFs, searchable, with links from articles that open the entry. Players see which book something is from, if the DM lets them. They can open linked entries only from books marked shareable | 7b |
| The free rules | The 2014 and 2024 rules, built in for the DM and players, with a side-by-side comparison | 7c |
| Story beats | A page of the moments when the party learns something, what each reveals, and how far each group has got | 7 |
| Publish | Sends all edits, after listing what each group will newly see | 8 |
| Live updates | Uploads to Cloudflare Pages by itself. Open player pages update within about half a minute | 8 |
| Recently learned | A player's last five reveals, and a notice when something new arrives | 5 |
| Who can see it | Checkboxes for all players or single groups, when creating or editing an article | 5 |
| Player view | The real player page for any group, as it is now or after publishing, at computer or phone size | 8 |
| Comments | On any text or article, by the DM and players, for everyone or only the DM | 8 |
| Help | How to use it. Players get their half, and the DM gets both | 9 |
| Display settings | Text size, font, line length, contents width and colors, per browser | 9 |
| Contents pane | Collapsible, resizable and hideable | 9 |
| World Anvil import | `tools/worldanvil_import.py`, a one-time conversion | 14.4 |

## 3. How it is built

.NET 10 and ASP.NET Core serve a Svelte page. No database and no third-party NuGet packages. The front end is built ahead of time into `src/Genesis.Api/wwwroot` (DM) and `src/Genesis.Api/player` (players), so running the app needs only .NET. Those folders are not in git. Each build leaves a fingerprint of its source in `wwwroot/built.txt`, and when Genesis starts and finds the source has changed, such as after a pull, it builds again (`FrontEnd.cs`). If that fails, it opens with the pages it has.

Text always moves in this order: **files, then the filter, then assembly, then the page.** Links, search, counts and headings are made from filtered text, so they can't reveal what the filter removed.

### Genesis.Core: rules and files, with no web code

| File | Job |
|---|---|
| `Article.cs` | One markdown file: fields at the top, then text |
| `Blocks.cs` | Splits text on its `:::` fences |
| `Reading.cs` | `Reader` (the DM or a group) and `ReadingFilter`, the only code that can make a `ReadableArticle` |
| `World.cs` | Everything in the world folder at one moment. `World.For(group)` is the same with that group's changes on top |
| `Merge.cs` | Combines a group's version of an article with later changes to the base, one paragraph at a time |
| `Versions.cs`, `VersionedThings.cs` | Parts of `WorldStore`: save, settle, move and delete what is different for a group. The second is for everything that isn't an article |
| `Things.cs` | Writes maps, pins, story beats and chapters as small articles, and reads them back, so versions of them work the same way |
| `OutlineVersion.cs` | The order of a group's book as the few lines that moved |
| `GroupPage.cs` | Gathers a group's page, and keeps the notes on it |
| `Outline.cs` | Reads and edits the outline text |
| `BookBuilder.cs` | Assembles a book from readable articles, smooths the joins, and checks for secret names |
| `Worlds.cs` | The list of worlds, making one, and which is open. Also a world's title, and whether it has a player page |
| `Types.cs` | The list of article types, and changing it. Part of `WorldStore` |
| `WorldStore.cs` | The only code that reads and writes `world/`. `Groups.cs`, `Snapshot.cs` and parts of `Beats.cs`, `Comments.cs` and `Todos.cs` are more of the same class |
| `Groups.cs` | Player groups and what each has learned |
| `Snapshot.cs` | The copy of the world as last published |
| `Revealer.cs` | Previews, makes and takes back reveals |
| `Publisher.cs` | Writes the player site |
| `Comments.cs` | Comments: the DM's own, the copy of players', and which groups can read the text one is on |
| `Beats.cs` | Story beats: what each reveals, and how far each group has got |
| `Maps.cs` | Maps, pins and markers, who may see them, and keeping uploaded files |
| `References.cs` | The DM's books and what was found in them. `WorldStore` and `Publisher` only get it as `ISources`, on purpose |
| `Sources.cs` | `ISources`, which is all the player site can ask about the books, and reading `[[ref:…]]` links |
| `Rules.cs` | The free rules: finding one by name, and the files that pages fetch. Players' files leave out kinds that are off |
| `Marks.cs` | Takes styles, sizes and web links out of text that is quoted in plain words |
| `Todos.cs` | Finds, fills in and restores `{todo}` markers, and works out what an edit replaced |

### Genesis.Api: the local server

| File | Job |
|---|---|
| `Program.cs` | All the endpoints, under `/api` |
| `FrontEnd.cs` | Rebuilds the pages at startup when their source has changed |
| `LiveSite.cs` | Uploads the player site in the background, with retries. Makes the comment database and adds the comment service |
| `CommentLink.cs` | Talks to the comment service, and checks what the DM sends |

### Genesis.Web: the pages

| File | Job |
|---|---|
| `App.svelte`, `main.ts` | The DM's page |
| `Player.svelte`, `player.ts` | The player's page. A separate build, with no editing or reveal code in it |
| `BookView.svelte`, `Blocks.svelte`, `Cover.svelte`, `Contents.svelte`, `SearchBox.svelte`, `Recent.svelte` | Parts of the book, shared by both pages |
| `Editor.svelte`, `TextBox.svelte` | Writing, with link suggestions |
| `FormatBar.svelte`, `format.ts` | The buttons for styles, sizes, lists and web links, and what each does to the text |
| `marks.ts` | Shows underline, sizes and web links. Shared with the comment service, which has to ignore sizes |
| `NewArticle.svelte`, `DeleteArticle.svelte` | The windows for starting and deleting an article |
| `Dice.svelte`, `dice.ts` | The dice tray, and its sums |
| `GroupPage.svelte`, `VersionPage.svelte`, `words.ts` | The page about one group, the list of what is different on it, and marking the words that differ |
| `VersionChip.svelte` | The small buttons that say something is a group's own version |
| `RevealPanel.svelte`, `PublishPanel.svelte` | Reveal, and the Publish window |
| `SettingsWindow.svelte`, `WorldSettings.svelte`, `GroupSettings.svelte`, `TypeSettings.svelte`, `SiteSettings.svelte` | Settings: worlds, groups and their links, article types, Cloudflare and comments |
| `Window.svelte` | The frame every window uses |
| `Access.svelte` | The checkboxes for who can see an article |
| `BeatsPage.svelte`, `BeatEditor.svelte`, `PickArticle.svelte` | Story beats, and choosing an article by name |
| `MapView.svelte`, `MapPage.svelte`, `PinNotes.svelte`, `pins.ts` | Maps, on both pages: the zoomable map, the page around it, and pins inside articles |
| `MapsDm.svelte`, `MapForm.svelte`, `PinForm.svelte`, `MapReveal.svelte` | The DM's side of maps |
| `mapfile.ts` | Opens a chosen file and makes the players' copy, in the browser |
| `findentries.ts` | Finds entries in the words on a book's pages. No PDF or browser code in it |
| `bookfile.ts` | Reads and draws PDFs with `pdf.js`, which loads only when a book is opened |
| `refs.svelte.ts`, `kinds.ts` | The list of entries, and finding one by name |
| `BookLinks.svelte`, `booklinks.ts` | The tick boxes under a text box, for which links to books and rules players can follow |
| `SharedCard.svelte` | For players: an entry they may open |
| `RulesList.svelte`, `RuleCard.svelte` | The free rules, on both pages: browsing and searching them, and the card for one |
| `rules.svelte.ts`, `ruletext.ts` | Fetching and finding rules, and turning their text into HTML with links in it |
| `RefsPage.svelte`, `RefBookForm.svelte`, `RefEntryForm.svelte` | The References page, adding a book, and fixing an entry |
| `RefCard.svelte`, `PagePart.svelte` | The card for one entry, and drawing part of a page |
| `PickRef.svelte`, `RefNote.svelte` | Which entry an article is, while editing and in the book |
| `TodoPanel.svelte`, `FillTodo.svelte` | To-dos |
| `PlayerView.svelte` | The real player page, inside the DM's |
| `DisplayOptions.svelte` | Display settings. In the DM's Settings window, and in the player page's Display button (`DisplaySettings.svelte`) |
| `ColorPicker.svelte`, `PaneToggle.svelte`, `Icon.svelte` | Small controls |
| `api.ts` | Every server call, and the shapes of the data |
| `markdown.ts` | Turns article text into safe HTML, and runs search |
| `world.svelte.ts` | Which world the page shows, and keeping what the browser remembers in each apart |
| `theme.ts`, `text.ts`, `layout.svelte.ts`, `fonts.ts`, `app.css` | Colors, fonts and sizes, layout, styles |
| `CommentsPanel.svelte`, `CommentLayer.svelte`, `NamePrompt.svelte`, `comments.svelte.ts` | Comments, on both pages |
| `quote.ts` | Decides whether some text is in an article. Shared with the comment service |
| `HelpPage.svelte`, `HelpPlayer.svelte`, `HelpDm.svelte` | Help. The DM's half isn't in the player's build |
| `place.ts`, `tip.ts` | Keeps the reader's place, and hover text |

### The comment service

`src/Genesis.Web/worker/index.ts`, built to `src/Genesis.Api/worker/worker.js`. It runs on Cloudflare, next to the player pages, with a small database. It answers only addresses starting with `/api/`. The pages stay plain files, so they work if it is down.

## 4. The world folder

| File | Contents |
|---|---|
| `articles/<type>/<name>.md` | One article each |
| `outline.txt` | `# Title` starts a chapter, `= Title` is a heading, other lines are article names. Two spaces nest a line |
| `chapters/<chapter>.md` | A chapter's intro and outro |
| `groups.json` | Each group's name, link, and what it learned and when. `pending` holds articles waiting for the next publish, `reached` the story beats it has got to, and `markers` where it is on each map. Known maps and pins are listed with the articles, as `map/…` and `pin/…` |
| `versions/<group>/` | What is different for that group. Missing until something is. See section 5a |
| `comments.json` | The DM's own comments, and a copy of everyone's from the site |
| `beats.json` | The story beats, in order. Made the first time one is changed |
| `maps.json` | Maps, and their pins |
| `maps/` | Map pictures and videos, named by their contents, so one never changes |
| `images/` | `cover.svg` is for everyone, `cover-dm.svg` for the DM |
| `world.json` | The title, any article types the DM added, and `playerPage`, which is `false` for a world players have no page for |
| `rules.json` | Whether players can look up creatures and magic items. Missing until it is first changed |
| `site.json` | The Cloudflare project's name and address, the comment database, and the key to it |
| `.published/` | The world as last published |

An article's id is its path, such as `person/captain-vey`. It stays the same when the article is renamed, and is never sent to players. Every save is written beside the file and swapped in, so a crash can't leave half a file.

**Types:** place, person, faction, species, term, plot, scene, event, deity, item, monster, homebrew, session and overview are built in. They can't be renamed or removed, so features can rely on them. **Settings**, then **Article types**, adds others, and renames and removes those. They are listed in `world.json` as `types`.

- Renaming or removing one changes the `type` line of every article that has it, in the base and in every group's version, so it is never a difference to decide about. Removing one that is in use asks what its articles become.
- **The files don't move.** An article's id is its folder and file name, and reveals, versions, story beats, pins and comments go by it. Only new articles use the new folder name.
- Only `term` does anything today: the book always writes a term with its name in the same line.
- `map`, `pin`, `beat`, `chapter` and `order` can't be types: versions use those words for other things. Nor can names that Windows doesn't allow for a folder.
- A type typed by hand in a file is listed too, for as long as something has it.

| Field | Meaning |
|---|---|
| `name`, `type` | Required |
| `visibility` | `players` means every group knows it from the start. Anything else means hidden. New articles start hidden |
| `aliases` | Other names that links can use |
| `reference` | The name of an entry in the DM's books. Only the DM sees it |
| `show_reference` | `true` when players may see which book that entry is in |
| `secret_name` | `true` when the name alone is a spoiler |
| `reveals` | Old. Lists typed into scenes become story beats until `beats.json` exists, and are ignored after that |
| `level`, `school`, `casting_time`, `range`, `components`, `duration`, `species`, `gender`, `height`, `weight`, `eyes`, `hair`, `skin` | Shown as a list of facts |

Only name, type, the reference and who can see it can be changed in the app. The rest are edited in the file.

### Writing format

| Syntax | Purpose | Players get |
|---|---|---|
| `[[Saltmere]]`, `[[Captain Vey\|the Captain]]` | Link by name or alias | A link if they know it, plain text if not |
| `[[ref:Lantern of Tides]]`, `[[ref:Lantern of Tides\|the lantern]]` | Open an entry in the DM's own books | The first: the name and its source. The second: only the words |
| `[[ref:Lantern of Tides\|the lantern\|show]]` | The same | The words and the source |
| `:::dm #id` ... `:::` | DM-only section. The id is added when saving | Nothing, until revealed |
| `{dm: text}` | DM-only words inside a sentence. Can't be revealed on its own | Nothing |
| `:::hook` ... `:::` | Something that might happen | Nothing |
| `:::read-aloud` ... `:::` | Boxed text to read out | The text |
| `**bold**`, `*italics*`, `++underline++`, `~~crossed out~~` | Styles | The same |
| `==S: text==`, `==L: text==`, `==XL: text==` | Text size, relative to the reader's own. There is no mark for the usual size | The same |
| `[words](https://…)` | Link to a website. Opens in a new tab, and doesn't tell it where the reader came from | The same |
| `{todo: text}` | A gap to fill in | Nothing, and publishing warns about the hole |
| `{check insight 15}` | Skill check | The skill without the DC |
| `![[picture.png]]` | Picture | Nothing. Only the cover is sent |
| `# Line` | Subtitle of the article | The text |

- Styles and sizes stay inside one paragraph. None of them uses braces, so they can't get in the way of removing DM-only notes.
- **One secret per block**, so each can be revealed alone. Blocks do not nest.
- A block that is never closed hides the rest of the article. An unknown block type counts as DM-only.
- A `{dm: }` note can hold other markers. It ends at its own closing brace, or hides the rest of its block if it has none.
- A link to something that doesn't exist is allowed. For the DM it is a button that starts the article.
- Renaming an article updates links to it, the outline, and chapter intros.

## 4a. More than one world

The main world is in `world/`. Any others are in `worlds/`, a folder each, named after their first title. `worlds/open.txt` says which is open, on this computer only. Neither folder is in the app's repo.

| Shared by every world | Separate |
|---|---|
| The DM's books in `references/`, and whether each is shareable | Everything in section 4, including the Cloudflare site and its comments |
| The free rules | Which rules players can look up |
| Colors, text and layout, in the browser | The group at the table, folded chapters and read comments, in the browser |

- **One world is open at a time.** Opening another restarts the server inside the same program, which takes about a second. That way nothing in the code has to ask which world it is for. It is refused while a site is being sent.
- **Every request from the page names its world** (`X-World`). If another is open by then, the server refuses, and the page asks to be reloaded. An old tab can't save into the wrong world.
- **A new world is one empty chapter,** with no groups and no player page.
- Deleting is done by hand, by deleting the folder.

### Without a player page

Most worlds shouldn't need one. It costs a Cloudflare site and the habit of publishing, which is worth it for a long campaign.

- Publish, comments, links and everything else about sending are left out of the page. Reveals, story beats, maps and group versions work as usual, and record what each group knows.
- Nothing waits for a publish, so ticking a group takes effect at once.
- **Player view** stays, to show the group what they know on the DM's own screen.
- It can be added under **Player site**. It can be removed until something is published or connected.
- `connect-cloudflare.cmd` connects whichever world is open. Each world's pages are made in their own folder (`publish/`, or `worlds/.publish/<world>/`).

## 5. What each group sees

1. If a group hasn't learned an article, it gets nothing from it, not even a page.
2. Otherwise it gets everything except DM-only parts.
3. Any DM-only block it has learned is added back as ordinary text.

Revealing never edits an article. It adds a line to `groups.json`, so the next group starts fresh.

**Choosing while writing.** Creating or editing an article offers checkboxes for all players and for each group. The DM's is always ticked and locked. Nothing else is ticked to begin with.

- Showing an article to a group this way waits for the next publish. A reveal in between never sends it. Players aren't told they learned something, because it didn't happen in play.
- Hiding an article from a group also takes back any DM-only parts of it that they learned. It takes effect the next time anything is sent.
- DM-only parts always stay hidden, whatever is ticked.

**Revealing.** Choose a group, see the exact text it will newly see, and confirm. If the text names something the group hasn't learned, that is offered too. If an article was edited since the last publish, the preview also says which other groups' pages would change. A reveal uses the last published text of everything else, so unfinished edits stay private. It can be taken back, but players may already have read it.

**The secret name check.** If text a group can read contains the name or alias of an unlearned article marked `secret_name`, nothing is sent until that is fixed.

| Way a secret could leak | What stops it |
|---|---|
| A link to a hidden article | It becomes plain text, with no id |
| Search, headings and chapter numbers | Made from filtered text only |
| File names, ids, word counts, other groups' names | Taken off every player file. Anchors are made from visible names |
| A chapter where nothing is known | Left out, and the rest renumber |
| Another group's reveals | Separate files and links |

**What can't be caught:** a secret described without its name, and the name of an article that isn't marked `secret_name`. The preview of the exact text is the protection there.

## 5a. Group versions

The world as written is **the base**. Every group starts from it with no changes. When one group's story goes its own way, only the differences are stored, a folder for each group. This covers articles, chapter intros and outros, the order of the book, story beats, maps and pins.

| In `world/versions/<group>/` | Contents |
|---|---|
| `articles/<type>/<name>.md` | The group's version of an article, or an article only it has |
| `articles/chapters/…`, `beat/…`, `map/…`, `pin/…` | The same for a chapter's intro and outro, a story beat, a map and a pin, each written as a small article |
| `start/…` | The base text each of those was made from. Something without one belongs only to the group |
| `changes.json` | `dropped`: what is left out of its story. `places`: lines of the book, and beats, that aren't where the base has them. `titles`: what its book calls a chapter or heading |
| `notes.md` | The DM's notes about the group. Never sent to anyone |

Example, from *Curse of Strahd*. In the base, Ismark drinks at the tavern. The Tuesday group took him along, so only their version says so. When the base later gains a paragraph about his sister, both groups get it.

**One rule decides everything else: the base never overwrites or deletes something a group has changed.**

| In the base, the DM | A group that changed the same thing |
|---|---|
| Edits a paragraph or field the group didn't touch | Gets the edit |
| Edits the same one | Keeps its own. It is listed as needing a decision |
| Makes something DM-only that the group's words also say | Keeps its words, but they are hidden from players until the DM decides. DM-only parts already learned in play stay known |
| Renames an article or retitles a chapter | Gets the new name, unless it has its own |
| Moves something in the outline | Follows, except for lines the group moved itself |
| Adds an article | Gets it, in the same place in its own order |
| Deletes an article, beat, map or pin | Keeps it as its own, unless unticked. A map is kept with the pins the group had on it |
| Takes a chapter out | Its own articles in that chapter go to **Not in the book yet**, and nothing of theirs is deleted |

- **How versions combine.** The start, the group's text and the base are compared each time the world is read, paragraph by paragraph and field by field. Nothing is written when the base changes, so there is no half-finished state. Each paragraph carries the block it is in, so no combination can lose the `:::dm` above one. A check tries 6,000 random edits on both sides and fails if hidden text ever comes out.
- **One set of rules.** `Things.cs` writes beats, maps, pins and chapters as articles, so all of this is the same code for each of them.
- **The order of the book** is kept as the fewest lines that moved: which line it is under, and which it comes after. A check rearranges 1,500 random books, and fails if one doesn't come back exactly or a new base article goes missing.
- **Undecided never blocks.** Publishing and playing go on with what the group has.
- **DM-only blocks have one id in the base and in every version.** An id is added to the base before the first copy is made, if it had none.
- **Links are stored with the base's names.** If a group calls something else by its own name, its pages use that name, and no base file changes. A chapter's base title isn't in the files of a group that calls it something else.
- **It applies before the filter.** `BookBuilder` asks for `World.For(reader)` first, so publishing, reveals, previews, comments and the player view all use the group's version, and none can forget to.
- One group's changes never go into another group's files. A map picture only one group has is only in that group's folder.
- A group's version and notes are deleted with the group.

### Where changes are made

- **Play** shows the version of the group at the table. The pencil on an article, **Edit** on a chapter intro and **Edit** or **Add pin** on a map change it for that group. **Save and send now** also sends that one article, without any other unfinished edits, and without waiting for a publish if they were only just given it. The plus adds an article that only they have.
- **Build** starts on the base every time. The list at the top switches to one group's version, and a bar says so for as long as it lasts. Everything can then be changed for that group: articles, the outline, intros, story beats and maps. To-dos belong to the base, so that button is away meanwhile.
- In the base, anything that a group has its own version of says so, with a button that goes there.
- The publish window names what a group with its own version gets only because the base changed.
- **Delete** in the base lists the groups that have their own version, know it or have reached it. In a group's version it is **Leave out**, which can be undone.

### The group page

**Group page** in the top bar, in Play and for a group in Build. It holds:

1. **Where they are:** the last story beat reached, the next one in the plan, and a piece of each map around their marker.
2. **Your notes:** one text for the DM only, with links that work. **New session** adds today's date at the top.
3. **What they've done:** beats reached and things revealed, by day. What was ticked while writing isn't listed, because it didn't happen in play.
4. **What's different for them:** changed, only theirs, left out, moved, and no longer in the base (deleted outside Genesis), with what needs a decision first. Each can go **Back to base** or **Move to base**. Moving isn't offered while something needs a decision, and is refused if it depends on something else that only the group has.

The number on the button counts what needs a decision, not how much is different.

## 6. The DM's page

The buttons are split by what the DM is doing. Search is always there.

| Where | For | Holds |
|---|---|---|
| **Build** | Writing the world | The base or one group's version, show articles, outline, maps, story beats (planning them), references, to-dos, new article. Articles and intros show **Edit** |
| **Play** | Running a session, and looking after groups | The group at the table, its page, maps, story beats (reaching them), references, comments, player view, new article for the group, publish. Articles and DM-only blocks show **Reveal**. Articles have a pencil, and intros **Edit** |
| **Settings** | Rarely changed | Display, groups and their links, the player site, help |

- **The group is chosen once,** at the top of Play. Reveals, story beats and the player view all use it.
- In Play, anything that group already has is marked **✓ Known**. Something waiting for the next publish isn't, because they don't have it yet.
- The number on **Publish** counts the articles, intros and outros that would change for any group. The number of new comments shows on **Play** while in Build.
- Switching modes keeps the place in the book or the list of beats, and closes a panel that belongs to the other mode, asking first if it has unsaved changes.
- In Build, the button for a beat opens it for editing. In Play, it reveals it.
- **Windows** are for short jobs that need an answer: a new article, deleting one, publishing, settings, filling in a to-do. **Side panels** are for work done while reading: editing, revealing, comments, to-dos. **Pages** need the whole screen: story beats, maps, references, the group page and help. A reference opens in a window, so the page behind it keeps its place.
- Clicking outside a window closes it, except where something typed would be lost. Settings opens at the side with a light shade, so changes to the display can be seen.
- The mode and group are remembered in that browser. Players have a simpler bar, and none of this.

### The book

The book is filtered first, then assembled. Assembly smooths the joins without changing any article:

| Seam | What the book does |
|---|---|
| Terms and very short articles | Run into the text with a bold lead-in instead of a heading |
| A title line that its own sentence continues | Becomes the bold start of that sentence |
| "the [[The Gull and Anchor]]" | The doubled "the" is dropped |
| Heading size | Set by depth in the outline |
| Lines like "Damage: 1d12" | Set as a list of facts |

- Rough joins are acceptable. The fix is to edit the article.
- Intros and outros start hidden, and an empty one only shows with **Show articles** on.
- An article listed twice in the outline is used once, and the DM is told. Articles not in the outline are listed at the end.
- Opening, closing or saving keeps the reader's place.
- The book has a print layout.

### To-dos

**To-dos** lists every `{todo}` in the book's order, with exact matches grouped. "Exact" ignores extra spaces but not capitals.

- One can be filled in from the list, by clicking it in the book, or by editing the article as usual. The other exact matches are always offered, each with its own sentence and checkbox, and never changed without being shown. The same words can need different answers in different articles.
- After an ordinary edit, the replacement is worked out from the words on either side. A short, clear one starts ticked. A long one, or one that can't be worked out, starts blank and unticked.
- Removing a marker without an answer is a separate button, so it can't happen by accident.
- It is all or nothing: if any file has changed since it was read, none are written. Undo puts every file back, and is refused if one has changed since.

## 7. Story beats

A beat is a moment when the party learns something. It has a name, and optionally an article it happens in, a note for the DM, and a list of what it reveals: articles and single DM-only blocks.

- **The page is in both modes.** Build adds, edits, orders and deletes beats, and only mentions who has reached each one. Play shows one group, the one at the table, and can only mark a beat, reveal what's left, or undo a mark.
- **How far each group has got belongs to the group.** It is kept in another file than the beats, so a second group starts from the same beats with nothing reached. A group can also have its own version of a beat, its own beats, and its own order (section 5a). Those are edited in Build, on that group.
- Beats have an expected order, but can be reached in any order. **Here now** is the last one a group reached.
- Reaching a beat shows its reveals with checkboxes, and then the usual preview of the exact text. If the reveal is refused, the beat isn't marked. If there is nothing new to reveal, it is simply marked.
- If something was left out, or added to the beat later, the page shows how much is left and offers it.
- Clearing a mark, or deleting a beat, never takes back what a group learned.
- A beat's article shows a button for it in the DM's book.
- Beats, notes and progress never reach players. A check looks for them in every published file.

## 7a. Maps

A map is a picture with pins. Maps and pins follow the same rules as articles: hidden until shown, revealed one at a time in Play, or ticked in Build and sent by the next publish.

| Who sees it | Rule |
|---|---|
| A map | Groups that know it. It is shown whole |
| A pin | Groups that know both the map and the pin. A new pin is the DM's alone |
| A pin or map in one group's version | Never any other group. The same goes for an older pin set to be about one group, whatever `groups.json` says |
| A group's marker | That group, and the DM. It goes out as soon as it is moved, because it isn't an edit |

- **Notes are filtered like articles,** so `{dm: }`, `:::dm` and links behave the same. The secret name check covers map names, pin names and notes.
- **Revealing** shows the exact note first. It sends that map or pin, and leaves other edits to the map at home. A pin can't be revealed before its map.
- **A linked pin** adds its name and note to the end of its article, for readers who have both. A pin named after an article is linked to it when it is made, and the link can be removed.
- In Play, adding, editing or moving a pin changes it for the group at the table only (section 5a).
- Pins keep their place when the picture is replaced, because places are stored as parts of the width and height.

### Files

| Kind | Players get |
|---|---|
| PNG, JPG, WebP, AVIF, BMP | A flat WebP copy, at most 4,096 pixels on its longest side |
| SVG | The same. Never the drawing itself, because its source can hold hidden layers |
| Moving GIF, WebP, PNG, MP4, WebM | The file as it is up to 25 MB (Cloudflare's limit), and a still. Over that, only the still |
| `.dd2vtt`, `.uvtt`, `.df2vtt` | The picture inside, treated like any other. Walls and lights are ignored |

- The browser opens the file and makes the copies, so no picture library is needed. What the browser can't open (TIFF, HEIC, project files) is refused, with what to do instead.
- Under 500 pixels is refused, and under 1,500 gives a warning. The limit is 95 MB, because GitHub refuses 100 MB.
- The server checks each file's first bytes and ignores its name. The DM's copy is served with rules that stop a drawing from running anything.
- Files are kept outside `.published/`. Unused ones are deleted after a day.
- **A secret drawn into the picture can't be hidden.** The form says so.

### Using the map

- It opens fitted to the page and can't be zoomed out further or dragged out of sight. It zooms in until one dot of the picture is three on the screen.
- Scroll, pinch, drag, buttons, or the keyboard. Pins stay the same size.
- **Placing** is one click, or moving the map under a crosshair and pressing Enter. Nothing needs dragging.
- Every pin is also in a list.
- Moving maps have a stop button, and start still for anyone whose device asks for less movement.

## 7b. References

The DM's own books, as PDFs, to look things up in and link to. Most of these books may not be shared, so players get at most a book's name and a page number unless the DM marks the book shareable. All of them are kept out of both repos.

| Where | What it does |
|---|---|
| **Build > References** | Add, rename and remove books. Look things up. Fix an entry, or add one |
| **Play > References** | Look things up |
| The search box, in both modes | Entries with a matching name are listed after the articles with one, and before articles that only mention the words, under "From your books" |
| `[[ref:Name]]` in an article | A link that opens the entry |
| **In your books**, while editing an article | Says which entry the article is. The DM then sees the start of that entry at the end of the article. If a name is close, it is offered |

**A card** shows an entry over the page. **Entry** is how it looks in the book. **Text** is only the words, in the reader's own font and size. **Page** is the whole page, and turns to the ones around it. Page numbers are always the file's own, shown as "PDF p. 12", so they also work for part of a book. The printed number can differ. While a page is being drawn, the card says so.

### Finding entries

The browser reads the PDF and looks for headings. A heading and what follows it, up to the next one, is an entry.

| Kind | How it is recognized |
|---|---|
| Creature | A line such as "Medium fey, neutral", or an "Armor Class" line. The name is the nearest heading |
| Item | A line under the heading such as "Wondrous item, rare" |
| Spell | A line under the heading with a level and school |
| Table | A heading above a row that starts with a die, such as d6 |
| Section | Any other heading |

- **Page layouts it knows:** one, two or three columns, two facing pages saved as one, a title or box that goes across two columns, and a creature's box set into the columns around it.
- **Headings are found by size, capitals, or a font that is only used for headings.** Spells, items and creatures are also found from the line under the name. Fonts that draw every letter as a capital often store a mix, such as "DiEt". Those names are put right.
- Text drawn twice in one spot, as an outline or shadow, is read once. Contents pages are ignored.
- Credits, such as "Written by", and the labels in a stat block aren't headings.
- Small headings used three or more times, such as "Background", and big ones used five or more times, such as "Clues", aren't listed. They stay part of whatever they are under.
- **These are guesses.** The DM can change a name or a kind, mark out a different part of the page, or remove or add an entry. A link to the old name still works.
- The picture is the book's own page, so a mistake in reading affects the name and the Text view, never what the Entry view says.
- A scan with no text in it can be opened and marked out by hand. Genesis doesn't read words out of pictures.
- Adding the same file again reads it again and replaces its entries, after asking. That is how a book gets the benefit when Genesis gets better at finding entries.

### Where books are kept

`references/`, beside `world/`, with a folder for each book: `book.pdf`, and `entries.json` for what was found. The folder's name is made from the file's contents.

- `.gitignore` keeps the folder out of the app's repo, and it isn't inside `world/`, so it isn't in the world's either. **It needs its own backup.** The PDFs can be added again, but corrections would be lost.
- An article holds only an entry's name, never its text. On a computer without the book, the link says so.
- The code that makes player pages is never given the folder, only `ISources`. That can say which book and page a name is in, and hand over an entry of a shareable book. It can't list, search or open a book.

### What players get

| The DM writes | The book isn't shareable | The book is shareable |
|---|---|---|
| `[[ref:Name]]` | Name (Book, PDF p. 12) | A link that opens the entry |
| `[[ref:Name\|words]]` | Only the words | Only the words |
| `[[ref:Name\|words\|show]]` | words (Book, PDF p. 12) | A link that opens the entry |
| The article's own entry, under **In your books** | Nothing, unless its box is ticked. Then "From Book, PDF p. 12" at the end | The same, as a link |

- **A link with its own words hides its source** until the DM ticks its box. The words may be there to hide what something is, and a page number would tell anyone with the book.
- **The boxes** are listed under the text box. Ticking one changes the link in the text.
- **Hidden links are never looked up** for the player site, so there's nothing about them to leak.
- **Shareable** is a box on each book, off at first. It asks the DM to check they're allowed to share the book. Players get only linked entries in text they can see: the picture, the words, the name and the page. Never the rest of the book, and they can't search it.
- **Nothing new goes out unseen.** Which book and page each name is in is saved with every publish, in `world/.published/sources.json`, and by a reveal for what it reveals. The publish window lists new sources and new entries, and the reveal panel shows them in the text.
- **Turning sharing off, or removing the book, takes its entries down at once.** The name and page stay until the next publish.
- **The pictures** are drawn by the DM's browser, because the server can't read PDFs. They're made in the background and kept in `references/`, in the book's `shared` folder. If one is missing, players see the source instead of a link.
- A secret name inside a shared entry stops a publish, as it does anywhere else.
- On a phone, a wide entry opens as text first. Its picture keeps a readable size and scrolls sideways.


## 7c. The free rules

The free 2014 and 2024 rules (SRD 5.1 and 5.2.1), built in, for the DM and for players.

| Where | What it does |
|---|---|
| **References > Rules**, in Build and Play | Browse by kind, or search names and text, in one edition at a time |
| The player page's **Rules** button | The same, without creatures and magic items |
| The search box, on both pages | Names that match, under "From the rules". 2014 only adds what 2024 doesn't have. The last row, "Search all the rules", opens the rules page with the same words, which also looks in the text |
| `[[rule:Name]]` in an article | A link that opens the entry |
| **Settings > Player site** | Whether players can look up creatures, and magic items. Both are off at first |

**A card** has one entry. If the other edition has the same thing, it also has **2014**, **2024** and **Compare**, side by side or stacked on a phone. Conditions, spells, items and creatures named in the text open in the same card, with **Back**.

### Links

- `[[rule:Name]]` finds any kind. `[[spell:Shield]]` asks for one kind. The others are `condition`, `class`, `feature`, `species`, `feat`, `background`, `gear`, `item` and `monster`.
- `@2014` at the end of the name asks for that edition. Without it, 2024 is tried first, then 2014.
- An old name finds the new one: `[[monster:Goblin]]` opens Goblin Warrior.
- **Suggestions** while typing, and **Copy link** on a card, always write a link that leads to that exact entry.

| The DM writes | Players get |
|---|---|
| `[[rule:Frightened]]` | A link that opens it |
| `[[monster:Wolf]]`, `[[item:Bag of Holding]]` | Only the name, unless that kind is turned on in Settings |
| `[[spell:Dancing Lights\|odd lights]]` | Only the words |
| `[[monster:Dire Wolf\|a beast\|show]]` | A link that opens it, whatever the settings are |

The boxes under the text box set this, as they do for books. A creature or item opened this way travels in that group's `book.json`. The publish window lists it first.

### The data

- `rules/2014.json` and `rules/2024.json`, about 2 MB each, made by `tools/rules_import.py`. They are committed, because they may be shared.
- **No single copy is complete**, so it uses two, each at a fixed commit. Most of the text is from OmnisGM's Markdown. Its 2024 creatures have no reactions and leave out some details, so those are from downfallx's Markdown, with ability scores and two dice values corrected.
- Players' pages fetch a list of names, then the text of one kind when something in it is opened. The files are in `rules/` on the site, once for all groups.
- **Checked against Open5e's data as a third copy.** All 319 and 339 spells are there, and over 99% the same word for word. Every creature's armor class, hit points, ability scores, dice and save DCs were compared. Where one copy disagreed with the other two, the two were used. The official PDFs themselves haven't been compared. **When importing again, compare again.**
- **The credit for each edition must be shown** wherever its rules are. It is under the list of rules, and each card names its source.
- This is only the free part of the published books. The rest comes from the DM's own books (section 7b).

## 7d. Dice

A plain dice tray for anyone who is short of a die. It is made for a phone first: the button rests where a thumb is, every target is at least 44 pixels, and the book stays where it was behind the tray.

- It is on the player page and in Play. It steps aside while a panel, such as comments, is open.
- It opens on one d20, or on what was rolled last. Tapping a die adds one, up to 40 in a roll. **Roll** can be repeated, and choosing a die after a roll starts over without the old modifier.
- Advantage and disadvantage are only offered for a single d20, and go back to normal when the tray closes, so nobody rolls with them by accident.
- **Rolls are private.** They aren't saved, sent or shown to anyone, the DM included. Only the last choice of dice is kept, in that browser.
- Every side is equally likely. The numbers come from the browser's secure random source, without the small bias a plain remainder would add.
- The dice tumble for half a second, or not at all if the device asks for less motion. Screen readers hear the total and what made it up.

## 8. Publishing

- **Publish** sends all edits, after listing what each group will newly see, what changed, and what will disappear. One problem in one group stops the whole publish.
- The site is plain files in `publish/`: one folder per group, named by its random 20-character link, holding a page, `book.json` and the cover.
- `connect-cloudflare.cmd` is run once to turn on live updates. After that, publishes and reveals upload by themselves, using a fixed version of Cloudflare's tool.
- Uploads retry four times. A sign-in or missing-project problem is reported at once.
- **Play > Player view** opens the real player page inside the app. It is the same page and data as the published site, built on request by the same code, and a check compares the two. It is loaded from `127.0.0.1` instead of `localhost`, so its display settings stay separate from the DM's.
- Player pages look for changes every 20 seconds while open, and on being returned to.
- **A link is not a password.** Anyone it is forwarded to can read that group's version, and comment. A new link turns the old one off. The site asks search engines not to list it.

### Comments

The DM turns them on under **Settings > Player site**. The first time makes a database in their Cloudflare account. Turning them off uploads the site without the comment service and keeps the database, so nothing is lost.

| Written by | Choice | Who gets it |
|---|---|---|
| DM | Only you | Nobody. It stays in `comments.json` on the DM's computer and is never sent |
| DM | Every group that can see this text | Those groups. Refused if no group can see the text, or if it contains a secret name |
| Player | Your group and the DM | Exactly that. Never another group |
| Player | Only the DM | The DM, and the browser it was written in |

- **The service decides who gets what.** It leaves things out before sending, and checks every request against the finished page for that group's link. It never relies on the page to hide anything.
- **A comment follows its text.** If a group can't see the text, it doesn't get the DM's comments on it. If the text changed, a player's own comment stays, without the old words. If the article is taken back, comments on it go too.
- Replies stay in the group they were written in, even under a DM comment that several groups can see.
- **Names are labels.** The page asks for one and remembers it in that browser. It isn't checked, so nothing depends on it. A random mark in the browser is what lets someone see and delete their own. Clearing the browser, or using another one, loses that.
- Each group's comments are kept under a random key, so a new group with an old name starts empty, and a new link keeps the old comments.
- The DM can resolve or delete anything. Players can resolve their own group's comments and delete their own.
- At most 10 comments a minute from one browser, and 60 from one group.
- The database holds the only live copy. Genesis copies it into the world folder each time it looks, as a backup to read. There is no way yet to put that copy back.
- `_worker.js` lists which article is which, so it must never be a public file. It is added only to the temporary copy being uploaded, never to `publish/`, and the upload tool sends it as a program.
- The DM's player view doesn't show comments.

## 9. Accessibility

Players may have any device, age or disability, so this applies to every new screen.

- **Text size** 80% to 200%, on top of the browser's own setting. **Fonts:** the rulebook look, a plain sans, Atkinson Hyperlegible (low vision), OpenDyslexic, or the device's own.
- **Colors:** a preset or any two colors. Text keeps at least 4.5:1 contrast whatever is picked. High-contrast mode works.
- **Line length:** fill the screen, or shorter lines.
- **Icon buttons** have a spoken name, hover text that also appears on keyboard focus and closes with Escape, and a target of at least 24 px (40 px on touch screens).
- Anything that can be dragged also works with the keyboard and with plain buttons.
- On a phone the contents list sits above the book and can't be hidden, so it is never out of reach.
- Any article can be commented on with a button, for people who can't select text.
- Nothing scrolls sideways at 200% text, down to a 320 px screen.
- Choices are saved in that reader's browser and affect nobody else.

### Help

**Update it when a feature changes.** The player half must stay true for someone who has never seen the app. Its comments section only shows when comments are on.

Examples use the Curse of Strahd setting with our own text. The player half must not spoil that campaign: only places and people met early, and nothing secret about them.

## 10. Decisions

| Decision | Choice | Why |
|---|---|---|
| Writing model | Small articles, compiled into one book | Long lists of entries hid the whole picture |
| Storage | Files, not a database | Readable history in source control, and any editor works |
| Source control | The app repo never holds the world. The world gets its own private repo | The app can be shared without the secrets |
| Player pages | Off in a new world, and added on purpose | One or two worlds in ten years will want one. The rest should stay simple |
| New articles | Hidden until shown | Forgetting to decide must not leak anything |
| Reveal and publish are separate | A reveal sends one thing, publish sends all edits | Revealing mid-session must not send half-written notes |
| Knowledge lives in the group | Not in the article | Several groups play the same world |
| A group's own version | Only the differences are kept, on top of the base | The base stays reusable for the next group, and most edits to it still reach everyone |
| The base and a group both changed a paragraph | The group's stays, and the DM decides later | What happened at the table is true there. Losing it would be worse than a stale line |
| Which version an edit changes | Play: the group's. Build: the base, until switched | At the table a change is about these people. While writing it is usually about the world |
| Something newly hidden in the base | Hidden from groups with their own wording too | Showing it could give away what the DM just hid |
| Player pages | Static files with secrets already removed | Nothing to break into, and free to host |
| Host | Cloudflare Pages | One command to upload, and unlisted links work |
| Uploads | Automatic after each reveal or publish | Asked for: no manual step at the table |
| Choosing who sees an article | Waits for publish | Ticking a box while writing must not leak out with the next reveal |
| Checking the player's side | The real page, not a lookalike | A preview built separately could be wrong. It replaced the group tabs |
| Buttons split into Build, Play and Settings | One mode at a time, and the book's own buttons follow it | One bar with ten buttons mixed writing with running a session |
| Story beats in both modes | Planned in Build, reached in Play | Writing a beat is building. At the table, only the next reveal matters |
| Adding pins to maps | Only the DM, to start | Keeps players' pages read-only apart from comments |
| Maps | Shown whole. No uncovering as a group explores | Much simpler. It can be added later |
| Maps and pins are known the way articles are | Kept in the same list for each group | Reveal, publish, take back and Recently learned already worked. A second set of rules could disagree with the first |
| Players' map copies | Made flat, by the DM's browser | Removes hidden layers and photo details, and needs no picture library |
| Player names | Asked for on the page, not enforced | No accounts wanted. So nothing secret can depend on a name |
| Where comments live | A small service and database on Cloudflare, apart from the pages | Players need somewhere to write. The book keeps working without it |
| The DM's private comments | Never leave the DM's computer | They are often about secrets |
| Secrets for one player | Not planned | They would need a private link or sign-in for each player |
| Dice rolls | Private, with no history | It stands in for a missing die. It isn't there to check on anyone |
| Story beats | Their own page, with progress kept in each group | Progress in one group must not affect another |
| Pins about one group | Pins in that group's version. The older setting on a base pin still works, but isn't offered for new ones | Two ways to do the same thing would be confusing |
| Beats, pins, maps and chapters in a group's version | Kept as small articles | One set of rules to get right, instead of five |
| Notes about a group | One text with dates in it, not a list of entries | Quick to add to after a session, and nothing to organize |
| Matching to-dos | Always ask, never change silently | Identical words can need different answers |
| Rules edition | 2024 by default, 2014 for comparison | What the DM's games use |
| The DM's books | On their computer only, in neither repo | They were bought to use, not to share |
| Page numbers in books | The file's own | Always the same rule, and it works for part of a book. The book's name is what matters most |
| Showing players a source | Plain links do. Links with their own words don't, until ticked | Forgetting costs a page number, not a secret |
| Sharing a book | Off for each book, and only linked entries when on | Most books can't be shared |
| What a reference card shows | The book's own page, cut to the entry | Text pulled from a PDF loses tables and order. The picture can't be wrong |
| An entry that makes no sense | Left out, and the rest of the book is added | One bad guess used to stop a whole book |
| Finding entries | Guessed from headings, and corrected by hand | Every publisher lays books out differently, so there is nothing exact to rely on |
| Where the rules come from | Two Markdown copies, checked against Open5e's data | Open5e has no 2024 Rules Glossary and leaves out some tables. Each of the others has gaps or wrong numbers of its own |
| Creatures and magic items for players | Off, and the DM can open single ones | Reading a stat block spoils a fight |
| Rules links | Any kind works with `[[rule:…]]`, and players can open plain ones | One thing to remember, and the rules aren't secret |
| Packages | None in .NET, few in the front end. `pdf.js` is the largest, and only the DM's page has it | Light, and little to keep updated |
| Article types | A built-in set that never changes, and any the DM adds | Features can rely on the built-in ones, and nobody is stuck with only those |
| Browser tests | In Python, on an invented world, run by GitHub on every push | They were already written that way. Only a computer that runs them needs Python |

## 11. Known limits

- Publishing works on a real Cloudflare account since 27 December 2026. Comments have too, from a computer and a phone.
- The fact fields at the top of an article are not filtered. If a group knows the article, it sees all of them. Markers such as `{dm: }` don't work there.
- `{dm: }` notes, hooks and pictures can't be revealed. Only whole articles and `:::dm` blocks can.
- Only articles can be sent straight away with **Save and send now**. A changed pin goes out when it is revealed, or with the next publish.
- To-dos inside a group's version aren't in the to-do list. They are still cut out for players, and publishing warns about the gap.
- Two paragraphs that were swapped or split count as several changes, so they can ask for more decisions than expected.
- Articles can't be copied or moved from one world to another in the app.
- There is one person at the keyboard: no sign-in, and no protection if someone else uses the computer.
- To-dos in pin notes aren't in the to-do list, and `:::dm` parts of a note can't be revealed on their own.
- Moving maps are sent as they are, including any details stored in the file.
- Entries in books are guesses. Names drawn as artwork, scans and unusual layouts give odd names or edges. Tried on one official book (a scan, 260 pages in a few seconds), two third-party adventures or releases, a 255-page third-party handbook, and made-up pages in one, two and three columns.
- Improvements to finding entries reach a book only when it is added again, which loses corrections made by hand.
- Books made for printing have very large pictures, so a page can take several seconds to draw the first time. The card says so, and **Text** works straight away.
- Marking out an entry by hand covers one part of one page.
- A PDF that needs a password can't be added.
- No spelling tolerance in search, no offline copy.
- The rules have no spell filters by class or level yet, and a rules entry can't be set as what an article is.

## 12. Tests

There are two kinds: core tests and browser tests.

### Core

`test.cmd` runs plain checks with no test packages, each on its own copy of `sample-world/`. New rules about hiding or saving text need one. The sample world is the worked example:

| Group | Has learned | Must be true |
|---|---|---|
| New group | The town, the inn and one term | "doppelganger", "bribes" and "cellar" appear nowhere, and Captain Vey has no page |
| Later on | Also Captain Vey, and his `#doppelganger` block | That block reads as ordinary text. His `#loyalty` block does not appear |
| Any group | Captain Vey's `#loyalty` block | Publishing is blocked, because the text names the Drowned Choir (`secret_name`) |

One check makes sure no name from the real world has slipped into the code, docs or tests.

### In a browser

`tests/browser/` holds the browser tests. Each one starts Genesis on a throwaway copy of a world, opens it in Chromium, and uses it as the DM or a player would. `test-browser.cmd` runs all of them, or only the ones named after it. They need Python, Playwright and Pillow, which the app itself doesn't.

| File | Covers |
|---|---|
| `editing.py`, `todos.py` | Writing, links, the outline, and gaps to fill in |
| `formatting.py` | Styles, sizes, lists and web links, and how they look to players |
| `player_view.py`, `story_beats.py` | Who may see what, and revealing it in play |
| `group_articles.py`, `group_profiles.py` | What differs for one group (section 5a) |
| `maps.py`, `dice.py` | Maps and dice, with touch |
| `references.py`, `sources.py`, `rules.py` | The DM's books, sharing from them, and the free rules |
| `publishing.py`, `live_site.py`, `comments.py` | A new copy of Genesis, the player site, and the comment service |
| `article_types.py` | Adding, renaming and removing types |
| `worlds.py` | Starting and switching worlds, and a world without a player page |
| `contents.py`, `layout.py`, `display.py`, `colors.py`, `help_page.py` | Finding your way, small screens, large text, and the keyboard |

`run.py` runs them and `kit.py` is what they share. `candlewick/` is an invented world of 46 articles, for tests that need a full book. Books and map pictures are made while the tests run. `cloudflare_api.py` and `wrangler_stand_in.py` stand in for Cloudflare, so no test can reach a real account. The comment service itself is the real one, run by Cloudflare's own tool on the same computer.

`comments.py` and `live_site.py` are skipped on Windows, unless they are asked for by name.

### On GitHub

`.github/workflows/tests.yml` builds the pages and runs both kinds on every push and pull request. A browser test that fails is tried once more, because GitHub's computers are slow. If one still fails, its pictures and logs are kept for a week on the run's page. The check for names from the real world needs that world, so it only runs on a computer that has one: **run `test.cmd` before pushing.**

**Not covered:** real phones, browsers other than Chromium, a real Cloudflare account, and how well entries are found in real books, which may not be put in this repo.

# Part 2: Next

## 13. Agreed features

In build order. Points marked **Proposed** are not confirmed yet.

### 13.1 DM on a phone

- Wanted, but not if it complicates the rest. Play is most of what a phone needs, and it already fits one.
- **Proposed:** a private connection from the phone to the app on the DM's computer, using an existing tool such as Tailscale. Secrets stay on that computer, and Genesis itself only needs a setting (`AllowedHosts`). The computer has to be on.
- Not proposed: putting the DM's version online behind a login.

### 13.2 Uncovering a map

Maybe later: a map that fills in as a group explores it ("fog of war"). Hidden areas would have to be cut out of the picture before it is sent, not covered in the page.

# Part 3: Older ideas, not built

## 14. Kept for later

### 14.1 Homebrew built on the rules

Rules entries are read-only. "Clone" copies one into a new world entry of type Monster or Item, with `based on` pointing to the original.

A cloned monster can also take single traits from others. For example, a Tyrannosaurus Rex with the Tarrasque's Reflective Carapace. Both are in the 2024 data.

Refer to a rule with a link instead of pasting its text. Pasted text goes stale: Shatter, for one, is worded differently in 2014 and 2024.

New spells, feats, species, subclasses and house rules are **Homebrew** entries. They appear in search beside the official rules, with a label. If a house rule fills in `changes rule`, the official rule's card shows a notice linking to it, so nobody reads the old version by mistake.

### 14.2 Extra fields for each type

These go with the built-in types, which can't be renamed. A type the DM added would have none, unless it could borrow them from a built-in one.

All optional. Fields marked (DM) would be DM-only unless switched.

| Type | Fields |
|---|---|
| Place | kind, parent place, population, government, rulers |
| Person | species, role, location, factions, status, goal (DM), stat block (DM) |
| Faction | kind, leader, base, goals (DM) |
| Species | kind of people, homeland, names list, playable traits, source |
| Term | meaning, used by, tone (neutral, title, slur), refers to |
| Plot | who is behind it, goal, steps, stuck on, what speeds it up, status. The whole entry stays DM-only by default |
| Monster | based on, added traits, challenge rating (DM), stat block (DM) |
| Item | kind, rarity, attunement, current holder (DM) |
| Event | date text, sort order, places, participants |
| Deity | domains, symbol, alignment, followers |
| Scene | place, people, trigger, encounter (monsters and counts), treasure, leads to, reveals. The whole entry stays DM-only by default |
| Homebrew | kind (spell, feat, metamagic, background, subclass, house rule), changes rule, text |
| Session | campaign, number, real date, pinned entries (DM), log |

**Plot** is a scheme that moves whether or not the party acts. **Scene** is something the party plays through.

**Scene** is what ties the setting to the plot. `leads to` links scenes into a storyline, including branches. `reveals` lists what the party learns there (built as story beats, section 7).

Event dates are free text ("3rd of Frostwane, 412") plus a sort number. A real in-world calendar can come later without changing the data.

### 14.3 Smaller ideas

- **Player names:** a different name shown to players until the true one is revealed.
- **More blocks:** `:::sidebar`, `:::statblock`, and rollable `:::table`.
- **Book lists:** every article matching a type or parent place.
- **At the table:** pinned entries, quick notes, link previews, spelling tolerance, and an offline copy.
- **Later still:** storyline view of linked scenes, timeline, encounter builder.

### 14.4 The World Anvil import

Done once, and kept in `tools/`. It changed markup, never wording. It can't tell public text from secret text inside a paragraph, so everything it imported starts hidden.

| World Anvil | Here |
|---|---|
| Person | Person |
| Landmark, Location, Settlement | Place |
| Organization | Faction, except regions, which become Place |
| Rank | Term |
| Military Conflict, Technology | Plot |
| Species | Species |
| Spell, and feats or class options stored as Article | Homebrew |
| Red text | `:::dm` |
| Green text | `:::hook` |
| Amber text, `TODO` lines | `{todo}` |
| `@[Name](Article:id)` | `[[Name]]`, matched by id, then by name |
| Images embedded in the text | Separate image files |

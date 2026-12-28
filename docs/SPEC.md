# Genesis: Spec

Living documentation for people and AI assistants. **Part 1 is what exists today. Part 2 is what is agreed and coming next. Part 3 is older ideas that are not built.** Nothing in Parts 2 and 3 should be read as working.

Last checked against the code: 27 December 2026. Examples use the invented sample world, never the real one.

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
2. Article types are fixed in code. Adding one is a code change.
3. DM-only text is removed before a player file is written. Hiding it in the browser does not count.
4. When visibility is unclear, or a marker is broken, treat the text as DM-only.
5. The files in `world/` are the only copy that matters. Everything else can be rebuilt.
6. What one group has learned never appears in another group's files.
7. The DM sees exactly what will change before it changes, for anything sent to players or done in several places at once.

## 2. Features

| Feature | How it works | Section |
|---|---|---|
| Build, Play and Settings | The DM's page has two modes with their own buttons, and a settings window | 6 |
| Book | Every article in outline order, laid out like a printed module | 6 |
| Editor | Side by side with the book. Refuses to overwrite a newer version of a file | 6 |
| Outline | Plain text that sets the order, nesting and chapters | 4 |
| Chapter intros and outros | Optional text around a chapter | 4 |
| Search | In the browser, over the text that reader can see. Ignores accents, apostrophes and punctuation | 6 |
| To-dos | Every gap in one list. Exact matches can be filled in together | 6 |
| Groups | Several player groups, each with its own knowledge and link | 5 |
| Reveal | Shows a group an article or one DM-only block, after showing the exact text. Can be taken back | 5 |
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
| World Anvil import | `tools/worldanvil_import.py`, a one-time conversion | 14.6 |

## 3. How it is built

.NET 10 and ASP.NET Core serve a Svelte page. No database and no third-party NuGet packages. The front end is built ahead of time into `src/Genesis.Api/wwwroot` (DM) and `src/Genesis.Api/player` (players), so running the app needs only .NET.

Text always moves in this order: **files, then the filter, then assembly, then the page.** Links, search, counts and headings are made from filtered text, so they can't reveal what the filter removed.

### Genesis.Core: rules and files, with no web code

| File | Job |
|---|---|
| `Article.cs` | One markdown file: fields at the top, then text |
| `Blocks.cs` | Splits text on its `:::` fences |
| `Reading.cs` | `Reader` (the DM or a group) and `ReadingFilter`, the only code that can make a `ReadableArticle` |
| `World.cs` | Everything in the world folder at one moment |
| `Outline.cs` | Reads and edits the outline text |
| `BookBuilder.cs` | Assembles a book from readable articles, smooths the joins, and checks for secret names |
| `WorldStore.cs` | The only code that reads and writes `world/`. `Groups.cs`, `Snapshot.cs` and parts of `Beats.cs`, `Comments.cs` and `Todos.cs` are more of the same class |
| `Groups.cs` | Player groups and what each has learned |
| `Snapshot.cs` | The copy of the world as last published |
| `Revealer.cs` | Previews, makes and takes back reveals |
| `Publisher.cs` | Writes the player site |
| `Comments.cs` | Comments: the DM's own, the copy of players', and which groups can read the text one is on |
| `Beats.cs` | Story beats: what each reveals, and how far each group has got |
| `Todos.cs` | Finds, fills in and restores `{todo}` markers, and works out what an edit replaced |

### Genesis.Api: the local server

| File | Job |
|---|---|
| `Program.cs` | All the endpoints, under `/api` |
| `LiveSite.cs` | Uploads the player site in the background, with retries. Makes the comment database and adds the comment service |
| `CommentLink.cs` | Talks to the comment service, and checks what the DM sends |

### Genesis.Web: the pages

| File | Job |
|---|---|
| `App.svelte`, `main.ts` | The DM's page |
| `Player.svelte`, `player.ts` | The player's page. A separate build, with no editing or reveal code in it |
| `BookView.svelte`, `Blocks.svelte`, `Cover.svelte`, `Contents.svelte`, `SearchBox.svelte`, `Recent.svelte` | Parts of the book, shared by both pages |
| `Editor.svelte`, `TextBox.svelte` | Writing, with link suggestions |
| `NewArticle.svelte` | The window for starting an article |
| `RevealPanel.svelte`, `PublishPanel.svelte` | Reveal, and the Publish window |
| `SettingsWindow.svelte`, `GroupSettings.svelte`, `SiteSettings.svelte` | Settings: groups and their links, Cloudflare and comments |
| `Window.svelte` | The frame every window uses |
| `Access.svelte` | The checkboxes for who can see an article |
| `BeatsPage.svelte`, `BeatEditor.svelte`, `PickArticle.svelte` | Story beats, and choosing an article by name |
| `TodoPanel.svelte`, `FillTodo.svelte` | To-dos |
| `PlayerView.svelte` | The real player page, inside the DM's |
| `DisplayOptions.svelte` | Display settings. In the DM's Settings window, and in the player page's Display button (`DisplaySettings.svelte`) |
| `ColorPicker.svelte`, `PaneToggle.svelte`, `Icon.svelte` | Small controls |
| `api.ts` | Every server call, and the shapes of the data |
| `markdown.ts` | Turns article text into safe HTML, and runs search |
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
| `groups.json` | Each group's name, link, and what it learned and when. `pending` holds articles waiting for the next publish, and `reached` the story beats |
| `comments.json` | The DM's own comments, and a copy of everyone's from the site |
| `beats.json` | The story beats, in order. Made the first time one is changed |
| `images/` | `cover.svg` is for everyone, `cover-dm.svg` for the DM |
| `world.json` | The title |
| `site.json` | The Cloudflare project's name and address, the comment database, and the key to it |
| `.published/` | The world as last published |

An article's id is its path, such as `person/captain-vey`. It stays the same when the article is renamed, and is never sent to players. Every save is written beside the file and swapped in, so a crash can't leave half a file.

**Types:** place, person, faction, species, term, plot, scene, event, deity, item, monster, homebrew, session, overview.

| Field | Meaning |
|---|---|
| `name`, `type` | Required |
| `visibility` | `players` means every group knows it from the start. Anything else means hidden. New articles start hidden |
| `aliases` | Other names that links can use |
| `secret_name` | `true` when the name alone is a spoiler |
| `reveals` | Old. Lists typed into scenes become story beats until `beats.json` exists, and are ignored after that |
| `level`, `school`, `casting_time`, `range`, `components`, `duration`, `species`, `gender`, `height`, `weight`, `eyes`, `hair`, `skin` | Shown as a list of facts |

Only name, type and who can see it can be changed in the app. The rest are edited in the file.

### Writing format

| Syntax | Purpose | Players get |
|---|---|---|
| `[[Saltmere]]`, `[[Captain Vey\|the Captain]]` | Link by name or alias | A link if they know it, plain text if not |
| `:::dm #id` ... `:::` | DM-only section. The id is added when saving | Nothing, until revealed |
| `{dm: text}` | DM-only words inside a sentence. Can't be revealed on its own | Nothing |
| `:::hook` ... `:::` | Something that might happen | Nothing |
| `:::read-aloud` ... `:::` | Boxed text to read out | The text |
| `{todo: text}` | A gap to fill in | Nothing, and publishing warns about the hole |
| `{check insight 15}` | Skill check | The skill without the DC |
| `![[picture.png]]` | Picture | Nothing. Only the cover is sent |
| `# Line` | Subtitle of the article | The text |

- **One secret per block**, so each can be revealed alone. Blocks do not nest.
- A block that is never closed hides the rest of the article. An unknown block type counts as DM-only.
- A `{dm: }` note can hold other markers. It ends at its own closing brace, or hides the rest of its block if it has none.
- A link to something that doesn't exist is allowed. For the DM it is a button that starts the article.
- Renaming an article updates links to it, the outline, and chapter intros.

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

## 6. The DM's page

The buttons are split by what the DM is doing. Search is always there.

| Where | For | Holds |
|---|---|---|
| **Build** | Writing the world | Show articles, outline, story beats (planning them), to-dos, new article. Articles and intros show **Edit** |
| **Play** | Running a session, and looking after groups | The group at the table, story beats (reaching them), comments, player view, publish. Articles and DM-only blocks show **Reveal** |
| **Settings** | Rarely changed | Display, groups and their links, the player site, help |

- **The group is chosen once,** at the top of Play. Reveals, story beats and the player view all use it.
- In Play, anything that group already has is marked **✓ Known**. Something waiting for the next publish isn't, because they don't have it yet.
- The number on **Publish** counts the articles, intros and outros that would change for any group. The number of new comments shows on **Play** while in Build.
- Switching modes keeps the place in the book or the list of beats, and closes a panel that belongs to the other mode, asking first if it has unsaved changes.
- In Build, the button for a beat opens it for editing. In Play, it reveals it.
- **Windows** are for short jobs that need an answer: a new article, publishing, settings, filling in a to-do. **Side panels** are for work done while reading: editing, revealing, comments, to-dos. **Pages** need the whole screen: story beats and help.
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
- **Beats belong to the story and are shared. How far each group has got belongs to the group.** They are kept in different files, so a second group starts from the same beats with nothing reached.
- Beats have an expected order, but can be reached in any order. **Here now** is the last one a group reached.
- Reaching a beat shows its reveals with checkboxes, and then the usual preview of the exact text. If the reveal is refused, the beat isn't marked. If there is nothing new to reveal, it is simply marked.
- If something was left out, or added to the beat later, the page shows how much is left and offers it.
- Clearing a mark, or deleting a beat, never takes back what a group learned.
- A beat's article shows a button for it in the DM's book.
- Beats, notes and progress never reach players. A check looks for them in every published file.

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
| New articles | Hidden until shown | Forgetting to decide must not leak anything |
| Reveal and publish are separate | A reveal sends one thing, publish sends all edits | Revealing mid-session must not send half-written notes |
| Knowledge lives in the group | Not in the article | Several groups play the same world |
| Player pages | Static files with secrets already removed | Nothing to break into, and free to host |
| Host | Cloudflare Pages | One command to upload, and unlisted links work |
| Uploads | Automatic after each reveal or publish | Asked for: no manual step at the table |
| Choosing who sees an article | Waits for publish | Ticking a box while writing must not leak out with the next reveal |
| Checking the player's side | The real page, not a lookalike | A preview built separately could be wrong. It replaced the group tabs |
| Buttons split into Build, Play and Settings | One mode at a time, and the book's own buttons follow it | One bar with ten buttons mixed writing with running a session |
| Story beats in both modes | Planned in Build, reached in Play | Writing a beat is building. At the table, only the next reveal matters |
| Adding pins to maps | Only the DM, to start | Keeps players' pages read-only apart from comments |
| Maps | Shown whole. No uncovering as a group explores | Much simpler. It can be added later |
| Player names | Asked for on the page, not enforced | No accounts wanted. So nothing secret can depend on a name |
| Where comments live | A small service and database on Cloudflare, apart from the pages | Players need somewhere to write. The book keeps working without it |
| The DM's private comments | Never leave the DM's computer | They are often about secrets |
| Secrets for one player | Not planned | They would need a private link or sign-in for each player |
| Story beats | Their own page, shared by all groups, with progress kept in each group | Progress in one group must not affect another. Leaves room for group profiles |
| Matching to-dos | Always ask, never change silently | Identical words can need different answers |
| Rules edition | 2024 by default, 2014 for comparison | What the DM's games use |
| Packages | None in .NET, few in the front end | Light, and little to keep updated |

## 11. Known limits

- Publishing works on a real Cloudflare account since 27 December 2026. Comments have too, from a computer and a phone.
- The fact fields at the top of an article are not filtered. If a group knows the article, it sees all of them. Markers such as `{dm: }` don't work there.
- `{dm: }` notes, hooks and pictures can't be revealed. Only whole articles and `:::dm` blocks can.
- There is one person at the keyboard: no sign-in, and no protection if someone else uses the computer.
- No spelling tolerance in search, no offline copy, no rules content.

## 12. Tests

`test.cmd` runs plain checks with no test packages, each on its own copy of `sample-world/`. New rules about hiding or saving text need one. The sample world is the worked example:

| Group | Has learned | Must be true |
|---|---|---|
| New group | The town, the inn and one term | "doppelganger", "bribes" and "cellar" appear nowhere, and Captain Vey has no page |
| Later on | Also Captain Vey, and his `#doppelganger` block | That block reads as ordinary text. His `#loyalty` block does not appear |
| Any group | Captain Vey's `#loyalty` block | Publishing is blocked, because the text names the Drowned Choir (`secret_name`) |

One check makes sure no name from the real world has slipped into the code, docs or tests.

# Part 2: Next

## 13. Agreed features

In build order. Points marked **Proposed** are not confirmed yet.

### 13.1 Maps

- Upload a picture as a map. Zoom and drag it with a mouse, by touch, and with the keyboard.
- **Pins** have a position, size, color, name and note. A pin can link to an article when it is made, or later.
- Only the DM adds or moves pins, to start with.
- Maps go in both modes: made in Build, used in Play.
- **Each pin is DM only, or DM and players.** The server leaves DM-only pins out of a group's files, like everything else.
- **Pins and notes belong to a group**, so two groups can use one map differently. **Proposed:** a pin can also be for all groups, such as a city everyone knows.
- **Group markers** show where each group is now. Each group sees only its own.
- A linked pin's note shows at the end of its article, under the map's name, with a link to the pin.
- **Proposed:** a map is hidden until it is shown to a group, like an article. It is shown whole or not at all. Uncovering it as a group explores ("fog of war") may come later. Secrets drawn into the picture itself can't be hidden, so use a player copy of the map.
- Needs pictures to reach players for the first time. They get new, meaningless file names, and are made smaller if they are very large.
- Every pin is also in a list, for people who can't use the map itself.
- Brings the first part of **group profiles**: a page for each group with where it is on the map and in the story, and notes that are true only for it. A group's notes sit on top of the shared text and never edit it.

### 13.2 References

Two kinds, found and shown the same way:

| | Built-in rules | Uploaded documents |
|---|---|---|
| What | The free 2014 and 2024 rules (sections 14.1 to 14.3) | PDFs the DM adds, official or homemade |
| Players can see | Yes | **No, by default** |

- Link with `[[ref:Siren Song Lyre]]`. Clicking opens a card over the page with the entry, its book and page number, and a link to that page of the PDF.
- Uploading reads the text and finds headings, which become entries. Finding them is a guess that depends on the layout, so the DM can correct an entry: its name, where it starts and where it ends.
- Scanned pages with no text in them can't be read, only opened.
- **Documents and the text taken from them stay on the DM's computer.** Most official books may not be shared. They live in a `references/` folder outside both repos, and never go to the player site. The app says so when one is added.
- **Proposed:** players get the DM's own words about an item. A document the DM wrote or may share can be marked as shareable.
- An article can say which entry it is, so the card shows on the article for the DM.
- Needs a PDF reader in the DM's page: Mozilla's `pdf.js`. That is a new front-end package.

### 13.3 DM on a phone

- Wanted, but not if it complicates the rest. Play is most of what a phone needs, and it already fits one.
- **Proposed:** a private connection from the phone to the app on the DM's computer, using an existing tool such as Tailscale. Secrets stay on that computer, and Genesis itself only needs a setting (`AllowedHosts`). The computer has to be on.
- Not proposed: putting the DM's version online behind a login.

# Part 3: Older ideas, not built

## 14. Kept for later

### 14.1 Rules lookup

Conditions, spells, monsters and rules for both editions, searchable beside the world. `[[rule:frightened]]`, `[[monster:doppelganger]]` and `[[rule:exhaustion@2014]]` are reserved for this, and show as plain text today.

### 14.2 Where the rules would come from

Import once from the Open5e repository, folder `data/v2/wizards-of-the-coast`. Pin the import to a commit. Reviewed at commit `50dbe59` (4 December 2026).

| | 2014 | 2024 | Same name in both |
|---|---|---|---|
| Conditions | 15 | 15 | 15 |
| Skills | 18 | 18 | 18 |
| Spells | 319 | 339 | 317 |
| Monsters | 325 | 331 | 283 |
| General rules sections | 221 | 55 | 22 |

All data for both editions is under 1 MB compressed, so phones can carry both.

This is SRD content only, not the full published books. Anything else is a short entry written by the DM with a book and page reference. Both SRD versions are licensed under CC-BY-4.0, so the app and the player site must show the attribution statement from each SRD they include.

**Editions**

- Every rules entry is keyed by kind, slug **and** edition from the first import.
- The world has a default edition: **2024**.
- A rules card with a match in the other edition shows `2014 | 2024 | Compare`. Compare puts them side by side, or stacked on a phone.
- Matching is by name, plus a small hand-made list for renames, such as Flying Sword to Animated Flying Sword and Quipper to Piranha.
- Some old names have no single match. 2024 has no plain "Goblin", only Goblin Minion, Goblin Warrior and Goblin Boss. `[[monster:goblin]]` therefore offers a choice when saving.
- General rules sections were reorganized too much to pair automatically. They get no Compare button unless paired by hand.
- Switching edition changes rules lookups only. It never converts the DM's own stat blocks.

**What players could search**

Conditions, skills, spells, equipment, species, classes, feats and general rules. **Monsters and magic items are left out of the player build by default**, with a setting to include them.

### 14.3 Homebrew built on the rules

Rules entries are read-only. "Clone" copies one into a new world entry of type Monster or Item, with `based on` pointing to the original.

A cloned monster can also take single traits from others. For example, a Tyrannosaurus Rex with the Tarrasque's Reflective Carapace. Both are in the 2024 data.

Refer to a rule with a link instead of pasting its text. Pasted text goes stale: Shatter, for one, is worded differently in 2014 and 2024.

New spells, feats, species, subclasses and house rules are **Homebrew** entries. They appear in search beside the official rules, with a label. If a house rule fills in `changes rule`, the official rule's card shows a notice linking to it, so nobody reads the old version by mistake.

### 14.4 Extra fields for each type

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

**Scene** is what ties the setting to the plot. `leads to` links scenes into a storyline, including branches. `reveals` lists what the party learns there (built, section 4).

Event dates are free text ("3rd of Frostwane, 412") plus a sort number. A real in-world calendar can come later without changing the data.

### 14.5 Smaller ideas

- **Party notes:** something one group believes or changed ("Vey died in session 9"), without editing the article.
- **Player names:** a different name shown to players until the true one is revealed.
- **More blocks:** `:::sidebar`, `:::statblock`, and rollable `:::table`.
- **Book lists:** every article matching a type or parent place.
- **At the table:** pinned entries, quick notes, link previews, spelling tolerance, and an offline copy.
- **Later still:** storyline view of linked scenes, timeline, maps with pins, encounter builder.

### 14.6 The World Anvil import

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

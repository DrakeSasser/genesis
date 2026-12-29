# Genesis

A world-building app for D&D. You write small articles; Genesis compiles them into one book, filtered for the DM or for each group of players.

## Run it

Double-click `start.cmd`. It opens http://localhost:5210. Close the window to stop.

Needs the .NET 10 SDK. Node 22.12 or newer is only needed the first time after a fresh clone, or when the front end changes.

| Command | What it does |
|---|---|
| `start.cmd` | Builds the front end if it is missing or changed, then runs the app |
| `build-web.cmd` | Rebuilds the front end. `start.cmd` does this for you, also after a `git pull` |
| `connect-cloudflare.cmd` | Turns on live updates for players. Run once |
| `test.cmd` | Runs the checks on the sample world, and looks for names from your world in the code |

To work on the front end with live reload: run `start.cmd`, then `npm run dev` in `src/Genesis.Web`.

## Folders

| Folder | Contents |
|---|---|
| `world/` | Your world. Plain files, and the only copy. **Never committed here** |
| `sample-world/` | A tiny invented world for new clones, examples and tests |
| `references/` | Your own books (PDFs), and what Genesis found in them. **Never committed anywhere** |
| `publish/` | The player site, remade each time you publish. Never committed here |
| `src/Genesis.Core` | Reading articles, filtering, assembling the book, saving |
| `src/Genesis.Api` | The local web server |
| `src/Genesis.Web` | The book and editor (Svelte) |
| `tests/` | Checks for the rules that protect secrets and text |
| `docs/SPEC.md` | The design |
| `tools/` | The World Anvil converter |

## The world folder

| File | Contents |
|---|---|
| `articles/<type>/<name>.md` | One article each |
| `outline.txt` | The order of the book |
| `chapters/<chapter>.md` | A chapter's optional intro and outro |
| `groups.json` | Each player group, the articles it knows and the DM-only parts it has learned |
| `comments.json` | Your own comments, and a copy of players' |
| `beats.json` | The story beats, in order |
| `maps.json`, `maps/` | Maps and their pins, and their pictures |
| `world.json` | The book's title |
| `site.json` | The player site's address, and the key to its comments. Keep it private |
| `images/` | Pictures. `cover.svg` is for everyone, `cover-dm.svg` for the DM |

If you draw a new cover, use `#f7c843` for the sky, `#2b2838` for the ground and `#fff` for the city, and the Display settings will recolor it.

You can edit these in any editor while Genesis is running. If you also have the same article open in Genesis, it refuses to overwrite the newer version.

## To-dos

While editing, wrap a gap in `{todo: name the innkeeper}` (the **To-do** button does this). It shows highlighted in the book, players never see it, and **To-dos** lists them all.

Click a to-do to fill it in. If exactly the same one appears elsewhere, you can fill in those places at the same time. The same offer appears when you replace one while editing an article. To link several places on purpose, give them the same words.

## Source control

This repo holds the app only. `.gitignore` keeps `world/`, `references/` and `publish/` out. Run `test.cmd` before pushing: one check fails if a name from your world has slipped into the code or docs.

`world/` is the only copy of your writing, so back it up. The simplest way is its own **private** repo:

```
cd world
git init
git add .
git commit -m "My world"
```

Then create a private repository on GitHub and push to it. The two repos don't know about each other. On another computer, clone the app, then clone your world into a folder named `world` inside it. Books in `references` are in neither repo, so add those again on each computer.

## Who can see an article

A new article is hidden until you say otherwise. Tick **All players** or single groups when you create it, or later when editing. They get it when you next publish. DM-only parts stay hidden either way.

To check, choose **Play**, then **Player view**. It shows the real player page for any group, as it is now or as it will be after you publish.

## Players

**Set up once:** run `connect-cloudflare.cmd`. It signs you in to Cloudflare, names the site, and saves that name in `world/site.json`. It needs Node 22.19 or newer. After that, Genesis sends changes by itself.

1. Open **Settings > Groups** and add your groups. Then choose **Play > Publish** for the first time.
2. Send each group its link. Links stay the same until you replace them.
3. While you play, choose the group at the top of **Play**, then click **Reveal** on any article or DM-only block. You see the exact text first, and open player pages pick it up within about half a minute.

**Reveal and Publish are different on purpose.** A reveal sends only that article, even if you have unfinished edits elsewhere. Publish sends everything you have edited. Genesis remembers what was last published in `world/.published`.

**Story beats** help you plan this. Write them in **Build**. Each beat is a moment when the party learns something, with a list of what it reveals. When a group gets there, open **Story beats** in **Play**, choose **Mark reached** and you can reveal it all in one step. Each group's progress is kept separately.

The site holds only what each group has learned. DM text is removed before the files are written, not hidden in the page. A link isn't a password: anyone who has it can read that group's version.

**Without Cloudflare:** Publish still makes the `publish` folder, which you can upload to any web host as plain files.

## Maps

**Build > Maps** takes PNG, JPG, WebP, GIF, AVIF, BMP and SVG pictures, MP4 and WebM videos, and Universal VTT files (`.dd2vtt`, `.uvtt`, `.df2vtt`). Any shape works, up to 95 MB. About 4,000 pixels across is a good size.

- **Players get a flattened copy** no more than 4,096 pixels across, so hidden layers and photo details stay on this computer.
- **Moving maps over 25 MB** go to players as a still picture, because Cloudflare allows 25 MB for each file.
- **TIFF, HEIC, PSD and map makers' own project files** can't be opened. Export a picture instead.

Maps and pins start hidden. Show them with **Reveal** in Play, or tick who can see them and publish.

## References

**Build > References** takes PDFs of books you own: official ones, third-party ones and homebrew. Genesis finds the creatures, items, tables and sections in them, and you can search them from the main search box, in Build or Play.

- **Link to one** with `[[ref:Name]]`, or the **Book link** button. Clicking it opens that part of the page.
- **If an article is something from a book,** choose it under **In your books** while editing. You'll see it at the end of the article.
- **Fix anything it got wrong** with **Fix this entry**. It guesses from headings, so some names and edges will be off.
- **After an update that finds entries better,** add the same PDF again. That replaces the book's entries, so anything you corrected in it is lost.
- **Books made for printing** can take a few seconds to draw each page the first time. **Text** shows the words straight away.
- **The text has to be selectable.** You can still open a scan, but you have to mark out its entries yourself.

### What players see of your books

- **A plain link, `[[ref:Name]]`,** shows the book's name and page after it.
- **A link with your own words, `[[ref:Name|words]]`,** shows only those words, in case the source gives something away. Tick its box under the text to show the source too.
- **What an article is,** under **In your books**, stays private until you tick its box.
- **To let players open entries,** tick **Shareable** on the book. They only get entries you link to, in text they can see, and never the whole book. Do this for books you wrote or have permission to share. Buying one usually doesn't cover that.

Publishing shows you any new sources first. Page numbers are the PDF's own, so they can differ from the printed ones.

**The books stay on this computer.** The books are in `references/`, which is in neither repo, so back that folder up yourself if you've corrected a lot of entries.

## Comments

Open **Settings > Player site** and choose **Let players comment**. You can turn it off again there. This is a one-time step that adds a small database to your Cloudflare account. The free plan covers it.

After that, anyone can select text and choose **Comment**, or use the speech bubble beside an article's name. Players can write to their group and you, or only to you. Your own "Only you" comments never leave this computer.

## Not built yet

Built-in rules, the DM's version on a phone, party notes, and the block types in the spec beyond DM only, possible plot and read aloud.

The app only answers on this computer. It has no login, so don't expose it to a network.

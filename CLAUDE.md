# Genesis: notes for AI assistants

Read `docs/SPEC.md` before designing anything. Part 1 is what exists, Part 2 is what's next, Part 3 isn't built. **Update it in the same change as the code**, including the decisions table, and the Help pages if people would notice the change. `README.md` has the layout and commands.

- `world/` is the author's private writing, kept out of this repo. Never reword, tidy or "fix" it unless asked for that specific text.
- The model is "write small, read whole": short articles are the source, the book is compiled. Never make the book editable or keep a second copy.
- Filter first, then assemble. `BookBuilder` works from `ReadableArticle`, which only `ReadingFilter` creates. Don't pass it raw article text.
- A group can have its own version of an article. Anything made for a group starts from `World.For(group)`, never from the base. The base never overwrites or deletes what a group changed (spec, section 5a).
- When something is unclear or malformed, hide it from players.
- New rules about hiding or saving text need a check in `tests/Genesis.Tests`. Run them before finishing: `dotnet run --project tests/Genesis.Tests`.
- When a page changes, run its test in `tests/browser` (`python tests/browser/run.py maps`), and add what is new to it. A new feature gets its own file. GitHub runs everything on each push.
- Never put names, plots or text from `world/` into code, docs, tests or commit messages. Use `sample-world/` for examples. A check looks for names, but it can't tell a renamed plot from a new one, so don't retell one either: this repo is public.
- `references/` holds books the author bought, which may not be shared. It is in neither repo. Never put text or pictures from one in code, docs, tests or player pages, and never give `ReferenceStore` itself to anything that writes them, only `ISources`. Entries reach players only from a book the author has marked shareable.
- `rules/` holds the free rules (CC-BY-4.0), made by `tools/rules_import.py`. Don't edit the files or reword the text. Wherever the rules are shown, the credit must be too.
- Keep it light. No configuration screens, no template builder, and ask before adding a package.

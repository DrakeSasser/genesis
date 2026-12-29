# Genesis: notes for AI assistants

Read `docs/SPEC.md` before designing anything. Part 1 is what exists, Part 2 is what's next, Part 3 isn't built. **Update it in the same change as the code**, including the decisions table, and the Help pages if people would notice the change. `README.md` has the layout and commands.

- `world/` is the author's private writing, kept out of this repo. Never reword, tidy or "fix" it unless asked for that specific text.
- The model is "write small, read whole": short articles are the source, the book is compiled. Never make the book editable or keep a second copy.
- Filter first, then assemble. `BookBuilder` works from `ReadableArticle`, which only `ReadingFilter` creates. Don't pass it raw article text.
- When something is unclear or malformed, hide it from players.
- New rules about hiding or saving text need a check in `tests/Genesis.Tests`. Run them before finishing: `dotnet run --project tests/Genesis.Tests`.
- Never put names, plots or text from `world/` into code, docs, tests or commit messages. Use `sample-world/` for examples. A check looks for this.
- `references/` holds books the author bought, which may not be shared. It is in neither repo. Never put text or pictures from one in code, docs, tests or player pages, and never give `ReferenceStore` itself to anything that writes them, only `ISources`. Entries reach players only from a book the author has marked shareable.
- Keep it light. No configuration screens, no template builder, and ask before adding a package.

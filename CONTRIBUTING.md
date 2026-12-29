# Contributing

Corrections, clearer explanations and new exercises are all welcome.

## Propose a change

1. For a typo or a small fix, open a pull request directly. For anything larger, open an issue first, so
   nobody writes a lesson that does not fit.
2. Fork the repository, open it in its dev container and make the change on a branch.
3. Run the checks under [Check your change](#check-your-change).
4. Open a pull request that says what changes and why.

Found something wrong but have no time to fix it? An issue with the lesson, the command and what you saw
is just as useful. Report security problems privately, as described in [SECURITY.md](SECURITY.md).

Everyone follows the [code of conduct](CODE_OF_CONDUCT.md). By contributing, you agree that your work is
published under the [MIT license](LICENSE).

## Lesson layout

```
lessons/NN-short-name/
  README.md        the chapter: teaches the topic on its own
  notebook.ipynb   Python walkthrough
  app.cs           the same ideas as a .NET 10 single-file app
```

[Lesson 04](lessons/04-tools/README.md) is the reference. Read it before writing.

## The chapter must teach

A reader with no AI background should understand the topic from the README alone, without running
anything. A summary of bullets and tables is not a lesson.

1. **Header:** navigation, time, cost, prerequisites, and what you can do afterwards.
2. **The problem:** a concrete situation that shows why this topic exists.
3. **The idea:** an everyday analogy, then the mechanism.
4. **Concepts, from first principles,** in explanatory prose. Show the actual messages, data or code,
   and explain what each part is for.
5. **Real results:** output you captured by running the code, and what it means. Include a failure.
   Never invent output.
6. **Design guidance:** what to do, and why, with the mistake it prevents.
7. **On Azure:** how the concept maps to Microsoft Foundry and related services, with code where it helps.
8. **Do it:** how to run the notebook and app, and what to watch for.
9. **Trade-offs,** including when not to use the technique.
10. **Check yourself:** 4 to 6 questions, each with a collapsed answer in a `<details>` block.
11. **Key points** and **Read more**.

Expect 2,500 to 4,500 words. Length is not the goal: cut anything that does not help the reader.

## Quality bar: two readers, one chapter

Every chapter must work for someone who has never built with a model **and** for an experienced
engineer who wants depth. On top of the structure above:

1. **Start in plain words.** A short section, "In plain words", of 120 to 200 words with one original
   everyday analogy, no code and no jargon. A reader who stops there still has the right idea.
2. **Words you will meet.** A small table defining the chapter's new terms in one sentence each.
3. **Cover the whole concept.** Name the main variants and options a practitioner will encounter, even
   those the code does not use, and say when each applies.
4. **Common mistakes.** A table of symptom, likely cause and fix. Prefer mistakes we reproduced.
5. **The desk so far.** Two or three sentences on what the operations desk agent can now do that it
   could not before, and what is still missing.
6. **Easy to scan.** Short paragraphs, a picture or example at least every few screens, and no section
   that needs a term explained only later.
7. **Depth is optional to read.** Put advanced material under headings that say so.

## Writing rules

- Plain language. Define a term the first time you use it.
- Explain the "why" and the trade-offs, not only the API.
- Use prose to explain, tables to compare, lists for steps and checklists.
- Diagrams are images, not Mermaid: see [Diagrams](#diagrams).
- Lead with the Azure service where one exists, and show the free local way to try it.
- Link to Microsoft Learn for reference detail instead of copying it.
- Say clearly what is free and local, and what needs an Azure subscription. Mark preview features as preview.
- No em-dashes.
- Original text only.

## Diagrams

Diagrams are JSON specs in `lessons/NN-name/images/src/`, rendered to SVG and PNG with the
`scenario-diagrams` agent skill (theme `nocturne`), which also fails a diagram with overlapping or
unreadable content. Embed the PNG with descriptive alt text. Commit the spec and both outputs.

## Code rules

- Use the helpers in `shared/python/agentlab` and `shared/dotnet/AgentLab`; never build a model client in a lesson.
- Use the operations desk scenario and `data/`. All data is fictional.
- Lessons must run on the local model. Never assert on exact model wording.
- Cloud lessons must exit cleanly with a helpful message when Azure is not configured.
- Treat model output and tool arguments as untrusted input. Bound every loop.
- Python packages go in `requirements.txt`; .NET versions go in `Directory.Packages.props`.

## Check your change

```bash
python scripts/run_notebooks.py NN-short-name
cd lessons/NN-short-name && dotnet run app.cs
```

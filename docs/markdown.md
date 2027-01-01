# Enlight Markdown v1

`enlight-markdown-v1` is the dialect of text components from schema 2. It is CommonMark with a selected set of extensions, parsed once by [Markdown.cs](../src/Enlight.Application/Markdown.cs). It does not promise full compatibility with CommonMark or GitHub Flavored Markdown.

## Storage

```json
{ "dialect": "enlight-markdown-v1", "text": "## Before entry\n\nWear **protective footwear**.",
  "summary": "Why does this matter?", "detail": "Read the posted requirements for each zone." }
```

The source is what is stored. `text` and `detail` are Markdown; the title and `summary` are plain. The learner receives only parsed content (`summary`, `body`, `detail`), never the source. A dialect this build cannot read is kept as it is, noted in the preview and refused for publication.

Schema 1 text keeps its own meaning and is never rewritten by opening or saving. Converting it is an explicit, undoable edit that escapes everything schema 1 showed as typed.

## Syntax

| Syntax | Learner sees |
| --- | --- |
| Paragraphs, `#` to `######`, `*em*`, `**strong**`, `~~del~~` | The same semantic elements. Headings nest under the component's heading. |
| `-` and `1.` lists, `- [x]` task lists | Lists. Task marks are read-only illustrations and record nothing. |
| `>` quotes, `> [!NOTE]` (also TIP, IMPORTANT, WARNING, CAUTION) | Quotes and labelled callouts |
| `---`, `` `code` ``, fenced and indented code | A rule and literal code. There is no syntax highlighting. |
| Pipe tables with a header row | A table that scrolls on its own when narrow |
| `[^1]` footnotes, `Term` followed by `:   Meaning` | Footnotes with links both ways, definition lists |
| `[label](https://…)`, `http:`, `mailto:`, `<https://…>` | A link that opens apart from the course |
| `[label](enlight://lesson/<lesson-id>)` | A button to that lesson, subject to its locks |

Raw HTML stays visible text. Images and other addresses are not linked or fetched; only the label is shown. Nothing is fetched while parsing or previewing.

## Limits and diagnostics

Each field takes at most 100,000 characters and a limited depth of lists and quotes; more blocks publication. `raw-html`, `unsafe-link`, `unsupported-image` and `table-headers` are advice with a line and column. A lesson link to a lesson that is not in the course is a course finding.

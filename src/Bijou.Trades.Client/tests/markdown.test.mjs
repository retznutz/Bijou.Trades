import assert from 'node:assert/strict'
import { test } from 'node:test'
import { Window } from 'happy-dom'

const window = new Window()
globalThis.window = window
globalThis.document = window.document
const { survivesVisualEditing } = await import('../app/utils/markdown.ts')
const { slugify, urlOf, fromDay, toDay } = await import('../app/utils/text.ts')

const fence = '```'
const kept = {
  headings: '# One\n\n## Two\n\nWith **bold**, *em*, ~~gone~~ and `code`.\n',
  links: 'See [about](/about "About us") and <https://example.com>.\n',
  'named address': 'See [cart](shop:/cart).\n',
  image: '![A red boat](/media/boat.jpg "On the lake")\n',
  nested: '- a\n  - b\n    - c\n- d\n\n1. one\n2. two\n   - mixed\n',
  start: '3. three\n4. four\n',
  table: '| A | B |\n|---|--:|\n| 1 | **2** |\n| a \\| b | `x` |\n',
  code: `${fence}js\nconst a = 1 < 2 && "x"\n${fence}\n`,
  tasks: '- [ ] todo\n- [x] done\n',
  quote: '> quote\n>\n> - list in quote\n',
  breaks: 'line one  \nline two\n',
  escapes: 'Literal \\*stars\\* and 1\\. and \\# and a_b_c and 5 < 6 & 7.\n',
  'reference link': 'See [ref][x].\n\n[x]: https://example.com\n',
  'empty list item': '1. a\n2.\n3. c\n',
  'loose list': '- a\n\n  second para\n\n- b\n',
  'inline image': 'Text ![icon](/media/i.png) more text.\n',
  empty: ''
}
for (const [name, text] of Object.entries(kept)) {
  test(`${name} can be edited visually`, () => assert.equal(survivesVisualEditing(text), true))
}

const raw = {
  footnote: 'Text[^1].\n\n[^1]: Note here.\n',
  comment: 'a\n\n<!-- keep -->\n\nb\n',
  'fence in fence': `${fence}${'`'}md\n${fence}js\nx\n${fence}\n${fence}${'`'}\n`
}
for (const [name, text] of Object.entries(raw)) {
  test(`${name} opens as raw Markdown`, () => assert.equal(survivesVisualEditing(text), false))
}

test('slugs, addresses and dates', () => {
  assert.equal(slugify('  Crème & Brûlée! '), 'creme-brulee')
  assert.equal(urlOf('index'), '/')
  assert.equal(urlOf('articles/index'), '/articles')
  assert.equal(urlOf('articles/x'), '/articles/x')
  assert.equal(toDay(fromDay('2026-03-01')), '2026-03-01')
  assert.equal(fromDay('soon'), null)
})

import { MarkdownManager } from '@tiptap/markdown'
import StarterKit from '@tiptap/starter-kit'
import { TableKit } from '@tiptap/extension-table'
import Image from '@tiptap/extension-image'
import TaskList from '@tiptap/extension-task-list'
import TaskItem from '@tiptap/extension-task-item'
import { marked } from 'marked'

/** What the visual editor understands. Underline is off because Markdown has no such thing. */
export const extensions = [
  StarterKit.configure({
    underline: false,
    link: {
      openOnClick: false,
      // Also lets through names set in Settings, such as shop:/cart. The server drops the ones it doesn't know.
      isAllowedUri: (url, { defaultValidate }) =>
        defaultValidate(url) || /^(?!(javascript|data|vbscript):)[a-z][a-z0-9-]*:/.test(url ?? '')
    }
  }),
  TableKit,
  Image.configure({ inline: false }),
  TaskList,
  TaskItem.configure({ nested: true })
]

const manager = new MarkdownManager({ extensions })

const rendered = (markdown: string) =>
  (marked.parse(markdown, { async: false }) as string)
    .replace(/\s+/g, ' ')
    .replace(/> </g, '><')
    .trim()

/**
 * True when the visual editor can open this text and give back the same page. Text that fails, such as an HTML comment
 * or a code block holding another fence, is edited as raw Markdown so nothing is lost.
 */
export function survivesVisualEditing(markdown: string): boolean {
  if (!markdown.trim()) return true
  // The site publishes footnotes, but the parser used here reads them as plain text, so comparing wouldn't notice.
  if (/\[\^[^\]\s]+\]/.test(markdown)) return false
  try {
    return rendered(markdown) === rendered(manager.serialize(manager.parse(markdown)))
  } catch {
    return false
  }
}

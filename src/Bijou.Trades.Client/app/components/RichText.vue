<script setup lang="ts">
import { EditorContent, useEditor } from '@tiptap/vue-3'
import { Markdown } from '@tiptap/markdown'
import type { MediaItem } from '~/types/api'

const props = defineProps<{ label: string }>()
const model = defineModel<string>({ required: true })
let written = model.value

const editor = useEditor({
  extensions: [...extensions, Markdown],
  content: model.value,
  contentType: 'markdown',
  editorProps: {
    attributes: {
      class: 'prose-editor',
      role: 'textbox',
      'aria-multiline': 'true',
      'aria-label': props.label
    }
  },
  // Only typing writes back, so opening a page never reformats its file.
  onUpdate: ({ editor }) => {
    written = editor.getMarkdown()
    model.value = written
  }
})

watch(model, (value) => {
  if (value !== written) {
    written = value
    editor.value?.commands.setContent(value, { contentType: 'markdown', emitUpdate: false })
  }
})

const linkOpen = ref(false)
const linkUrl = ref('')
const picking = ref(false)

const styles = [
  { label: 'Paragraph', value: 0 },
  { label: 'Heading', value: 2 },
  { label: 'Subheading', value: 3 },
  { label: 'Small heading', value: 4 }
]
const style = computed({
  get: () => [2, 3, 4].find((level) => editor.value?.isActive('heading', { level })) ?? 0,
  set: (level) => {
    const chain = editor.value!.chain().focus()
    if (level) chain.setHeading({ level: level as 2 | 3 | 4 }).run()
    else chain.setParagraph().run()
  }
})

const run = (command: string) => {
  const chain = editor.value!.chain().focus() as unknown as Record<
    string,
    () => { run: () => void }
  >
  chain[command]!().run()
}
const tools = [
  { letter: 'B', label: 'Bold', mark: 'bold', command: 'toggleBold' },
  { letter: 'I', label: 'Italic', mark: 'italic', command: 'toggleItalic' },
  { icon: 'pi pi-code', label: 'Code', mark: 'code', command: 'toggleCode' },
  { icon: 'pi pi-list', label: 'Bulleted list', mark: 'bulletList', command: 'toggleBulletList' },
  {
    icon: 'pi pi-sort-numeric-down',
    label: 'Numbered list',
    mark: 'orderedList',
    command: 'toggleOrderedList'
  },
  { icon: 'pi pi-check-square', label: 'Checklist', mark: 'taskList', command: 'toggleTaskList' },
  { icon: 'pi pi-comment', label: 'Quote', mark: 'blockquote', command: 'toggleBlockquote' }
]
const more = computed(() => [
  {
    label: 'Insert table',
    command: () => editor.value!.chain().focus().insertTable({ rows: 3, cols: 2 }).run()
  },
  ...(editor.value?.isActive('table')
    ? [
        { label: 'Add row', command: () => run('addRowAfter') },
        { label: 'Add column', command: () => run('addColumnAfter') },
        { label: 'Delete row', command: () => run('deleteRow') },
        { label: 'Delete column', command: () => run('deleteColumn') },
        { label: 'Delete table', command: () => run('deleteTable') }
      ]
    : []),
  { label: 'Code block', command: () => run('toggleCodeBlock') },
  { label: 'Strikethrough', command: () => run('toggleStrike') },
  { label: 'Divider', command: () => run('setHorizontalRule') }
])
const menu = useTemplateRef('menu')

function openLink() {
  linkUrl.value = editor.value!.getAttributes('link').href ?? ''
  linkOpen.value = true
}

function saveLink() {
  const chain = editor.value!.chain().focus().extendMarkRange('link')
  const href = linkUrl.value.trim()
  if (!href) chain.unsetLink().run()
  else if (editor.value!.state.selection.empty && !editor.value!.isActive('link')) {
    chain
      .insertContent({ type: 'text', text: href, marks: [{ type: 'link', attrs: { href } }] })
      .run()
  } else chain.setLink({ href }).run()
  linkOpen.value = false
}

function insertImage(item: MediaItem) {
  // Alt text stays in the library, so correcting it there corrects every page.
  editor.value!.chain().focus().setImage({ src: item.url, alt: '' }).run()
}

/** Puts the cursor at the start of a top-level block. */
function focusBlock(index: number) {
  const instance = editor.value
  if (!instance) return
  const doc = instance.state.doc
  let position = 0
  for (let i = 0; i < Math.min(index, doc.childCount - 1); i++) position += doc.child(i).nodeSize
  instance
    .chain()
    .focus(position + 1)
    .run()
  const element = instance.view.nodeDOM(position)
  if (element instanceof Element) element.scrollIntoView({ block: 'center' })
}

defineExpose({ focusBlock })
</script>

<template>
  <div class="rich">
    <div class="tools" role="toolbar" :aria-label="`${label} formatting`">
      <Select
        v-model="style"
        :options="styles"
        option-label="label"
        option-value="value"
        size="small"
        aria-label="Text style"
      />
      <Button
        v-for="tool in tools"
        :key="tool.command"
        v-tooltip.top="tool.label"
        :icon="tool.icon"
        :aria-label="tool.label"
        :aria-pressed="editor?.isActive(tool.mark) ?? false"
        :severity="editor?.isActive(tool.mark) ? undefined : 'secondary'"
        text
        size="small"
        @click="run(tool.command)"
        ><span v-if="tool.letter" class="letter" :class="tool.mark" aria-hidden="true">{{
          tool.letter
        }}</span></Button
      >
      <Button
        v-tooltip.top="'Link'"
        icon="pi pi-link"
        aria-label="Link"
        severity="secondary"
        text
        size="small"
        @click="openLink"
      />
      <Button
        v-tooltip.top="'Image'"
        icon="pi pi-image"
        aria-label="Image"
        severity="secondary"
        text
        size="small"
        @click="picking = true"
      />
      <Button
        icon="pi pi-ellipsis-h"
        aria-label="More"
        aria-haspopup="true"
        severity="secondary"
        text
        size="small"
        @click="menu?.toggle($event)"
      />
      <Menu ref="menu" :model="more" popup />
    </div>
    <EditorContent :editor="editor" />
    <Dialog v-model:visible="linkOpen" modal header="Link" class="w-96">
      <form class="grid gap-4" @submit.prevent="saveLink">
        <FormField
          label="Address"
          for="link-url"
          help="A page such as /about, or a full address. Leave empty to remove the link."
        >
          <InputText id="link-url" v-model="linkUrl" autofocus fluid />
        </FormField>
        <Button type="submit" label="Set link" />
      </form>
    </Dialog>
    <MediaPicker v-model:visible="picking" images-only @pick="insertImage" />
  </div>
</template>

<style scoped>
.rich {
  border: 1px solid var(--p-form-field-border-color);
  border-radius: 4px;
  background: var(--p-form-field-background);
}

.rich:focus-within {
  border-color: var(--p-primary-color);
}

.tools {
  position: sticky;
  top: 0;
  z-index: 2;
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.1rem;
  padding: 0.25rem;
  border-bottom: 1px solid var(--p-content-border-color);
  border-radius: 4px 4px 0 0;
  background: var(--p-content-background);
}

.letter {
  width: 1em;
  font-family: Georgia, serif;
  font-size: 1.05rem;
  line-height: 1;
}

.letter.bold {
  font-weight: 800;
}

.letter.italic {
  font-style: italic;
}
</style>

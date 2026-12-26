<script setup lang="ts">
import { useConfirm } from 'primevue/useconfirm'
import type { FieldDefinition, Fields, PageDetail } from '~/types/api'
import { useSiteStore } from '~/stores/site'

const route = useRoute()
const site = useSiteStore()
const notify = useNotify()
const confirm = useConfirm()

const field = (
  name: string,
  label: string,
  kind: FieldDefinition['kind'],
  help = ''
): FieldDefinition => ({
  name,
  label,
  kind,
  help,
  required: name === 'title',
  ai: true,
  options: [],
  of: '',
  fields: []
})
const heading = [
  field('title', 'Title', 'text'),
  field(
    'description',
    'Description',
    'textarea',
    'One or two sentences. Used by search results, link previews and AI assistants.'
  )
]
const details = [
  field('image', 'Main image', 'image'),
  field('date', 'Date', 'date'),
  field('author', 'Author', 'text'),
  field('tags', 'Tags', 'tags')
]

/** The version on the server that this edit started from. Null for a page that doesn't exist yet. */
const saved = ref<PageDetail | null>(null)
const fields = ref<Fields>({})
const body = ref('')
const id = ref('')
const state = ref<'loading' | 'ready' | 'missing' | 'failed'>('loading')
const failure = ref('')
const errors = ref<Record<string, string>>({})
const saving = ref(false)
const theirs = ref<PageDetail | null>(null)
const comparing = ref(false)
const width = ref<'full' | 'phone'>('full')
const showPage = ref(false)
const revision = ref(0)
const autoId = ref(false)

const url = computed(() => '/' + [route.params.path ?? []].flat().filter(Boolean).join('/'))
const newType = computed(() => String(route.query.new ?? ''))
const type = computed(() => site.typeOf(String(fields.value.type ?? 'page')))
const typeFields = computed(
  () => type.value?.fields.filter((f) => !details.some((d) => d.name === f.name)) ?? []
)
/** Blank lines around the text carry no meaning, and the server tidies them on save. */
const trimLines = (text: string) => text.replace(/^\n+|\n+$/g, '')
const bodyChanged = computed(() => trimLines(body.value) !== trimLines(saved.value?.body ?? ''))

/** Only what changed is sent, so the rest of the file is left exactly as its author wrote it. */
const changes = computed(() => {
  const before = saved.value?.fields ?? {}
  const result: Fields = {}
  for (const key of new Set([...Object.keys(before), ...Object.keys(fields.value)])) {
    const next = isEmpty(fields.value[key]) ? null : fields.value[key]
    const old = isEmpty(before[key]) ? null : before[key]
    if (JSON.stringify(next) !== JSON.stringify(old)) result[key] = next
  }
  return result
})
const dirty = computed(
  () =>
    state.value === 'ready' &&
    (Object.keys(changes.value).length > 0 ||
      bodyChanged.value ||
      id.value !== (saved.value?.id ?? ''))
)
const edit = computed(() => ({
  id: saved.value?.id ?? null,
  newId: id.value,
  fields: changes.value,
  body: bodyChanged.value ? body.value : null,
  baseHash: saved.value?.hash ?? null
}))

const frameElement = useTemplateRef<HTMLIFrameElement>('frameElement')
const bodyEditor = useTemplateRef<{ focusAt: (block?: number, line?: number) => void }>(
  'bodyEditor'
)
const panel = useTemplateRef<HTMLElement>('panel')
let frame: PageFrame | null = null
let request: AbortController | null = null
let timer: ReturnType<typeof setTimeout> | undefined

function open(page: PageDetail) {
  saved.value = page
  fields.value = structuredClone(toRaw(page.fields))
  body.value = trimLines(page.body)
  id.value = page.id
  autoId.value = false
  errors.value = {}
  theirs.value = null
  revision.value++
  state.value = 'ready'
}

function start(typeName: string, at = '') {
  saved.value = null
  fields.value = {
    type: typeName,
    draft: true,
    ...(typeName === 'article' ? { date: toDay(new Date()) } : {})
  }
  body.value = ''
  id.value = at
  autoId.value = !at
  errors.value = {}
  theirs.value = null
  revision.value++
  state.value = 'ready'
}

async function load() {
  if (newType.value) {
    start(newType.value, url.value === '/' ? '' : url.value.slice(1))
    return
  }
  state.value = 'loading'
  try {
    open(await api<PageDetail>('page', { query: { url: url.value } }))
  } catch (error) {
    failure.value = (error as Error).message
    state.value = (error as ApiError).status === 404 ? 'missing' : 'failed'
  }
}

async function preview() {
  if (state.value !== 'ready' || !frame) return
  request?.abort()
  request = new AbortController()
  try {
    const html = await api<string>('preview', {
      method: 'POST',
      json: { ...edit.value, newId: id.value || 'new-page' },
      signal: request.signal
    })
    await frame.show(saved.value?.url ?? 'new', html)
  } catch (error) {
    if ((error as Error).name !== 'AbortError') notify.failed(error)
  }
}

async function save(baseHash = edit.value.baseHash) {
  if (saving.value) return
  if (!id.value) {
    errors.value = { title: 'Add a title.' }
    return
  }
  saving.value = true
  errors.value = {}
  const sent = JSON.stringify(edit.value)
  try {
    const page = await api<PageDetail>('page', {
      method: 'POST',
      json: { ...edit.value, baseHash }
    })
    // Typing continues while a save is on its way. Those keystrokes stay on screen and count as unsaved.
    if (JSON.stringify(edit.value) === sent) {
      saved.value = page
      fields.value = structuredClone(page.fields)
    } else {
      saved.value = page
    }
    theirs.value = null
    comparing.value = false
    autoId.value = false
    notify.done(page.draft ? 'Saved as a draft' : 'Saved and published')
    if (page.url !== url.value || newType.value)
      await navigateTo(`/edit${page.url}`, { replace: true })
  } catch (error) {
    const problem = error as ApiError
    if (problem.status === 409 && !problem.field && saved.value) await loadTheirs()
    else if (problem.field) errors.value = { [problem.field]: problem.message }
    else notify.failed(problem)
  } finally {
    saving.value = false
  }
}

async function loadTheirs() {
  try {
    const page = await api<PageDetail>('page', { query: { id: saved.value!.id } })
    if (page.hash === saved.value!.hash) return
    if (dirty.value) theirs.value = page
    else open(page)
  } catch (error) {
    notify.failed(error)
  }
}

function pick(target: FrameTarget) {
  showPage.value = false
  nextTick(() => {
    if (target.field === 'body') {
      const skipped = bodyChanged.value ? 1 : (saved.value?.body.match(/^\n*/)?.[0].length ?? 0)
      bodyEditor.value?.focusAt(target.block ?? 0, Math.max(1, (target.line ?? 1) - skipped))
      return
    }
    const row = panel.value?.querySelector(`[data-field="${CSS.escape(target.field!)}"]`)
    row?.scrollIntoView({ block: 'center' })
    row
      ?.querySelector<HTMLElement>(
        'input, textarea, [contenteditable="true"], [role="combobox"], button'
      )
      ?.focus()
  })
}

function onFocus(event: FocusEvent) {
  const name = (event.target as Element).closest('[data-field]')?.getAttribute('data-field')
  if (name) frame?.highlight(name)
}

function follow(path: string) {
  if (/^\/(media|assets)\/|\.(md|txt|xml)$/.test(path)) window.open(path, '_blank', 'noopener')
  else navigateTo(`/edit${path.replace(/^\/_cms.*/, '/')}`)
}

function viewAsVisitor() {
  if (saved.value?.draft) return
  sessionStorage.setItem('cmsVisitor', '1')
  window.location.href = saved.value?.url ?? '/'
}

function remove() {
  confirm.require({
    header: `Delete "${saved.value!.fields.title}"?`,
    message: 'The page goes offline straight away. A copy of the file stays on the server.',
    acceptProps: { label: 'Delete page', severity: 'danger' },
    rejectProps: { label: 'Keep it', severity: 'secondary', text: true },
    accept: async () => {
      try {
        await api('page', {
          method: 'DELETE',
          query: { id: saved.value!.id, hash: saved.value!.hash }
        })
        state.value = 'loading'
        notify.done('Page deleted')
        await navigateTo('/pages')
      } catch (error) {
        notify.failed(error)
      }
    }
  })
}

const mayLeave = () => !dirty.value || window.confirm('Leave without saving your changes?')

onBeforeRouteLeave(mayLeave)
onBeforeRouteUpdate((to) => {
  if (to.path === route.path && to.query.new === route.query.new) return true
  // Saving a renamed or new page moves to its address with nothing left unsaved.
  return mayLeave()
})

const beforeUnload = (event: BeforeUnloadEvent) => dirty.value && event.preventDefault()
const onKey = (event: KeyboardEvent) => {
  if ((event.metaKey || event.ctrlKey) && event.key === 's') {
    event.preventDefault()
    if (dirty.value) save()
  }
}

onMounted(() => {
  frame = new PageFrame(frameElement.value!, { onPick: pick, onFollow: follow })
  window.addEventListener('beforeunload', beforeUnload)
  window.addEventListener('keydown', onKey)
  load()
})
onBeforeUnmount(() => {
  clearTimeout(timer)
  request?.abort()
  window.removeEventListener('beforeunload', beforeUnload)
  window.removeEventListener('keydown', onKey)
})

watch([url, newType], () => {
  if (saved.value?.url === url.value && !newType.value) return
  load()
})
watch(
  () => fields.value.title,
  (title) => {
    if (autoId.value)
      id.value = [type.value?.folder, slugify(String(title ?? ''))].filter(Boolean).join('/')
  }
)
watch([edit, state], ([, now], [, before]) => {
  clearTimeout(timer)
  // The first look at a page appears at once; typing is gathered up.
  timer = setTimeout(preview, now === before ? 150 : 0)
})
site.onChange((change) => {
  if (saving.value || !saved.value) return
  if (change.pageIds.includes(saved.value.id)) loadTheirs()
  else if (state.value === 'ready') preview()
})
useHead({ title: () => `${fields.value.title || 'New page'} – Editor` })
</script>

<template>
  <div class="editor" :class="{ 'show-page': showPage }">
    <section class="side" aria-label="Edit page">
      <header class="side-head">
        <p class="address">{{ state === 'ready' ? urlOf(id || 'new-page') : url }}</p>
        <div class="flex">
          <a
            v-if="saved && !saved.draft"
            v-tooltip.bottom="'Markdown version'"
            :href="saved.markdownUrl"
            target="_blank"
            class="icon-link"
            aria-label="Open the Markdown version"
            ><i class="pi pi-hashtag" aria-hidden="true"
          /></a>
          <button
            v-if="saved && !saved.draft"
            v-tooltip.bottom="'View as visitor'"
            type="button"
            class="icon-link"
            aria-label="View as visitor"
            @click="viewAsVisitor"
          >
            <i class="pi pi-eye" aria-hidden="true" />
          </button>
        </div>
      </header>

      <div v-if="state === 'ready'" :key="revision" ref="panel" class="panel" @focusin="onFocus">
        <Message v-if="theirs" severity="warn">
          <p class="mb-2">Someone else changed this page while you were editing.</p>
          <div class="flex flex-wrap gap-2">
            <Button label="Compare" size="small" @click="comparing = true" />
            <Button
              label="Use their version"
              size="small"
              severity="secondary"
              @click="open(theirs)"
            />
          </div>
        </Message>
        <div v-for="item in heading" :key="item.name" :data-field="item.name">
          <FieldInput
            :id="`f-${item.name}`"
            v-model="fields[item.name]"
            :field="item"
            :error="errors[item.name]"
          />
        </div>
        <div v-for="item in typeFields" :key="item.name" :data-field="item.name">
          <FieldInput
            :id="`f-${item.name}`"
            v-model="fields[item.name]"
            :field="item"
            :error="errors[item.name]"
          />
        </div>
        <div data-field="body" class="grid gap-1.5">
          <p class="font-medium">Text</p>
          <MarkdownField id="f-body" ref="bodyEditor" v-model="body" label="Text" />
        </div>
        <h2 class="border-surface border-t pt-4">Page details</h2>
        <div v-for="item in details" :key="item.name" :data-field="item.name">
          <FieldInput
            :id="`f-${item.name}`"
            v-model="fields[item.name]"
            :field="item"
            :error="errors[item.name]"
          />
        </div>
        <FormField
          label="Address"
          for="f-id"
          :error="errors.id"
          :help="
            saved
              ? 'The old address will send visitors to the new one.'
              : 'Lowercase letters, numbers, dashes and slashes.'
          "
        >
          <InputText id="f-id" v-model="id" fluid :invalid="!!errors.id" @input="autoId = false" />
        </FormField>
        <FormField label="Content type" for="f-type" :error="errors.type">
          <Select
            v-model="fields.type"
            label-id="f-type"
            :options="site.types"
            option-label="label"
            option-value="name"
            fluid
            aria-labelledby="f-type-label"
          />
        </FormField>
        <Button
          v-if="saved"
          label="Delete page"
          severity="danger"
          text
          size="small"
          class="justify-self-start"
          @click="remove"
        />
      </div>

      <div v-else-if="state === 'missing'" class="panel">
        <h2>There is no page at this address</h2>
        <p>Create one here, or go back to the list of pages.</p>
        <Button
          v-for="kind in site.types"
          :key="kind.name"
          :label="`Create ${kind.label.toLowerCase()}`"
          severity="secondary"
          class="justify-self-start"
          @click="navigateTo({ path: route.path, query: { new: kind.name } })"
        />
      </div>
      <div v-else-if="state === 'failed'" class="panel">
        <Message severity="error">{{ failure }}</Message>
        <Button label="Try again" class="justify-self-start" @click="load" />
      </div>
      <div v-else class="panel">
        <ProgressSpinner class="!h-10 !w-10" aria-label="Loading page" />
      </div>

      <footer v-if="state === 'ready'" class="side-foot">
        <div class="flex items-center gap-2">
          <ToggleSwitch
            input-id="f-draft"
            :model-value="fields.draft === true"
            @update:model-value="fields.draft = $event"
          />
          <label for="f-draft">Draft</label>
        </div>
        <span class="status" :class="{ unsaved: dirty }" role="status">{{
          dirty ? 'Unsaved changes' : 'All changes saved'
        }}</span>
        <Button label="Save" :loading="saving" :disabled="!dirty" @click="save()" />
      </footer>
    </section>

    <section class="page" aria-label="Page preview">
      <div class="page-bar">
        <SelectButton
          v-model="width"
          :options="[
            { label: 'Desktop', value: 'full' },
            { label: 'Phone', value: 'phone' }
          ]"
          option-label="label"
          option-value="value"
          :allow-empty="false"
          size="small"
          aria-label="Preview width"
        />
        <span class="text-muted-color text-sm">Click anything on the page to edit it.</span>
      </div>
      <iframe
        v-show="state === 'ready'"
        ref="frameElement"
        title="Page being edited"
        :class="{ phone: width === 'phone' }"
      />
    </section>
    <Button
      class="swap"
      :label="showPage ? 'Edit' : 'Show page'"
      size="small"
      rounded
      @click="showPage = !showPage"
    />

    <Dialog
      v-model:visible="comparing"
      modal
      header="Two versions of this page"
      class="w-[min(72rem,96vw)]"
    >
      <div v-if="theirs" class="grid gap-4 md:grid-cols-2">
        <div class="grid content-start gap-2">
          <h2>Yours</h2>
          <p>{{ fields.title }}</p>
          <pre class="version">{{ body }}</pre>
          <Button
            label="Save mine over theirs"
            severity="danger"
            :loading="saving"
            class="justify-self-start"
            @click="save(theirs.hash)"
          />
        </div>
        <div class="grid content-start gap-2">
          <h2>Theirs</h2>
          <p>{{ theirs.fields.title }}</p>
          <pre class="version">{{ theirs.body.trimStart() }}</pre>
          <Button
            label="Use their version"
            class="justify-self-start"
            @click="(open(theirs), (comparing = false))"
          />
        </div>
      </div>
    </Dialog>
  </div>
</template>

<style scoped>
.editor {
  display: grid;
  grid-template-columns: 27rem minmax(0, 1fr);
  height: 100%;
}

.side {
  display: grid;
  grid-template-rows: auto minmax(0, 1fr) auto;
  min-height: 0;
  border-right: 1px solid var(--p-content-border-color);
}

.side-head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 0.5rem;
  min-height: 2.9rem;
  padding: 0.35rem 0.5rem 0.35rem 1.1rem;
  border-bottom: 1px solid var(--p-content-border-color);
}

.address {
  overflow: hidden;
  color: var(--p-text-muted-color);
  text-overflow: ellipsis;
  white-space: nowrap;
}

.icon-link {
  display: grid;
  place-items: center;
  width: 2.2rem;
  height: 2.2rem;
  border-radius: 4px;
  cursor: pointer;
}

.icon-link:hover {
  background: var(--p-content-hover-background);
}

.panel {
  display: grid;
  align-content: start;
  gap: 1.35rem;
  padding: 1.1rem;
  overflow-y: auto;
}

.panel > * {
  min-width: 0;
}

.side-foot {
  display: flex;
  align-items: center;
  gap: 0.9rem;
  padding: 0.7rem 1.1rem;
  border-top: 1px solid var(--p-content-border-color);
}

.status {
  margin-left: auto;
  color: var(--p-text-muted-color);
  font-size: 0.9rem;
}

.unsaved {
  color: var(--cms-unsaved);
  font-weight: 600;
}

.page {
  display: grid;
  grid-template-rows: auto minmax(0, 1fr);
  min-height: 0;
  background: var(--p-content-hover-background);
}

.page-bar {
  display: flex;
  align-items: center;
  gap: 0.9rem;
  min-height: 2.9rem;
  padding: 0.35rem 0.8rem;
  border-bottom: 1px solid var(--p-content-border-color);
  background: var(--p-content-background);
}

iframe {
  width: 100%;
  height: 100%;
  border: 0;
  background: #fff;
  color-scheme: light;
}

iframe.phone {
  width: 390px;
  margin-inline: auto;
}

.version {
  max-height: 50vh;
  padding: 0.7rem;
  overflow: auto;
  background: var(--p-content-hover-background);
  font-size: 0.85rem;
  white-space: pre-wrap;
}

.swap {
  display: none;
}

@media (max-width: 62rem) {
  .editor {
    grid-template-columns: minmax(0, 1fr);
  }

  .editor.show-page .side,
  .editor:not(.show-page) .page {
    display: none;
  }

  .swap {
    display: inline-flex;
    position: fixed;
    right: 1rem;
    bottom: 8.5rem;
  }
}
</style>

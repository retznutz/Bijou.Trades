<script setup lang="ts">
import { useConfirm } from 'primevue/useconfirm'
import type { ContentType } from '~/types/api'
import { useSiteStore } from '~/stores/site'

definePageMeta({ admin: true })
const site = useSiteStore()
const notify = useNotify()
const confirm = useConfirm()
const form = ref<ContentType | null>(null)
const isNew = ref(false)
const error = ref<ApiError | null>(null)
const busy = ref(false)
const errorFor = (field: string) => (error.value?.field === field ? error.value.message : undefined)
const uses = (name: string) => site.pages.filter((p) => p.type === name).length
const schemas = [
  'WebPage',
  'Article',
  'BlogPosting',
  'NewsArticle',
  'CollectionPage',
  'Product',
  'Service',
  'Event',
  'FAQPage',
  'AboutPage',
  'ContactPage'
]

function open(type: ContentType) {
  form.value = structuredClone(toRaw(type))
  isNew.value = false
  error.value = null
}

function create() {
  form.value = { name: '', label: '', folder: '', schema: 'WebPage', fields: [] }
  isNew.value = true
  error.value = null
}

async function save() {
  const type = form.value!
  if (isNew.value) type.name = slugify(type.label)
  busy.value = true
  error.value = null
  try {
    if (isNew.value && site.typeOf(type.name))
      throw new ApiError('There is already a type with that name.', 409, 'name')
    await api(`types/${encodeURIComponent(type.name)}`, { method: 'PUT', json: type })
    await site.load()
    isNew.value = false
    notify.done('Content type saved')
  } catch (e) {
    error.value = e as ApiError
  } finally {
    busy.value = false
  }
}

function remove() {
  const { name, label } = form.value!
  confirm.require({
    header: `Delete the type "${label}"?`,
    message: 'Its templates stay in the theme folder.',
    acceptProps: { label: 'Delete type', severity: 'danger' },
    rejectProps: { label: 'Keep it', severity: 'secondary', text: true },
    accept: async () => {
      try {
        await api(`types/${encodeURIComponent(name)}`, { method: 'DELETE' })
        form.value = null
        await site.load()
        notify.done('Content type deleted')
      } catch (e) {
        notify.failed(e)
      }
    }
  })
}
</script>

<template>
  <main class="grid content-start gap-6 p-6 lg:grid-cols-[16rem_minmax(0,52rem)]">
    <div class="grid content-start gap-3">
      <h1>Content types</h1>
      <p class="text-muted-color">Each type decides which fields a page has.</p>
      <ul class="grid gap-1">
        <li v-for="type in site.types" :key="type.name">
          <button
            type="button"
            class="hover:bg-emphasis w-full cursor-pointer rounded px-3 py-2 text-left aria-[current]:bg-emphasis aria-[current]:font-medium"
            :aria-current="form?.name === type.name && !isNew ? 'true' : undefined"
            @click="open(type)"
          >
            {{ type.label }}
            <span class="text-muted-color text-sm font-normal">{{
              uses(type.name) === 1 ? '1 page' : `${uses(type.name)} pages`
            }}</span>
          </button>
        </li>
      </ul>
      <Button label="New type" icon="pi pi-plus" class="justify-self-start" @click="create" />
    </div>
    <form v-if="form" class="grid content-start gap-5" @submit.prevent="save">
      <Message v-if="error && !['name', 'folder'].includes(error.field ?? '')" severity="error">{{
        error.message
      }}</Message>
      <div class="grid gap-4 md:grid-cols-3">
        <FormField label="Name" for="type-label" :error="errorFor('name')">
          <InputText id="type-label" v-model="form.label" fluid />
        </FormField>
        <FormField
          label="Folder for new pages"
          for="type-folder"
          help="Also the start of their address."
          :error="errorFor('folder')"
        >
          <InputText id="type-folder" v-model="form.folder" fluid placeholder="Top level" />
        </FormField>
        <FormField label="Search engine type" for="type-schema" help="From schema.org.">
          <Select v-model="form.schema" label-id="type-schema" :options="schemas" editable fluid />
        </FormField>
      </div>
      <h2>Fields</h2>
      <p class="text-muted-color">
        Every page already has a title, description, main image, date, author, tags and text.
      </p>
      <FieldDesigner v-model="form.fields" />
      <div class="flex gap-2">
        <Button type="submit" label="Save type" :loading="busy" />
        <Button
          v-if="!isNew"
          type="button"
          label="Delete type"
          severity="danger"
          text
          @click="remove"
        />
      </div>
    </form>
  </main>
</template>

<script setup lang="ts">
import type { MediaItem } from '~/types/api'

const props = defineProps<{ imagesOnly?: boolean }>()
const emit = defineEmits<{ open: [item: MediaItem] }>()
const items = ref<MediaItem[]>([])
const search = ref('')
const uploading = ref(0)
const over = ref(false)
const loaded = ref(false)
const input = useTemplateRef<HTMLInputElement>('input')
const notify = useNotify()

const shown = computed(() => {
  const words = search.value.toLowerCase().split(/\s+/).filter(Boolean)
  return items.value.filter((item) => {
    const text = `${item.path} ${item.alt} ${item.caption} ${item.description}`.toLowerCase()
    return (!props.imagesOnly || item.width > 0) && words.every((word) => text.includes(word))
  })
})

async function load() {
  try {
    items.value = await api<MediaItem[]>('media')
  } catch (error) {
    notify.failed(error)
  } finally {
    loaded.value = true
  }
}

async function upload(files: FileList | null | undefined) {
  const list = [...(files ?? [])]
  uploading.value += list.length
  let last: MediaItem | undefined
  for (const file of list) {
    try {
      last = await api<MediaItem>('media', { method: 'POST', query: { name: file.name }, file })
    } catch (error) {
      notify.failed(new Error(`${file.name}: ${(error as Error).message}`))
    } finally {
      uploading.value--
    }
  }
  if (input.value) input.value.value = ''
  await load()
  // A single upload goes straight to its description, while the person still has the image in mind.
  if (list.length === 1 && last && (!props.imagesOnly || last.width > 0)) emit('open', last)
}

function drop(event: DragEvent) {
  over.value = false
  upload(event.dataTransfer?.files)
}

onMounted(load)
defineExpose({ load })
</script>

<template>
  <div
    class="grid gap-4"
    :class="{ 'drop-over': over }"
    @dragover.prevent="over = true"
    @dragleave.self="over = false"
    @drop.prevent="drop"
  >
    <div class="flex flex-wrap items-center gap-3">
      <InputText
        v-model="search"
        placeholder="Search names and descriptions"
        aria-label="Search media"
        class="w-72"
      />
      <Button label="Upload" icon="pi pi-upload" :loading="uploading > 0" @click="input?.click()" />
      <input
        ref="input"
        type="file"
        multiple
        hidden
        accept="image/jpeg,image/png,image/webp,image/gif,application/pdf"
        data-testid="upload"
        @change="upload(input?.files)"
      />
      <span class="text-muted-color text-sm"
        >Or drop files here. JPG, PNG, WebP, GIF or PDF, up to 25 MB.</span
      >
    </div>
    <ul v-if="shown.length" class="grid-list">
      <li v-for="item in shown" :key="item.path">
        <button type="button" class="tile" @click="emit('open', item)">
          <img v-if="item.thumbnail" :src="item.thumbnail" alt="" loading="lazy" />
          <span v-else class="file"><i class="pi pi-file-pdf" aria-hidden="true" /></span>
          <span class="name">{{ item.path.split('/').pop() }}</span>
          <span v-if="item.width && !item.alt && !item.decorative" class="missing"
            >Needs alt text</span
          >
        </button>
      </li>
    </ul>
    <p v-else-if="loaded" class="text-muted-color py-8">
      {{
        search
          ? 'No files match that search.'
          : 'No files yet. Upload an image to use it on a page.'
      }}
    </p>
  </div>
</template>

<style scoped>
.grid-list {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(9.5rem, 1fr));
  gap: 1rem;
}

.tile {
  display: grid;
  gap: 0.35rem;
  width: 100%;
  text-align: left;
  cursor: pointer;
}

.tile img,
.file {
  display: grid;
  place-items: center;
  width: 100%;
  height: 7rem;
  object-fit: contain;
  background: var(--p-content-hover-background);
}

.tile:hover img,
.tile:hover .file {
  outline: 2px solid var(--p-primary-color);
}

.file i {
  font-size: 2rem;
}

.name {
  overflow-wrap: anywhere;
  font-size: 0.85rem;
}

.missing {
  color: var(--cms-unsaved);
  font-size: 0.8rem;
}

.drop-over {
  outline: 2px dashed var(--p-primary-color);
  outline-offset: 0.5rem;
}
</style>

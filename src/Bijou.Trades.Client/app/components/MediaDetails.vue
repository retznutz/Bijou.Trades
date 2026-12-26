<script setup lang="ts">
import type { MediaItem } from '~/types/api'

/** Describes one file. With requireAlt, an image can't be used until it has alt text or is marked decorative. */
const props = defineProps<{ item: MediaItem; requireAlt?: boolean; action: string }>()
const emit = defineEmits<{ saved: [item: MediaItem] }>()
const form = reactive({ alt: '', caption: '', description: '', decorative: false })
const busy = ref(false)
const notify = useNotify()

watch(
  () => props.item,
  ({ alt, caption, description, decorative }) =>
    Object.assign(form, { alt, caption, description, decorative }),
  { immediate: true }
)

const missing = computed(
  () => !!props.requireAlt && props.item.width > 0 && !form.decorative && !form.alt.trim()
)

async function save() {
  busy.value = true
  try {
    emit(
      'saved',
      await api<MediaItem>('media', { method: 'PUT', query: { path: props.item.path }, json: form })
    )
  } catch (error) {
    notify.failed(error)
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <form class="grid gap-4" @submit.prevent="save">
    <template v-if="item.width">
      <img
        :src="item.thumbnail ?? item.versionedUrl"
        alt=""
        class="bg-emphasis max-h-60 w-full object-contain"
      />
      <FormField
        label="Alt text"
        for="media-alt"
        help="What the image shows, in one sentence. Read by screen readers and AI assistants."
      >
        <Textarea
          id="media-alt"
          v-model="form.alt"
          rows="2"
          auto-resize
          fluid
          :disabled="form.decorative"
        />
      </FormField>
      <div class="flex items-center gap-2">
        <Checkbox v-model="form.decorative" input-id="media-decorative" binary />
        <label for="media-decorative">Decorative. The page loses nothing without it.</label>
      </div>
      <FormField label="Caption" for="media-caption" help="Shown under the image.">
        <InputText id="media-caption" v-model="form.caption" fluid />
      </FormField>
    </template>
    <FormField
      label="Long description"
      for="media-description"
      help="For charts and diagrams. Published in both the HTML and Markdown versions."
    >
      <Textarea id="media-description" v-model="form.description" rows="3" auto-resize fluid />
    </FormField>
    <p v-if="missing" class="text-sm">Add alt text or mark the image as decorative to use it.</p>
    <Button
      type="submit"
      :label="action"
      :loading="busy"
      :disabled="missing"
      class="justify-self-start"
    />
  </form>
</template>

<script setup lang="ts">
import type { MediaItem } from '~/types/api'

defineProps<{ imagesOnly?: boolean }>()
const visible = defineModel<boolean>('visible', { required: true })
const emit = defineEmits<{ pick: [item: MediaItem] }>()
const chosen = ref<MediaItem | null>(null)

function open(item: MediaItem) {
  if (item.width && !item.alt && !item.decorative) chosen.value = item
  else done(item)
}

function done(item: MediaItem) {
  chosen.value = null
  visible.value = false
  emit('pick', item)
}
</script>

<template>
  <Dialog
    v-model:visible="visible"
    modal
    :header="chosen ? 'Describe this image' : 'Choose an image'"
    class="w-[min(56rem,94vw)]"
    @hide="chosen = null"
  >
    <div v-if="chosen" class="grid max-w-xl gap-4">
      <MediaDetails :item="chosen" require-alt action="Save and use image" @saved="done" />
      <Button
        label="Choose a different image"
        text
        class="justify-self-start"
        @click="chosen = null"
      />
    </div>
    <MediaBrowser v-else :images-only="imagesOnly" @open="open" />
  </Dialog>
</template>

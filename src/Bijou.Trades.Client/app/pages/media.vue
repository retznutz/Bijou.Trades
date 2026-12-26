<script setup lang="ts">
import { useConfirm } from 'primevue/useconfirm'
import type { MediaItem } from '~/types/api'

const browser = useTemplateRef<{ load: () => Promise<void> }>('browser')
const item = ref<MediaItem | null>(null)
const usage = ref<{ id: string; title: string; url: string }[]>([])
const notify = useNotify()
const confirm = useConfirm()

async function open(next: MediaItem) {
  item.value = next
  usage.value = []
  usage.value = await api('media/usage', { query: { path: next.path } })
}

async function saved() {
  item.value = null
  notify.done('Description saved')
  await browser.value?.load()
}

function remove() {
  const { path } = item.value!
  const pages = usage.value.length
  confirm.require({
    header: 'Delete this file?',
    message: pages
      ? `It is used on ${pages === 1 ? '1 page' : `${pages} pages`}, which will be left with a missing image.`
      : 'It is not used on any page.',
    acceptProps: { label: 'Delete file', severity: 'danger' },
    rejectProps: { label: 'Keep it', severity: 'secondary', text: true },
    accept: async () => {
      try {
        await api('media', { method: 'DELETE', query: { path, force: true } })
        item.value = null
        notify.done('File deleted')
        await browser.value?.load()
      } catch (error) {
        notify.failed(error)
      }
    }
  })
}
</script>

<template>
  <main class="grid content-start gap-5 p-6">
    <h1>Media</h1>
    <MediaBrowser ref="browser" @open="open" />
    <Dialog
      :visible="!!item"
      modal
      :header="item?.path"
      class="w-[min(38rem,94vw)]"
      @update:visible="item = null"
    >
      <div v-if="item" class="grid gap-5">
        <p class="text-muted-color text-sm">
          <template v-if="item.width">{{ item.width }} by {{ item.height }} pixels, </template
          >{{ fileSize(item.size) }}. Address: <code>{{ item.url }}</code>
        </p>
        <MediaDetails :item="item" action="Save description" @saved="saved" />
        <div v-if="usage.length" class="grid gap-1">
          <h2>Used on</h2>
          <NuxtLink
            v-for="page in usage"
            :key="page.id"
            :to="`/edit${page.url}`"
            class="text-primary underline"
            >{{ page.title }}</NuxtLink
          >
        </div>
        <Button
          label="Delete file"
          severity="danger"
          text
          class="justify-self-start"
          @click="remove"
        />
      </div>
    </Dialog>
  </main>
</template>

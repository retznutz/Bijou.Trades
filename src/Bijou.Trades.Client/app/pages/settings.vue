<script setup lang="ts">
import type { SiteSettings } from '~/types/api'

definePageMeta({ admin: true })
const notify = useNotify()
const form = ref<SiteSettings | null>(null)
const redirects = ref<{ from: string; to: string }[]>([])
const links = ref<{ name: string; address: string }[]>([])
const error = ref<ApiError | null>(null)
const busy = ref(false)
const errorFor = (field: string) => (error.value?.field === field ? error.value.message : undefined)

async function load() {
  form.value = await api<SiteSettings>('settings')
  redirects.value = Object.entries(form.value.redirects).map(([from, to]) => ({ from, to }))
  links.value = Object.entries(form.value.links).map(([name, address]) => ({ name, address }))
}

async function save() {
  busy.value = true
  error.value = null
  try {
    const rows = redirects.value.filter((r) => r.from.trim() || r.to.trim())
    await api('settings', {
      method: 'PUT',
      json: {
        ...form.value,
        redirects: Object.fromEntries(rows.map((r) => [r.from.trim(), r.to.trim()])),
        links: Object.fromEntries(
          links.value
            .filter((l) => l.name.trim() || l.address.trim())
            .map((l) => [l.name.trim(), l.address.trim()])
        )
      }
    })
    await load()
    notify.done('Settings saved and published')
  } catch (e) {
    error.value = e as ApiError
    if (!error.value.field) notify.failed(e)
  } finally {
    busy.value = false
  }
}

onMounted(() => load().catch(notify.failed))
</script>

<template>
  <main class="p-6">
    <form v-if="form" class="grid max-w-2xl gap-8" @submit.prevent="save">
      <h1>Settings</h1>
      <section class="grid gap-4">
        <FormField label="Site name" for="s-name" :error="errorFor('name')"
          ><InputText id="s-name" v-model="form.name" fluid
        /></FormField>
        <FormField
          label="What the site is about"
          for="s-description"
          help="One or two sentences. AI assistants read this first."
        >
          <Textarea id="s-description" v-model="form.description" rows="2" auto-resize fluid />
        </FormField>
        <FormField
          label="Public address"
          for="s-url"
          help="Used for links in sitemaps and Markdown files."
          :error="errorFor('baseUrl')"
        >
          <InputText id="s-url" v-model="form.baseUrl" fluid placeholder="https://example.com" />
        </FormField>
        <FormField label="Language code" for="s-lang"
          ><InputText id="s-lang" v-model="form.language" class="w-32"
        /></FormField>
      </section>

      <section class="grid gap-3">
        <h2>Menu</h2>
        <div v-for="(item, index) in form.menu" :key="index" class="flex items-center gap-2">
          <InputText
            v-model="item.label"
            :aria-label="`Menu item ${index + 1} text`"
            placeholder="Text"
            class="flex-1"
          />
          <InputText
            v-model="item.url"
            :aria-label="`Menu item ${index + 1} address`"
            placeholder="/address"
            class="flex-1"
          />
          <Button
            type="button"
            icon="pi pi-arrow-up"
            aria-label="Move up"
            severity="secondary"
            text
            :disabled="index === 0"
            @click="move(form.menu, index, -1)"
          />
          <Button
            type="button"
            icon="pi pi-trash"
            aria-label="Remove menu item"
            severity="secondary"
            text
            @click="form.menu.splice(index, 1)"
          />
        </div>
        <Button
          type="button"
          label="Add menu item"
          icon="pi pi-plus"
          severity="secondary"
          size="small"
          class="justify-self-start"
          @click="form.menu.push({ label: '', url: '' })"
        />
      </section>

      <section class="grid gap-3">
        <h2>Named addresses</h2>
        <p class="text-muted-color">
          Give another site or an email address a short name, then use the name in any link. With
          <code>shop</code> set to https://shop.example.com, a link to <code>shop:/cart</code> goes
          to https://shop.example.com/cart. Change the address here and every link follows.
        </p>
        <p v-if="errorFor('links')" class="text-red-600 dark:text-red-400" role="alert">
          {{ errorFor('links') }}
        </p>
        <div v-for="(row, index) in links" :key="index" class="flex items-center gap-2">
          <InputText
            v-model="row.name"
            :aria-label="`Named address ${index + 1} name`"
            placeholder="shop"
            class="w-40"
          />
          <InputText
            v-model="row.address"
            :aria-label="`Named address ${index + 1} address`"
            placeholder="https://shop.example.com"
            class="flex-1"
          />
          <Button
            type="button"
            icon="pi pi-trash"
            aria-label="Remove named address"
            severity="secondary"
            text
            @click="links.splice(index, 1)"
          />
        </div>
        <Button
          type="button"
          label="Add named address"
          icon="pi pi-plus"
          severity="secondary"
          size="small"
          class="justify-self-start"
          @click="links.push({ name: '', address: '' })"
        />
      </section>

      <section class="grid gap-4">
        <h2>AI assistants</h2>
        <p class="text-muted-color">
          Every page has a Markdown version at its address plus .md, and any client that asks for
          Markdown gets it. Google and Bing always get HTML.
        </p>
        <div class="flex items-center gap-3">
          <ToggleSwitch v-model="form.ai.serveMarkdownToBots" input-id="s-bots-on" />
          <label for="s-bots-on">Also send Markdown to these AI bots at the normal address</label>
        </div>
        <FormField
          label="AI bots"
          for="s-bots"
          help="Part of the name each bot sends. Press Enter after each one."
        >
          <AutoComplete
            v-model="form.ai.bots"
            input-id="s-bots"
            multiple
            :typeahead="false"
            fluid
            :disabled="!form.ai.serveMarkdownToBots"
          />
        </FormField>
        <FormField
          label="Ask these bots to stay away"
          for="s-blocked"
          help="Listed in robots.txt. Well-behaved bots follow it."
        >
          <AutoComplete
            v-model="form.ai.blocked"
            input-id="s-blocked"
            multiple
            :typeahead="false"
            fluid
          />
        </FormField>
      </section>

      <section class="grid gap-3">
        <h2>Redirects</h2>
        <p class="text-muted-color">Added for you when a page's address changes.</p>
        <p v-if="errorFor('redirects')" class="text-red-600 dark:text-red-400" role="alert">
          {{ errorFor('redirects') }}
        </p>
        <div v-for="(row, index) in redirects" :key="index" class="flex items-center gap-2">
          <InputText
            v-model="row.from"
            :aria-label="`Redirect ${index + 1} old address`"
            placeholder="/old"
            class="flex-1"
          />
          <span>to</span>
          <InputText
            v-model="row.to"
            :aria-label="`Redirect ${index + 1} new address`"
            placeholder="/new"
            class="flex-1"
          />
          <Button
            type="button"
            icon="pi pi-trash"
            aria-label="Remove redirect"
            severity="secondary"
            text
            @click="redirects.splice(index, 1)"
          />
        </div>
        <Button
          type="button"
          label="Add redirect"
          icon="pi pi-plus"
          severity="secondary"
          size="small"
          class="justify-self-start"
          @click="redirects.push({ from: '', to: '' })"
        />
      </section>
      <Button type="submit" label="Save settings" :loading="busy" class="justify-self-start" />
    </form>
  </main>
</template>

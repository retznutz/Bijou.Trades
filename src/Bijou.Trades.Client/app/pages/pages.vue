<script setup lang="ts">
import { useSiteStore } from '~/stores/site'

const site = useSiteStore()
const search = ref('')
const menu = useTemplateRef('menu')
const rows = computed(() => {
  const text = search.value.toLowerCase()
  return site.pages.filter((p) => `${p.title} ${p.url}`.toLowerCase().includes(text))
})
const kinds = computed(() =>
  site.types.map((type) => ({
    label: type.label,
    command: () => navigateTo({ path: '/edit/', query: { new: type.name } })
  }))
)
const labelOf = (type: string) => site.typeOf(type)?.label ?? type
</script>

<template>
  <main class="grid content-start gap-5 p-6">
    <div class="flex flex-wrap items-center gap-3">
      <h1 class="mr-auto">Pages</h1>
      <InputText
        v-model="search"
        placeholder="Search titles and addresses"
        aria-label="Search pages"
        class="w-72"
      />
      <Button
        label="New page"
        icon="pi pi-plus"
        aria-haspopup="true"
        @click="menu?.toggle($event)"
      />
      <Menu ref="menu" :model="kinds" popup />
    </div>
    <Message v-if="site.problems.length" severity="warn">
      <p class="font-medium">
        Some files need attention. The last good version of each stays online.
      </p>
      <ul class="mt-1 list-disc pl-5">
        <li v-for="problem in site.problems" :key="problem">{{ problem }}</li>
      </ul>
    </Message>
    <DataTable
      :value="rows"
      data-key="id"
      sort-field="updated"
      :sort-order="-1"
      size="small"
      paginator
      :rows="50"
      :always-show-paginator="false"
    >
      <template #empty>{{
        search ? 'No pages match that search.' : 'No pages yet. Create one to get started.'
      }}</template>
      <Column field="title" header="Title" sortable>
        <template #body="{ data }">
          <NuxtLink
            :to="`/edit${data.url}`"
            class="text-primary font-medium underline-offset-2 hover:underline"
            >{{ data.title }}</NuxtLink
          >
          <Tag v-if="data.draft" value="Draft" severity="warn" class="ml-2" />
        </template>
      </Column>
      <Column field="url" header="Address" sortable />
      <Column field="type" header="Type" sortable>
        <template #body="{ data }">{{ labelOf(data.type) }}</template>
      </Column>
      <Column field="updated" header="Updated" sortable />
    </DataTable>
  </main>
</template>

<script setup lang="ts">
import type { FieldDefinition, Fields, MediaItem } from '~/types/api'
import { useSiteStore } from '~/stores/site'

const props = defineProps<{ field: FieldDefinition; id: string; error?: string }>()
const model = defineModel<unknown>()
const site = useSiteStore()
const picking = ref(false)

const text = computed({
  get: () => (isEmpty(model.value) ? '' : String(model.value)),
  set: (v) => (model.value = v)
})
const number = computed({
  get: () => (typeof model.value === 'number' ? model.value : null),
  set: (v) => (model.value = v)
})
const day = computed({
  get: () => fromDay(model.value),
  set: (v) => (model.value = v ? toDay(v) : '')
})
const tags = computed({
  get: () => (Array.isArray(model.value) ? model.value.map(String) : []),
  set: (v: string[]) => (model.value = [...new Set(v.map((t) => t.trim()).filter(Boolean))])
})
const entries = computed(() => (Array.isArray(model.value) ? (model.value as Fields[]) : []))
const targets = computed(() =>
  site.pages
    .filter((p) => !props.field.of || p.type === props.field.of)
    .map((p) => ({ label: p.title, value: p.id }))
)

const setEntries = (change: (list: Fields[]) => void) => {
  const list = entries.value.map((e) => ({ ...e }))
  change(list)
  model.value = list
}

const pick = (item: MediaItem) => (model.value = item.url)
</script>

<template>
  <div v-if="field.kind === 'toggle'" class="flex items-center gap-3">
    <ToggleSwitch
      :input-id="id"
      :model-value="model === true"
      @update:model-value="model = $event"
    />
    <label :for="id" class="font-medium">{{ field.label }}</label>
    <span v-if="field.help" class="text-muted-color text-sm">{{ field.help }}</span>
  </div>
  <FormField
    v-else
    :label="field.label"
    :for="id"
    :help="field.help"
    :error="error"
    :required="field.required"
  >
    <Textarea
      v-if="field.kind === 'textarea'"
      :id="id"
      v-model="text"
      rows="3"
      auto-resize
      fluid
      :invalid="!!error"
    />
    <MarkdownField
      v-else-if="field.kind === 'markdown'"
      :id="id"
      v-model="text"
      :label="field.label"
      :rows="8"
    />
    <InputNumber
      v-else-if="field.kind === 'number'"
      v-model="number"
      :input-id="id"
      :max-fraction-digits="10"
      :use-grouping="false"
      fluid
      :invalid="!!error"
    />
    <DatePicker
      v-else-if="field.kind === 'date'"
      v-model="day"
      :input-id="id"
      date-format="yy-mm-dd"
      show-icon
      show-button-bar
      fluid
      :invalid="!!error"
    />
    <Select
      v-else-if="field.kind === 'select'"
      v-model="text"
      :label-id="id"
      :options="field.options"
      show-clear
      fluid
      :invalid="!!error"
      :aria-labelledby="`${id}-label`"
    />
    <AutoComplete
      v-else-if="field.kind === 'tags'"
      v-model="tags"
      :input-id="id"
      multiple
      :typeahead="false"
      fluid
      :invalid="!!error"
      :placeholder="tags.length ? '' : 'Type, then press Enter'"
    />
    <Select
      v-else-if="field.kind === 'reference'"
      v-model="text"
      :label-id="id"
      :options="targets"
      option-label="label"
      option-value="value"
      filter
      show-clear
      fluid
      placeholder="Choose a page"
      :aria-labelledby="`${id}-label`"
    />
    <div v-else-if="field.kind === 'image'" class="flex items-center gap-3">
      <img v-if="text" :src="text" alt="" class="border-surface h-16 w-24 border object-cover" />
      <Button
        :id="id"
        :label="text ? 'Change image' : 'Choose image'"
        severity="secondary"
        size="small"
        @click="picking = true"
      />
      <Button
        v-if="text"
        label="Remove"
        severity="secondary"
        text
        size="small"
        @click="model = ''"
      />
      <MediaPicker v-model:visible="picking" images-only @pick="pick" />
    </div>
    <div v-else-if="field.kind === 'group'" class="grid gap-3">
      <div
        v-for="(entry, index) in entries"
        :key="index"
        class="border-surface grid gap-3 rounded border p-3"
      >
        <div class="flex items-center">
          <span class="text-muted-color mr-auto text-sm"
            >{{ index + 1 }} of {{ entries.length }}</span
          >
          <Button
            icon="pi pi-arrow-up"
            aria-label="Move up"
            severity="secondary"
            text
            size="small"
            :disabled="index === 0"
            @click="setEntries((l) => move(l, index, -1))"
          />
          <Button
            icon="pi pi-arrow-down"
            aria-label="Move down"
            severity="secondary"
            text
            size="small"
            :disabled="index === entries.length - 1"
            @click="setEntries((l) => move(l, index, 1))"
          />
          <Button
            icon="pi pi-trash"
            aria-label="Remove"
            severity="secondary"
            text
            size="small"
            @click="setEntries((l) => l.splice(index, 1))"
          />
        </div>
        <FieldInput
          v-for="part in field.fields"
          :id="`${id}-${index}-${part.name}`"
          :key="part.name"
          :field="part"
          :model-value="entry[part.name]"
          @update:model-value="setEntries((l) => (l[index]![part.name] = $event))"
        />
      </div>
      <Button
        :id="id"
        label="Add entry"
        icon="pi pi-plus"
        severity="secondary"
        size="small"
        class="justify-self-start"
        @click="setEntries((l) => l.push({}))"
      />
    </div>
    <InputText v-else :id="id" v-model="text" fluid :invalid="!!error" />
  </FormField>
</template>

<script setup lang="ts">
import type { FieldDefinition, FieldKind } from '~/types/api'
import { useSiteStore } from '~/stores/site'

const props = defineProps<{ nested?: boolean }>()
const fields = defineModel<FieldDefinition[]>({ required: true })
const site = useSiteStore()
const uid = useId()

const kinds: { label: string; value: FieldKind }[] = [
  { label: 'Short text', value: 'text' },
  { label: 'Long text', value: 'textarea' },
  { label: 'Formatted text', value: 'markdown' },
  { label: 'Number', value: 'number' },
  { label: 'Yes or no', value: 'toggle' },
  { label: 'Date', value: 'date' },
  { label: 'Choice', value: 'select' },
  { label: 'Tags', value: 'tags' },
  { label: 'Image', value: 'image' },
  { label: 'Link to a page', value: 'reference' },
  { label: 'Repeating group', value: 'group' }
]
const available = computed(() => kinds.filter((k) => !props.nested || k.value !== 'group'))
const anyType = computed(() => [{ label: 'Any page', name: '' }, ...site.types])

const add = () =>
  fields.value.push({
    name: '',
    label: '',
    kind: 'text',
    required: false,
    help: '',
    ai: true,
    options: [],
    of: '',
    fields: []
  })

/** Suggests a key from the label until the field has been saved once. */
function rename(field: FieldDefinition, label: string) {
  const key = (text: string) => slugify(text).replace(/-(.)/g, (_, c: string) => c.toUpperCase())
  if (!field.name || field.name === key(field.label)) field.name = key(label)
  field.label = label
}
</script>

<template>
  <div class="grid gap-3">
    <div
      v-for="(field, index) in fields"
      :key="index"
      class="border-surface grid gap-3 rounded border p-3"
    >
      <div class="flex flex-wrap items-end gap-3">
        <FormField label="Label" :for="`${uid}-${index}-label`">
          <InputText
            :id="`${uid}-${index}-label`"
            :model-value="field.label"
            @update:model-value="rename(field, $event ?? '')"
          />
        </FormField>
        <FormField label="Name in the file" :for="`${uid}-${index}-name`">
          <InputText :id="`${uid}-${index}-name`" v-model="field.name" class="font-mono" />
        </FormField>
        <FormField label="Kind" :for="`${uid}-${index}-kind`">
          <Select
            v-model="field.kind"
            :label-id="`${uid}-${index}-kind`"
            :options="available"
            option-label="label"
            option-value="value"
            class="w-44"
          />
        </FormField>
        <div class="ml-auto flex">
          <Button
            icon="pi pi-arrow-up"
            aria-label="Move up"
            severity="secondary"
            text
            :disabled="index === 0"
            @click="move(fields, index, -1)"
          />
          <Button
            icon="pi pi-arrow-down"
            aria-label="Move down"
            severity="secondary"
            text
            :disabled="index === fields.length - 1"
            @click="move(fields, index, 1)"
          />
          <Button
            icon="pi pi-trash"
            aria-label="Remove field"
            severity="secondary"
            text
            @click="fields.splice(index, 1)"
          />
        </div>
      </div>
      <FormField v-if="field.kind === 'select'" label="Choices" :for="`${uid}-${index}-options`">
        <AutoComplete
          v-model="field.options"
          :input-id="`${uid}-${index}-options`"
          multiple
          :typeahead="false"
          fluid
          placeholder="Type a choice, then press Enter"
        />
      </FormField>
      <FormField v-if="field.kind === 'reference'" label="Which pages" :for="`${uid}-${index}-of`">
        <Select
          v-model="field.of"
          :label-id="`${uid}-${index}-of`"
          :options="anyType"
          option-label="label"
          option-value="name"
          class="w-60"
        />
      </FormField>
      <FormField label="Hint for editors" :for="`${uid}-${index}-help`">
        <InputText :id="`${uid}-${index}-help`" v-model="field.help" fluid />
      </FormField>
      <div class="flex flex-wrap gap-x-6 gap-y-2">
        <span class="flex items-center gap-2">
          <Checkbox v-model="field.required" :input-id="`${uid}-${index}-required`" binary />
          <label :for="`${uid}-${index}-required`">Required to publish</label>
        </span>
        <span class="flex items-center gap-2">
          <Checkbox v-model="field.ai" :input-id="`${uid}-${index}-ai`" binary />
          <label :for="`${uid}-${index}-ai`">Include in the Markdown version</label>
        </span>
      </div>
      <div v-if="field.kind === 'group'" class="grid gap-2 pl-4">
        <h3 class="font-medium">Fields in each entry</h3>
        <FieldDesigner v-model="field.fields" nested />
      </div>
    </div>
    <Button
      label="Add field"
      icon="pi pi-plus"
      severity="secondary"
      class="justify-self-start"
      @click="add"
    />
  </div>
</template>

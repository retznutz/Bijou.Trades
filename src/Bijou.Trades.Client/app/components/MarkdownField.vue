<script setup lang="ts">
const props = defineProps<{ id: string; label: string; rows?: number }>()
const model = defineModel<string>({ required: true })
const visual = ref(survivesVisualEditing(model.value))
const forcedRaw = ref(!visual.value)
const rich = useTemplateRef<{ focusBlock: (index: number) => void }>('rich')
const raw = useTemplateRef<{ $el: HTMLTextAreaElement }>('raw')
const modes = [
  { label: 'Visual', value: true },
  { label: 'Markdown', value: false }
]

function choose(value: boolean) {
  if (value && !survivesVisualEditing(model.value)) {
    forcedRaw.value = true
    return
  }
  forcedRaw.value = false
  visual.value = value
}

/** Moves to the block that was clicked on the page. */
async function focusAt(block = 0, line = 1) {
  await nextTick()
  if (visual.value) {
    rich.value?.focusBlock(block)
    return
  }
  const area = raw.value?.$el
  if (!area) return
  const lines = model.value.split('\n')
  const start = lines.slice(0, line - 1).join('\n').length + (line > 1 ? 1 : 0)
  area.focus()
  area.setSelectionRange(start, start + (lines[line - 1]?.length ?? 0))
  area.scrollTop = (area.scrollHeight / lines.length) * Math.max(0, line - 4)
}

defineExpose({ focusAt })
</script>

<template>
  <div class="grid gap-2">
    <SelectButton
      :model-value="visual"
      :options="modes"
      option-label="label"
      option-value="value"
      :allow-empty="false"
      size="small"
      :aria-label="`${props.label} editor`"
      @update:model-value="choose"
    />
    <Message v-if="forcedRaw" severity="info" size="small">
      This text uses Markdown the visual editor would change, such as an HTML comment. Edit it here
      to keep it exact.
    </Message>
    <RichText v-if="visual" ref="rich" v-model="model" :label="label" />
    <Textarea
      v-else
      :id="id"
      ref="raw"
      v-model="model"
      :rows="rows ?? 18"
      class="font-mono text-sm"
      fluid
      spellcheck="true"
    />
  </div>
</template>

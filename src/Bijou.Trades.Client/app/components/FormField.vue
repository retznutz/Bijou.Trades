<script setup lang="ts">
defineProps<{ label: string; for?: string; help?: string; error?: string; required?: boolean }>()
</script>

<template>
  <div class="grid content-start gap-1.5">
    <label
      :id="$props.for ? `${$props.for}-label` : undefined"
      :for="$props.for"
      class="font-medium"
    >
      {{ label }}<span v-if="required" class="text-muted-color font-normal"> (required)</span>
    </label>
    <slot />
    <p v-if="error" class="text-red-600 dark:text-red-400" role="alert">{{ error }}</p>
    <p v-else-if="help" class="text-muted-color text-sm">{{ help }}</p>
  </div>
</template>

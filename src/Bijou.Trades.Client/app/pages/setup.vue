<script setup lang="ts">
import { useSessionStore } from '~/stores/session'

definePageMeta({ layout: 'front' })
const session = useSessionStore()
const form = reactive({ code: '', userName: '', password: '' })
const error = ref<ApiError | null>(null)
const busy = ref(false)
const errorFor = (field: string) => (error.value?.field === field ? error.value.message : undefined)

async function submit() {
  busy.value = true
  error.value = null
  try {
    await session.setup(form.code, form.userName, form.password)
    await navigateTo('/edit/')
  } catch (e) {
    error.value = e as ApiError
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <div class="grid gap-6">
    <div class="grid gap-2">
      <h1>Create the first account</h1>
      <p class="text-muted-color">This account can edit everything and add other people.</p>
    </div>
    <form class="grid gap-4" @submit.prevent="submit">
      <Message v-if="error && !error.field" severity="error">{{ error.message }}</Message>
      <FormField
        label="Setup code"
        for="code"
        help="Printed in the server log when the site started."
        :error="errorFor('code')"
      >
        <InputText id="code" v-model="form.code" autocomplete="off" autofocus fluid />
      </FormField>
      <FormField label="Name" for="name" :error="errorFor('userName')">
        <InputText id="name" v-model="form.userName" autocomplete="username" fluid />
      </FormField>
      <FormField
        label="Password"
        for="password"
        help="At least 12 characters."
        :error="errorFor('password')"
      >
        <Password
          v-model="form.password"
          input-id="password"
          :feedback="false"
          toggle-mask
          fluid
          :input-props="{ autocomplete: 'new-password' }"
        />
      </FormField>
      <Button type="submit" label="Create account" :loading="busy" />
    </form>
  </div>
</template>

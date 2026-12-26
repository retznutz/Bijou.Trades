<script setup lang="ts">
import { useSessionStore } from '~/stores/session'

definePageMeta({ layout: 'front' })
const session = useSessionStore()
const route = useRoute()
const userName = ref('')
const password = ref('')
const error = ref('')
const busy = ref(false)

async function submit() {
  busy.value = true
  error.value = ''
  try {
    await session.login(userName.value, password.value)
    const to = String(route.query.to ?? '')
    await navigateTo(to.startsWith('/') && !to.startsWith('//') ? to : '/edit/')
  } catch (e) {
    error.value = (e as Error).message
  } finally {
    busy.value = false
  }
}

function backToSite() {
  sessionStorage.setItem('cmsVisitor', '1')
  window.location.href = '/'
}
</script>

<template>
  <div class="grid gap-6">
    <h1>Sign in to edit this site</h1>
    <form class="grid gap-4" @submit.prevent="submit">
      <Message v-if="error" severity="error">{{ error }}</Message>
      <FormField label="Name" for="name">
        <InputText id="name" v-model="userName" autocomplete="username" autofocus fluid />
      </FormField>
      <FormField label="Password" for="password">
        <Password
          v-model="password"
          input-id="password"
          :feedback="false"
          toggle-mask
          fluid
          :input-props="{ autocomplete: 'current-password' }"
        />
      </FormField>
      <Button type="submit" label="Sign in" :loading="busy" />
      <Button type="button" label="Back to the site" text @click="backToSite" />
    </form>
  </div>
</template>

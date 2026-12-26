<script setup lang="ts">
import { useConfirm } from 'primevue/useconfirm'
import type { User } from '~/types/api'
import { useSessionStore } from '~/stores/session'

const session = useSessionStore()
const notify = useNotify()
const confirm = useConfirm()
const users = ref<User[]>([])
const own = reactive({ current: '', next: '' })
const ownError = ref<ApiError | null>(null)
const form = ref<{
  id: string | null
  userName: string
  role: 'Admin' | 'Editor'
  password: string
} | null>(null)
const error = ref<ApiError | null>(null)
const busy = ref(false)
const roles = [
  { label: 'Editor: pages and media', value: 'Editor' },
  { label: 'Admin: everything', value: 'Admin' }
]

async function load() {
  if (session.isAdmin) users.value = await api<User[]>('users')
}

async function changeOwn() {
  ownError.value = null
  try {
    await api('password', { method: 'POST', json: own })
    await session.load()
    Object.assign(own, { current: '', next: '' })
    notify.done('Password changed')
  } catch (e) {
    ownError.value = e as ApiError
  }
}

async function save() {
  const { id, userName, role, password } = form.value!
  busy.value = true
  error.value = null
  try {
    if (id) await api(`users/${id}`, { method: 'PUT', json: { role, password } })
    else await api('users', { method: 'POST', json: { userName, role, password } })
    form.value = null
    notify.done('Account saved')
    await load()
  } catch (e) {
    error.value = e as ApiError
  } finally {
    busy.value = false
  }
}

function open(user?: User) {
  error.value = null
  form.value = {
    id: user?.id ?? null,
    userName: user?.userName ?? '',
    role: user?.role ?? 'Editor',
    password: ''
  }
}

function remove(user: User) {
  confirm.require({
    header: `Delete ${user.userName}'s account?`,
    message: 'They are signed out straight away. Pages they wrote stay.',
    acceptProps: { label: 'Delete account', severity: 'danger' },
    rejectProps: { label: 'Keep it', severity: 'secondary', text: true },
    accept: () => api(`users/${user.id}`, { method: 'DELETE' }).then(load).catch(notify.failed)
  })
}

onMounted(() => load().catch(notify.failed))
</script>

<template>
  <main class="grid content-start gap-8 p-6">
    <section v-if="session.isAdmin" class="grid max-w-3xl gap-4">
      <div class="flex items-center">
        <h1 class="mr-auto">Users</h1>
        <Button label="Add user" icon="pi pi-plus" @click="open()" />
      </div>
      <DataTable :value="users" data-key="id" size="small">
        <Column field="userName" header="Name" />
        <Column field="role" header="Role" />
        <Column>
          <template #body="{ data }">
            <Tag v-if="data.locked" value="Locked for a few minutes" severity="warn" />
          </template>
        </Column>
        <Column class="text-right">
          <template #body="{ data }">
            <Button
              label="Change"
              text
              size="small"
              :aria-label="`Change ${data.userName}`"
              @click="open(data)"
            />
            <Button
              v-if="data.id !== session.user?.id"
              label="Delete"
              severity="danger"
              text
              size="small"
              :aria-label="`Delete ${data.userName}`"
              @click="remove(data)"
            />
          </template>
        </Column>
      </DataTable>
    </section>
    <form class="grid max-w-sm gap-4" @submit.prevent="changeOwn">
      <h2>Change your password</h2>
      <Message
        v-if="ownError && ownError.field !== 'current' && ownError.field !== 'password'"
        severity="error"
        >{{ ownError.message }}</Message
      >
      <FormField
        label="Current password"
        for="p-current"
        :error="ownError?.field === 'current' ? ownError.message : undefined"
      >
        <Password
          v-model="own.current"
          input-id="p-current"
          :feedback="false"
          fluid
          :input-props="{ autocomplete: 'current-password' }"
        />
      </FormField>
      <FormField
        label="New password"
        for="p-next"
        help="At least 12 characters. Your other devices are signed out."
        :error="ownError?.field === 'password' ? ownError.message : undefined"
      >
        <Password
          v-model="own.next"
          input-id="p-next"
          :feedback="false"
          toggle-mask
          fluid
          :input-props="{ autocomplete: 'new-password' }"
        />
      </FormField>
      <Button type="submit" label="Change password" class="justify-self-start" />
    </form>
    <Dialog
      :visible="!!form"
      modal
      :header="form?.id ? `Change ${form.userName}` : 'Add a user'"
      class="w-96"
      @update:visible="form = null"
    >
      <form v-if="form" class="grid gap-4" @submit.prevent="save">
        <Message v-if="error" severity="error">{{ error.message }}</Message>
        <FormField v-if="!form.id" label="Name" for="u-name"
          ><InputText id="u-name" v-model="form.userName" autocomplete="off" fluid
        /></FormField>
        <FormField label="Role" for="u-role">
          <Select
            v-model="form.role"
            label-id="u-role"
            :options="roles"
            option-label="label"
            option-value="value"
            fluid
          />
        </FormField>
        <FormField
          :label="form.id ? 'New password' : 'Password'"
          for="u-password"
          :help="form.id ? 'Leave empty to keep the current one.' : 'At least 12 characters.'"
        >
          <Password
            v-model="form.password"
            input-id="u-password"
            :feedback="false"
            toggle-mask
            fluid
            :input-props="{ autocomplete: 'new-password' }"
          />
        </FormField>
        <Button type="submit" label="Save account" :loading="busy" />
      </form>
    </Dialog>
  </main>
</template>

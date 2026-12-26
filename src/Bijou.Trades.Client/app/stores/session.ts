import { defineStore } from 'pinia'
import type { Session, User } from '~/types/api'

export const useSessionStore = defineStore('session', () => {
  const user = ref<User | null>(null)
  const setupNeeded = ref(false)
  const csrf = ref('')
  const loaded = ref(false)

  async function load() {
    const session = await api<Session>('session')
    user.value = session.user
    setupNeeded.value = session.setupNeeded
    csrf.value = session.csrf
    loaded.value = true
  }

  async function login(userName: string, password: string) {
    await api('login', { method: 'POST', json: { userName, password } })
    // Tokens are tied to the signed-in person, so a fresh one is needed.
    await load()
  }

  async function setup(code: string, userName: string, password: string) {
    await api('setup', { method: 'POST', json: { code, userName, password } })
    await load()
  }

  async function logout() {
    await api('logout', { method: 'POST' })
    window.location.href = '/'
  }

  const isAdmin = computed(() => user.value?.role === 'Admin')
  return { user, setupNeeded, csrf, loaded, isAdmin, load, login, setup, logout }
})

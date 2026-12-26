import { defineStore } from 'pinia'
import type { ContentType, PageSummary, SiteChanged } from '~/types/api'

export const useSiteStore = defineStore('site', () => {
  const pages = ref<PageSummary[]>([])
  const problems = ref<string[]>([])
  const types = ref<ContentType[]>([])
  const listeners = new Set<(change: SiteChanged) => void>()
  let events: EventSource | null = null

  async function load() {
    const [list, kinds] = await Promise.all([
      api<{ pages: PageSummary[]; problems: string[] }>('pages'),
      api<ContentType[]>('types')
    ])
    pages.value = list.pages
    problems.value = list.problems
    types.value = kinds
  }

  /** Follows changes made by other people and by programs that edit the files directly. */
  function connect() {
    if (events) return
    events = new EventSource('/_cms/api/events')
    events.onmessage = (message) => {
      const change = JSON.parse(message.data) as SiteChanged
      if (change.source === 'hello') return
      load().catch(() => {})
      listeners.forEach((listener) => listener(change))
    }
  }

  function onChange(listener: (change: SiteChanged) => void) {
    listeners.add(listener)
    onScopeDispose(() => listeners.delete(listener))
  }

  const typeOf = (name: string) => types.value.find((t) => t.name === name)
  return { pages, problems, types, load, connect, onChange, typeOf }
})

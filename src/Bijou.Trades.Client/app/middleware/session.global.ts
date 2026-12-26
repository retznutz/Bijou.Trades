import { useSessionStore } from '~/stores/session'
import { useSiteStore } from '~/stores/site'

export default defineNuxtRouteMiddleware(async (to) => {
  const session = useSessionStore()
  if (!session.loaded) await session.load()

  // A public page opened this on the strength of the hint cookie.
  if (to.query.auto !== undefined) {
    if (session.user) return navigateTo(to.path, { replace: true })
    // The session is over. Loading it cleared the hint, so the page will stay open this time.
    const page = '/' + to.path.replace(/^\/edit/, '').replace(/^[\\/]+/, '')
    return navigateTo(page, { external: true, replace: true })
  }

  const open = to.path === '/login' || to.path === '/setup'
  if (!session.user) {
    if (session.setupNeeded) return to.path === '/setup' ? undefined : navigateTo('/setup')
    return to.path === '/login'
      ? undefined
      : navigateTo({ path: '/login', query: { to: to.fullPath } })
  }

  if (open) return navigateTo('/edit/')
  if (to.meta.admin && !session.isAdmin) return navigateTo('/edit/')
  const site = useSiteStore()
  if (site.types.length === 0) await site.load()
  site.connect()
})

<script setup lang="ts">
import { useSessionStore } from '~/stores/session'

const session = useSessionStore()
const links = computed(() => [
  { to: '/edit/', icon: 'pi pi-pencil', label: 'Edit' },
  { to: '/pages', icon: 'pi pi-file', label: 'Pages' },
  { to: '/media', icon: 'pi pi-images', label: 'Media' },
  ...(session.isAdmin
    ? [
        { to: '/types', icon: 'pi pi-list-check', label: 'Types' },
        { to: '/settings', icon: 'pi pi-cog', label: 'Settings' }
      ]
    : []),
  { to: '/account', icon: 'pi pi-user', label: session.isAdmin ? 'Users' : 'Account' }
])

const route = useRoute()
const isCurrent = (to: string) => route.path.startsWith(to.replace(/\/$/, ''))
</script>

<template>
  <div class="shell">
    <nav class="rail" aria-label="Editor">
      <NuxtLink
        v-for="link in links"
        :key="link.to"
        :to="link.to"
        class="rail-link"
        :aria-current="isCurrent(link.to) ? 'page' : undefined"
      >
        <i :class="link.icon" aria-hidden="true" />
        {{ link.label }}
      </NuxtLink>
      <button type="button" class="rail-link sign-out" @click="session.logout()">
        <i class="pi pi-sign-out" aria-hidden="true" />
        Sign out
      </button>
    </nav>
    <div class="screen"><slot /></div>
  </div>
</template>

<style scoped>
.shell {
  display: grid;
  grid-template-columns: 4.75rem minmax(0, 1fr);
  height: 100dvh;
}

.rail {
  display: flex;
  flex-direction: column;
  gap: 0.25rem;
  padding: 0.5rem 0.35rem;
  overflow-y: auto;
  background: var(--p-primary-900);
}

.rail-link {
  display: grid;
  justify-items: center;
  gap: 0.3rem;
  padding: 0.6rem 0.15rem;
  border-radius: 4px;
  color: var(--p-primary-100);
  font-size: 0.75rem;
  text-align: center;
  cursor: pointer;
}

.rail-link i {
  font-size: 1.15rem;
}

.rail-link:hover {
  background: var(--p-primary-800);
}

.rail-link[aria-current] {
  background: var(--p-primary-700);
  color: #fff;
}

.rail-link:focus-visible {
  outline-color: #fff;
}

.sign-out {
  margin-top: auto;
}

.screen {
  min-width: 0;
  overflow: auto;
}

@media (max-width: 48rem) {
  .shell {
    grid-template-columns: minmax(0, 1fr);
    grid-template-rows: minmax(0, 1fr) auto;
  }

  .rail {
    flex-direction: row;
    justify-content: space-around;
    order: 2;
    padding: 0.2rem;
  }

  .sign-out {
    margin-top: 0;
  }
}
</style>

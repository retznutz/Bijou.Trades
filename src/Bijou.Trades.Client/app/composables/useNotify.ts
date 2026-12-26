import { useToast } from 'primevue/usetoast'

/** Short confirmations and errors. */
export function useNotify() {
  const toast = useToast()
  return {
    done: (summary: string) => toast.add({ severity: 'success', summary, life: 2500 }),
    failed: (error: unknown) =>
      toast.add({
        severity: 'error',
        summary: error instanceof Error ? error.message : 'Something went wrong. Try again.',
        life: 8000
      })
  }
}

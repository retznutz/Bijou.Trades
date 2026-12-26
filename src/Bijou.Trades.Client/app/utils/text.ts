/** Lowercase slug, matching the server's rule. */
export const slugify = (text: string) =>
  text
    .normalize('NFD')
    .replace(/\p{Mn}/gu, '')
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-|-$/g, '')

/** Public path for a page id, matching the server's rule. */
export const urlOf = (id: string) => (id === 'index' ? '/' : '/' + id.replace(/\/index$/, ''))

/** 2026-12-26 in local time. */
export const toDay = (date: Date) =>
  `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`

export const fromDay = (day: unknown) => {
  const match = /^(\d{4})-(\d{2})-(\d{2})/.exec(String(day ?? ''))
  return match ? new Date(+match[1]!, +match[2]! - 1, +match[3]!) : null
}

export const fileSize = (bytes: number) =>
  bytes < 1024 * 1024 ? `${Math.ceil(bytes / 1024)} KB` : `${(bytes / 1024 / 1024).toFixed(1)} MB`

export const isEmpty = (value: unknown) =>
  value === undefined ||
  value === null ||
  value === '' ||
  (Array.isArray(value) && value.length === 0)

/** Moves an entry within a list. */
export function move<T>(list: T[], index: number, by: -1 | 1) {
  const target = index + by
  if (target < 0 || target >= list.length) return
  list.splice(target, 0, ...list.splice(index, 1))
}

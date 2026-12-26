import { useSessionStore } from '~/stores/session'

/** A refusal from the server, worded for the person using the editor. */
export class ApiError extends Error {
  constructor(
    message: string,
    readonly status: number,
    readonly field?: string
  ) {
    super(message)
  }
}

interface Options {
  method?: 'GET' | 'POST' | 'PUT' | 'DELETE'
  json?: unknown
  file?: Blob
  query?: Record<string, string | boolean>
  signal?: AbortSignal
}

/** Calls the CMS server. Every write carries the session's CSRF token. */
export async function api<T = void>(
  path: string,
  options: Options = {},
  retried = false
): Promise<T> {
  const session = useSessionStore()
  const method = options.method ?? 'GET'
  const query = options.query
    ? '?' + new URLSearchParams(Object.entries(options.query).map(([k, v]) => [k, String(v)]))
    : ''
  let response: Response
  try {
    response = await fetch(`/_cms/api/${path}${query}`, {
      method,
      signal: options.signal,
      headers: {
        ...(method === 'GET' ? {} : { 'X-CSRF-Token': session.csrf }),
        ...(options.json === undefined ? {} : { 'Content-Type': 'application/json' })
      },
      body: options.file ?? (options.json === undefined ? undefined : JSON.stringify(options.json))
    })
  } catch (error) {
    if (options.signal?.aborted) throw error
    throw new ApiError("The server can't be reached. Check your connection and try again.", 0)
  }

  if (response.ok) {
    if (response.status === 204) return undefined as T
    const type = response.headers.get('content-type') ?? ''
    return (type.includes('json') ? response.json() : response.text()) as Promise<T>
  }

  const problem = (await response.json().catch(() => ({}))) as { message?: string; field?: string }
  if (problem.field === 'csrf' && !retried) {
    await session.load()
    return api<T>(path, options, true)
  }

  if (response.status === 401) {
    session.user = null
    throw new ApiError('You have been signed out. Sign in again in another tab, then retry.', 401)
  }

  const fallback: Record<number, string> = {
    403: 'Only an admin can do that.',
    413: 'That file is too large.',
    429: 'Too many attempts. Wait a minute, then try again.'
  }
  throw new ApiError(
    problem.message ??
      fallback[response.status] ??
      `The server answered with an error (${response.status}).`,
    response.status,
    problem.field
  )
}

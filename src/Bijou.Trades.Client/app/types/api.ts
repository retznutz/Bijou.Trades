export type FieldKind =
  | 'text'
  | 'textarea'
  | 'markdown'
  | 'number'
  | 'toggle'
  | 'date'
  | 'select'
  | 'tags'
  | 'image'
  | 'reference'
  | 'group'

export interface FieldDefinition {
  name: string
  label: string
  kind: FieldKind
  required: boolean
  help: string
  ai: boolean
  options: string[]
  of: string
  fields: FieldDefinition[]
}

export interface ContentType {
  name: string
  label: string
  folder: string
  schema: string
  fields: FieldDefinition[]
}

export type Fields = Record<string, unknown>

export interface PageSummary {
  id: string
  url: string
  type: string
  title: string
  draft: boolean
  date: string
  updated: string
}

export interface PageDetail {
  id: string
  url: string
  markdownUrl: string
  type: string
  fields: Fields
  body: string
  hash: string
  draft: boolean
}

export interface MediaItem {
  path: string
  url: string
  versionedUrl: string
  thumbnail: string | null
  size: number
  width: number
  height: number
  alt: string
  caption: string
  description: string
  decorative: boolean
}

export interface User {
  id: string
  userName: string
  role: 'Admin' | 'Editor'
  locked?: boolean
}

export interface Session {
  user: User | null
  setupNeeded: boolean
  csrf: string
}

export interface SiteSettings {
  name: string
  description: string
  baseUrl: string
  language: string
  menu: { label: string; url: string }[]
  ai: { serveMarkdownToBots: boolean; bots: string[]; blocked: string[] }
  redirects: Record<string, string>
  links: Record<string, string>
}

export interface SiteChanged {
  source: 'hello' | 'editor' | 'disk'
  pageIds: string[]
}

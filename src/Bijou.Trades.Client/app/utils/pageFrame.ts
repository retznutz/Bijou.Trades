import { Idiomorph } from 'idiomorph'

export interface FrameTarget {
  field?: string
  /** Line in the source file. */
  line?: number
  /** Position among the body's top-level blocks. */
  block?: number
}

interface Handlers {
  onPick: (target: FrameTarget) => void
  onFollow: (path: string) => void
}

/** Shows the page being edited and keeps it in step without reloading, so scroll position holds. */
export class PageFrame {
  private sheet: CSSStyleSheet | null = null
  private current = ''
  private loading: Promise<void> = Promise.resolve()
  private active = ''

  constructor(
    private readonly frame: HTMLIFrameElement,
    private readonly handlers: Handlers
  ) {}

  async show(url: string, html: string) {
    await this.loading
    const doc = this.frame.contentDocument
    if (url !== this.current || !doc) {
      this.current = url
      this.loading = new Promise((resolve) => {
        this.frame.addEventListener('load', () => resolve(this.prepare()), { once: true })
      })
      this.frame.srcdoc = html
      return this.loading
    }

    const next = new DOMParser().parseFromString(html, 'text/html')
    Idiomorph.morph(doc.documentElement, next.documentElement, { head: { style: 'merge' } })
  }

  /** Outlines the element a field controls and brings it into view. */
  highlight(field: string) {
    this.active = field
    this.paint()
    const element = this.frame.contentDocument?.querySelector(
      `[data-cms-field="${CSS.escape(field)}"]`
    )
    if (!element || field === 'body') return
    const box = element.getBoundingClientRect()
    if (box.bottom < 0 || box.top > this.frame.clientHeight) {
      element.scrollIntoView({ block: 'center', behavior: 'smooth' })
    }
  }

  private paint() {
    const active =
      this.active && this.active !== 'body' ? `[data-cms-field="${CSS.escape(this.active)}"],` : ''
    this.sheet?.replaceSync(`
      [data-cms-field], [data-cms-line] { cursor: pointer; }
      ${active} [data-cms-field]:not(:has([data-cms-line])):hover, [data-cms-line]:hover {
        outline: 2px solid #127a82; outline-offset: 4px;
      }`)
  }

  private prepare() {
    const doc = this.frame.contentDocument!
    // A constructed sheet lives outside the page's own markup, so updates never remove it.
    this.sheet = new (this.frame.contentWindow as Window & typeof globalThis).CSSStyleSheet()
    doc.adoptedStyleSheets = [...doc.adoptedStyleSheets, this.sheet]
    this.paint()
    doc.addEventListener('submit', (event) => event.preventDefault(), true)
    doc.addEventListener(
      'click',
      (event) => {
        const element = event.target as Element
        if (element.closest('summary')) return
        event.preventDefault()
        const link = element.closest('a')
        const field = element.closest('[data-cms-field]')
        if (field && !(link && (event.metaKey || event.ctrlKey))) {
          const block = element.closest('[data-cms-line]')
          this.handlers.onPick({
            field: field.getAttribute('data-cms-field')!,
            line: block ? Number(block.getAttribute('data-cms-line')) : undefined,
            block: block ? [...field.querySelectorAll('[data-cms-line]')].indexOf(block) : undefined
          })
        } else if (link) {
          const target = new URL(link.getAttribute('href') ?? '', window.location.origin)
          if (target.origin === window.location.origin) this.handlers.onFollow(target.pathname)
          else window.open(target, '_blank', 'noopener')
        }
      },
      true
    )
  }
}

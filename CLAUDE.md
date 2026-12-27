# CMS

File-based CMS: .NET 10 server, Nuxt 4 + PrimeVue 4 editor. See README.md for how to run and test it.

## Rules that are easy to break

- **Every published page is identical for every visitor.** Never vary public HTML by login state. The editor opens through a small script that reads a hint cookie.
- **Nothing public is rendered on request.** `PublicSiteMiddleware` only picks a file. The one exception is the signed-in preview, which uses the same `PageRenderer`.
- **HTML and Markdown must say the same thing.** A change to one template of a type needs the same change in the other. `Starter_pages_say_the_same_in_both_formats` checks the starter site.
- **All changes to `site/` go through `Publisher`,** which holds the lock and publishes the result.
- **Links from authors go through `MarkdownRenderer.Link`** (the `link` filter in templates). It fills in named addresses and blocks script addresses.
- **All paths from users go through `SafePath`.**
- **Saving keeps what it doesn't understand.** `Yaml.Patch` leaves untouched keys and comments as written, and the editor sends only changed fields.

## Versions

- PrimeVue and `@primevue/nuxt-module` stay at 4.5.5, `@primeuix/themes` at 2.0.3 and `primeicons` at 7.0.0. Later majors have a different licence.
- Use npm. In a `.vue` file, never give a template `ref` the same name as a plain script variable: production builds bind to the variable and crash.

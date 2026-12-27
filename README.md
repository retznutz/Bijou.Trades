# CMS

A small CMS with no database. Pages are Markdown files. Saving one publishes a static HTML file for people and search engines and a static Markdown file for AI assistants.

- **Server:** .NET 10. Builds the pages, serves them from memory and handles accounts.
- **Editor:** Nuxt 4 and PrimeVue 4, built to static files that the .NET server hosts. Production needs no Node.

## Run it

You need the .NET 10 SDK and Node 24.

```sh
cd src/Bijou.Trades.Client && npm install && npm run build && cd ../..
dotnet run --project src/Bijou.Trades.Server
```

Open <http://localhost:5080/_cms/>. The first run copies the example site from `starter/` into `local/` and prints a setup code in the terminal. Use the code to create the first admin.

To work on the editor with live reload, leave the server running and start `npm run dev` in `src/Bijou.Trades.Client`, then open <http://localhost:3080/_cms/>. The site itself is on the same port, passed through from the server.

## Where things live

Everything sits under one folder, set by `Cms:Root` (`local/` in development).

| Folder | What it holds | Back it up? |
|---|---|---|
| `site/content` | One `.md` file per page. `about.md` is `/about`, `articles/index.md` is `/articles` | Yes |
| `site/types` | Content types, one `.yml` each | Yes |
| `site/media` | Originals, each with a `.yml` for alt text, caption and description | Yes |
| `site/theme` | `layouts/`, `types/`, `partials/` (Liquid) and `assets/` | Yes |
| `site/site.yml` | Name, address, menu, AI settings, redirects | Yes |
| `data` | Accounts, session keys, the last 20 versions of each page | Yes, privately |
| `output` | Generated files | No, it can be rebuilt |

`site/` can be a git repository. Editing its files with any other tool republishes the site, and a file with a mistake keeps its last good version online.

## Templates

A type called `article` uses `theme/types/article.html.liquid` and `theme/types/article.md.liquid`. Without them, a built-in template lists every field, so new types work in both formats straight away.

| In a template | What it gives |
|---|---|
| `page.title`, `page.url`, `page.content`, `page.<field>` | The page's values |
| `page.image.figure`, `page.image.img` (HTML), `page.image.markdown` (Markdown) | An image with its descriptions |
| `page.front_matter` | Metadata block, for Markdown templates |
| `collections.article` | Published pages of a type, newest first |
| `paginator` | Items of a page that has a `collection` field |
| `page.image.srcset` | The resized copies, for a template that writes its own `<img>` |
| `{{ page.button_url \| link }}` | A link address, with named addresses filled in |
| `{{ "site.css" \| asset_url }}` | A theme file's address, safe to cache for a year |
| `{% edit "title" %}` inside a tag | Makes the element clickable in the editor. Prints nothing on the public site |

Values are escaped for the format being produced. A field with `ai: false` is left out of the Markdown version.

### Named addresses

Settings has a list of short names for other sites and email addresses, stored as `links` in `site.yml`. With `shop: https://shop.example.com`, a link to `shop:/cart` goes to `https://shop.example.com/cart`. It works in page text and menus, and in any field a template passes through the `link` filter. `site.links.shop` is the address on its own.

## What each client receives

| Request | Response |
|---|---|
| `/about.md` | Markdown |
| `/about` with `Accept: text/markdown` | Markdown |
| `/about` from a bot on the AI list in Settings | Markdown |
| `/about` from Google, Bing or another search engine | Always HTML |
| `/about` from anything else | HTML |

A test compares the words, links and alt text of both versions, because sending bots different content is what search engines treat as cloaking. The server also publishes `sitemap.xml`, `robots.txt` and `llms.txt`.

## Put it online

```sh
docker build -t cms .
docker run -p 8080:8080 -v cms-data:/data -e ASPNETCORE_FORWARDEDHEADERS_ENABLED=true -e Cms__BaseUrl=https://example.com cms
```

- **Use HTTPS.** The editor refuses to work without it. If a proxy handles HTTPS, set `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`, and make sure the container can only be reached through that proxy, because this setting trusts the addresses it sends.
- **Set the public address** with `Cms__BaseUrl`, or leave that out and set it in Settings. It goes into sitemaps, canonical links and Markdown links.
- **Run one instance.** Two servers sharing a folder would not see each other's saves in time.
- **Behind a CDN,** keep the `Cache-Control` headers. Pages ask the CDN to check back each time, which is what stops cached HTML reaching an AI bot. Some CDNs ignore `Vary: Accept`, so check yours.
- **Protect `data/`.** Session keys are stored unencrypted, readable only by the server's user.

Forgotten password: `dotnet Bijou.Trades.Server.dll reset-password NAME`. It works while the site is running.

## Tests

```sh
dotnet test
cd src/Bijou.Trades.Client && npm test && npm run lint && npm run typecheck
cd tests/e2e && npm install && npm test   # needs Chrome and a built editor
```

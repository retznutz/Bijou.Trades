import { readFileSync, writeFileSync } from 'node:fs'
import { join } from 'node:path'
import { expect, test, type Page } from '@playwright/test'

const root = process.env.CMS_E2E_ROOT!
const shots = process.env.CMS_E2E_SHOTS
const password = 'a long enough password'
const shoot = async (page: Page, name: string) => {
  if (shots) await page.screenshot({ path: join(shots, `${name}.png`) })
}

test.describe.configure({ mode: 'serial' })
let page: Page
const problems: string[] = []

test.beforeAll(async ({ browser }) => {
  page = await browser.newPage()
  page.on('pageerror', (error) => problems.push(error.message))
  page.on('console', (message) => {
    if (message.type() === 'error' && !/status of (400|401|404|409)/.test(message.text())) problems.push(message.text())
  })
})
test.afterAll(() => page.close())
test.afterEach(() => expect(problems.splice(0)).toEqual([]))

const preview = () => page.frameLocator('iframe[title="Page being edited"]')

test('the first admin is created with the setup code', async () => {
  await page.goto('/_cms/')
  await expect(page).toHaveURL(/\/_cms\/setup$/)
  await page.getByLabel('Setup code').fill('E2ESETUPCODE')
  await page.getByLabel('Name').fill('ada')
  await page.getByRole('textbox', { name: 'Password' }).fill(password)
  await shoot(page, 'setup')
  await page.getByRole('button', { name: 'Create account' }).click()
  await expect(preview().getByRole('heading', { level: 1 })).toHaveText('Write once, publish twice')
  await shoot(page, 'editor')
})

test('visiting a page while signed in opens the editor beside it', async () => {
  await page.goto('/about')
  await expect(page).toHaveURL(/\/_cms\/edit\/about$/)
  await expect(preview().getByRole('heading', { level: 1 })).toHaveText('About this site')
  await expect(page.getByText('All changes saved')).toBeVisible()
})

test('typing changes the page beside the editor but not the public site', async ({ request }) => {
  await page.getByLabel('Title', { exact: false }).first().fill('About our boats')
  await expect(preview().getByRole('heading', { level: 1 })).toHaveText('About our boats')
  await page.getByRole('textbox', { name: 'Text', exact: true }).click()
  await page.keyboard.press('ControlOrMeta+Home')
  await page.keyboard.type('Fresh paint. ')
  await expect(preview().locator('.body')).toContainText('Fresh paint.')
  await expect(page.getByText('Unsaved changes')).toBeVisible()
  expect(await (await request.get('/about')).text()).not.toContain('boats')
})

test('saving publishes both versions', async ({ request }) => {
  await page.getByRole('button', { name: 'Save', exact: true }).click()
  await expect(page.getByText('Saved and published')).toBeVisible()
  await expect(page.getByText('All changes saved')).toBeVisible()
  expect(await (await request.get('/about')).text()).toContain('<h1>About our boats</h1>')
  const markdown = await (await request.get('/about', { headers: { Accept: 'text/markdown' } })).text()
  expect(markdown).toContain('# About our boats')
  expect(markdown).toContain('Fresh paint.')
  expect(markdown).toContain('| `content/` |')
})

test('clicking the page moves to the matching field', async () => {
  await preview().getByRole('heading', { level: 1 }).click()
  await expect(page.locator('#f-title')).toBeFocused()
  await preview().locator('.body p').last().click()
  await expect(page.getByRole('textbox', { name: 'Text', exact: true })).toBeFocused()
  await page.keyboard.type('Clicked. ')
  await expect(preview().locator('.body p').last()).toContainText('Clicked. Everything on the public site')
  await page.keyboard.press('ControlOrMeta+s')
  await expect(page.getByText('All changes saved')).toBeVisible()
})

test('an uploaded image must be described, and the description reaches the Markdown', async ({ request }) => {
  const field = page.locator('[data-field="image"]')
  await field.getByRole('button', { name: 'Choose image' }).click()
  await page.getByTestId('upload').setInputFiles({
    name: 'Red Boat.png',
    mimeType: 'image/png',
    buffer: readFileSync(new URL('../../starter/media/one-file-two-formats.png', import.meta.url))
  })
  const use = page.getByRole('button', { name: 'Save and use image' })
  await expect(use).toBeDisabled()
  await shoot(page, 'describe-image')
  await page.getByLabel('Alt text').fill('A red boat at anchor')
  await use.click()
  await expect(preview().getByAltText('A red boat at anchor')).toBeVisible()
  await page.getByRole('button', { name: 'Save', exact: true }).click()
  await expect(page.getByText('All changes saved')).toBeVisible()
  const markdown = await (await request.get('/about.md')).text()
  expect(markdown).toMatch(/!\[A red boat at anchor\]\(http:\/\/localhost:5080\/media\/\d{4}\/red-boat\.png\)/)
})

test('the editor survives a refresh, and view as visitor stays on the site', async () => {
  await page.reload()
  await expect(preview().getByRole('heading', { level: 1 })).toHaveText('About our boats')
  await page.getByRole('button', { name: 'View as visitor' }).click()
  await expect(page).toHaveURL(/:5099\/about$/)
  await page.waitForTimeout(300)
  await expect(page).toHaveURL(/:5099\/about$/)
  await shoot(page, 'visitor')
  await page.getByRole('link', { name: 'Edit', exact: true }).click()
  await expect(page).toHaveURL(/\/_cms\/edit\/about$/)
})

test('a page changed on disk updates an open editor, and a clash is offered as a choice', async () => {
  const file = join(root, 'site/content/about.md')
  await expect(preview().getByRole('heading', { level: 1 })).toHaveText('About our boats')
  writeFileSync(file, readFileSync(file, 'utf8').replace('title: About our boats', 'title: Edited on disk'))
  await expect(page.locator('#f-title')).toHaveValue('Edited on disk')
  await page.locator('#f-title').fill('Mine')
  writeFileSync(file, readFileSync(file, 'utf8').replace('title: Edited on disk', 'title: Theirs'))
  await expect(page.getByText('Someone else changed this page')).toBeVisible()
  await page.getByRole('button', { name: 'Compare' }).click()
  await shoot(page, 'compare')
  await page.getByRole('button', { name: 'Save mine over theirs' }).click()
  await expect(page.getByText('All changes saved')).toBeVisible()
  expect(readFileSync(file, 'utf8')).toContain('title: Mine')
})

test('a new article starts as a draft and appears in the list once published', async ({ request }) => {
  await page.getByRole('link', { name: 'Pages' }).click()
  await page.getByRole('button', { name: 'New page' }).click()
  await page.getByRole('menuitem', { name: 'Article' }).click()
  await page.locator('#f-title').fill('Sails & Ropes')
  await expect(page.locator('#f-id')).toHaveValue('articles/sails-ropes')
  await page.getByRole('button', { name: 'Save', exact: true }).click()
  await expect(page).toHaveURL(/\/_cms\/edit\/articles\/sails-ropes$/)
  expect((await request.get('/articles/sails-ropes')).status()).toBe(404)
  await page.getByLabel('Draft').click()
  await page.getByRole('button', { name: 'Save', exact: true }).click()
  await expect(page.getByText('Saved and published')).toBeVisible()
  await expect.poll(async () => (await request.get('/articles.md')).text()).toContain('Sails & Ropes')
  await shoot(page, 'article')
})

test('a new content type is usable without writing a template', async ({ request }) => {
  await page.getByRole('link', { name: 'Types' }).click()
  await page.getByRole('button', { name: 'New type' }).click()
  await page.getByLabel('Name', { exact: true }).fill('Boat')
  await page.getByLabel('Folder for new pages').fill('boats')
  await page.getByRole('button', { name: 'Add field' }).click()
  await page.getByLabel('Label').fill('Hull colour')
  await expect(page.getByLabel('Name in the file')).toHaveValue('hullColour')
  await shoot(page, 'types')
  await page.getByRole('button', { name: 'Save type' }).click()
  await expect(page.getByText('Content type saved')).toBeVisible()
  await page.goto('/_cms/edit/?new=boat')
  await page.locator('#f-title').fill('Kestrel')
  await page.locator('#f-hullColour').fill('Blue')
  await page.getByLabel('Draft').click()
  await page.getByRole('button', { name: 'Save', exact: true }).click()
  await expect(page).toHaveURL(/\/boats\/kestrel$/)
  expect(await (await request.get('/boats/kestrel.md')).text()).toContain('**Hull colour:** Blue')
  expect(await (await request.get('/boats/kestrel')).text()).toContain('Blue')
})

test('the key points heading can be edited by clicking it', async ({ request }) => {
  await page.goto('/articles/how-publishing-works')
  const heading = preview().locator('.key-points h2')
  await expect(heading).toHaveText('Key points')
  await heading.click()
  await expect(page.locator('#f-keyPointsHeading')).toBeFocused()
  await page.keyboard.type('In short')
  await expect(heading).toHaveText('In short')
  await shoot(page, 'key-points')
  await page.keyboard.press('ControlOrMeta+s')
  await expect(page.getByText('All changes saved')).toBeVisible()
  expect(await (await request.get('/articles/how-publishing-works')).text()).toContain('>In short</h2>')
  expect(await (await request.get('/articles/how-publishing-works.md')).text()).toContain('**In short**')
  await page.locator('#f-keyPointsHeading').fill('')
  await expect(heading).toHaveText('Key points')
  await page.keyboard.press('ControlOrMeta+s')
  await expect(page.getByText('All changes saved')).toBeVisible()
  expect(await (await request.get('/articles/how-publishing-works.md')).text()).toContain('**Key points**')
})

test('page two of a list opens the list in the editor', async ({ request }) => {
  const file = join(root, 'site/content/articles/index.md')
  writeFileSync(file, readFileSync(file, 'utf8').replace('paginate: 10', 'paginate: 2'))
  await expect.poll(async () => (await request.get('/articles/page/2')).status()).toBe(200)
  await page.goto('/articles/page/2')
  await expect(page).toHaveURL(/\/_cms\/edit\/articles\/page\/2$/)
  await expect(page.locator('#f-title')).toHaveValue('Articles')
})

test('settings, media and users open, and signing out ends the session', async ({ request }) => {
  const asBot = async () => (await request.get('/about', { headers: { 'User-Agent': 'GPTBot/1.3' } })).headers()['content-type']
  expect(await asBot()).toContain('text/markdown')
  await page.getByRole('link', { name: 'Settings' }).click()
  await page.getByLabel('Also send Markdown').click()
  await page.getByRole('button', { name: 'Save settings' }).click()
  await expect(page.getByText('Settings saved and published')).toBeVisible()
  expect(await asBot()).toContain('text/html')
  await expect(page.getByLabel('Also send Markdown')).not.toBeChecked()
  await shoot(page, 'settings')
  await page.getByRole('link', { name: 'Media' }).click()
  await expect(page.getByRole('button', { name: /red-boat/ })).toBeVisible()
  await shoot(page, 'media')
  await page.getByRole('link', { name: 'Users' }).click()
  await expect(page.getByRole('cell', { name: 'ada', exact: true })).toBeVisible()
  await shoot(page, 'users')
  await page.getByRole('button', { name: 'Sign out' }).click()
  await expect(page).toHaveURL(/:5099\/$/)
  await page.goto('/_cms/pages')
  await expect(page).toHaveURL(/\/_cms\/login/)
  await page.getByLabel('Name').fill('ada')
  await page.getByRole('textbox', { name: 'Password' }).fill('not the password')
  await page.getByRole('button', { name: 'Sign in' }).click()
  await expect(page.getByText("That name and password don't match")).toBeVisible()
  await page.getByRole('textbox', { name: 'Password' }).fill(password)
  await page.getByRole('button', { name: 'Sign in' }).click()
  await expect(page).toHaveURL(/\/_cms\/pages$/)
  await expect(page.getByRole('link', { name: 'Sails & Ropes' })).toBeVisible()
})

test('a session that has ended leaves the public site open', async () => {
  await page.context().clearCookies({ name: 'cms_session' })
  await page.goto('/about')
  await expect.poll(async () => (await page.context().cookies()).some((c) => c.name === 'cms')).toBe(false)
  await expect(page).toHaveURL(/:5099\/about$/)
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Mine')
  await page.goto('/')
  await page.waitForTimeout(300)
  await expect(page).toHaveURL(/:5099\/$/)
})

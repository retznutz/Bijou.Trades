import { mkdtempSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { defineConfig } from '@playwright/test'

// Every run gets its own empty site, so nothing here touches a real one.
const root = (process.env.CMS_E2E_ROOT ??= mkdtempSync(join(tmpdir(), 'cms-e2e-')))
const port = 5099

export default defineConfig({
  timeout: 40_000,
  workers: 1,
  outputDir: join(root, 'results'),
  use: { baseURL: `http://localhost:${port}`, channel: 'chrome', viewport: { width: 1440, height: 900 }, trace: 'retain-on-failure' },
  webServer: {
    command: `dotnet run --no-launch-profile --project ../../src/Bijou.Trades.Server`,
    url: `http://localhost:${port}/`,
    env: { ASPNETCORE_ENVIRONMENT: 'Development', ASPNETCORE_URLS: `http://localhost:${port}`, Cms__Root: root, Cms__SetupCode: 'E2ESETUPCODE' }
  }
})

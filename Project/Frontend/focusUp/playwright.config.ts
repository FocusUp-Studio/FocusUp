import { defineConfig } from '@playwright/test'
import { mkdtempSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { join } from 'node:path'

const baseURL = 'http://localhost:4175'
const production = process.env.FOCUSUP_E2E_PRODUCTION === '1'
const directory = process.env.FOCUSUP_E2E_DIR ?? mkdtempSync(join(tmpdir(), 'focusup-e2e-'))
process.env.FOCUSUP_E2E_DIR = directory

export default defineConfig({
  testDir: './e2e',
  timeout: 90_000,
  expect: { timeout: 10_000 },
  fullyParallel: false,
  workers: 1,
  forbidOnly: !!process.env.CI,
  retries: 0,
  reporter: [['list'], ['html', { open: 'never' }]],
  use: {
    baseURL,
    actionTimeout: 15_000,
    navigationTimeout: 30_000,
    browserName: 'chromium',
    locale: 'de-CH',
    timezoneId: 'Europe/Zurich',
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
    launchOptions: { executablePath: process.env.PLAYWRIGHT_CHROMIUM_EXECUTABLE_PATH },
  },
  webServer: [
    {
      command: 'dotnet run --project ../../Backend/FocusUp.E2EHost',
      env: { FOCUSUP_E2E_DIR: directory, PORT: '5167' },
      url: 'http://localhost:5167/swagger/v1/swagger.json',
      timeout: 180_000,
      reuseExistingServer: false,
    },
    {
      command: production
        ? 'npm run build-only && npm run preview -- --config vite.e2e.config.ts --host localhost --port 4175 --strictPort'
        : 'npm run dev -- --config vite.e2e.config.ts --host localhost --port 4175 --strictPort',
      env: { VITE_API_URL: '' },
      url: baseURL,
      timeout: 120_000,
      reuseExistingServer: false,
    },
  ],
})

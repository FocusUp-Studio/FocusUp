import { readFileSync } from 'node:fs'
import { defineConfig, mergeConfig } from 'vite'
import config from './vite.config.ts'

const proxy = {
  '/api': { target: 'http://localhost:5167', changeOrigin: true },
  '/uploads': { target: 'http://localhost:5167', changeOrigin: true },
}

// Serve the actual built frontend with the same headers as production Nginx.
// The API target remains the isolated E2E host, never the production API.
const nginxConfig = readFileSync(new URL('./nginx.conf', import.meta.url), 'utf8')
const productionHeaders: Record<string, string> = {}
for (const rawLine of nginxConfig.split('\n')) {
  const line = rawLine.trim()
  if (!line.startsWith('add_header ')) continue
  const parts = line.match(/^add_header ([^ ]+) "([^"]+)" always;$/)
  if (parts?.[1] && parts[2]) productionHeaders[parts[1]] = parts[2]
}
if (!productionHeaders['Content-Security-Policy']) {
  throw new Error('Production content security policy is missing')
}

export default mergeConfig(
  config,
  defineConfig({
    server: { proxy },
    preview: { proxy, headers: productionHeaders },
  }),
)

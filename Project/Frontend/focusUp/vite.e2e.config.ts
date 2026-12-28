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
const productionHeaders = Object.fromEntries(
  [...nginxConfig.matchAll(/^\s*add_header\s+(\S+)\s+"([^"]+)"\s+always;/gm)].map(
    ([, name, value]) => [name, value],
  ),
)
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

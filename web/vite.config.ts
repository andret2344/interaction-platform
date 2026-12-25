import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'
import { fileURLToPath } from 'node:url'

const proxy = {
  '/api': { target: 'http://127.0.0.1:8789', changeOrigin: false },
  '/ws': { target: 'ws://127.0.0.1:8790', ws: true, changeOrigin: false },
}
const headers = { 'Referrer-Policy': 'no-referrer', 'X-Content-Type-Options': 'nosniff' }

export default defineConfig({
  plugins: [vue()],
  build: {
    // Serve even small font subsets as same-origin files under the production CSP.
    assetsInlineLimit: 0,
    license: { fileName: 'third-party-notices.txt' },
  },
  server: {
    host: '127.0.0.1', port: 5173, strictPort: true, proxy, headers,
    fs: { allow: [fileURLToPath(new URL('.', import.meta.url)), fileURLToPath(new URL('../contracts', import.meta.url))] },
  },
  preview: { host: '127.0.0.1', port: 5173, strictPort: true, headers, proxy },
})

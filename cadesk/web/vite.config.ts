import { readFileSync, writeFileSync, existsSync } from 'node:fs'
import { resolve } from 'node:path'
import { defineConfig, type Plugin } from 'vite'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'

function stampServiceWorkerBuildId(): Plugin {
  return {
    name: 'cadesk-stamp-sw-build-id',
    closeBundle() {
      const swDist = resolve(__dirname, 'dist', 'sw.js')
      if (!existsSync(swDist)) return
      const buildId = process.env.BUILD_ID || `${Date.now().toString(36)}`
      const contents = readFileSync(swDist, 'utf8')
      if (contents.includes('__BUILD_ID__')) {
        writeFileSync(swDist, contents.replaceAll('__BUILD_ID__', buildId), 'utf8')
      }
    },
  }
}

// In development the API runs on http://localhost:5080 (see the API's launchSettings.json).
export default defineConfig({
  plugins: [tailwindcss(), react(), stampServiceWorkerBuildId()],
  server: {
    port: 5173,
    proxy: {
      '/api': 'http://localhost:5080',
      '/dev': 'http://localhost:5080',
    },
  },
})

import { defineConfig } from 'vitest/config';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const root = path.dirname(fileURLToPath(import.meta.url));
const sharedData = path.resolve(root, '../Assets/Resources/PhaseZero');
const phaseTwoData = path.resolve(root, '../Assets/StreamingAssets/PhaseTwo');
const dataFiles = ['city_layout.json', 'tuning.json'];

function serveSharedUnityData() {
  return {
    name: 'serve-shared-unity-phase-zero-and-phase-two-data',
    configureServer(server) {
      server.middlewares.use((request, response, next) => {
        let clean;
        try { clean = decodeURIComponent((request.url || '').split('?')[0]).replace(/^\/+/, ''); }
        catch { return next(); }
        if (clean.startsWith('data/') && dataFiles.includes(clean.slice(5))) {
          response.setHeader('Content-Type', 'application/json; charset=utf-8');
          response.setHeader('Cache-Control', 'no-store');
          fs.createReadStream(path.join(sharedData, clean.slice(5))).pipe(response);
          return;
        }
        if (clean.startsWith('phase2/')) {
          const file = path.resolve(phaseTwoData, clean.slice(7));
          if (!file.startsWith(phaseTwoData + path.sep) || !fs.existsSync(file) || !fs.statSync(file).isFile()) return next();
          if (!['.json', '.b10mesh', '.txt'].includes(path.extname(file)) || fs.statSync(file).size > 64 * 1024 * 1024) return next();
          response.setHeader('Content-Type', file.endsWith('.json') ? 'application/json; charset=utf-8' : file.endsWith('.txt') ? 'text/plain; charset=utf-8' : 'application/octet-stream');
          response.setHeader('Cache-Control', 'no-store');
          fs.createReadStream(file).pipe(response);
          return;
        }
        next();
      });
    },
    generateBundle() {
      for (const file of dataFiles) {
        this.emitFile({ type: 'asset', fileName: `data/${file}`, source: fs.readFileSync(path.join(sharedData, file)) });
      }
      // Ship only the tiny verified fixture in the static web build. Large local
      // Manhattan/Times Square caches remain available to the dev server on demand.
      const sample = path.join(phaseTwoData, 'times-square-sample');
      const emitTree = directory => {
        for (const entry of fs.readdirSync(directory, { withFileTypes: true })) {
          if (entry.name.endsWith('.meta')) continue;
          const full = path.join(directory, entry.name);
          if (entry.isDirectory()) emitTree(full);
          else if (['.json', '.b10mesh', '.txt'].includes(path.extname(entry.name))) {
            const relative = path.relative(phaseTwoData, full).split(path.sep).join('/');
            this.emitFile({ type: 'asset', fileName: `phase2/${relative}`, source: fs.readFileSync(full) });
          }
        }
      };
      if (fs.existsSync(sample)) emitTree(sample);
    },
  };
}

export default defineConfig({
  base: './',
  plugins: [serveSharedUnityData()],
  server: { host: '0.0.0.0', port: 5173, strictPort: true, allowedHosts: true },
  preview: { host: '0.0.0.0', port: 5173, strictPort: true, allowedHosts: true },
  build: {
    target: 'es2022',
    chunkSizeWarningLimit: 850,
    rollupOptions: {
      input: {
        main: path.resolve(root, 'index.html'),
        nyc: path.resolve(root, 'nyc.html'),
      },
    },
  },
  test: { environment: 'node', include: ['tests/**/*.test.js'] },
});

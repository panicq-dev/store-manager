// Junta o robô num arquivo só e põe o Node ao lado: a loja não precisa instalar nada.
import { build } from 'esbuild';
import { cpSync, rmSync } from 'node:fs';

rmSync('dist', { recursive: true, force: true });
await build({
  entryPoints: ['robo.js'], outfile: 'dist/robo.mjs', bundle: true, platform: 'node', format: 'esm', target: 'node24', minify: true,
  external: ['better-sqlite3'], // outra forma de guardar a sessão, que não usamos
  // Partes antigas da biblioteca ainda usam require.
  banner: { js: "import { createRequire as __cr } from 'node:module'; const require = __cr(import.meta.url);" }
});
cpSync('node_modules/baileys-core/dist/wasm', 'dist/wasm', { recursive: true });
cpSync(process.execPath, 'dist/node.exe');

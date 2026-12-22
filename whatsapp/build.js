// Junta o robô num arquivo só e põe o Node ao lado: a loja não precisa instalar nada.
import { build } from 'esbuild';
import { cpSync, rmSync } from 'node:fs';

// O node.exe daqui vai para a loja, e o Vendaí prende o robô com --permission e --allow-net.
if (Number(process.versions.node.split('.')[0]) < 26) throw new Error('Monte com o Node 26 ou mais novo.');
rmSync('dist', { recursive: true, force: true });
await build({
  entryPoints: ['robo.js'], outfile: 'dist/robo.mjs', bundle: true, platform: 'node', format: 'esm', target: 'node26', minify: true,
  external: ['better-sqlite3'], // outra forma de guardar a sessão, que não usamos
  // Partes antigas da biblioteca ainda usam require.
  banner: { js: "import { createRequire as __cr } from 'node:module'; const require = __cr(import.meta.url);" }
});
cpSync('node_modules/baileys-core/dist/wasm', 'dist/wasm', { recursive: true });
cpSync(process.execPath, 'dist/node.exe');

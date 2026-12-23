// Junta o robô num arquivo só e põe o Node ao lado: a loja não precisa instalar nada.
import { build } from 'esbuild';
import { cpSync, existsSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';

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

// As licenças de código aberto pedem que o aviso vá junto com o programa.
const { packages } = JSON.parse(readFileSync('package-lock.json', 'utf8'));
const avisos = Object.entries(packages).filter(([pasta, p]) => pasta && !p.dev && existsSync(pasta)).map(([pasta, p]) => {
  const arquivo = readdirSync(pasta).find(f => /^licen[cs]e/i.test(f));
  return `${pasta.split('node_modules/').at(-1)} ${p.version} (${p.license})\n\n${arquivo ? readFileSync(`${pasta}/${arquivo}`, 'utf8').trim() : ''}`;
});
writeFileSync('dist/LICENCAS.txt', ['Componentes de código aberto usados no Vendaí.',
  'Programa: .NET, Entity Framework Core, CommunityToolkit.Mvvm, WPF-UI e QRCoder (MIT), SQLitePCLRaw (Apache-2.0) e SQLite (domínio público).',
  'Robô do WhatsApp: Node.js (MIT, https://github.com/nodejs/node/blob/main/LICENSE) e os pacotes abaixo.', ...avisos].join(`\n\n${'-'.repeat(60)}\n\n`));

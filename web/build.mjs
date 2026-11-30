import { readFile } from 'node:fs/promises';
import { transformAsync } from '@babel/core';
import angularLinker from '@angular/compiler-cli/linker/babel';
import { build } from 'esbuild';

await build({
  entryPoints: ['.build/main.js'],
  bundle: true,
  supported: { "async-await": false },
  minify: true,
  legalComments: 'eof',
  format: 'esm',
  outfile: '../src/Ems.Api/wwwroot/app.js',
  define: { ngDevMode: 'false', ngJitMode: 'false' },
  plugins: [{
    name: 'angular-linker',
    setup(builder) {
      builder.onLoad({ filter: /node_modules\/.*\.mjs$/ }, async ({ path }) => {
        const source = await readFile(path, 'utf8');
        if (!source.includes('ɵɵngDeclare')) return;
        const linked = await transformAsync(source, {
          filename: path, plugins: [angularLinker], babelrc: false, configFile: false, compact: true
        });
        return { contents: linked.code, loader: 'js' };
      });
    }
  }]
});

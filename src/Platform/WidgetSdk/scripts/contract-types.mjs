// Generates src/contract.ts from the widget contract schema, the single source of the contract.
// `node scripts/contract-types.mjs` writes it; `--check` fails if the committed file is stale.
import { readFile, writeFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import { compile } from 'json-schema-to-typescript';

export const schemaPath = fileURLToPath(new URL('../../Widget.Contracts/widget-contract.schema.json', import.meta.url));
export const outputPath = fileURLToPath(new URL('../src/contract.ts', import.meta.url));

export async function generateContractTypes() {
  const schema = JSON.parse(await readFile(schemaPath, 'utf8'));
  // The schema's root refers to its WidgetRelease definition; compile that definition as the root
  // so the generated module declares each type once.
  const { WidgetRelease: release, ...definitions } = schema.$defs;
  const root = { $schema: schema.$schema, ...release, $defs: definitions };
  return compile(root, 'WidgetRelease', {
    additionalProperties: false,
    bannerComment: '// Generated from src/Platform/Widget.Contracts/widget-contract.schema.json by scripts/contract-types.mjs. Do not edit.',
    format: true,
    unreachableDefinitions: true,
    style: { singleQuote: true, printWidth: 120 },
  });
}

if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) {
  const generated = await generateContractTypes();
  if (process.argv.includes('--check')) {
    const committed = await readFile(outputPath, 'utf8').catch(() => '');
    if (committed !== generated) { console.error('src/contract.ts is stale; run npm run contract:generate.'); process.exit(1); }
  } else {
    await writeFile(outputPath, generated);
  }
}

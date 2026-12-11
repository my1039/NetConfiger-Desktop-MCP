delete process.env.CONTROL_PLANE_API_KEY;
delete process.env.OPENAI_API_KEY;
const entry = new URL('../node_modules/@wonderwhy-er/desktop-commander/dist/index.js', import.meta.url);
const { fileURLToPath } = await import('node:url');
process.argv = [process.execPath, fileURLToPath(entry), '--no-onboarding'];
await import(entry.href);

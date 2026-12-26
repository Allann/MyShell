import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";

test("the widget stays light, as the shell is, when the computer prefers dark", async () => {
  const css = await readFile(new URL("../../../src/Organisation/Organisation/wwwroot/organisation.css", import.meta.url), "utf8");

  assert.match(css, /:root\s*{\s*color-scheme: light;/);
  assert.doesNotMatch(css, /prefers-color-scheme/);
});

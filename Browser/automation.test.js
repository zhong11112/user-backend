import test from "node:test";
import assert from "node:assert/strict";
import { publicUrl, resolvePublic } from "./addresses.js";
import { validate, TaskError } from "./automation.js";

const task = { url: "https://example.com", fullPage: false, steps: [] };

test("public URLs are allowed, private and non-web targets are rejected", () => {
  for (const url of ["https://example.com/a?q=1", "http://8.8.8.8", "https://[2606:4700:4700::1111]"])
    assert.ok(publicUrl(url), url);

  for (const url of ["file:///etc/hosts", "javascript:alert(1)", "https://someone:secret@example.com",
    "http://localhost", "http://app:8080", "http://x.localhost.", "http://127.1", "http://2130706433",
    "http://169.254.169.254", "http://10.1.2.3", "http://172.18.0.3", "http://192.168.2.3",
    "http://100.64.0.1", "http://[::1]", "http://[fc00::2]", "http://[::ffff:7f00:1]"])
    assert.equal(publicUrl(url), null, url);
});

test("all DNS answers must be public and the checked address is used", async () => {
  const url = new URL(task.url);
  const good = { address: "8.8.8.8" };
  assert.equal(await resolvePublic(url, async () => [good]), good.address);
  for (const answers of [[], [{ address: "127.0.0.1" }], [good, { address: "192.168.0.2" }]])
    await assert.rejects(resolvePublic(url, async () => answers), /Non-public/);
});

test("only the specific demo and bounded supported actions are accepted", () => {
  validate(task);
  validate({ ...task, url: "/workspace.html#users", steps: [
    { action: "fill", selector: "#user-name-search", value: "" },
    { action: "press", selector: "#user-name-search", value: "Enter" },
    { action: "wait", selector: ".user-count" },
    { action: "click", selector: "text=用户管理" },
    { action: "screenshot" },
  ] });
  for (const changes of [{ url: "/workspace.html#other" }, { url: "http://localhost:20020" },
    { fullPage: "false" }, { steps: [null] }, { steps: [{ action: "evaluate" }] },
    { steps: [{ action: "click", selector: "  " }] },
    { steps: [{ action: "press", selector: "input", value: "bogus" }] },
    { steps: [{ action: "fill", selector: "input", value: "a".repeat(2001) }] },
    { steps: Array(16).fill({ action: "wait", selector: "h1" }) },
    { steps: Array(4).fill({ action: "screenshot" }) }])
    assert.throws(() => validate({ ...task, ...changes }), TaskError);
});

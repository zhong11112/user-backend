// Run against this Compose project with: docker compose exec -T browser node smoke.js
import assert from "node:assert/strict";
import { chromium } from "playwright";
import { capture } from "./automation.js";

const browser = await chromium.launch({ chromiumSandbox: true });
try {
  const page = await browser.newPage({ acceptDownloads: true });
  const errors = [];
  page.on("pageerror", error => errors.push(error.message));
  await page.goto("http://app:8080/workspace.html#browser-automation");
  await page.getByRole("button", { name: "载入搜索示例" }).click();
  await page.getByRole("button", { name: "运行并截图" }).click();
  const preview = page.locator(".capture-preview img");
  await preview.waitFor();
  assert.equal(await preview.getAttribute("alt"), "最终截图");
  await preview.evaluate(img => img.decode());
  assert.equal(await preview.evaluate(img => img.naturalWidth), 1440);
  const after = await preview.getAttribute("src");
  await page.getByRole("button", { name: "第 1 步", exact: true }).click();
  await preview.evaluate(img => img.decode());
  assert.notEqual(await preview.getAttribute("src"), after);
  const [download] = await Promise.all([
    page.waitForEvent("download"),
    page.getByRole("link", { name: "下载 PNG" }).click(),
  ]);
  assert.equal(download.suggestedFilename(), "screenshot-1.png");
  assert.equal(await download.failure(), null);

  await page.setViewportSize({ width: 375, height: 812 });
  assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), 375);
  await page.getByRole("button", { name: "添加步骤" }).click();
  await page.getByLabel("第 4 步定位器").fill("#user-name-search");
  await page.getByLabel("上移第 4 步").click();
  assert.equal(await page.getByLabel("第 3 步操作").inputValue(), "click");
  await page.getByLabel("删除第 3 步").click();
  await page.getByRole("button", { name: "清空" }).click();
  await page.getByLabel("目标网址").fill("http://127.0.0.1");
  await page.getByRole("button", { name: "运行并截图" }).click();
  await page.getByRole("alert").waitFor();
  assert.match(await page.getByRole("alert").innerText(), /公开/);
  assert.deepEqual(errors, []);
  console.log("Passed: workspace demo, result tabs, PNG download, mobile layout, step editing, private URL error");

  // Hold the font request locally so this test never depends on a public site's response time.
  const longPage = await browser.newPage({ viewport: { width: 800, height: 600 } });
  await longPage.route("https://fonts.test/slow.woff2", () => {});
  await longPage.setContent(`
    <style>
      @font-face { font-family: slow; src: url(https://fonts.test/slow.woff2); font-display: swap; }
      body { font: 24px slow, sans-serif; height: 1800px; margin: 0; }
    </style>
    <p style="margin:0">Test content</p>
  `, { waitUntil: "domcontentloaded" });
  await longPage.waitForFunction(() => document.fonts.status === "loading");
  const png = await capture(longPage, true);
  assert.equal(png.readUInt32BE(16), 800);
  assert.equal(png.readUInt32BE(20), 1800);
  assert.equal(await longPage.evaluate(() => document.fonts.status), "loading");
  console.log("Passed: full-page PNG while a web font is pending");
} finally {
  await browser.close();
}

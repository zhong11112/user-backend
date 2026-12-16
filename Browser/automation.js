import { chromium, errors } from "playwright";
import { publicUrl } from "./addresses.js";

const demo = "/workspace.html#users";
const actions = ["click", "fill", "press", "wait", "screenshot"];
const keys = ["Enter", "Tab", "Escape", "Space", "ArrowDown", "ArrowUp", "PageDown", "PageUp"];
const viewport = { width: 1440, height: 900 };

export class TaskError extends Error {}

export function validate(task) {
  const { url, steps, fullPage } = task ?? {};
  if (url !== demo && (typeof url !== "string" || url.length > 4096 ||
      !/^https?:\/\//i.test(url) || !publicUrl(url)))
    throw new TaskError("请输入公开的 HTTP 或 HTTPS 网址，不支持本机、内网地址或带账号密码的网址。");
  if (typeof fullPage !== "boolean" || !Array.isArray(steps) || steps.length > 15)
    throw new TaskError("请检查截图设置，操作步骤不能超过 15 步。");

  let captures = 0;
  for (const [i, step] of steps.entries()) {
    const { action, selector, value } = step ?? {};
    if (!actions.includes(action))
      throw new TaskError("第 " + (i + 1) + " 步的操作类型无效。");
    if (action === "screenshot") {
      if (++captures > 3) throw new TaskError("最多可添加 3 个截图步骤。");
      continue;
    }
    if (typeof selector !== "string" || !selector.trim() || selector.length > 500 ||
        (action === "fill" && (typeof value !== "string" || value.length > 2000)) ||
        (action === "press" && !keys.includes(value)))
      throw new TaskError("请检查第 " + (i + 1) + " 步的定位器、输入内容或按键。");
  }
}

// The local example is a separate mode. Only its static files and read-only user query are needed.
async function allowDemo(route) {
  const request = route.request();
  const url = new URL(request.url());
  const allowed = url.origin === "http://app:8080" && request.method() === "GET" &&
    (url.pathname === "/workspace.html" || url.pathname.startsWith("/assets/") ||
     url.pathname === "/user-directory-api/v1/users");
  await (allowed ? route.continue() : route.abort());
}

export async function capture(page, fullPage) {
  const session = await page.context().newCDPSession(page);
  try {
    let clip;
    if (fullPage) {
      const { cssContentSize } = await session.send("Page.getLayoutMetrics");
      const { width, height } = cssContentSize;
      if (width > 8192 || height > 16384 || width * height > 18000000)
        throw new TaskError("页面过大，请改用可视区域截图。");
      clip = { x: 0, y: 0, width, height };
    }
    try {
      return await page.screenshot({ type: "png", fullPage, clip, animations: "disabled", timeout: 6000 });
    } catch (error) {
      if (!(error instanceof errors.TimeoutError)) throw error;
      // A pending web font can hold up Playwright even when the page is already readable.
      const { data } = await session.send("Page.captureScreenshot", {
        format: "png", captureBeyondViewport: fullPage, clip: clip && { ...clip, scale: 1 },
      });
      return Buffer.from(data, "base64");
    }
  } finally {
    await session.detach().catch(() => {});
  }
}

export async function run(task, signal) {
  const local = task.url === demo;
  let stage = "启动浏览器";
  let browser;
  const close = () => browser?.close().catch(() => {});
  signal.addEventListener("abort", close, { once: true });

  try {
    browser = await chromium.launch({
      chromiumSandbox: true,
      timeout: 12000,
      proxy: local ? undefined : { server: "http://browser-proxy:3128", bypass: "<-loopback>" },
      args: ["--disable-quic", "--force-webrtc-ip-handling-policy=disable_non_proxied_udp"],
    });
    signal.throwIfAborted();
    const context = await browser.newContext({
      viewport, locale: "zh-CN", acceptDownloads: false, serviceWorkers: "block",
    });
    context.setDefaultTimeout(10000);
    if (local) await context.route("**/*", allowDemo);
    const page = await context.newPage();
    context.on("page", popup => { if (popup !== page) void popup.close().catch(() => {}); });

    stage = "打开网页";
    const response = await page.goto(local ? "http://app:8080" + demo : task.url,
      { waitUntil: "domcontentloaded", timeout: 20000 });
    if (!response?.ok())
      throw new TaskError("打开网页失败，网站拒绝访问、地址受限或服务器返回错误" +
        (response ? "（HTTP " + response.status() + "）" : "") + "。");
    if (local) await page.locator('.directory-panel[aria-busy="false"]').waitFor();

    const screenshots = [];
    let bytes = 0;
    async function save(step) {
      await page.waitForLoadState("load", { timeout: 3000 }).catch(() => {});
      const png = await capture(page, task.fullPage);
      bytes += png.length;
      if (bytes > 16 * 1024 * 1024)
        throw new TaskError("截图总大小超过 16 MB，请减少截图步骤或改用可视区域。");
      screenshots.push({ step, png: png.toString("base64") });
    }

    for (const [i, step] of task.steps.entries()) {
      stage = "第 " + (i + 1) + " 步";
      if (step.action === "screenshot") {
        await save(i + 1);
        continue;
      }
      const target = page.locator(step.selector.trim());
      switch (step.action) {
        case "click": await target.click(); break;
        case "fill": await target.fill(step.value); break;
        case "press": await target.press(step.value); break;
        case "wait": await target.waitFor({ state: "visible" }); break;
      }
    }
    stage = "获取最终截图";
    if (task.steps.at(-1)?.action !== "screenshot") await save(null);
    return { screenshots };
  } catch (error) {
    if (signal.aborted) throw new TaskError("任务已取消或超过 60 秒，请缩短操作流程。");
    if (error instanceof TaskError) throw error;
    if (stage === "启动浏览器") throw error;
    if (stage === "打开网页")
      throw new TaskError("无法打开网页，请检查网址、网络和证书。仅允许访问公开网页。");
    if (error instanceof errors.TimeoutError)
      throw new TaskError(stage + "超时，请检查页面是否加载完成、元素是否可见且可操作。");
    throw new TaskError(stage + "失败，请检查定位器是否有效且只匹配一个元素，或确认网页仍可用。");
  } finally {
    signal.removeEventListener("abort", close);
    await close();
  }
}

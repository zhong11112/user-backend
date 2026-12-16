# 浏览器自动化

在 `back` 目录运行 `docker compose up -d --build --wait`，打开[浏览器自动化](http://127.0.0.1:20020/workspace.html#browser-automation)。首次构建会下载 Chromium 和浏览器依赖。

- 直接输入公开的 HTTP 或 HTTPS 网址，选择可视区域或整个页面，点击「运行并截图」。
- 点击「载入搜索示例」可在本地工作台截图、按姓名搜索「示例用户一」、等待查询完成并再次截图。切换结果后可查看原图或下载 PNG。
- 点击、填写、按键和等待都使用 Playwright 定位器，如 `#search`、`input[name="q"]` 或 `text=搜索`。定位器应唯一。动态页面可在操作后等待结果元素可见。仅操作当前标签页，弹窗和下载会被关闭或拒绝。
- 每个任务使用全新的 Chromium 会话。只对有权操作的页面运行。点击和按键可能提交表单，请勿输入敏感信息。截图只返回到本次页面，刷新或重新运行前请下载所需图片。

## 接口

向 `POST /user-directory-api/v1/browser-automation` 发送 `application/json`。例如下面的请求直接截取公开网页。

```json
{ "url": "https://example.com", "fullPage": false, "steps": [] }
```

下例在本地演示页面获取筛选前后的截图。

```json
{
  "url": "/workspace.html#users",
  "fullPage": false,
  "steps": [
    { "action": "screenshot" },
    { "action": "fill", "selector": "#user-name-search", "value": "示例用户一" },
    { "action": "wait", "selector": ".directory-panel[aria-busy=false]" }
  ]
}
```

`steps` 还支持 `click` 和 `press`。按键在 `value` 里指定，支持 Enter、Tab、Escape、Space、ArrowDown、ArrowUp、PageDown、PageUp。返回的 `screenshots` 数组包含步骤编号 `step` 和 Base64 编码的 PNG 字段 `png`。自动截取的最后一张图的 `step` 为 null。如果最后一步本身就是截图，则不重复截取。

同一时间运行一个任务，最长 60 秒，最多 15 步，其中最多 3 个截图步骤。可视区域为 1440 × 900。整页上限为宽 8192、高 16384、总计 1800 万像素。每次任务的 PNG 合计不超过 16 MB。

## 运行与验证

浏览器仅连接内部 Docker 网络。公网访问经独立代理解析域名并连接已检查的公网 IP。唯一的本地示例只允许读取工作台静态资源和用户查询接口。浏览器及代理均不发布宿主机端口。应用入口默认只绑定本机，请勿未经身份验证直接对公网开放。

`seccomp_profile.json` 基于 [Playwright 的 Docker 配置](https://github.com/microsoft/playwright/blob/v1.66.0/utils/docker/seccomp_profile.json)。容器已移除全部 Linux capabilities。为让非 root 用户启用 Chromium 沙箱，配置允许浏览器在自己的用户命名空间内调用 `chroot`。

在 `back` 目录执行以下测试。

```powershell
docker compose exec -T browser npm test
docker compose exec -T browser node smoke.js
```

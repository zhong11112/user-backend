import http from "node:http";
import { run, validate, TaskError } from "./automation.js";

let busy = false;

http.createServer(async (req, res) => {
  function reply(status, body) {
    res.writeHead(status, { "Content-Type": "application/json", "Cache-Control": "no-store" });
    res.end(JSON.stringify(body));
  }

  if (req.method === "GET" && req.url === "/health") return reply(200, { ok: true });
  if (req.method !== "POST" || req.url !== "/run") return reply(404, {});
  if (!req.headers["content-type"]?.startsWith("application/json")) return reply(415, {});

  let task;
  try {
    let body = "";
    req.setEncoding("utf8");
    for await (const chunk of req) {
      body += chunk;
      if (body.length > 262144) return reply(413, { title: "操作内容过长，请缩短后重试。" });
    }
    task = JSON.parse(body);
    validate(task);
  } catch (error) {
    return reply(400, { title: error instanceof TaskError ? error.message : "请求格式无效。" });
  }

  if (busy) return reply(429, { title: "浏览器正在执行其他任务，请稍后再试。" });
  busy = true;
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), 60000);
  res.on("close", () => controller.abort());
  try {
    reply(200, await run(task, controller.signal));
  } catch (error) {
    if (error instanceof TaskError) reply(controller.signal.aborted ? 504 : 422, { title: error.message });
    else {
      console.error("Browser launch failed", error);
      reply(503, { title: "浏览器服务暂时不可用，请稍后重试。" });
    }
  } finally {
    clearTimeout(timer);
    busy = false;
  }
}).listen(3000);

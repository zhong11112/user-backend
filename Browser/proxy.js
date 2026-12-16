import http from "node:http";
import net from "node:net";
import { publicUrl, resolvePublic } from "./addresses.js";

// The browser has no direct internet route. Recheck every request, including
// redirects, subresources and new HTTPS tunnels, at the outgoing connection.
const proxy = http.createServer(async (req, res) => {
  try {
    const url = publicUrl(req.url);
    if (url?.protocol !== "http:") throw new Error("Invalid HTTP target");
    const ip = await resolvePublic(url);
    if (res.destroyed) return;
    const headers = { ...req.headers, host: url.host, connection: "close" };
    delete headers["proxy-authorization"];
    delete headers["proxy-connection"];
    const upstream = http.request({
      host: ip, port: url.port || 80, method: req.method,
      path: url.pathname + url.search, headers, agent: false,
    }, response => {
      res.writeHead(response.statusCode, response.headers);
      response.on("error", () => res.destroy()).pipe(res);
    });
    upstream.setTimeout(20000, () => upstream.destroy());
    upstream.on("error", () => res.destroy());
    res.on("close", () => upstream.destroy());
    req.pipe(upstream);
  } catch {
    res.writeHead(403).end();
  }
});

proxy.on("connect", async (req, client, head) => {
  client.on("error", () => client.destroy());
  try {
    const url = publicUrl("https://" + req.url);
    if (!url || url.pathname !== "/" || url.search || url.hash)
      throw new Error("Invalid tunnel target");
    const ip = await resolvePublic(url);
    if (client.destroyed) return;
    const upstream = net.connect(Number(url.port || 443), ip, () => {
      client.write("HTTP/1.1 200 Connection Established\r\n\r\n");
      if (head.length) upstream.write(head);
      client.pipe(upstream).pipe(client);
    });
    upstream.setTimeout(30000, () => upstream.destroy());
    upstream.on("error", () => client.destroy());
    upstream.on("close", () => client.destroy());
    client.on("close", () => upstream.destroy());
  } catch {
    client.end("HTTP/1.1 403 Forbidden\r\nConnection: close\r\n\r\n");
  }
});

proxy.listen(3128);

FROM node:22-bookworm-slim@sha256:be979e5523c76fa4d5ca4ebd3099078f220aa47ec39c48ad5b5df9314debd6eb AS deps
WORKDIR /worker
COPY package.json package-lock.json ./
RUN --mount=type=cache,target=/root/.npm npm ci --ignore-scripts --no-audit --no-fund

FROM deps AS proxy
COPY addresses.js proxy.js ./
USER node
CMD ["node", "proxy.js"]

FROM mcr.microsoft.com/playwright:v1.63.0-noble@sha256:eff16c30e6f3f4af0a03fa4b706120d5e9b0891c344a27d64559aff5900a4a27 AS browser
WORKDIR /worker
COPY --from=deps /worker/ ./
COPY *.js ./
USER pwuser
CMD ["node", "server.js"]

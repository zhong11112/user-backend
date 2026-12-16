FROM node:22-bookworm-slim@sha256:be979e5523c76fa4d5ca4ebd3099078f220aa47ec39c48ad5b5df9314debd6eb AS frontend-build
WORKDIR /ui
COPY web/package.json web/package-lock.json ./
RUN --mount=type=cache,target=/root/.npm npm ci --ignore-scripts
COPY web/workspace.html web/vite.config.js ./
COPY web/src/ ./src/
RUN npm run build:prod

FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:cf3f65c82e25016f002204a1940137934f5a368b4fa7084b6b744b08a4832eff AS backend-build
WORKDIR /src
COPY back/UserDirectory.Api.csproj ./
RUN --mount=type=cache,target=/root/.nuget/packages dotnet restore
COPY back/Program.cs ./
COPY back/BrowserAutomationEndpoint.cs ./
COPY back/Excel*.cs ./
COPY back/Database/*.cs ./Database/
RUN --mount=type=cache,target=/root/.nuget/packages dotnet publish -c Release --no-restore -o /output

FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:e4f02c02f087efd118ac2d279306df7ef2c686945dd9e42e53a5666564830cd7
WORKDIR /app
COPY --from=backend-build /output/ ./
COPY --from=frontend-build /ui/dist/ ./wwwroot/
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "UserDirectory.Api.dll"]

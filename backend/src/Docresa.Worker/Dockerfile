FROM node:24.24.0-bookworm-slim AS importer-deps
WORKDIR /workspace
RUN apt-get update && apt-get install -y --no-install-recommends \
    build-essential libcairo2-dev libpango1.0-dev libjpeg-dev libgif-dev librsvg2-dev pkg-config \
    && rm -rf /var/lib/apt/lists/*
RUN npm install --global pnpm@10.34.10
COPY package.json pnpm-lock.yaml pnpm-workspace.yaml .npmrc ./
COPY apps/web/package.json apps/web/package.json
COPY packages/design-importer/package.json packages/design-importer/package.json
COPY packages/document-schema/package.json packages/document-schema/package.json
COPY packages/renderer/package.json packages/renderer/package.json
RUN pnpm install --prod --frozen-lockfile --filter @docresa/design-importer
COPY packages/design-importer/src packages/design-importer/src

FROM node:24.24.0-bookworm-slim AS renderer-build
WORKDIR /workspace
RUN npm install --global pnpm@10.34.10
COPY package.json pnpm-lock.yaml pnpm-workspace.yaml .npmrc ./
COPY packages/design-importer/package.json packages/design-importer/package.json
COPY packages/renderer/package.json packages/renderer/package.json
COPY packages/document-schema/package.json packages/document-schema/package.json
RUN pnpm install --frozen-lockfile --filter @docresa/renderer...
COPY scripts/build-renderer.mjs scripts/build-renderer.mjs
COPY packages/renderer packages/renderer
COPY packages/document-schema packages/document-schema
RUN pnpm --filter @docresa/renderer run build

FROM mcr.microsoft.com/dotnet/sdk:10.0.405 AS worker-build
WORKDIR /src
COPY . .
COPY --from=renderer-build /workspace/packages/renderer/dist packages/renderer/dist
RUN dotnet publish backend/src/Docresa.Worker/Docresa.Worker.csproj --configuration Release --output /out
RUN case "$(uname -m)" in \
      x86_64) playwright_node=/out/.playwright/node/linux-x64/node ;; \
      aarch64) playwright_node=/out/.playwright/node/linux-arm64/node ;; \
      *) echo "Unsupported Playwright build architecture: $(uname -m)" >&2; exit 1 ;; \
    esac \
    && PLAYWRIGHT_BROWSERS_PATH=/ms-playwright "$playwright_node" /out/.playwright/package/cli.js install chromium

FROM node:24.24.0-bookworm-slim AS runtime
ARG ASPNETCORE_RUNTIME_VERSION=10.0.16
ENV DOTNET_EnableDiagnostics=0 NODE_ENV=production
RUN apt-get update && apt-get install -y --no-install-recommends ca-certificates curl util-linux \
    libatomic1 \
    libcairo2 libpango-1.0-0 libpangocairo-1.0-0 libjpeg62-turbo libgif7 librsvg2-2 \
    && curl -fsSL https://packages.microsoft.com/config/debian/12/packages-microsoft-prod.deb -o /tmp/packages-microsoft-prod.deb \
    && dpkg -i /tmp/packages-microsoft-prod.deb \
    && rm /tmp/packages-microsoft-prod.deb \
    && apt-get update \
    && apt-get install -y --no-install-recommends "aspnetcore-runtime-10.0=${ASPNETCORE_RUNTIME_VERSION}-1" \
    && rm -rf /var/lib/apt/lists/* \
    && useradd --system --uid 10001 --create-home docresa \
    && install -d -o docresa -g docresa /app /var/lib/docresa /var/tmp/docresa
WORKDIR /app
COPY --from=importer-deps --chown=docresa:docresa /workspace/node_modules ./node_modules
COPY --from=importer-deps --chown=docresa:docresa /workspace/packages/design-importer ./packages/design-importer
COPY --from=worker-build --chown=docresa:docresa /out ./worker
COPY --from=worker-build /ms-playwright /ms-playwright
RUN node /app/worker/.playwright/package/cli.js install-deps chromium \
    && sandbox="$(find /ms-playwright -type f \( -name chrome_sandbox -o -name chrome-sandbox \) -print -quit)" \
    && test -n "$sandbox" \
    && install -o root -g root -m 4755 "$sandbox" /usr/local/bin/chrome-sandbox-helper
ENV PLAYWRIGHT_BROWSERS_PATH=/ms-playwright CHROME_DEVEL_SANDBOX=/usr/local/bin/chrome-sandbox-helper
USER 10001:10001
ENTRYPOINT ["dotnet", "/app/worker/Docresa.Worker.dll"]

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

FROM mcr.microsoft.com/dotnet/sdk:10.0.405 AS api-build
WORKDIR /src
COPY . .
RUN dotnet publish backend/src/Docresa.Api/Docresa.Api.csproj --configuration Release --output /out

FROM node:24.24.0-bookworm-slim AS runtime
ARG ASPNETCORE_RUNTIME_VERSION=10.0.16
ENV ASPNETCORE_URLS=http://+:5080 \
    DOTNET_EnableDiagnostics=0 \
    NODE_ENV=production
RUN apt-get update && apt-get install -y --no-install-recommends ca-certificates curl util-linux \
    libcairo2 libpango-1.0-0 libpangocairo-1.0-0 libjpeg62-turbo libgif7 librsvg2-2 \
    && curl -fsSL https://packages.microsoft.com/config/debian/12/packages-microsoft-prod.deb -o /tmp/packages-microsoft-prod.deb \
    && dpkg -i /tmp/packages-microsoft-prod.deb \
    && rm /tmp/packages-microsoft-prod.deb \
    && apt-get update \
    && apt-get install -y --no-install-recommends "aspnetcore-runtime-10.0=${ASPNETCORE_RUNTIME_VERSION}-1" \
    && rm -rf /var/lib/apt/lists/* \
    && useradd --system --uid 10001 --create-home docresa \
    && install -d -o docresa -g docresa /app /var/lib/docresa /var/lib/docresa-keys /var/tmp/docresa
WORKDIR /app
COPY --from=importer-deps --chown=docresa:docresa /workspace/node_modules ./node_modules
COPY --from=importer-deps --chown=docresa:docresa /workspace/packages/design-importer ./packages/design-importer
COPY --from=api-build --chown=docresa:docresa /out ./api
USER 10001:10001
EXPOSE 5080
ENTRYPOINT ["dotnet", "/app/api/Docresa.Api.dll"]

FROM node:24.24.0-bookworm-slim AS build
WORKDIR /workspace
RUN npm install --global pnpm@10.34.10
COPY package.json pnpm-lock.yaml pnpm-workspace.yaml .npmrc ./
COPY apps/web/package.json apps/web/package.json
COPY packages/design-importer/package.json packages/design-importer/package.json
COPY packages/document-schema/package.json packages/document-schema/package.json
COPY packages/renderer/package.json packages/renderer/package.json
RUN pnpm install --frozen-lockfile --filter @docresa/web...
COPY apps/web apps/web
COPY packages/document-schema packages/document-schema
COPY packages/renderer packages/renderer
RUN pnpm --filter @docresa/web build

FROM node:24.24.0-bookworm-slim AS runtime
ENV NODE_ENV=production NEXT_TELEMETRY_DISABLED=1 PORT=3000 HOSTNAME=0.0.0.0
RUN useradd --system --uid 10001 --create-home docresa \
    && install -d -o docresa -g docresa /app
WORKDIR /app
COPY --from=build --chown=docresa:docresa /workspace/apps/web/.next/standalone ./
COPY --from=build --chown=docresa:docresa /workspace/apps/web/.next/static ./apps/web/.next/static
COPY --from=build --chown=docresa:docresa /workspace/apps/web/public ./apps/web/public
USER 10001:10001
EXPOSE 3000
CMD ["node", "apps/web/server.js"]

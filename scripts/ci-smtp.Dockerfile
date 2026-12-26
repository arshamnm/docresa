FROM node:24.24.0-bookworm-slim
WORKDIR /smtp
COPY scripts/ci-smtp/package.json scripts/ci-smtp/package-lock.json ./
RUN npm ci --omit=dev --ignore-scripts \
    && chown -R 10001:10001 /smtp
COPY --chown=10001:10001 scripts/ci-smtp-server.cjs /smtp/server.cjs
USER 10001:10001
EXPOSE 2525
CMD ["node", "/smtp/server.cjs"]

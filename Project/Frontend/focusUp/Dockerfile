# Node 24 matches current CI and remains supported.
FROM node:26-alpine AS base
WORKDIR /app
COPY package.json package-lock.json ./
COPY scripts/install-git-hooks.mjs scripts/collect-license-notices.mjs ./scripts/
RUN CI=true npm ci

FROM base AS sources
COPY index.html env.d.ts vite.config.ts vitest.config.ts vite.e2e.config.ts playwright.config.ts eslint.config.ts tsconfig*.json ./
COPY src/ ./src/
COPY public/ ./public/
COPY e2e/ ./e2e/

FROM sources AS development
EXPOSE 5173
CMD ["npm", "run", "dev", "--", "--host", "0.0.0.0", "--port", "5173"]

FROM sources AS build
# Public build-time URL only. Never pass a credential via a VITE_ build argument.
ARG VITE_API_URL
# Keep this allowlist synchronized with nginx.conf connect-src.
RUN test "$VITE_API_URL" = "https://focusup-api.up.railway.app" || \
    (echo "Set VITE_API_URL to the reviewed HTTPS Railway API origin." >&2; exit 1)
RUN VITE_API_URL="$VITE_API_URL" npm run build && node scripts/collect-license-notices.mjs

# Non-root runtime uses an unprivileged port; Railway target must be 8080.
FROM nginx:stable-alpine AS production
# Refresh Alpine security patches even when the upstream Nginx tag lags.
RUN apk upgrade --no-cache
COPY nginx-runtime.conf /etc/nginx/nginx.conf
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist /usr/share/nginx/html
# Source identity is baked into an immutable runtime file, never read from Railway variables.
ARG FOCUSUP_SOURCE_REVISION=development
ARG FOCUSUP_RELEASE_VERSION=development
RUN case "$FOCUSUP_SOURCE_REVISION" in development) ;; *[!0-9a-f]*|'') exit 1 ;; *) test "${#FOCUSUP_SOURCE_REVISION}" -eq 40 ;; esac \
    && case "$FOCUSUP_RELEASE_VERSION" in ''|*[!A-Za-z0-9.+-]*) exit 1 ;; *) test "${#FOCUSUP_RELEASE_VERSION}" -le 80 ;; esac \
    && printf '{"status":"ok","revision":"%s","version":"%s"}\n' "$FOCUSUP_SOURCE_REVISION" "$FOCUSUP_RELEASE_VERSION" > /usr/share/nginx/html/health.json
RUN mkdir -p /tmp/nginx && chown 101:101 /tmp/nginx
USER 101:101
EXPOSE 8080
ENTRYPOINT ["nginx"]
CMD ["-g", "daemon off;"]

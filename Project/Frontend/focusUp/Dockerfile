# Node 24 matches current CI and remains supported.
FROM node:24-alpine AS base
WORKDIR /app
COPY package*.json ./
COPY scripts/ ./scripts/
RUN CI=true npm ci

FROM base AS development
COPY . ./
EXPOSE 5173
CMD ["npm", "run", "dev", "--", "--host", "0.0.0.0", "--port", "5173"]

FROM base AS build
COPY . ./
# Public build-time URL only. Never pass a credential via a VITE_ build argument.
ARG VITE_API_URL
# Keep this allowlist synchronized with nginx.conf connect-src.
RUN test "$VITE_API_URL" = "https://focusup-api.up.railway.app" || \
    (echo "Set VITE_API_URL to the reviewed HTTPS Railway API origin." >&2; exit 1)
RUN VITE_API_URL="$VITE_API_URL" npm run build && node scripts/collect-license-notices.mjs

# Preserve the current port 80 contract for Railway and Compose.
FROM nginx:stable-alpine AS production
# Refresh Alpine security patches even when the upstream Nginx tag lags.
RUN apk upgrade --no-cache
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist /usr/share/nginx/html
# Source identity is baked into an immutable runtime file, never read from Railway variables.
ARG FOCUSUP_SOURCE_REVISION=development
ARG FOCUSUP_RELEASE_VERSION=development
RUN case "$FOCUSUP_SOURCE_REVISION" in development) ;; *[!0-9a-f]*|'') exit 1 ;; *) test "${#FOCUSUP_SOURCE_REVISION}" -eq 40 ;; esac \
    && case "$FOCUSUP_RELEASE_VERSION" in ''|*[!A-Za-z0-9.+-]*) exit 1 ;; *) test "${#FOCUSUP_RELEASE_VERSION}" -le 80 ;; esac \
    && printf '{"status":"ok","revision":"%s","version":"%s"}\n' "$FOCUSUP_SOURCE_REVISION" "$FOCUSUP_RELEASE_VERSION" > /usr/share/nginx/html/health.json
EXPOSE 80
CMD ["nginx", "-g", "daemon off;"]

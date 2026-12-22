# Gleiche Basis
FROM node:20-alpine AS base

WORKDIR /app

COPY package*.json ./
COPY scripts/ ./scripts/

RUN npm ci

# Development build
FROM base AS development

COPY . ./

EXPOSE 5173

CMD ["npm", "run", "dev", "--", "--host", "0.0.0.0", "--port", "5173"]

# Production build
FROM base AS build

COPY . .

RUN npm run build

# Production server
FROM nginx:alpine AS production

COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist /usr/share/nginx/html

EXPOSE 80

CMD ["nginx", "-g", "daemon off;"]
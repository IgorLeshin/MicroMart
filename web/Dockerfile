FROM node:22-alpine AS build
WORKDIR /app
COPY web/package.json web/package-lock.json ./
RUN npm ci --legacy-peer-deps
COPY web/ .
RUN npm run build

# Runs as a non-root user by default, listening on 8080 (not 80) - matches
# the non-root pattern already used for Catalog.Api and Gateway.
FROM nginxinc/nginx-unprivileged:1.27-alpine AS final
COPY --from=build /app/dist /usr/share/nginx/html
COPY web/nginx.conf /etc/nginx/conf.d/default.conf
EXPOSE 8080

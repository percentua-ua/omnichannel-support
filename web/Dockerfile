# Build from repo root:
#   docker build -f web/Dockerfile -t supporthub-ui .
FROM node:22-alpine AS build
WORKDIR /web

COPY web/package.json web/package-lock.json ./
RUN npm ci

COPY web/ ./
RUN npx vite build --outDir /out --emptyOutDir

FROM nginx:1.27-alpine AS final
COPY web/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /out /usr/share/nginx/html
EXPOSE 80

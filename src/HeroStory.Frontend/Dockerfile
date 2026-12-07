FROM node:22-alpine AS build
WORKDIR /src

ARG VITE_API_BASE_URL=http://localhost:8080/api
ARG VITE_APP_TITLE="Hero Story"
ARG VITE_IMAGE_POLL_INTERVAL_MS=3000
ARG VITE_DEV_AUTH_ENABLED=false
ENV VITE_API_BASE_URL=$VITE_API_BASE_URL \
    VITE_APP_TITLE=$VITE_APP_TITLE \
    VITE_IMAGE_POLL_INTERVAL_MS=$VITE_IMAGE_POLL_INTERVAL_MS \
    VITE_DEV_AUTH_ENABLED=$VITE_DEV_AUTH_ENABLED

COPY ["src/HeroStory.Frontend/package.json", "./"]
COPY ["src/HeroStory.Frontend/package-lock.json", "./"]
RUN npm ci
COPY ["src/HeroStory.Frontend/", "./"]
RUN npm run build

FROM nginx:1.27-alpine AS runtime
COPY ["src/HeroStory.Frontend/nginx.conf", "/etc/nginx/conf.d/default.conf"]
COPY --from=build /src/dist /usr/share/nginx/html
EXPOSE 80

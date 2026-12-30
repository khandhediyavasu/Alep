# syntax=docker/dockerfile:1.7
# =============================================================================
# Client Service Expiry Reminder System - container images
#
# One Dockerfile, two images (picked with --target, docker-compose.yml does this):
#   api  - ASP.NET Core (.NET 10) API, listens on 8080 inside the container
#   web  - nginx serving the Angular build and proxying /api, /health, /swagger
#          to the api container (same origin, so no CORS is needed)
#
# Build context: repository root. Application sources are in the nested project folder.
# =============================================================================

# -----------------------------------------------------------------------------
# API: build
# global.json is deliberately not copied: it pins an SDK feature band the
# official image may not ship, and the image's own .NET 10 SDK is what we want.
# -----------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api-build
WORKDIR /src

# Restore first so the package layer is cached until the .csproj changes.
COPY ["Client Service Expiry Reminder System/Client Service Expiry Reminder System/ClientExpiryReminder.API/ClientExpiryReminder.API.csproj", "ClientExpiryReminder.API/"]
RUN dotnet restore ClientExpiryReminder.API/ClientExpiryReminder.API.csproj

COPY ["Client Service Expiry Reminder System/Client Service Expiry Reminder System/ClientExpiryReminder.API/", "ClientExpiryReminder.API/"]
RUN dotnet publish ClientExpiryReminder.API/ClientExpiryReminder.API.csproj \
        --configuration Release \
        --no-restore \
        --output /app/publish \
        /p:UseAppHost=false

# -----------------------------------------------------------------------------
# API: runtime
# -----------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS api

# curl     - container health check
# tzdata   - App:TimeZone (Asia/Kolkata) resolution
# fonts    - QuestPDF (PDF reports) and ClosedXML (Excel column sizing) need real fonts
RUN apt-get update \
    && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
        curl tzdata fontconfig fonts-dejavu-core \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY --from=api-build /app/publish ./

# Serilog writes logs/app-*.log under the content root; Firebase key is mounted in secrets/.
RUN mkdir -p /app/logs /app/secrets && chown -R "$APP_UID" /app/logs

ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    DOTNET_RUNNING_IN_CONTAINER=true \
    DOTNET_NOLOGO=true

# Non-root user that ships with the official .NET images.
USER $APP_UID
EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=60s --retries=3 \
    CMD curl -fsS http://localhost:8080/health > /dev/null || exit 1

ENTRYPOINT ["dotnet", "ClientExpiryReminder.API.dll"]

# -----------------------------------------------------------------------------
# UI: build (Angular production build, includes the PWA service worker)
# Debian-based Node image: Angular's native build tools are more reliable on glibc.
# -----------------------------------------------------------------------------
FROM node:24-bookworm-slim AS ui-build
WORKDIR /src

COPY ["Client Service Expiry Reminder System/Client Service Expiry Reminder System/ClientExpiryReminder.UI/package.json", "Client Service Expiry Reminder System/Client Service Expiry Reminder System/ClientExpiryReminder.UI/package-lock.json", "./"]
RUN npm ci --no-audit --no-fund

COPY ["Client Service Expiry Reminder System/Client Service Expiry Reminder System/ClientExpiryReminder.UI/", "./"]
RUN npx ng build --configuration production

# -----------------------------------------------------------------------------
# UI: runtime (nginx)
# -----------------------------------------------------------------------------
FROM nginx:stable-alpine AS web

RUN rm -f /etc/nginx/conf.d/default.conf && mkdir -p /etc/nginx/snippets

COPY <<'EOF' /etc/nginx/snippets/security-headers.conf
add_header X-Content-Type-Options "nosniff" always;
add_header X-Frame-Options "SAMEORIGIN" always;
add_header Referrer-Policy "strict-origin-when-cross-origin" always;
EOF

COPY <<'EOF' /etc/nginx/conf.d/app.conf
# Keep the scheme the host's reverse proxy (TLS) saw, so the API knows the request was HTTPS.
map $http_x_forwarded_proto $forwarded_proto {
    default $http_x_forwarded_proto;
    ''      $scheme;
}

server {
    listen 80;
    server_name _;
    server_tokens off;

    root /usr/share/nginx/html;
    index index.html;

    client_max_body_size 10m;

    gzip on;
    gzip_vary on;
    gzip_comp_level 5;
    gzip_min_length 1024;
    gzip_types text/plain text/css application/javascript application/json
               application/manifest+json image/svg+xml application/xml;

    # Docker's internal DNS: re-resolve "api" so a recreated api container
    # (new IP) does not leave nginx pointing at the old one.
    resolver 127.0.0.11 valid=10s ipv6=off;
    set $api_upstream http://api:8080;

    location = /nginx-health {
        access_log off;
        default_type text/plain;
        return 200 "ok\n";
    }

    # API, health check and (when enabled) Swagger go to the .NET container.
    location ~ ^/(api|health|swagger)(/|$) {
        proxy_pass $api_upstream;
        proxy_http_version 1.1;
        proxy_set_header Connection "";
        proxy_set_header Host $host;
        proxy_set_header X-Real-IP $remote_addr;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $forwarded_proto;
        proxy_set_header X-Forwarded-Host $host;
        proxy_connect_timeout 10s;
        proxy_send_timeout 120s;
        proxy_read_timeout 120s;   # Excel / PDF exports
    }

    # Files that must never be cached, or PWA / push updates never reach users.
    location ~ ^/(index\.html|ngsw\.json|ngsw-worker\.js|safety-worker\.js|worker-basic\.min\.js|firebase-messaging-sw\.js)$ {
        add_header Cache-Control "no-cache" always;
        include /etc/nginx/snippets/security-headers.conf;
        try_files $uri =404;
    }

    # nginx does not know this extension and would send a generic download type.
    location = /manifest.webmanifest {
        default_type application/manifest+json;
        add_header Cache-Control "no-cache" always;
        include /etc/nginx/snippets/security-headers.conf;
        try_files $uri =404;
    }

    # Static assets (Angular's file names are content-hashed).
    location ~* \.(?:js|mjs|css|woff2?|ttf|eot|svg|png|jpe?g|gif|ico|webp)$ {
        add_header Cache-Control "public, max-age=604800" always;
        include /etc/nginx/snippets/security-headers.conf;
        access_log off;
        try_files $uri =404;
    }

    # Single-page app: unknown paths fall back to index.html (Angular router).
    location / {
        add_header Cache-Control "no-cache" always;
        include /etc/nginx/snippets/security-headers.conf;
        try_files $uri $uri/ /index.html;
    }
}
EOF

COPY --from=ui-build /src/dist/ClientExpiryReminder.UI/browser /usr/share/nginx/html

EXPOSE 80

HEALTHCHECK --interval=30s --timeout=5s --start-period=10s --retries=3 \
    CMD wget -q -O /dev/null http://127.0.0.1/nginx-health || exit 1

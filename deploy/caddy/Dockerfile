# The edge image: Caddy with the production Caddyfiles and the built React app (container-deployment.md §1.2,
# ADR-F013). Built from the repository root: docker build -f deploy/caddy/Dockerfile .
# Base images are pinned by digest; bump them in a pull request (infrastructure-operations-architecture.md §5.2).

FROM docker.io/library/node:24-alpine@sha256:ebfe2f90462722a7a4de65e91990e97fe0d401c70e0e762c5b53302f905ec1c1 AS app
WORKDIR /src
COPY App/package.json App/package-lock.json ./
RUN npm ci
COPY App/ ./
RUN npm run build

# The released Caddy 2.11.9 binary lags behind Go security fixes, and no newer Caddy exists yet. Rebuilding the same
# Caddy version with a patched Go toolchain and patched modules keeps the Trivy gate free of fixable findings
# (ADR-008). When the gate fails on stdlib or a Go module, bump the golang image and add or bump the module in
# `go get` below to the "Fixed Version" Trivy reports. Drop this stage, and the COPY below, once a Caddy release
# ships with them. go-jose v3 has no fix yet and is accepted in .trivyignore.
FROM docker.io/library/golang:1.26.12-alpine@sha256:d34389256c71ba781b9caf896befc399bc5327885fe91de8d3edf449a6c04b2c AS caddy
WORKDIR /build
RUN go mod init healthyhires/caddy \
 && printf '%s\n' 'package main' \
      'import caddycmd "github.com/caddyserver/caddy/v2/cmd"' \
      'import _ "github.com/caddyserver/caddy/v2/modules/standard"' \
      'func main() { caddycmd.Main() }' > main.go \
 && go get github.com/caddyserver/caddy/v2@v2.11.9 \
      golang.org/x/net@v0.64.0 \
      github.com/klauspost/compress@v1.20.2 \
 && go mod tidy \
 && CGO_ENABLED=0 go build -trimpath -ldflags '-s -w' -o /caddy .

FROM docker.io/library/caddy:2.11.9@sha256:0c2243efcf437ab7f7a978f1027fcf0d4f9be8a75df27b1b3fbc5dbe0ffa8cf0
# The Caddy image ships Alpine packages with High findings that Alpine has already fixed (busybox 1.37.0-r32,
# OpenSSL 3.5.10-r0). Upgrading them here keeps the Trivy gate free of fixable findings (ADR-008). Drop this once
# the Caddy image is rebuilt on the patched packages.
RUN apk upgrade --no-cache busybox busybox-binsh ssl_client libcrypto3 libssl3
COPY --from=caddy /caddy /usr/bin/caddy
COPY configs_production/Caddyfile.production /etc/caddy/Caddyfile
COPY configs_production/site.caddy /etc/caddy/site.caddy
COPY --from=app /src/dist /srv

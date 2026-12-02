# syntax=docker/dockerfile:1.7
# ---------------------------------------------------------------------------
# The Ollo app, built and run in containers (compose.yaml). Every stage downloads only through the egress proxy
# (ops/docker/local.sh and ops/server/build.sh build on a network whose one way out is that proxy): nuget.org, the npm registry, Ubuntu's
# archive for ffmpeg, and the speech models' GitHub releases, each model file checked against models.sha256.
#   build     the host (Release), its client manifest, and the page's typed client (trax client)
#   web       npm ci (lockfile, no install scripts), typecheck, vite build
#   publish   the host with the page in wwwroot
#   models    sherpa-onnx 2.0.3 (linux-aarch64), Parakeet TDT 0.6B v3 int8, pyannote 3.0, CAM++, Silero VAD
#   runtime   ASP.NET 10 on Ubuntu 24.04 with ffmpeg, as the image's non-root `app` user
# arm64 (Apple Silicon) and amd64 (most servers): the sherpa-onnx binaries are pinned per CPU.
# ---------------------------------------------------------------------------
# Base images, pinned by digest (multi-platform): bump them on purpose, with
#   docker buildx imagetools inspect <image:tag>
ARG SDK=mcr.microsoft.com/dotnet/sdk:10.0-noble@sha256:8c6edfb26c85153f236d26efebd9ad349aec403583f343f201ee67838b23658d
ARG ASPNET=mcr.microsoft.com/dotnet/aspnet:10.0-noble@sha256:aac50ceef10391e78a899e3d2ccd00bbafa2dcb56ccf4586cbccf00edb84fc21
ARG NODE=node:22-bookworm-slim@sha256:be979e5523c76fa4d5ca4ebd3099078f220aa47ec39c48ad5b5df9314debd6eb
ARG UBUNTU=ubuntu:24.04@sha256:562111b88caa79c71391c0c4d3c2114a7d5c35915c20561fd893cb1e07929e6b
# Only the workbench's page scenarios: Playwright's Chromium, at Microsoft.Playwright's version (see the workbench).
ARG PLAYWRIGHT_IMAGE=mcr.microsoft.com/playwright:v1.65.2-noble@sha256:d25b33f3d4d72b7cdc149823ebe8ced8df5d9cd2ceb543cfc92e1bfac071d2e5

FROM ${SDK} AS build
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
RUN dotnet tool install --tool-path /tools trax.cli --version 1.72.0
WORKDIR /src
COPY src/Ollo/Ollo.csproj src/Ollo/Directory.Packages.props src/Ollo/packages.lock.json src/Ollo/
RUN dotnet restore src/Ollo --locked-mode
COPY src/Ollo/ src/Ollo/
COPY web/ web/
RUN dotnet build src/Ollo -c Release --no-restore -v q
RUN mkdir -p /tmp/export \
    && Ollo__DataRoot=/tmp/export ASPNETCORE_ENVIRONMENT=Production \
       dotnet src/Ollo/bin/Release/net10.0/Ollo.dll --trax-export-client web/src/trax/manifest.json \
    && /tools/trax client --manifest web/src/trax/manifest.json --out web/src/trax --documents 'web/src/graphql/*.graphql'

FROM ${NODE} AS web
WORKDIR /web
COPY web/package.json web/package-lock.json ./
RUN npm ci --ignore-scripts --no-audit --no-fund
COPY --from=build /src/web/ ./
RUN npx tsc -b && npx vite build --outDir /out/wwwroot --emptyOutDir

FROM build AS publish
COPY --from=web /out/wwwroot src/Ollo/wwwroot
RUN dotnet publish src/Ollo -c Release --no-restore -o /app -v q

# The Mac app's server (mac/build-server.sh): the same host and page, self-contained for Apple Silicon, restored from
# packages.mac.lock.json. Only built when asked for (--target mac-server); the server image never runs these stages.
# The macOS speech tools and models are not here: the app downloads them on first launch and checks every file.
FROM build AS mac-publish
COPY --from=web /out/wwwroot src/Ollo/wwwroot
RUN dotnet restore src/Ollo -p:OlloMac=true --locked-mode -v q \
    && dotnet publish src/Ollo -c Release -r osx-arm64 --self-contained -p:OlloMac=true --no-restore \
       -p:DebugType=none -p:SatelliteResourceLanguages=en -o /mac -v q
FROM scratch AS mac-server
COPY --from=mac-publish /mac /

FROM ${UBUNTU} AS models
ARG TARGETARCH
RUN apt-get update && apt-get install -y --no-install-recommends ca-certificates curl bzip2 && rm -rf /var/lib/apt/lists/*
WORKDIR /opt/stt
ARG RELEASES=https://github.com/k2-fsa/sherpa-onnx/releases/download
# sherpa-onnx's command-line tools for this CPU (arm64 or amd64), unpacked as /opt/stt/sherpa.
RUN set -eux; \
    case "${TARGETARCH:-arm64}" in \
        arm64) SHERPA=sherpa-onnx-v2.0.3-linux-aarch64-shared-cpu ;; \
        amd64) SHERPA=sherpa-onnx-v2.0.3-linux-x64-shared ;; \
        *) echo "no sherpa-onnx build pinned for ${TARGETARCH}" >&2; exit 1 ;; \
    esac; \
    get() { curl -fsSL --retry 3 "$1" -o "$2"; }; \
    get "$RELEASES/v2.0.3/$SHERPA.tar.bz2" sherpa.tar.bz2; \
    get "$RELEASES/asr-models/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8.tar.bz2" parakeet.tar.bz2; \
    get "$RELEASES/speaker-segmentation-models/sherpa-onnx-pyannote-segmentation-3-0.tar.bz2" pyannote.tar.bz2; \
    get "$RELEASES/speaker-recongition-models/3dspeaker_speech_campplus_sv_en_voxceleb_16k.onnx" 3dspeaker_speech_campplus_sv_en_voxceleb_16k.onnx; \
    get "$RELEASES/asr-models/silero_vad.onnx" silero_vad.onnx; \
    for t in *.tar.bz2; do tar -xjf "$t"; rm "$t"; done; \
    mv "$SHERPA" sherpa; \
    rm -rf sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8/test_wavs
# Every model file, and the tools for this CPU, against the hashes pinned in the repo.
COPY ops/docker/models.sha256 ops/docker/sherpa-arm64.sha256 ops/docker/sherpa-amd64.sha256 /opt/stt/sums/
RUN sha256sum -c sums/models.sha256 && sha256sum -c "sums/sherpa-${TARGETARCH:-arm64}.sha256"

FROM ${ASPNET} AS runtime
RUN apt-get update && apt-get install -y --no-install-recommends ffmpeg curl && rm -rf /var/lib/apt/lists/*
COPY --from=models /opt/stt /opt/stt
COPY --from=publish /app /app
RUN install -d -o app -g app -m 0700 /data
# The content root: the page in wwwroot is served from here.
WORKDIR /app
USER app
ENV ASPNETCORE_URLS=http://0.0.0.0:5400 \
    ASPNETCORE_ENVIRONMENT=Production \
    Ollo__DataRoot=/data \
    Ollo__SherpaDir=sherpa \
    DOTNET_CLI_TELEMETRY_OPTOUT=1
VOLUME /data
EXPOSE 5400
HEALTHCHECK --interval=30s --timeout=5s --start-period=60s CMD curl -fs http://127.0.0.1:5400/trax/health || exit 1
ENTRYPOINT ["dotnet", "/app/Ollo.dll"]

# ---------------------------------------------------------------------------
# Not the app itself: the Docker-only setup's sync container, and the workbench the tests run in.
# ---------------------------------------------------------------------------

# The sync job, for the Docker-only setup (compose profile "local"): ops/mac/ollo-sync.sh every 30 s, against the
# app on the internal network, with ~/Ollo (inbox, notes) mounted and its key from its own volume. Git is off here:
# pushing the vault needs your SSH key, which never goes into a container.
FROM ${UBUNTU} AS sync
RUN apt-get update && apt-get install -y --no-install-recommends curl jq perl ca-certificates \
    && rm -rf /var/lib/apt/lists/* && useradd -u 1655 -M -d /ollo -s /usr/sbin/nologin meetsync
COPY --chmod=0755 ops/mac/ollo-sync.sh /usr/local/bin/ollo-sync.sh
USER meetsync
ENV HOME=/ollo OLLO_INBOX=/ollo/inbox OLLO_SENT=/ollo/sent OLLO_REFUSED=/ollo/refused \
    OLLO_STATE=/ollo/.sync OLLO_NOTES=/ollo/notes OLLO_URL=http://app:5400/trax/graphql \
    OLLO_SYNC_KEY_FILE=/key/sync OLLO_GIT=none
ENTRYPOINT ["/bin/bash", "-c", "while :; do /bin/bash /usr/local/bin/ollo-sync.sh; sleep 30; done"]

# The workbench: where the tests run (ops/test/run.sh), never on your machine itself. The SDK, Node 22, ffmpeg, jq, git,
# python3, the trax CLI, the same checked models as the app, and Playwright's Chromium for the page scenarios. Run as
# `agent`, on the build network (its one way out: the proxy).
FROM ${NODE} AS node
FROM ${PLAYWRIGHT_IMAGE} AS playwright

FROM ${SDK} AS workbench
RUN apt-get update && apt-get install -y --no-install-recommends ffmpeg jq git python3 curl ca-certificates bzip2 bc \
    && rm -rf /var/lib/apt/lists/*
COPY --from=node /usr/local/bin/node /usr/local/bin/node
COPY --from=node /usr/local/lib/node_modules /usr/local/lib/node_modules
RUN ln -s ../lib/node_modules/npm/bin/npm-cli.js /usr/local/bin/npm \
    && ln -s ../lib/node_modules/npm/bin/npx-cli.js /usr/local/bin/npx
COPY --from=models /opt/stt /opt/stt
# Playwright's Chromium (its headless shell) for the page scenarios (ops/test/page-tests.sh), copied from Microsoft's
# Playwright image (pinned above) rather than downloaded: Playwright's CDN sends Chromium to Google's storage, which the
# egress proxy doesn't allow. The libraries it needs come from Ubuntu's archive, installed by the driver inside the
# Microsoft.Playwright package the scenarios use, its .nupkg checked against playwright.sha256. All three are the same
# version as src/Ollo/Directory.Packages.props (page-tests.sh checks the two agree): bump them together.
ARG PLAYWRIGHT=1.65.2
ARG TARGETARCH
ENV PLAYWRIGHT_BROWSERS_PATH=/opt/ms-playwright
COPY ops/docker/playwright.sha256 /tmp/playwright/
RUN --mount=type=bind,from=playwright,source=/ms-playwright,target=/mnt/ms-playwright set -eux; \
    case "${TARGETARCH:-arm64}" in arm64) NODE=linux-arm64 ;; amd64) NODE=linux-x64 ;; *) exit 1 ;; esac; \
    mkdir -p "$PLAYWRIGHT_BROWSERS_PATH"; \
    cp -a /mnt/ms-playwright/chromium_headless_shell-* "$PLAYWRIGHT_BROWSERS_PATH/"; \
    cd /tmp/playwright; \
    curl -fsSL --retry 3 -o microsoft.playwright.nupkg \
        "https://api.nuget.org/v3-flatcontainer/microsoft.playwright/${PLAYWRIGHT}/microsoft.playwright.${PLAYWRIGHT}.nupkg"; \
    sha256sum -c playwright.sha256; \
    python3 -c 'import sys, zipfile; zipfile.ZipFile(sys.argv[1]).extractall("pkg")' microsoft.playwright.nupkg; \
    chmod +x "pkg/.playwright/node/$NODE/node"; \
    "pkg/.playwright/node/$NODE/node" pkg/.playwright/package/cli.js install-deps chromium; \
    echo "$PLAYWRIGHT" > "$PLAYWRIGHT_BROWSERS_PATH/version"; \
    chmod -R a+rX "$PLAYWRIGHT_BROWSERS_PATH"; \
    cd / && rm -rf /tmp/playwright /var/lib/apt/lists/*
# The test scripts source this: the proxy, by name (containers here get Docker's DNS).
RUN printf '%s\n' 'export HTTP_PROXY=http://egress:3128 HTTPS_PROXY=http://egress:3128' \
        'export http_proxy=$HTTP_PROXY https_proxy=$HTTPS_PROXY NO_PROXY=localhost,127.0.0.1 no_proxy=localhost,127.0.0.1' \
        >/etc/profile.d/proxy.sh \
    && useradd -m -u 1001 -s /bin/bash agent
USER agent
# Reqnroll (the page scenarios' Gherkin runner) sends usage data when it builds and runs unless this is 0; Ollo sends none.
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 REQNROLL_TELEMETRY_ENABLED=0 \
    PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin:/home/agent/.dotnet/tools
RUN dotnet tool install -g trax.cli --version 1.72.0
WORKDIR /home/agent

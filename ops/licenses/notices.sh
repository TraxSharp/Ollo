#!/bin/bash
# ---------------------------------------------------------------------------
# Writes THIRD_PARTY_NOTICES.md at the repository's root: every third-party component the Mac app, the server image and
# the page contain, with its license and the texts its license asks to go with every copy. Run it in the workbench
# after changing a NuGet or npm package, and commit the result (the Mac app bundles it):
#   bash ops/test/run.sh --out THIRD_PARTY_NOTICES.md 'bash ops/licenses/notices.sh'
# It reads what the packages carry (notices.py): a locked restore of both lock files, which also fetches the .NET
# runtime packs the Mac app's server is published with, and `npm ci --ignore-scripts` for the page. Texts no package
# carries are in ops/licenses/texts. onnxruntime's notices come from the archive sherpa-onnx 2.0.3 builds against,
# checked by its SHA-256. The parts about what is downloaded or installed separately are ops/licenses/not-bundled.md.
# ---------------------------------------------------------------------------
set -euo pipefail
source /etc/profile.d/proxy.sh
cd "$(dirname "$0")/../.."
dotnet restore src/Ollo --locked-mode -v q >/dev/null
dotnet restore src/Ollo -p:OlloMac=true --locked-mode -v q >/dev/null
(cd web && npm ci --ignore-scripts --no-audit --no-fund --update-notifier=false >/dev/null)
T=$(mktemp -d /tmp/notices.XXXXXX)
trap 'rm -rf "$T"' EXIT
curl -fsSL --retry 3 -o "$T/onnxruntime.zip" \
    https://github.com/csukuangfj/onnxruntime-libs/releases/download/v1.28.2/onnxruntime-osx-arm64-1.28.2.zip
echo "d9e5c0c79929e201f5b8eb095e6809a91ce78be9866a1bca0dfab7e20b40ae40  $T/onnxruntime.zip" | sha256sum -c --quiet
python3 -I ops/licenses/notices.py "$T/onnxruntime.zip" >"$T/notices.md"
mv "$T/notices.md" THIRD_PARTY_NOTICES.md
echo "wrote THIRD_PARTY_NOTICES.md ($(wc -l <THIRD_PARTY_NOTICES.md) lines)"

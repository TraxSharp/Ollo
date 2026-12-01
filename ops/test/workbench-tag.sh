#!/bin/bash
# Prints the workbench image's tag: a hash of what the image is built from (ops/docker/Dockerfile, and the speech
# models' and sherpa-onnx's checksums), so a change to any of them makes run.sh and run-podman.sh build it again.
# The base images' digests, the trax CLI's version and the model URLs are all in the Dockerfile.
set -euo pipefail
cd "$(dirname "$0")/../.."
if command -v sha256sum >/dev/null; then sum() { sha256sum "$@"; }; else sum() { shasum -a 256 "$@"; }; fi
sum ops/docker/Dockerfile ops/docker/*.sha256 | sum | cut -c1-16

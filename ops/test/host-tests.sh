#!/bin/bash
# The host's unit and integration tests (NUnit), in the workbench container:
#   bash ops/test/run.sh 'bash ops/test/host-tests.sh'
set -euo pipefail
source /etc/profile.d/proxy.sh
cd ~/Ollo/src/Ollo
dotnet build tests/Ollo.Tests/Ollo.Tests.csproj -nologo -v q 2>&1 | grep -E " error |Build succeeded" | sort -u | head -40
timeout 900 dotnet test tests/Ollo.Tests/Ollo.Tests.csproj --no-build -nologo 2>&1 | grep -E "^\s+Failed |Error Message|^(Passed|Failed)!" | head -60

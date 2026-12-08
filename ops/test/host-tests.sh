#!/bin/bash
# The host's unit and integration tests (NUnit), in the workbench container:
#   bash ops/test/run.sh 'bash ops/test/host-tests.sh'
set -euo pipefail
source /etc/profile.d/proxy.sh
# Context servers' version 2: the committed client is what trax client writes from Ollo's schema and documents.
cd ~/Ollo
trax client --schema docs/ollo-context.graphql --documents 'src/Ollo/Context/Servers/GraphQL/ops/*.graphql' \
    --name OlloContext --namespace Ollo.Context.Servers.GraphQL --out src/Ollo/Context/Servers/GraphQL/Client --check
cd ~/Ollo/src/Ollo
dotnet build tests/Ollo.Tests/Ollo.Tests.csproj -nologo -v q 2>&1 | grep -E " error |Build succeeded" | sort -u | head -40
timeout 900 dotnet test tests/Ollo.Tests/Ollo.Tests.csproj --no-build -nologo 2>&1 | grep -E "^\s+Failed |Error Message|^(Passed|Failed)!" | head -60

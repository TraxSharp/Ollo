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
# A cap so a hung test can't hold the job, well above a full run (13 minutes in the workbench, more on a CI runner).
# A run stopped by it says so: grep has nothing to show then, as no summary was written.
status=0
timeout 1800 dotnet test tests/Ollo.Tests/Ollo.Tests.csproj --no-build -nologo >/tmp/ollo-tests.log 2>&1 || status=$?
grep -E "^\s+Failed |Error Message|^(Passed|Failed)!" /tmp/ollo-tests.log | head -60 || true
if [ "$status" -eq 124 ]; then
    echo "The tests were stopped after 30 minutes. The last lines they wrote:" >&2
    tail -20 /tmp/ollo-tests.log >&2
fi
exit "$status"

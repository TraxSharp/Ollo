#!/bin/bash
# The decision-model evaluation, in the workbench: ops/test/decision-eval.sh runs it with the OLLO_EVAL_* settings and
# OLLO_EVAL_PROXY, its own proxy's address, the one way to the model server. Builds the tests through the build proxy,
# then runs the evaluation alone (it is [Explicit], so the NUnit suite never runs it).
set -euo pipefail
source /etc/profile.d/proxy.sh
cd ~/Ollo/src/Ollo
dotnet build tests/Ollo.Tests/Ollo.Tests.csproj -nologo -v q 2>&1 | grep -E " error |Build succeeded" | sort -u | head -40
export OLLO_EVAL_OUT=$HOME/Ollo/TestResults/decision-eval
export HTTP_PROXY=$OLLO_EVAL_PROXY HTTPS_PROXY=$OLLO_EVAL_PROXY http_proxy=$OLLO_EVAL_PROXY https_proxy=$OLLO_EVAL_PROXY
dotnet test tests/Ollo.Tests/Ollo.Tests.csproj --no-build -nologo --filter "TestCategory=DecisionEval" \
    --logger "console;verbosity=detailed" 2>&1 | grep -vE "^\s*$"

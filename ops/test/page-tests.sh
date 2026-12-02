#!/bin/bash
# The page scenarios (src/Ollo/tests/Ollo.PageTests/specs/*.feature): the real page, built into the host's wwwroot,
# driven in Playwright's Chromium against the real host with the fake speech tools and the fake model. In the workbench:
#   bash ops/test/run.sh 'bash ops/test/page-tests.sh'                    every feature
#   bash ops/test/run.sh 'bash ops/test/page-tests.sh ExportingAMeeting'  one: its Feature: title, without spaces
#   bash ops/test/run.sh --out TestResults/page 'bash ops/test/page-tests.sh'
#                                         a failed scenario's trace, screenshot and console come back to TestResults/page
set -euo pipefail
source /etc/profile.d/proxy.sh
# Reqnroll sends usage data when it builds and runs the scenarios unless this is 0. Ollo sends none.
export REQNROLL_TELEMETRY_ENABLED=0
cd ~/Ollo
RESULTS=$PWD/TestResults/page
rm -rf "$RESULTS" && mkdir -p "$RESULTS"
export OLLO_PAGE_RESULTS=$RESULTS

# The Chromium in the image was installed for one Microsoft.Playwright version; the package must be the same one.
want=$(sed -n 's/.*Include="Microsoft.Playwright" Version="\([^"]*\)".*/\1/p' src/Ollo/Directory.Packages.props)
have=$(cat "${PLAYWRIGHT_BROWSERS_PATH:-/opt/ms-playwright}/version" 2>/dev/null || echo none)
if [ "$want" != "$have" ]; then
    echo "Microsoft.Playwright is $want in Directory.Packages.props, but the workbench's Chromium is for $have:" >&2
    echo "move ops/docker/Dockerfile's PLAYWRIGHT, PLAYWRIGHT_IMAGE and playwright.sha256 to $want too." >&2
    exit 1
fi

# The page, into the host's wwwroot, as the image build makes it.
(cd web && npm ci --ignore-scripts --no-audit --no-fund --no-update-notifier --silent && npm run build --silent >/dev/null)

cd src/Ollo
dotnet build tests/Ollo.PageTests/Ollo.PageTests.csproj -nologo -v q 2>&1 | grep -E " error |Build succeeded" | sort -u | head -40
FILTER=()
[ $# -eq 0 ] || FILTER=(--filter "FullyQualifiedName~$1")
status=0
timeout 1800 dotnet test tests/Ollo.PageTests/Ollo.PageTests.csproj --no-build -nologo --logger "console;verbosity=normal" ${FILTER[@]+"${FILTER[@]}"} \
    >"$RESULTS/test.log" 2>&1 || status=$?
grep -E "^\s+(Passed|Failed) |^\s+Error Message|^\s+(Given|When|Then|And|But) .*(error|failed)|^(Passed|Failed)!" "$RESULTS/test.log" | head -150
if [ $status -ne 0 ]; then
    echo "The whole log, and each failed scenario's trace, screenshot and console: $RESULTS (bring them back with run.sh --out TestResults/page)."
fi
exit $status

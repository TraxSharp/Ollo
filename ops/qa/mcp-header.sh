#!/bin/sh
# Claude Code's headersHelper for the QA instance's MCP (ops/qa/mcp.sh): prints the header with the QA key, read from
# the QA folder each time Claude Code connects. Only ever the QA key (ops/qa/up.sh made it), never a real one.
key=$(cat "$(dirname "$0")/.qa/user-key") || exit 1
printf '{"X-Api-Key":"%s"}' "$key"

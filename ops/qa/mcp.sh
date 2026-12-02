#!/bin/bash
# ---------------------------------------------------------------------------
# The QA instance's MCP for Claude Code. Checks that /mcp answers with the QA key (initialize, then tools/list), and
# prints the command that adds it to Claude Code as "ollo-qa", for this project only, with a headersHelper that reads
# the QA key file (ops/qa/mcp-header.sh), so the key is never in ~/.claude.json. Adds nothing itself.
#   bash ops/qa/mcp.sh             check, and print the add command (and the remove command, for afterwards)
# ---------------------------------------------------------------------------
set -euo pipefail
. "$(dirname "$0")/lib.sh"
need_key

rpc() { # method params-json -> the answer
    printf 'header = "X-Api-Key: %s"\n' "$(cat "$QA_KEY")" |
        curl -fsS --max-time 30 -K - -H 'Content-Type: application/json' -H 'Accept: application/json, text/event-stream' \
            --data-binary "$(jq -cn --arg m "$1" --argjson p "$2" '{jsonrpc: "2.0", id: 1, method: $m, params: $p}')" "$QA_URL/mcp"
}
server=$(rpc initialize '{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"ollo-qa-check","version":"1"}}' |
    jq -r '.result.serverInfo | "\(.name) \(.version)"')
tools=$(rpc tools/list '{}' | jq -r '[.result.tools[].name] | join(", ")')
echo "MCP at $QA_URL/mcp answers: $server; tools: $tools"
echo
echo "To use it from Claude Code (this project only; restart Claude Code or run /mcp after):"
printf "  claude mcp add-json --scope local ollo-qa '%s'\n" \
    "$(jq -cn --arg u "$QA_URL/mcp" --arg h "$QA_ROOT/ops/qa/mcp-header.sh" '{type: "http", url: $u, headersHelper: $h}')"
echo "Afterwards:"
echo "  claude mcp remove --scope local ollo-qa"

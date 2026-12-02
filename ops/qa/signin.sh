#!/bin/bash
# Prints a one-time sign-in link for the QA instance (ops/qa/up.sh): the page's "Open in Browser" handoff. Open it in
# any browser within 60 seconds and the page is signed in, without the key being typed, pasted or put in the address.
#   bash ops/qa/signin.sh          print the link
#   bash ops/qa/signin.sh --open   also open it in the default browser
set -euo pipefail
. "$(dirname "$0")/lib.sh"
need_key
link=$(signin_link)
echo "$link"
[ "${1:-}" != --open ] || open "$link"

#!/bin/bash
# ---------------------------------------------------------------------------
# Tests ops/server/keys.sh with ssh stubbed: which keys it sends, in which order, and from where (a key command, a
# hidden prompt, or stdin). Nothing leaves the test's temporary folder.
#   bash ops/test/run.sh 'bash ops/test/keys-test.sh'
# ---------------------------------------------------------------------------
set -uo pipefail
ROOT=$(cd "$(dirname "$0")/../.." && pwd)
T=$(mktemp -d "${TMPDIR:-/tmp}/keys-test.XXXXXX")
mkdir -p "$T/bin"
printf '%s\n' "OLLO_SERVER=me@box" "OLLO_TS_TAG=tag:ollo" "OLLO_MODEL=m" "OLLO_TIMEZONE=UTC" >"$T/server.env"
SYNC_K=$(printf 'S%.0s' $(seq 40)) USER_K=$(printf 'U%.0s' $(seq 40))

# ssh: what it was asked to run, then what came on its stdin.
cat >"$T/bin/ssh" <<'EOF'
#!/bin/bash
{ echo "ssh $*"; cat; echo "--"; } >>"$SSH_LOG"
EOF
# A password manager: prints the key named by its argument, after a line on stderr, and notes what came on stdin.
cat >"$T/bin/vault" <<'EOF'
#!/bin/bash
echo "vault: unlocking" >&2
[ -z "$(cat)" ] || echo "vault $1 had stdin" >>"$SSH_LOG.stdin"
case "$1" in sync) printf '%s\n' "$SYNC_K";; user) printf '  %s\r\nsecond line\n' "$USER_K";; esac
EOF
# keys.sh never runs op itself: should it try, this one fails, and the real one is never reached.
printf '#!/bin/sh\necho "op was run" >>"$SSH_LOG.op"; exit 1\n' >"$T/bin/op"
chmod +x "$T/bin/ssh" "$T/bin/vault" "$T/bin/op"
export PATH="$T/bin:$PATH" SSH_LOG=$T/ssh.log OLLO_SERVER_ENV=$T/server.env SYNC_K USER_K
unset OLLO_SYNC_KEY_COMMAND OLLO_USER_KEY_COMMAND

pass=0 fail=0
check() { # $1: description, then a command
    local what=$1; shift
    if "$@"; then echo "  ok    $what"; pass=$((pass + 1)); else echo "  FAIL  $what"; fail=$((fail + 1)); fi
}
sent() { sed -n '/make-secrets.sh/,/^--$/p' "$SSH_LOG" | sed '1d;$d'; } # the lines make-secrets.sh got
keys() { rm -f "$SSH_LOG" "$SSH_LOG.stdin" "$T/err"; bash "$ROOT/ops/server/keys.sh" "$@" 2>"$T/err"; }

echo "1. both keys from commands"
printf 'typed\n' | OLLO_SYNC_KEY_COMMAND='vault sync' OLLO_USER_KEY_COMMAND='vault user' keys >/dev/null
check "keys.sh succeeded" test $? = 0
check "make-secrets.sh got the sync key, then the user key (the first line, trimmed)" \
    test "$(sent)" = "$(printf '%s\n%s\n' "$SYNC_K" "$USER_K")"
check "neither command got stdin" test ! -e "$SSH_LOG.stdin"
check "no key was in ssh's arguments" bash -c "! grep '^ssh ' '$SSH_LOG' | grep -q -e '$SYNC_K' -e '$USER_K'"
check "the pod was restarted" grep -q "install.sh" "$SSH_LOG"

echo "2. no commands: stdin, one per line, as before"
printf '%s\n%s\n' "$SYNC_K" "$USER_K" | keys >/dev/null
check "make-secrets.sh got both, in order" test "$(sent)" = "$(printf '%s\n%s\n' "$SYNC_K" "$USER_K")"

echo "3. the sync key from a command, the user key from stdin"
printf '%s\n' "$USER_K" | OLLO_SYNC_KEY_COMMAND='vault sync' keys >/dev/null
check "make-secrets.sh got both, in order" test "$(sent)" = "$(printf '%s\n%s\n' "$SYNC_K" "$USER_K")"

echo "4. a failing command stops everything, and shows its stderr, never its output"
OLLO_SYNC_KEY_COMMAND='echo "vault: locked" >&2; echo Leaked; exit 4' OLLO_USER_KEY_COMMAND='vault user' keys </dev/null >"$T/out"
check "keys.sh failed" test $? != 0
check "nothing was sent" test ! -e "$SSH_LOG"
check "it said which key and why" grep -q "the sync key command failed (exit 4)" "$T/err"
check "with the command's stderr" grep -q "vault: locked" "$T/err"
check "and not what it printed" bash -c "! grep -q Leaked '$T/err' '$T/out'"

echo "5. a command that prints something that is not a key"
OLLO_USER_KEY_COMMAND='echo "not a key"' OLLO_SYNC_KEY_COMMAND='vault sync' keys </dev/null >"$T/out"
check "keys.sh failed" test $? != 0
check "nothing was sent" test ! -e "$SSH_LOG"
check "it said the user key is malformed, without showing it" bash -c "grep -q 'the user key must be 32 to 128 letters and digits' '$T/err' && ! grep -q 'not a key' '$T/err' '$T/out'"

echo "6. a command that prints nothing"
OLLO_SYNC_KEY_COMMAND=true keys </dev/null >/dev/null
check "keys.sh failed" test $? != 0
check "nothing was sent" test ! -e "$SSH_LOG"

check "op was never run" test ! -e "$SSH_LOG.op"

echo
echo "$pass passed, $fail failed"
[ "$fail" = 0 ] && rm -rf "$T" || echo "kept $T"
[ "$fail" = 0 ]

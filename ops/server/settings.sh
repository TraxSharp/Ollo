# Sourced by ops/server/deploy.sh and keys.sh (on your Mac): reads server.env from the repository's root as data,
# never by sourcing it, and checks each value's shape. Sets the OLLO_* variables below; the environment wins.
SERVER_ENV=${OLLO_SERVER_ENV:-server.env}
[ -f "$SERVER_ENV" ] || { echo "no $SERVER_ENV: copy ops/server/server.env.example to server.env and fill it in" >&2; exit 1; }
server_setting() { # $1: name, $2: default, $3: the pattern the value must match
    local v
    v=${!1:-$(sed -n "s/^$1=//p" "$SERVER_ENV" | tail -1)}
    v=${v:-$2}
    [[ $v =~ $3 ]] || { echo "$SERVER_ENV: $1 is missing or malformed ('$v')" >&2; exit 1; }
    printf -v "$1" '%s' "$v"
}
server_setting OLLO_SERVER "" '^[A-Za-z0-9._-]+@[A-Za-z0-9._-]+$|^[A-Za-z0-9._-]+$'
server_setting OLLO_TS_TAG "" '^tag:[a-z0-9-]+$'
server_setting OLLO_TS_HOSTNAME ollo '^[a-z0-9-]+$'
server_setting OLLO_TS_TAILNET "" '^$|^[a-z0-9-]+(\.[a-z0-9-]+)*\.ts\.net$'
server_setting OLLO_MODEL "" '^[A-Za-z0-9._:/-]+$'
server_setting OLLO_DECISION_MODEL "" '^$|^[A-Za-z0-9._:/-]+$'
server_setting OLLO_EMBEDDING_MODEL "" '^$|^[A-Za-z0-9._:/-]+$'
server_setting OLLO_LLM_PORT 8080 '^[0-9]+$'
server_setting OLLO_LLM_KEY_FILE "" '^$|^[A-Za-z0-9_./~-]+$'
server_setting OLLO_TIMEZONE "$(readlink /etc/localtime | sed 's#.*/zoneinfo/##')" '^[A-Za-z0-9_+/-]+$'
server_setting OLLO_THREADS 8 '^[0-9]+$'
server_setting OLLO_LIVE_THREADS 4 '^[0-9]+$'
server_setting OLLO_KEEP_AUDIO false '^(true|false)$'
P='~/.local/bin/podstacks'

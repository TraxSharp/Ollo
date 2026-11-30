#!/usr/bin/env python3
"""Derive apps-nouserns.json from podman's default seccomp profile.

Used by the Ollo app container (not by the ts and netfw sidecars, which
need NET_ADMIN). Differences from the default:

- no new user namespaces: clone() is allowed only without CLONE_NEWUSER,
  clone3() returns ENOSYS so glibc falls back to the filterable clone(),
  unshare()/setns() are denied. A nested userns hands an unprivileged process
  CAP_SYS_ADMIN/NET_ADMIN over fresh namespaces, which is the usual first step
  of kernel LPE exploits.
- no mount API at all (mount, fsopen, open_tree, move_mount, pivot_root, ...).
- no kernel keyring (keyctl/add_key/request_key).

ops/server/install.sh runs it the first time; re-run it after a podman or
containers-common update:
  python3 make-apps-nouserns.py > ~/.config/containers/seccomp/apps-nouserns.json
"""
import json

CLONE_NEWUSER = 0x10000000
DENY = ["unshare", "setns", "mount", "umount", "umount2", "fsopen", "fsmount",
        "fsconfig", "fspick", "open_tree", "open_tree_attr", "move_mount",
        "mount_setattr", "pivot_root", "keyctl", "add_key", "request_key"]

p = json.load(open("/usr/share/containers/seccomp.json"))
strip = set(DENY) | {"clone", "clone3"}
rules = []
for r in p["syscalls"]:
    names = [n for n in r["names"] if n not in strip]
    if names:
        rules.append({**r, "names": names})
rules.append({"names": ["clone"], "action": "SCMP_ACT_ALLOW",
              "args": [{"index": 0, "value": CLONE_NEWUSER, "valueTwo": 0,
                        "op": "SCMP_CMP_MASKED_EQ"}]})
rules.append({"names": ["clone3"], "action": "SCMP_ACT_ERRNO", "errnoRet": 38})
rules.append({"names": DENY, "action": "SCMP_ACT_ERRNO", "errnoRet": 1})
p["syscalls"] = rules
print(json.dumps(p, indent=1))
